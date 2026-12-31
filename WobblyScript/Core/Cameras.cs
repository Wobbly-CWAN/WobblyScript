using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// Where players look from after <c>player:set_camera</c>. Each scope has at most one view for a player and the newest one
    /// shows; when none is left the player has their own camera again.
    /// </summary>
    internal sealed class Cameras
    {
        private sealed class Entry
        {
            public Scope Scope;
            public View View;
            /// <summary>Inside the call that set it, which then answers a refusal itself.</summary>
            public bool Setting;
            public string Why;
        }

        private sealed class Body
        {
            /// <summary>Newest last.</summary>
            public readonly List<Entry> Entries = new List<Entry>();
            public double NextCheck;
            public Entry Newest => Entries[Entries.Count - 1];
        }

        private readonly Dictionary<uint, Body> players = new Dictionary<uint, Body>();
        // The fixed places each pack asked for lately, and when.
        private readonly Dictionary<PackRuntime, Dictionary<string, double>> places = new Dictionary<PackRuntime, Dictionary<string, double>>();
        private readonly IHost host;

        public Cameras(IHost host) { this.host = host; }

        /// <returns>null, or why not; then everything is as it was.</returns>
        public string Set(Scope scope, uint id, View view)
        {
            if (!view.Other.HasValue && TooFast(scope.Pack, view.Key)) return Reasons.TooFast;
            if (!players.TryGetValue(id, out var b)) players.Add(id, b = new Body());
            int index = b.Entries.FindIndex(e => e.Scope == scope);
            var own = index < 0 ? null : b.Entries[index];
            if (own != null) b.Entries.RemoveAt(index);
            var entry = new Entry { Scope = scope, View = view, Setting = true };
            b.Entries.Add(entry);
            if (!scope.CameraUndo)
            {
                scope.CameraUndo = true;    // one undo per scope, however often it sets
                scope.OnEnd(() => Drop(scope));
            }
            Apply(id, b);
            entry.Setting = false;
            if (entry.Why != null && b.Entries.Remove(entry))
            {
                if (own != null) b.Entries.Insert(index, own);
                Show(id, b);
            }
            return entry.Why;
        }

        /// <summary>Whether a script has set this player's camera.</summary>
        public bool Has(uint id) => players.ContainsKey(id);

        /// <summary>The pack's view of this player goes.</summary>
        public void Release(PackRuntime pack, uint id)
        {
            if (players.TryGetValue(id, out var b)) Remove(id, b, e => e.Scope.Pack == pack);
        }

        // The scope ended: at once, as there may be no later tick.
        private void Drop(Scope scope)
        {
            foreach (var id in players.Keys.ToList()) Remove(id, players[id], e => e.Scope == scope);
        }

        private void Remove(uint id, Body b, Predicate<Entry> which)
        {
            var newest = b.Newest;
            if (b.Entries.RemoveAll(which) == 0) return;
            if (b.Entries.Count == 0 || b.Newest != newest) Show(id, b);
        }

        // The newest view, or their own camera when there is none.
        private void Show(uint id, Body b)
        {
            if (b.Entries.Count > 0) Apply(id, b);
            else
            {
                players.Remove(id);
                host.SetView(id, null, _ => { });
            }
        }

        private void Apply(uint id, Body b)
        {
            var entry = b.Newest;
            b.NextCheck = host.RealTime + Limits.CameraCheckSeconds;
            host.SetView(id, entry.View, why => Answer(id, entry, why));
        }

        private void Answer(uint id, Entry entry, string why)
        {
            if (why == null) return;
            entry.Why = why;
            if (entry.Setting || !players.TryGetValue(id, out var b) || b.Newest != entry) return;
            host.Log(LogLevel.Warning, "[" + entry.Scope.Pack.Info.Id + "] player:set_camera: " +
                Texts.CleanName(host.PlayerById(id)?.Name) + "'s camera couldn't be set: " + why);
            Remove(id, b, e => e == entry);
        }

        /// <summary>A player left the game: nothing is asked of the game for them, and whoever watched them has their own.</summary>
        public void Left(uint id)
        {
            players.Remove(id);
            foreach (var other in players.Keys.ToList()) Remove(other, players[other], e => e.View.Other == id);
        }

        /// <summary>After the packs have stopped, which gave every camera back.</summary>
        public void Clear()
        {
            players.Clear();
            places.Clear();
        }

        /// <summary>The game takes a camera at a respawn, a seat or a move: it is set again.</summary>
        public void Tick()
        {
            if (players.Count == 0) return;
            double now = host.RealTime;
            foreach (var id in players.Keys.ToList())
            {
                if (!players.TryGetValue(id, out var b) || now < b.NextCheck) continue;
                b.NextCheck = now + Limits.CameraCheckSeconds;
                if (!host.HasView(id)) Apply(id, b);
            }
        }

        private bool TooFast(PackRuntime pack, string key)
        {
            if (!places.TryGetValue(pack, out var asked)) places.Add(pack, asked = new Dictionary<string, double>(StringComparer.Ordinal));
            double now = host.RealTime;
            foreach (var old in asked.Where(a => now - a.Value >= 1).Select(a => a.Key).ToList()) asked.Remove(old);
            if (!asked.ContainsKey(key) && asked.Count >= Limits.CameraPlacesPerSecond) return true;
            asked[key] = now;
            return false;
        }
    }
}
