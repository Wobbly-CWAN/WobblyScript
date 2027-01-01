using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>
    /// The line of text a script keeps on a player's screen. A player's own text wins over the one for everyone, and of each
    /// kind the newest shows. Players whose machine has no toolkit get a banner when the text changes.
    /// </summary>
    internal sealed class StatusLines
    {
        private sealed class Entry { public Scope Scope; public uint? Id; public string Text; }

        private sealed class Line
        {
            public double SeenAt;
            /// <summary>What should show, as the last look found it; the one the toolkit's line shows now.</summary>
            public string Text, Shown;
            /// <summary>The toolkit's line, or else a banner, still has to take up <see cref="Text"/>.</summary>
            public bool Due, BannerDue;
            public string LastBanner;
            public double NextTry = double.NegativeInfinity;
            public int Failures;
        }

        // Newest last.
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<uint, Line> players = new Dictionary<uint, Line>();
        private readonly IHost host;
        private readonly BannerLimiter banners;
        private readonly LogOnce once;

        public StatusLines(IHost host, BannerLimiter banners, LogOnce once)
        {
            this.host = host;
            this.banners = banners;
            this.once = once;
        }

        /// <summary>How many texts scripts have set, for the gates.</summary>
        public int Count => entries.Count;

        public void See(uint id)
        {
            if (!players.ContainsKey(id)) players[id] = new Line { SeenAt = host.RealTime };
        }

        public void Left(uint id)
        {
            players.Remove(id);
            entries.RemoveAll(e => e.Id == id);
        }

        /// <summary>A scope's text for one player, or for everyone without an id; null takes it back.</summary>
        /// <returns>null, or why not.</returns>
        public string Set(Scope scope, uint? id, string text)
        {
            if (!host.IsAuthority) return Reasons.NotHost;
            if (id.HasValue)
            {
                if (host.PlayerById(id.Value) == null) return Reasons.PlayerLeft;
                See(id.Value);
            }
            entries.RemoveAll(e => e.Scope == scope && e.Id == id);
            if (text == null) return null;
            entries.Add(new Entry { Scope = scope, Id = id, Text = text });
            if (!scope.StatusUndo)
            {
                scope.StatusUndo = true;
                scope.OnEnd(() => Drop(scope));
            }
            return null;
        }

        // The scope ended: the lines change at once, as there may be no later tick.
        private void Drop(Scope scope)
        {
            if (entries.RemoveAll(e => e.Scope == scope) == 0) return;
            foreach (var pair in players)
                if (Look(pair.Key, pair.Value) && host.IsAuthority) Send(pair.Key, pair.Value);
        }

        public void Tick()
        {
            if (!host.IsAuthority) return;
            double now = host.RealTime;
            foreach (var pair in players)
            {
                var line = pair.Value;
                Look(pair.Key, line);
                if (line.Due && now >= line.NextTry) Send(pair.Key, line);
                if (line.BannerDue && now >= line.NextTry && now - line.SeenAt >= Limits.StatusFirstBannerSeconds
                    && banners.IsFree(pair.Key))
                    Banner(pair.Key, line);
            }
        }

        private Entry Wanted(uint id) => entries.FindLast(e => e.Id == id) ?? entries.FindLast(e => e.Id == null);

        // Whether what should show has changed.
        private bool Look(uint id, Line line)
        {
            var text = Wanted(id)?.Text;
            if (text == line.Text) return false;
            line.Text = text;
            line.Due = true;
            line.BannerDue = false;
            line.Failures = 0;
            return true;
        }

        // The toolkit's line is tried first each time: a toolkit that answers late gets it from the next change on.
        private void Send(uint id, Line line)
        {
            line.Due = false;
            if (line.Text == line.Shown) return;
            line.NextTry = host.RealTime + Limits.StatusGapSeconds;
            var result = host.Status(id, line.Text == null ? null : Texts.PlainText(line.Text));
            switch (result)
            {
                case "RanHere":
                case "Queued":
                    line.Shown = line.Text;
                    break;
                case "NotReadyYet":
                    line.Due = true;
                    line.NextTry = host.RealTime + Limits.StatusRetrySeconds;
                    break;
                case "NoToolkit":
                case "NoChannel":
                case "PeerTooOld":
                    line.Shown = null;
                    line.NextTry = double.NegativeInfinity;      // nothing was sent: no gap before the banner
                    line.BannerDue = line.Text != null && line.Text != line.LastBanner;
                    break;
                default:
                    line.Due = Retry(line, result);
                    break;
            }
        }

        private void Banner(uint id, Line line)
        {
            var wanted = Wanted(id);
            var why = banners.Banner(wanted.Scope, id, wanted.Text, "status");
            if (why == null)
            {
                line.LastBanner = line.Text;
                line.BannerDue = false;
            }
            else line.BannerDue = Retry(line, why);
        }

        private bool Retry(Line line, string why)
        {
            line.NextTry = host.RealTime + Limits.StatusRetrySeconds;
            if (++line.Failures < Limits.StatusTries) return true;
            once.Log(LogLevel.Warning, "status", why, "a status text wasn't sent: " + why);
            return false;
        }

        public void Clear()
        {
            entries.Clear();
            players.Clear();
        }
    }
}
