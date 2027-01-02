using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// The props behind Core's piece keys: the toolkit's world objects with their colliders off before the toolkit takes
    /// them over, so a piece is never in anybody's way and lifts nothing. Every call into the game is guarded: a failure is
    /// logged once.
    /// </summary>
    internal sealed class WorldPieces
    {
        private sealed class Entry
        {
            /// <summary>Null until it has arrived.</summary>
            public ModWorldObject Obj;
            public Vector3 Position;
            public Quaternion Rotation;
            public Rgb? Colour;
            public bool Cancelled;
            /// <summary>The map there was on its way when the spawn was asked for.</summary>
            public bool Loading;
            public Action<string> Done;
        }

        private readonly Action<LogLevel, string> log;
        private readonly Dictionary<long, Entry> entries = new Dictionary<long, Entry>();
        // Pieces nobody has a key for any more that couldn't be deleted yet: just appeared.
        private readonly List<ModWorldObject> doomed = new List<ModWorldObject>();
        private readonly HashSet<string> said = new HashSet<string>(StringComparer.Ordinal);
        private long next;
        private float nextPump;

        public WorldPieces(Action<LogLevel, string> log) { this.log = log; }

        public long Spawn(SpawnRow row, PieceAt at, Rgb? colour, Action<string> done)
        {
            long key = ++next;
            var entry = new Entry { Position = Position(at), Colour = colour, Done = done };
            entries[key] = entry;
            try
            {
                entry.Rotation = Rotation(at);
                entry.Loading = OnItsWay(entry.Position);
                Request(row.Prefab, entry, key);
            }
            catch (Exception e)
            {
                Failed("spawn", e);
                if (entries.Remove(key)) done("failed");
            }
            return key;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Request(string prefab, Entry entry, long key) =>
            ModWorldObjects.Spawn(prefab, entry.Position, entry.Rotation, CollidersOff, (r, o) => Arrived(key, r, o));

        // Before the toolkit takes the prop over: what has no collider on then is never counted as solid.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CollidersOff(GameObject g)
        {
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }

        private void Arrived(long key, ModRespawnResult result, ModWorldObject o)
        {
            // Not there any more: the world unloaded while it was on the way.
            if (!entries.TryGetValue(key, out var entry))
            {
                Doom(o);
                return;
            }
            if (entry.Cancelled)
            {
                entries.Remove(key);
                Doom(o);
                return;
            }
            if (result != ModRespawnResult.Done || o == null)
            {
                Give(key, o, WhyFailed(entry));
                return;
            }
            entry.Obj = o;
            try { PutDownThere(key, entry, o); }
            catch (Exception e)
            {
                Failed("spawn", e);
                Give(key, o, "failed");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PutDownThere(long key, Entry entry, ModWorldObject o) =>
            o.PutDown(entry.Position, entry.Rotation, r => PutDown(key, o, r));

        private void PutDown(long key, ModWorldObject o, ModRespawnResult result)
        {
            if (!entries.TryGetValue(key, out var entry))
            {
                Doom(o);
                return;
            }
            if (result != ModRespawnResult.Done)
            {
                Give(key, o, WhyFailed(entry));
                return;
            }
            if (entry.Colour.HasValue) Paint(o, entry.Colour.Value);
            var done = entry.Done;
            entry.Done = null;
            done?.Invoke(null);
        }

        private string WhyFailed(Entry entry) => entry.Loading || OnItsWay(entry.Position) ? "loading" : "failed";

        private bool OnItsWay(Vector3 at)
        {
            try { return MapLoading.Coming(at); }
            catch (Exception e)
            {
                Failed("area", e);
                return false;
            }
        }

        // It didn't work: forgotten, removed, and the answer given.
        private void Give(long key, ModWorldObject o, string why)
        {
            if (!entries.TryGetValue(key, out var entry)) return;
            entries.Remove(key);
            Doom(o);
            entry.Done?.Invoke(why);
        }

        // Null before it arrived and once it's gone. A gone one stays gone, so its entry goes too.
        private ModWorldObject Valid(long key)
        {
            if (!entries.TryGetValue(key, out var entry) || entry.Obj == null) return null;
            if (entry.Obj.IsValid) return entry.Obj;
            entries.Remove(key);
            return null;
        }

        public bool Has(long key)
        {
            try { return Valid(key) != null; }
            catch (Exception e)
            {
                Failed("look", e);
                return true;
            }
        }

        public bool Move(long key, PieceAt at)
        {
            try
            {
                var o = Valid(key);
                return o != null && MoveTo(o, Position(at), Rotation(at));
            }
            catch (Exception e)
            {
                Failed("move", e);
                return false;
            }
        }

        // Within its square Fix is enough. In another one PutDown also moves it to that one's scene, or it would go with the old one.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool MoveTo(ModWorldObject o, Vector3 position, Quaternion rotation)
        {
            var area = ModWorld.AreaAt(position);
            if (area == null) return false;
            if (area == ModWorld.AreaAt(o.GameObject.transform.position)) return o.Fix(position, rotation);
            if (!o.Hold()) return false;
            var result = ModRespawnResult.Failed;
            o.PutDown(position, rotation, r => result = r);      // answers inside the call
            if (result == ModRespawnResult.Done) return true;
            o.CancelHold();      // back where it was; a held one could never be moved again
            return false;
        }

        /// <returns>False when it takes no colour, or is gone.</returns>
        public bool Paint(long key, Rgb colour)
        {
            var o = Valid(key);
            return o != null && Paint(o, colour);
        }

        private bool Paint(ModWorldObject o, Rgb colour)
        {
            try { return PaintProp(o, colour); }
            catch (Exception e)
            {
                Failed("paint", e);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool PaintProp(ModWorldObject o, Rgb colour)
        {
            var part = o.GameObject.GetComponentInChildren<PropColour>();
            if (!part) return false;
            part.SetPrimaryColour(new Color(colour.R, colour.G, colour.B));
            return true;
        }

        /// <returns>True when it's gone now (or was); false to be asked again.</returns>
        public bool Remove(long key)
        {
            try
            {
                if (!entries.TryGetValue(key, out var entry)) return true;
                if (entry.Obj == null)
                {
                    entry.Cancelled = true;     // deleted when it arrives
                    return true;
                }
                if (entry.Obj.IsValid && !entry.Obj.Delete()) return false;
                entries.Remove(key);
                return true;
            }
            catch (Exception e)
            {
                Failed("remove", e);
                return false;
            }
        }

        // Deleted now, or as soon as the toolkit can.
        private void Doom(ModWorldObject o)
        {
            try
            {
                if (o == null || !o.IsValid) return;
                if (!o.Delete()) doomed.Add(o);
            }
            catch (Exception e) { Failed("remove", e); }
        }

        /// <summary>Called once a frame; asks again four times a second.</summary>
        public void Pump()
        {
            if (doomed.Count == 0 || Time.realtimeSinceStartup < nextPump) return;
            nextPump = Time.realtimeSinceStartup + 0.25f;
            try { doomed.RemoveAll(o => !o.IsValid || o.Delete()); }
            catch (Exception e) { Failed("remove", e); }
        }

        /// <summary>Every pack has stopped and the world stays: nobody has a key any more, so what is here goes as soon as it can.</summary>
        public void Orphan()
        {
            foreach (var entry in entries.Values)
                if (entry.Obj != null) Doom(entry.Obj);
            entries.Clear();      // one still on the way is deleted when it arrives (Arrived, PutDown)
        }

        /// <summary>The world is going, and everything in it.</summary>
        public void Clear()
        {
            entries.Clear();
            doomed.Clear();
        }

        private static Vector3 Position(PieceAt at) => new Vector3((float)at.X, (float)at.Y, (float)at.Z);

        private static Quaternion Rotation(PieceAt at) => Quaternion.Euler(0f, (float)(at.Yaw % 360), (float)(at.Roll % 360));

        private void Failed(string what, Exception e)
        {
            if (said.Add(what + " " + e.GetType().Name)) log(LogLevel.Warning, "piece " + what + " failed: " + e);
        }
    }

    /// <summary>Whether the part of the map at a place is on its way.</summary>
    internal static class MapLoading
    {
        // The game counts that part of the map as loaded, but its scene isn't ready. The game's question is the one
        // ModWorld.LoadedSquares asks, for one square.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Coming(Vector3 at)
        {
            if (ModWorld.AreaAt(at) != null || !UnitySingleton<WorldManager>.InstanceExists) return false;
            var world = UnitySingleton<WorldManager>.Instance;
            var square = WorldManager.WorldToChunkSpace(at);
            return world.IsChunkValid(square) && world.IsChunkLoaded(square);
        }
    }
}
