using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Raises the player events by comparing each look at the players with the last one: players.joined and players.left, then
    /// for each player players.died, respawned, seated and unseated.
    /// </summary>
    internal sealed class PlayerDiff
    {
        private struct Seen
        {
            public bool? Dead, Seated;
            public int? Body;
        }

        private Dictionary<uint, PlayerInfo> known;
        private Dictionary<uint, Seen> seen = new Dictionary<uint, Seen>();
        // The numbers of the players who left. Reset keeps them: the game's counter isn't reset either.
        private readonly HashSet<uint> left = new HashSet<uint>();

        /// <summary>Who was there at the last look; null before the first.</summary>
        public IReadOnlyDictionary<uint, PlayerInfo> Known => known;

        /// <summary>Whether a player of this number was there and has left.</summary>
        public bool HasLeft(uint id) => left.Contains(id);

        /// <summary>Forget who was there; the next poll is a first look again.</summary>
        public void Reset()
        {
            known = null;
            seen.Clear();
        }

        public void Poll(Scheduler scheduler, IHost host)
        {
            host.LookForArrivals();
            var now = new Dictionary<uint, PlayerInfo>();
            foreach (var p in host.Players())
                now[p.Id] = p;
            var before = known;
            known = now;
            // Ahead of players.joined, which may ask for their saved data.
            foreach (var id in now.Keys) scheduler.People.See(id);
            foreach (var id in now.Keys) scheduler.Statuses.See(id);
            // The game never hands a number out twice (handles rest on that), so say so if it ever does.
            foreach (var id in now.Keys)
                if (left.Remove(id))
                    scheduler.Once.Log(LogLevel.Error, "player number", "reused", "player number " + id +
                        " came back after its player left; scripts may take the new player for the old one. Please report this.");
            if (before == null)
                // Every pack hears who is there. A connect that came first has found nobody, so nobody is heard twice.
                foreach (var p in PlayerCalls.Sorted(host, now.Values)) scheduler.RaisePlayer("players.joined", p.Id, p);
            else
            {
                foreach (var id in now.Keys)
                    if (!before.ContainsKey(id)) scheduler.RaisePlayer("players.joined", id, now[id]);
                foreach (var id in before.Keys)
                    if (!now.ContainsKey(id))
                    {
                        left.Add(id);
                        scheduler.Areas.Left(id, before[id]);
                        scheduler.RaisePlayer("players.left", id, before[id]);
                        scheduler.PlayerGone(id);
                    }
            }
            scheduler.Areas.See(now.Keys);
            Look(scheduler, host, now);
        }

        // A player seen for the first time is only recorded, and a read that failed changes nothing.
        private void Look(Scheduler scheduler, IHost host, Dictionary<uint, PlayerInfo> now)
        {
            var next = new Dictionary<uint, Seen>();
            foreach (var pair in now)
            {
                uint id = pair.Key;
                var read = new Seen
                {
                    Dead = Read(scheduler, () => host.State(id, PlayerState.Dead)),
                    Seated = Read(scheduler, () => host.State(id, PlayerState.Seated)),
                    Body = Read(scheduler, () => host.BodyId(id)),
                };
                // Also on a first look, which makes the note of their body.
                bool lastDied = Read(scheduler, () => (bool?)host.LastBodyDied(id)) == true;
                if (seen.TryGetValue(id, out var was))
                {
                    var info = pair.Value;
                    void Raise(string name) =>
                        scheduler.RaiseCore(name, (object)id, id, null, pack => new DynValue[0], pack => new[] { pack.Handles.Get(id, info) }, true);
                    // The way from seat to seat isn't getting out; the look after the drive compares with before it.
                    if (scheduler.Drives.Under(id)) read.Seated = was.Seated;
                    // The game may kill and give a new body between two looks; then only the old body tells.
                    if (lastDied)
                    {
                        if (was.Dead != true) Raise("players.died");
                        was.Dead = false;       // the new body starts alive
                    }
                    if (was.Body.HasValue && read.Body.HasValue && was.Body != read.Body) Raise("players.respawned");
                    if (was.Dead == false && read.Dead == true) Raise("players.died");
                    if (was.Seated == false && read.Seated == true) Raise("players.seated");
                    if (was.Seated == true && read.Seated == false) Raise("players.unseated");
                    read.Dead = read.Dead ?? was.Dead;
                    read.Seated = read.Seated ?? was.Seated;
                    read.Body = read.Body ?? was.Body;
                }
                next[id] = read;
            }
            seen = next;
        }

        private static T? Read<T>(Scheduler scheduler, Func<T?> read) where T : struct
        {
            try { return read(); }
            catch (Exception e)
            {
                scheduler.Once.Log(LogLevel.Warning, "player events", e.GetType().Name,
                    "reading a player's state failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }
    }
}
