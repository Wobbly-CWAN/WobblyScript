using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// Who holds whose outfit off. While any scope holds a player, the body is undressed, again after a new body or a piece the
    /// game put on; when none does, the saved outfit is loaded. Game calls are spaced.
    /// </summary>
    internal sealed class Outfits
    {
        private sealed class Body
        {
            public readonly List<Scope> Holders = new List<Scope>();
            /// <summary>We took clothes off and haven't given them back.</summary>
            public bool Bare;
            /// <summary>What should be worn hasn't been sent yet.</summary>
            public bool Due;
            public double SentAt = double.NegativeInfinity;
            public double CheckedAt;
            /// <summary>Failed calls in a row, and when the last one was.</summary>
            public int Failures;
            public double FailedAt = double.NegativeInfinity;
        }

        private readonly Dictionary<uint, Body> players = new Dictionary<uint, Body>();
        private readonly IHost host;
        private readonly LogOnce once;

        /// <summary>Game calls that returned, for the self-test.</summary>
        public int TakenOff, GivenBack;

        public Outfits(IHost host, LogOnce once)
        {
            this.host = host;
            this.once = once;
        }

        /// <summary>A scope starts or stops holding a player's outfit off.</summary>
        /// <returns>null, or why not.</returns>
        public string Set(Scope scope, uint id, bool wear)
        {
            double now = host.RealTime;
            if (!players.TryGetValue(id, out var b))
            {
                if (wear) return null;
                players[id] = b = new Body { CheckedAt = now };
            }
            if (!wear)
            {
                if (!b.Holders.Contains(scope)) b.Holders.Add(scope);
                if (!scope.OutfitUndo)
                {
                    scope.OutfitUndo = true;    // one undo per scope, however often it asks
                    scope.OnEnd(() => Drop(scope));
                }
                b.Due = true;
                if (now - b.SentAt < Limits.OutfitGapSeconds || Apply(id, b, now)) return null;
                b.Holders.Remove(scope);
                return "unavailable";
            }
            if (!b.Holders.Remove(scope) || b.Holders.Count > 0) return null;
            b.Due = b.Bare;
            if (!b.Due || now - b.SentAt < Limits.OutfitGapSeconds) return null;
            return Apply(id, b, now) ? null : "unavailable";
        }

        // The scope ended: at once, gap or not, as there may be no later tick.
        private void Drop(Scope scope)
        {
            foreach (var pair in players)
            {
                var b = pair.Value;
                if (b.Holders.Remove(scope) && b.Holders.Count == 0 && b.Bare) Apply(pair.Key, b, host.RealTime);
            }
        }

        public void Tick()
        {
            if (players.Count == 0) return;
            double now = host.RealTime;
            foreach (var id in players.Keys.ToList())
            {
                var b = players[id];
                if (now - b.CheckedAt >= Limits.OutfitCheckSeconds)
                {
                    b.CheckedAt = now;
                    if (host.PlayerById(id) == null)
                    {
                        players.Remove(id);
                        continue;
                    }
                    if (b.Holders.Count > 0) Check(id, b);
                }
                bool gap = now - Math.Max(b.SentAt, b.FailedAt) >= Limits.OutfitGapSeconds;
                if (b.Due && gap) Apply(id, b, now);
                else if (!b.Due && b.Holders.Count == 0 && !b.Bare) players.Remove(id);
            }
        }

        // A new body, or the game put something on.
        private void Check(uint id, Body b)
        {
            if (!host.IsAuthority) return;
            try
            {
                var s = host.Outfit(id);
                if (s != null && s.Value.Wearing && !s.Value.Parachute) b.Due = true;
            }
            catch (Exception e) { Failed(e); }
        }

        // false when the game can't do it.
        private bool Apply(uint id, Body b, double now)
        {
            b.Due = false;
            if (!host.IsAuthority) return true;
            try
            {
                if (b.Holders.Count > 0)
                {
                    var s = host.Outfit(id);
                    if (s == null || !s.Value.Wearing || s.Value.Parachute) return true;
                    b.Bare = true;      // before the call: one that fails half-way must still be undone
                    host.TakeOffOutfit(id);
                    b.SentAt = now;
                    b.Failures = 0;
                    TakenOff++;
                }
                else if (b.Bare)
                {
                    host.GiveBackOutfit(id);
                    b.Bare = false;
                    b.SentAt = now;
                    b.Failures = 0;
                    GivenBack++;
                }
                return true;
            }
            catch (Exception e)
            {
                b.FailedAt = now;
                b.Due = ++b.Failures < Limits.OutfitTries;
                Failed(e);
                return false;
            }
        }

        private void Failed(Exception e) =>
            once.Log(LogLevel.Warning, "outfit", e.GetType().Name, "taking off or giving back an outfit failed: " + e);

        public void Clear() => players.Clear();
    }
}
