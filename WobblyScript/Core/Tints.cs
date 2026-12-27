using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// Who colours whose body. Each scope has at most one colour per player and the newest one shows; when none is left the
    /// body gets its default back. Sends are spaced, and a colour the game changed or a new body is painted again.
    /// </summary>
    internal sealed class Tints
    {
        private sealed class Entry { public Scope Scope; public Rgb Colour; }

        private sealed class Body
        {
            public readonly List<Entry> Entries = new List<Entry>();
            public double SentAt = double.NegativeInfinity;
            public double CheckedAt;
            /// <summary>The body and colour of the last send; null before one, and after a look that found no body.</summary>
            public int? BodyId;
            public Rgb Sent;
            /// <summary>What should show hasn't been sent yet.</summary>
            public bool Due;
            /// <summary>Failed sends in a row, and when the last one was.</summary>
            public int Failures;
            public double FailedAt = double.NegativeInfinity;
        }

        private readonly Dictionary<uint, Body> players = new Dictionary<uint, Body>();
        private readonly IHost host;
        private readonly LogOnce once;

        public Tints(IHost host, LogOnce once)
        {
            this.host = host;
            this.once = once;
        }

        /// <summary>A scope's colour for a player, or null to take it back.</summary>
        /// <returns>null, or why not.</returns>
        public string Set(Scope scope, uint id, Rgb? colour)
        {
            double now = host.RealTime;
            if (!players.TryGetValue(id, out var b))
            {
                if (!colour.HasValue) return null;
                players[id] = b = new Body { CheckedAt = now };
            }
            bool showed = b.Entries.Count > 0 && b.Entries[b.Entries.Count - 1].Scope == scope;
            b.Entries.RemoveAll(e => e.Scope == scope);
            if (colour.HasValue)
            {
                b.Entries.Add(new Entry { Scope = scope, Colour = colour.Value });
                if (!scope.TintUndo)
                {
                    scope.TintUndo = true;      // one undo per scope, however often it tints
                    scope.OnEnd(() => Drop(scope));
                }
            }
            else if (!showed) return null;      // nothing on the body changes

            b.Due = !colour.HasValue || b.BodyId == null || !Same(b.Sent, colour.Value);
            if (!b.Due || now - b.SentAt < Limits.TintGapSeconds) return null;
            if (Send(id, b, now)) return null;
            b.Entries.RemoveAll(e => e.Scope == scope);
            return "unavailable";
        }

        // The scope ended: at once, as there may be no later tick.
        private void Drop(Scope scope)
        {
            foreach (var pair in players)
            {
                var b = pair.Value;
                bool showed = b.Entries.Count > 0 && b.Entries[b.Entries.Count - 1].Scope == scope;
                b.Entries.RemoveAll(e => e.Scope == scope);
                if (showed || b.Due) Send(pair.Key, b, host.RealTime);
            }
        }

        public void Tick()
        {
            if (players.Count == 0) return;
            double now = host.RealTime;
            foreach (var id in players.Keys.ToList())
            {
                var b = players[id];
                if (now - b.CheckedAt >= Limits.TintCheckSeconds)
                {
                    b.CheckedAt = now;
                    if (host.PlayerById(id) == null)
                    {
                        players.Remove(id);
                        continue;
                    }
                    if (b.Entries.Count > 0) Check(id, b);
                }
                bool gap = now - Math.Max(b.SentAt, b.FailedAt) >= Limits.TintGapSeconds;
                if (b.Due && gap) Send(id, b, now);
                else if (!b.Due && gap && b.Entries.Count == 0) players.Remove(id);
            }
        }

        // A new body, or the game put another colour on it.
        private void Check(uint id, Body b)
        {
            if (!host.IsAuthority) return;
            try
            {
                var body = host.Body(id);
                if (body == null) return;
                if (b.BodyId != body.Value.BodyId || !Same(body.Value.Now, b.Entries[b.Entries.Count - 1].Colour)) b.Due = true;
            }
            catch (Exception e) { Failed(e); }
        }

        // false when the game can't do it.
        private bool Send(uint id, Body b, double now)
        {
            b.Due = false;
            if (!host.IsAuthority) return true;
            try
            {
                var body = host.Body(id);
                if (body == null)
                {
                    b.BodyId = null;
                    return true;
                }
                bool undo = b.Entries.Count == 0;
                var colour = undo ? body.Value.Default : b.Entries[b.Entries.Count - 1].Colour;
                host.SetBody(id, colour, undo);
                b.SentAt = now;
                b.Failures = 0;
                b.BodyId = body.Value.BodyId;
                b.Sent = colour;
                return true;
            }
            catch (Exception e)
            {
                // It may have coloured the body before it failed: Tick sends again what should show, a few times.
                b.FailedAt = now;
                b.Due = ++b.Failures < Limits.TintTries;
                Failed(e);
                return false;
            }
        }

        private void Failed(Exception e) =>
            once.Log(LogLevel.Warning, "tint", e.GetType().Name, "colouring a player failed: " + e);

        private static bool Same(Rgb a, Rgb b) =>
            Math.Abs(a.R - b.R) <= 0.01f && Math.Abs(a.G - b.G) <= 0.01f && Math.Abs(a.B - b.B) <= 0.01f;

        public void Clear() => players.Clear();
    }
}
