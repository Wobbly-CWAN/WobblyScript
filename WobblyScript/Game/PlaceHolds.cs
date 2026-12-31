using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// Keeps the map loaded where a vehicle is to appear: the host loads it only round players, and removes what stands
    /// elsewhere. The game counts each square as often as it's added, so every ticket removes its own.
    /// </summary>
    internal sealed class PlaceHolds
    {
        private const double LoadSeconds = 12, LeaveSeconds = 3;
        private const float GroundAbove = 4f, GroundDepth = 12f;

        private enum Step { Scene, Terrain, Ready, Never }

        private sealed class Ticket
        {
            public Vector3 At;
            public Vector2Int Middle;
            public Step Step;
            public double From;
            public double? LeaveAt;
            public readonly List<Vector2Int> Squares = new List<Vector2Int>();
            public bool Loading => Step == Step.Scene || Step == Step.Terrain;
        }

        private readonly GameHost host;
        private readonly Dictionary<long, Ticket> tickets = new Dictionary<long, Ticket>();
        private long last;

        public PlaceHolds(GameHost host) { this.host = host; }

        public long Keep(Vector3 at)
        {
            var ticket = new Ticket { At = at, From = host.RealTime };
            tickets[++last] = ticket;
            host.Guarded("keeping the map loaded at a place", () => Add(ticket));
            return last;
        }

        public bool? Ready(long place)
        {
            if (!tickets.TryGetValue(place, out var ticket) || ticket.Step == Step.Never) return null;
            return ticket.Step == Step.Ready;
        }

        public void Leave(long place)
        {
            if (tickets.TryGetValue(place, out var ticket)) ticket.LeaveAt = ticket.LeaveAt ?? host.RealTime + LeaveSeconds;
        }

        public void Pump()
        {
            if (tickets.Count == 0) return;
            foreach (var pair in tickets.ToList())
            {
                var ticket = pair.Value;
                if (ticket.Loading) Load(ticket);
                if (ticket.LeaveAt == null || host.RealTime < ticket.LeaveAt) continue;
                tickets.Remove(pair.Key);
                Remove(ticket);
            }
        }

        public void Clear()
        {
            foreach (var ticket in tickets.Values) Remove(ticket);
            tickets.Clear();
        }

        /// <summary>The highest ground from a little above the point downwards, players and vehicles left out.</summary>
        public float? GroundAt(Vector3 at) => host.Guarded("looking for the ground", () => Ground(at), null);

        private void Load(Ticket ticket)
        {
            host.Guarded("loading the map at a place", () => Advance(ticket));
            double took = host.RealTime - ticket.From;
            if (ticket.Loading && took > LoadSeconds)
                ticket.Step = host.Guarded("looking at the map at a place", () => Loaded(ticket.At), false) ? Step.Ready : Step.Never;
            if (ticket.Loading) return;
            host.Log(LogLevel.Info, FormattableString.Invariant($"drive: map at ({ticket.At.x:0}, {ticket.At.z:0}) ") +
                (ticket.Step == Step.Ready ? FormattableString.Invariant($"ready after {took:0.0} s") : "didn't load"));
        }

        private void Remove(Ticket ticket)
        {
            foreach (var square in ticket.Squares) host.Guarded("letting a part of the map go", () => Unkeep(square));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Loaded(Vector3 at) => ModWorld.AreaAt(at) != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Add(Ticket ticket)
        {
            if (!UnitySingleton<WorldManager>.InstanceExists)
            {
                ticket.Step = Loaded(ticket.At) ? Step.Ready : Step.Never;
                return;
            }
            var world = UnitySingleton<WorldManager>.Instance;
            ticket.Middle = WorldManager.WorldToChunkSpace(ticket.At);
            if (Loaded(ticket.At) && !tickets.Values.Any(t => t != ticket && t.Loading && t.Middle == ticket.Middle))
                ticket.Step = Step.Ready;
            else if (!world.IsChunkValid(ticket.Middle) && !Loaded(ticket.At))
                ticket.Step = Step.Never;
            else
                // Its own guard: games before 1.0 can't skip the delay between two squares.
                host.Guarded("loading the map without a delay", NoDelay);
            // The squares around it too, so that there's a road when they drive off.
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    var square = new Vector2Int(ticket.Middle.x + x, ticket.Middle.y + y);
                    if (!world.IsChunkValid(square)) continue;
                    ticket.Squares.Add(square);     // noted first: a call that throws still gets its remove
                    world.AddKeepChunkLoaded(square);
                }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NoDelay()
        {
            if (UnitySingleton<GameInstance>.InstanceExists) UnitySingleton<GameInstance>.Instance.ForceNoLoadingDelay();
        }

        // The scene first, then the terrain over it, a frame apart.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Advance(Ticket ticket)
        {
            if (ticket.Step == Step.Scene && !Loaded(ticket.At)) return;
            var terrain = UnityEngine.Object.FindObjectOfType<WobblyTerrainManager>();   // Instance would create one where none exists
            if (!terrain) ticket.Step = Step.Ready;
            else if (ticket.Step == Step.Scene)
            {
                terrain.UpdateTerrains();
                ticket.Step = Step.Terrain;
            }
            else if (terrain.HasFinishedLoadingTerrain()) ticket.Step = Step.Ready;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Unkeep(Vector2Int square)
        {
            if (UnitySingleton<WorldManager>.InstanceExists) UnitySingleton<WorldManager>.Instance.RemoveKeepChunkLoaded(square);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float? Ground(Vector3 at)
        {
            var hits = Physics.RaycastAll(at + Vector3.up * GroundAbove, Vector3.down, GroundDepth, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float? highest = null;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i].collider;
                if (hit.GetComponentInParent<PlayerCharacter>() || hit.GetComponentInParent<PlayerVehicle>()) continue;
                if (highest == null || hits[i].point.y > highest) highest = hits[i].point.y;
            }
            return highest;
        }
    }
}
