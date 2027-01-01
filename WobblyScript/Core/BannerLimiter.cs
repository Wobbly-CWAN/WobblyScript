using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>
    /// One banner per 4 s per target, a queue of 3 per target, repeats dropped. Shared by all packs. In a full queue, a
    /// banner takes the place of an older one.
    /// </summary>
    internal sealed class BannerLimiter
    {
        private sealed class Entry { public Scope Scope; public string Text; public string Key; }

        private sealed class Target
        {
            public uint? Id;
            public double NextAllowed = double.MinValue;
            public readonly List<Entry> Queue = new List<Entry>();
            public readonly Dictionary<string, double> Recent = new Dictionary<string, double>(StringComparer.Ordinal);
        }

        private readonly Dictionary<long, Target> targets = new Dictionary<long, Target>();
        private readonly IHost host;
        private readonly LogOnce once;

        public BannerLimiter(IHost host, LogOnce once)
        {
            this.host = host;
            this.once = once;
        }

        /// <remarks>With the pack's <paramref name="replace"/> key, a queued banner with it is replaced and the text may repeat.</remarks>
        /// <returns>null when the banner was sent or queued, else why not.</returns>
        public string Banner(Scope scope, uint? id, string text, string replace = null)
        {
            if (!host.IsAuthority) return Reasons.NotHost;
            double now = host.RealTime;
            long key = id.HasValue ? id.Value : -1L;
            if (!targets.TryGetValue(key, out var t)) targets[key] = t = new Target { Id = id };

            string own = replace == null ? null : scope.Pack.Info.Id + "/" + replace;
            if (own == null && t.Recent.TryGetValue(text, out double at) && now - at < Limits.BannerDuplicateSeconds) return Reasons.BannerRepeat;

            var queued = own == null ? null : t.Queue.Find(e => e.Key == own);
            if (queued != null)
            {
                queued.Scope.QueuedBanners--;
                scope.QueuedBanners++;
                queued.Scope = scope;
                queued.Text = text;
            }
            else if (t.Queue.Count == 0 && now >= t.NextAllowed)
            {
                var failed = Send(t, text, now);
                if (failed != null) return failed;
            }
            else
            {
                if (t.Queue.Count >= Limits.BannerQueue && !MakeRoom(t, scope.Pack)) return Reasons.BannerFull;
                t.Queue.Add(new Entry { Scope = scope, Text = text, Key = own });
                scope.QueuedBanners++;
            }

            Remember(t, text, now);
            return null;
        }

        /// <summary>Whether a banner to this player would go out at once: none waits for them or for everyone.</summary>
        public bool IsFree(uint id) => IsFreeTarget(id) && IsFreeTarget(-1L);

        private bool IsFreeTarget(long key) =>
            !targets.TryGetValue(key, out var t) || t.Queue.Count == 0 && host.RealTime >= t.NextAllowed;

        // Takes out the pack's own oldest waiting banner, else the oldest of a pack that has more than one waiting: nobody
        // loses their only one to another pack.
        private static bool MakeRoom(Target t, PackRuntime pack)
        {
            var gone = t.Queue.Find(e => e.Scope.Pack == pack)
                ?? t.Queue.Find(e => t.Queue.Exists(o => o != e && o.Scope.Pack == e.Scope.Pack));
            if (gone == null) return false;
            t.Queue.Remove(gone);
            gone.Scope.QueuedBanners--;
            t.Recent.Remove(gone.Text);        // never shown, so it may be sent again
            return true;
        }

        private static void Remember(Target t, string text, double now)
        {
            if (t.Recent.Count >= 64)
            {
                var old = new List<string>();
                foreach (var pair in t.Recent)
                    if (now - pair.Value >= Limits.BannerDuplicateSeconds) old.Add(pair.Key);
                foreach (var k in old) t.Recent.Remove(k);
                if (t.Recent.Count >= 64) t.Recent.Clear();
            }
            t.Recent[text] = now;
        }

        private string Send(Target t, string text, double now)
        {
            var result = host.Banner(t.Id, text.Length > Limits.ToolkitBannerChars ? Texts.PlainText(text) : text);
            if (result != "Queued" && result != "RanHere")
            {
                once.Log(LogLevel.Warning, "banner", result, "a banner wasn't sent: " + result);
                return Reasons.FromSend(result);
            }
            t.NextAllowed = now + Limits.BannerGapSeconds;
            return null;
        }

        public void Tick()
        {
            double now = host.RealTime;
            foreach (var t in targets.Values)
            {
                if (t.Queue.Count == 0 || now < t.NextAllowed) continue;
                var e = t.Queue[0];
                t.Queue.RemoveAt(0);
                e.Scope.QueuedBanners--;
                if (host.IsAuthority) Send(t, e.Text, now);
            }
        }

        /// <summary>Forgets every target, once the packs stopped.</summary>
        public void Clear() => targets.Clear();

        public void DropScope(Scope scope)
        {
            foreach (var t in targets.Values) t.Queue.RemoveAll(e => e.Scope == scope);
            scope.QueuedBanners = 0;
        }

        /// <summary>Queued banners of a scope, counted from the queues.</summary>
        public int Count(Scope scope)
        {
            int n = 0;
            foreach (var t in targets.Values)
                foreach (var e in t.Queue)
                    if (e.Scope == scope) n++;
            return n;
        }
    }
}
