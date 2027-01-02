using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// Who holds whose icon hidden (<c>player:hide_icon</c>). The game is never told to move or change anybody: the other PCs get
    /// a "your character is nobody" message with a time ahead of the session clock, and an empty name. While any scope holds a
    /// player this is repeated. When none does, name and character are sent back at once, and new bodies are watched for until
    /// the clock has passed the times sent. Because of that watch this is not cleared when the packs stop, only when the world ends.
    /// </summary>
    internal sealed class Icons
    {
        /// <summary>One other PC, as one hidden or watched player sees it.</summary>
        private sealed class Viewer
        {
            public uint Pc, First;
            /// <summary>The highest time sent to this PC for this player; they only ever rise.</summary>
            public ulong Stamp;
            public bool Blocked;
            /// <summary>Name and character haven't reached this PC since they were due.</summary>
            public bool Owed;
            /// <summary>The name went out while there was no body to send.</summary>
            public bool Named;
            public int Tries;
            public double NextTry;
            /// <summary>When to send again, for a PC that may still be loading.</summary>
            public readonly List<double> Resends = new List<double>();

            public void Settle()
            {
                Blocked = Owed = Named = false;
                Resends.Clear();
            }
        }

        private sealed class Hidden
        {
            public uint Id;
            /// <summary>Empty while the player is only watched.</summary>
            public readonly List<Scope> Holders = new List<Scope>();
            public readonly Dictionary<uint, Viewer> Viewers = new Dictionary<uint, Viewer>();
            public int? Body;
            public double NextBlock;
            /// <summary>When the empty name goes out again after a new body.</summary>
            public readonly List<double> Names = new List<double>();
            /// <summary>The message for later joiners is still to be sent.</summary>
            public bool PutBack;
        }

        private readonly Dictionary<uint, Hidden> players = new Dictionary<uint, Hidden>();
        /// <summary>When each PC was first looked at, by its number and first player; numbers are used again.</summary>
        private readonly Dictionary<(uint, uint), double> seen = new Dictionary<(uint, uint), double>();
        private readonly IHost host;
        private readonly LogOnce once;

        public Icons(IHost host, LogOnce once)
        {
            this.host = host;
            this.once = once;
        }

        /// <summary>
        /// The PCs that are neither the host's nor the player's own, each with its lowest player id. <paramref name="all"/> has
        /// everyone in the session, with the PC number of a joined one and null for the host's own.
        /// </summary>
        public static List<IconViewer> ViewersOf(IEnumerable<(uint Id, uint? Pc)> all, uint id)
        {
            var list = all.ToList();
            int at = list.FindIndex(p => p.Id == id);
            if (at < 0) return new List<IconViewer>();
            var own = list[at].Pc;
            return list.Where(p => p.Pc.HasValue && p.Pc != own).GroupBy(p => p.Pc.Value)
                .Select(g => new IconViewer { Pc = g.Key, FirstPlayer = g.Min(p => p.Id) }).ToList();
        }

        /// <summary>Whether this game version can hide this player's icon.</summary>
        public bool Available(uint id)
        {
            try { return host.IconsAvailable(id); }
            catch (Exception e)
            {
                Failed(e);
                return false;
            }
        }

        /// <summary>A scope starts or stops holding a player's icon hidden.</summary>
        public void Set(Scope scope, uint id, bool shown)
        {
            if (!players.TryGetValue(id, out var h))
            {
                if (shown) return;
                players[id] = h = new Hidden { Id = id };
            }
            if (shown)
            {
                if (h.Holders.Remove(scope) && h.Holders.Count == 0) Show(h);
                return;
            }
            if (!scope.IconUndo)
            {
                scope.IconUndo = true;      // one undo per scope, however often it asks
                scope.OnEnd(() => Drop(scope));
            }
            if (h.Holders.Contains(scope)) return;
            h.Holders.Add(scope);
            if (h.Holders.Count == 1) Begin(h);
        }

        private void Drop(Scope scope)
        {
            foreach (var h in players.Values.ToList())
                if (h.Holders.Remove(scope) && h.Holders.Count == 0) Show(h);
        }

        private void Begin(Hidden h)
        {
            foreach (var v in h.Viewers.Values) v.Settle();
            h.Names.Clear();
            h.PutBack = false;
            h.Body = BodyOf(h.Id);
            h.NextBlock = host.RealTime + Limits.IconBlockSeconds;
            if (!host.IsAuthority) return;
            Try(() => host.ForgetLink(h.Id));
            Try(() => host.IconOnHost(h.Id, false));
            foreach (var v in Look(h)) Block(h, v);
        }

        private void Show(Hidden h)
        {
            h.Names.Clear();
            h.Body = BodyOf(h.Id);
            if (!host.IsAuthority) return;
            double now = host.RealTime;
            foreach (var v in Look(h))
            {
                Owe(v);
                SendShow(h, v, now);
                if (seen.TryGetValue((v.Pc, v.First), out var first) && now - first < Limits.IconNewPcSeconds)
                    foreach (var after in Limits.IconResendSeconds) v.Resends.Add(now + after);
            }
            h.PutBack = true;
            PutBack(h);
            Try(() => host.IconOnHost(h.Id, true));
        }

        private static void Owe(Viewer v)
        {
            v.Owed = true;
            v.Named = false;
            v.Tries = 0;
        }

        // Who is there now. A PC with the same number and another first player is a new one.
        private List<Viewer> Look(Hidden h)
        {
            var there = new List<Viewer>();
            List<IconViewer> now;
            try { now = host.IconViewers(h.Id); }
            catch (Exception e)
            {
                Failed(e);
                return there;
            }
            foreach (var pc in now)
            {
                if (!seen.ContainsKey((pc.Pc, pc.FirstPlayer))) seen[(pc.Pc, pc.FirstPlayer)] = host.RealTime;
                if (!h.Viewers.TryGetValue(pc.Pc, out var v)) h.Viewers[pc.Pc] = v = new Viewer { Pc = pc.Pc, First = pc.FirstPlayer };
                else if (v.First != pc.FirstPlayer)
                {
                    v.First = pc.FirstPlayer;
                    v.Settle();
                }
                there.Add(v);
            }
            return there;
        }

        private void Block(Hidden h, Viewer v)
        {
            Try(() =>
            {
                ulong stamp = Math.Max(host.NetClock() + Limits.IconLeadMs, v.Stamp + 1);
                if (!host.BlockIcon(h.Id, v.Pc, stamp)) return;
                v.Stamp = stamp;
                v.Blocked = true;
                host.SendName(h.Id, v.Pc, false);
            });
        }

        // The name, then the character. Without a body the name goes once, and the rest waits for one.
        private void SendShow(Hidden h, Viewer v, double now)
        {
            v.NextTry = now + Limits.IconTrySeconds;
            bool sent = false, body = BodyOf(h.Id).HasValue;
            try
            {
                if (!body)
                {
                    if (!v.Named) v.Named = host.SendName(h.Id, v.Pc, true);
                    return;
                }
                bool named = host.SendName(h.Id, v.Pc, true);
                ulong stamp = v.Stamp > 0 ? v.Stamp + 1 : host.NetClock();
                if (host.LinkIcon(h.Id, v.Pc, stamp))
                {
                    v.Stamp = stamp;
                    sent = named;
                }
            }
            catch (Exception e) { Failed(e); }
            if (sent) v.Owed = false;
            else if (body && ++v.Tries >= Limits.IconShowTries)
            {
                v.Owed = false;
                once.Log(LogLevel.Warning, "icon", "show", "showing a player's icon again failed " + Limits.IconShowTries + " times on a PC");
            }
        }

        private void PutBack(Hidden h)
        {
            if (!h.PutBack || !BodyOf(h.Id).HasValue) return;
            h.PutBack = false;
            Try(() => host.PutBackLink(h.Id));
        }

        public void Tick()
        {
            if (players.Count == 0) return;
            foreach (var h in players.Values.ToList())
            {
                try { Tick(h); }
                catch (Exception e) { Failed(e); }
            }
        }

        private void Tick(Hidden h)
        {
            if (host.InSession(h.Id) == null)
            {
                players.Remove(h.Id);
                return;
            }
            if (!host.IsAuthority) return;
            double now = host.RealTime;
            var body = BodyOf(h.Id);
            bool fresh = body.HasValue && body != h.Body;
            if (fresh) h.Body = body;
            var there = Look(h);
            if (h.Holders.Count > 0)
            {
                bool due = now >= h.NextBlock;
                if (due) h.NextBlock = now + Limits.IconBlockSeconds;
                if (fresh)
                {
                    Try(() => host.ForgetLink(h.Id));
                    h.Names.Clear();
                    foreach (var after in Limits.IconNameSeconds) h.Names.Add(now + after);
                }
                // Also every block: a second player on the host's PC may have come.
                if (fresh || due) Try(() => host.IconOnHost(h.Id, false));
                bool name = h.Names.RemoveAll(at => now >= at) > 0;
                foreach (var v in there)
                {
                    if (fresh || due || !v.Blocked) Block(h, v);
                    else if (name) Try(() => host.SendName(h.Id, v.Pc, false));
                }
                return;
            }
            if (fresh)
            {
                foreach (var v in there) Owe(v);
                Try(() => host.IconOnHost(h.Id, true));
            }
            bool waiting = false;
            ulong last = 0;
            foreach (var v in there)
            {
                if (v.Resends.RemoveAll(at => now >= at) > 0) Owe(v);
                if (v.Owed && (fresh || now >= v.NextTry)) SendShow(h, v, now);
                waiting |= v.Owed || v.Resends.Count > 0;
                if (v.Stamp > last) last = v.Stamp;
            }
            PutBack(h);
            if (!waiting && host.NetClock() > last) players.Remove(h.Id);
        }

        private int? BodyOf(uint id)
        {
            try { return host.BodyId(id); }
            catch (Exception e)
            {
                Failed(e);
                return null;
            }
        }

        private void Try(Action call)
        {
            try { call(); }
            catch (Exception e) { Failed(e); }
        }

        private void Failed(Exception e) =>
            once.Log(LogLevel.Warning, "icon", e.GetType().Name, "hiding or showing a player's icon failed: " + e);

        /// <summary>The world ends, and with it every body and controller.</summary>
        public void Clear()
        {
            players.Clear();
            seen.Clear();
        }
    }
}
