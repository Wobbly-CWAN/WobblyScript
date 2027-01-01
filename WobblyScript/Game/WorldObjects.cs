using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// The props and vehicles behind Core's object keys, through the toolkit's world objects: a prop is spawned and put down,
    /// a vehicle is a working standing thing that drives. Every toolkit call is guarded: a failure is logged once and
    /// answers "failed".
    /// </summary>
    internal sealed class WorldObjects
    {
        private sealed class Entry
        {
            /// <summary>Null until it has arrived.</summary>
            public ModWorldObject Obj;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool Vehicle, Board, WantFixed, Cancelled;
            /// <summary>The map there was on its way when the spawn was asked for.</summary>
            public bool Loading;
            public Action<string> Done;
        }

        private readonly Action<LogLevel, string> log;
        private readonly Dictionary<long, Entry> entries = new Dictionary<long, Entry>();
        // Things nobody has a key for any more that couldn't be deleted yet: just appeared, or a vehicle in use.
        private readonly List<ModWorldObject> doomed = new List<ModWorldObject>();
        private readonly HashSet<string> said = new HashSet<string>(StringComparer.Ordinal);
        private long next;

        public WorldObjects(Action<LogLevel, string> log) { this.log = log; }

        /// <summary>Waiting to be deleted.</summary>
        internal int DoomedCount => doomed.Count;
        internal int Count => entries.Count;

        /// <summary>The toolkit's handles of what has arrived and has a key.</summary>
        internal List<ModWorldObject> Arrivals()
        {
            var list = new List<ModWorldObject>();
            foreach (var e in entries.Values)
                if (e.Obj != null) list.Add(e.Obj);
            return list;
        }

        public long Spawn(SpawnRow row, float x, float y, float z, float yaw, bool fixedInPlace, Action<string> done)
        {
            long key = ++next;
            var entry = new Entry
            {
                Position = new Vector3(x, y, z), Rotation = Quaternion.Euler(0f, yaw, 0f),
                Vehicle = row.Kind == SpawnRow.VehicleKind, Board = row.Kind == SpawnRow.BoardKind, WantFixed = fixedInPlace, Done = done,
            };
            entries[key] = entry;
            entry.Loading = OnItsWay(entry.Position);
            try
            {
                Action<ModRespawnResult, ModWorldObject> arrived = (r, o) => Arrived(key, r, o);
                if (entry.Vehicle)
                    ModWorldObjects.SpawnStanding(row.Prefab, entry.Position, entry.Rotation,
                        new ModStandingOptions { Works = true, Drives = true }, arrived);
                // A board has no body to put down as a prop: it stands, as the game's own object.
                else if (entry.Board)
                    ModWorldObjects.SpawnStanding(row.Prefab, entry.Position, entry.Rotation,
                        new ModStandingOptions { Works = true, Prepare = NumberBoards.PadsOff }, arrived);
                else ModWorldObjects.Spawn(row.Prefab, entry.Position, entry.Rotation, arrived);
            }
            catch (Exception e)
            {
                Failed("spawn", e);
                if (entries.Remove(key)) done("failed");
            }
            return key;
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
            try { o.PutDown(entry.Position, entry.Rotation, r => PutDown(key, o, r)); }
            catch (Exception e)
            {
                Failed("spawn", e);
                Give(key, o, "failed");
            }
        }

        private void PutDown(long key, ModWorldObject o, ModRespawnResult result)
        {
            if (!entries.TryGetValue(key, out var entry))
            {
                Doom(o);
                return;
            }
            if (result != ModRespawnResult.Done)
            {
                Give(key, o, result == ModRespawnResult.Blocked ? "blocked" : WhyFailed(entry));
                return;
            }
            // A prop goes loose; a vehicle is let settle.
            if (entry.Vehicle || !entry.WantFixed && !entry.Board)
            {
                try { o.Loosen(); }
                catch (Exception e) { Failed("spawn", e); }
            }
            var done = entry.Done;
            entry.Done = null;
            done?.Invoke(null);
        }

        // Both moments: the answer comes at least a frame later, and the area may have arrived by then.
        private string WhyFailed(Entry entry) => entry.Loading || OnItsWay(entry.Position) ? "loading" : "failed";

        // The game counts that part of the map as loaded, but its scene isn't ready.
        private bool OnItsWay(Vector3 at)
        {
            try { return Coming(at); }
            catch (Exception e)
            {
                Failed("area", e);
                return false;
            }
        }

        // The game's question is the one ModWorld.LoadedSquares asks, for one square.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Coming(Vector3 at)
        {
            if (ModWorld.AreaAt(at) != null || !UnitySingleton<WorldManager>.InstanceExists) return false;
            var world = UnitySingleton<WorldManager>.Instance;
            var square = WorldManager.WorldToChunkSpace(at);
            return world.IsChunkValid(square) && world.IsChunkLoaded(square);
        }

        // It didn't work: forgotten, removed, and the answer given.
        private void Give(long key, ModWorldObject o, string why)
        {
            if (!entries.TryGetValue(key, out var entry)) return;
            entries.Remove(key);
            Doom(o);
            entry.Done?.Invoke(why);
        }

        public Vec3? Position(long key)
        {
            try
            {
                var o = Valid(key);
                if (o == null) return null;
                var p = o.GameObject.transform.position;
                return new Vec3 { X = p.x, Y = p.y, Z = p.z };
            }
            catch (Exception e)
            {
                Failed("position", e);
                return null;
            }
        }

        public float? Yaw(long key)
        {
            try
            {
                var o = Valid(key);
                return o == null ? (float?)null : o.GameObject.transform.eulerAngles.y;
            }
            catch (Exception e)
            {
                Failed("yaw", e);
                return null;
            }
        }

        public bool Held(long key, out uint? by)
        {
            by = null;
            try
            {
                var o = Valid(key);
                if (o == null) return false;
                // Not IsHeld alone: that one is for another mod moving it, not for hands.
                return Grabbed(o.GameObject, out by) || o.IsHeld;
            }
            catch (Exception e)
            {
                Failed("held", e);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Grabbed(GameObject g, out uint? by)
        {
            by = null;
            var d = g.GetComponent<DynamicObject>();
            if (!d || !d.HasGrabbers()) return false;
            by = Net.PlayerFor(d.GetFirstGrabber())?.NetworkId;
            return true;
        }

        // Null before it arrived and once it's gone. A gone one stays gone, so its entry goes too.
        private ModWorldObject Valid(long key)
        {
            if (!entries.TryGetValue(key, out var entry) || entry.Obj == null) return null;
            if (entry.Obj.IsValid) return entry.Obj;
            entries.Remove(key);
            return null;
        }

        /// <summary>The key of what this is; 0 for anything nobody spawned.</summary>
        internal long KeyOf(GameObject g)
        {
            try
            {
                // Not through Valid, which removes entries. Unity's ==, as Game Pass makes new wrappers.
                foreach (var entry in entries)
                    if (entry.Value.Obj != null && entry.Value.Obj.GameObject == g) return entry.Key;
            }
            catch (Exception e) { Failed("key", e); }
            return 0;
        }

        /// <summary>Null when there is none by this key.</summary>
        internal GameObject GameObjectOf(long key)
        {
            try { return Valid(key)?.GameObject; }
            catch (Exception e)
            {
                Failed("game object", e);
                return null;
            }
        }

        /// <returns>null, or "busy", "blocked", "failed", "gone".</returns>
        public string Move(long key, float x, float y, float z, float? yaw)
        {
            try
            {
                var o = Valid(key);
                if (o == null) return "gone";
                bool vehicle = entries[key].Vehicle;
                bool wasLoose = !vehicle && !entries[key].Board && !o.IsFixed;
                if (!o.Hold()) return "busy";
                var rotation = yaw.HasValue ? Quaternion.Euler(0f, yaw.Value, 0f) : o.GameObject.transform.rotation;
                var result = ModRespawnResult.Failed;
                o.PutDown(new Vector3(x, y, z), rotation, r => result = r);    // answers inside the call
                if (result == ModRespawnResult.Done)
                {
                    if (wasLoose || vehicle) o.Loosen();
                    Teleported(o.GameObject);
                    return null;
                }
                o.CancelHold();     // back where it was, loose or fixed as it was
                if (vehicle && !o.IsHeld) o.Loosen();     // made anew there: let it settle, or the game pins it until a player is near
                return result == ModRespawnResult.Blocked ? "blocked" : "failed";
            }
            catch (Exception e)
            {
                Failed("move", e);
                return "failed";
            }
        }

        // A failure here mustn't answer "failed": the object has moved.
        private void Teleported(GameObject g)
        {
            try
            {
                var net = g.GetComponent<HawkNetworkBehaviour>();
                if (net && net.networkObject != null)
                    ScriptModules.RaiseObjectTeleported(net.networkObject.GetNetworkID(), e => Failed("teleport listener", e));
            }
            catch (Exception e) { Failed("teleported", e); }
        }

        public bool ShowNumber(long key, sbyte number)
        {
            var o = Valid(key);
            return o != null && NumberBoards.Show(o.GameObject, number);
        }

        /// <returns>null, or "busy", "failed", "gone".</returns>
        public string Fix(long key, bool fix)
        {
            try
            {
                var o = Valid(key);
                if (o == null) return "gone";
                if (fix ? o.Fix() : o.Loosen()) return null;
                if (o.IsFixed == fix) return null;
                return o.IsHeld ? "busy" : "failed";
            }
            catch (Exception e)
            {
                Failed(fix ? "fix" : "loosen", e);
                return "failed";
            }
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

        private float nextPump;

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

        private void Failed(string what, Exception e)
        {
            if (said.Add(what + " " + e.GetType().Name)) log(LogLevel.Warning, "object " + what + " failed: " + e);
        }
    }
}
