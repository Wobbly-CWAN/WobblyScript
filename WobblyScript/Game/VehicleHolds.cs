using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// The only place that locks vehicles, all under one handle of ours, so that what other mods and the game hold is left
    /// alone. A vehicle is held for a player, or for <see cref="New"/> while it waits for its driver.
    /// </summary>
    internal sealed class VehicleHolds
    {
        private const string New = "new";
        private const float PlaneSpeed = 50f, AirMetres = 10f, LookDegrees = 15f, FlownMetres = 5f;
        private const double SettleSeconds = 0.3;

        private sealed class Held
        {
            public PlayerVehicle Vehicle;
            public long Key;                                    // the spawned object's, for Free
            public readonly HashSet<object> For = new HashSet<object>();
        }

        /// <summary>Unlocked, with our handle against the game's optimization still on it.</summary>
        private struct Freed
        {
            public PlayerVehicle Vehicle;
            public double Until;
            public Vector3 From;
            public bool Flew;
        }

        private readonly GameHost host;
        private readonly Func<GameObject> handle;
        // By instance id: on Game Pass two wrappers of one vehicle aren't the same reference.
        private readonly Dictionary<int, Held> held = new Dictionary<int, Held>();
        private readonly Dictionary<int, Freed> freed = new Dictionary<int, Freed>();

        public VehicleHolds(GameHost host, Func<GameObject> handle)
        {
            this.host = host;
            this.handle = handle;
        }

        public string Prepare(GameObject vehicle, long key) =>
            host.Guarded("preparing a vehicle", () => PrepareNew(vehicle, key), "not a vehicle");

        public void Free(long key, bool fly)
        {
            foreach (var entry in held)
            {
                if (entry.Value.Key != key) continue;
                Remove(entry.Key, New, fly);
                return;
            }
        }

        public string Hold(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid || p.IsSeated != true) return "not seated";
            return host.Guarded("holding a vehicle", () => HoldEntered(id, p), "unavailable");
        }

        public bool IsHeld(uint id)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid && p.IsSeated == true && host.Guarded("looking at a held vehicle", () => HeldFor(id, p), false);
        }

        public void LetGo(uint id) => LetGo(id, null);

        // All they hold but `keep`. A plane in the air flies on.
        private void LetGo(uint id, int? keep)
        {
            List<int> keys = null;
            foreach (var entry in held)
                if (entry.Key != keep && entry.Value.For.Contains(id)) (keys ?? (keys = new List<int>())).Add(entry.Key);
            if (keys == null) return;
            foreach (int key in keys)
            {
                var v = held[key].Vehicle;
                Remove(key, id, v && InTheAir(v.gameObject));
            }
        }

        /// <summary>The vehicle they drive; null when they drive none.</summary>
        public GameObject Driven(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid || p.IsSeated != true) return null;
            return host.Guarded("reading what a player drives", () => ReadDriven(p), null);
        }

        public bool InTheAir(GameObject vehicle) => host.Guarded("looking below a plane", () => Flying(vehicle), false);

        public bool LooksAhead(GameObject vehicle) => host.Guarded("reading a pilot's camera", () => Ahead(vehicle), true);

        public void Pump()
        {
            List<int> gone = null;
            foreach (var entry in held)
                if (!entry.Value.Vehicle) (gone ?? (gone = new List<int>())).Add(entry.Key);
            if (gone != null)
                foreach (int key in gone) held.Remove(key);

            List<int> due = null;
            foreach (var entry in freed)
                if (!entry.Value.Vehicle || host.RealTime >= entry.Value.Until) (due ?? (due = new List<int>())).Add(entry.Key);
            if (due == null) return;
            foreach (int key in due)
            {
                var f = freed[key];
                freed.Remove(key);
                if (!f.Vehicle) continue;
                host.Guarded("letting the game optimize a vehicle", () => Disallow(f.Vehicle), false);
                if (f.Flew && host.Guarded("reading a plane's place", () => Vector3.Distance(f.Vehicle.transform.position, f.From) < FlownMetres, false))
                    host.Log(LogLevel.Warning, "a plane that was let go didn't fly off");
            }
        }

        /// <summary>The world or the plugin is going: everything back on what still exists.</summary>
        public void Clear()
        {
            foreach (var h in held.Values)
            {
                if (!h.Vehicle) continue;
                host.Guarded("unlocking a vehicle", () => Unlock(h.Vehicle), false);
                host.Guarded("letting the game optimize a vehicle", () => Disallow(h.Vehicle), false);
            }
            foreach (var f in freed.Values)
                if (f.Vehicle) host.Guarded("letting the game optimize a vehicle", () => Disallow(f.Vehicle), false);
            held.Clear();
            freed.Clear();
        }

        // False: the game couldn't lock it, and nothing of ours stays on it.
        private bool Add(PlayerVehicle v, object who)
        {
            int key = v.GetInstanceID();
            if (!held.TryGetValue(key, out var h))
            {
                bool allowed = freed.Remove(key);
                if (!host.Guarded("locking a vehicle", () => Lock(v, allowed), false))
                {
                    host.Guarded("unlocking a vehicle", () => Unlock(v), false);
                    host.Guarded("letting the game optimize a vehicle", () => Disallow(v), false);
                    return false;
                }
                held[key] = h = new Held { Vehicle = v };
            }
            h.For.Add(who);
            return true;
        }

        private void Remove(int key, object who, bool fly)
        {
            if (!held.TryGetValue(key, out var h) || !h.For.Remove(who) || h.For.Count > 0) return;
            held.Remove(key);
            var v = h.Vehicle;
            if (!v) return;
            host.Guarded("unlocking a vehicle", () => Unlock(v), false);
            var from = host.Guarded("reading a vehicle's place", () => v.transform.position, default);
            if (fly) host.Guarded("sending a plane off", () => Push(v), false);
            freed[key] = new Freed { Vehicle = v, Until = host.RealTime + SettleSeconds, From = from, Flew = fly };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string PrepareNew(GameObject vehicle, long key)
        {
            var v = vehicle.GetComponent<PlayerVehicle>();
            if (!v || !Add(v, New)) return "not a vehicle";
            held[v.GetInstanceID()].Key = key;
            v.SetIndestructable(handle(), true);
            v.GetActionEnterExitInteract().SetShouldKnockoutbPlayerIfGoingFast(false);
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string HoldEntered(uint id, ModPlayer p)
        {
            var v = Entered(p);
            if (!v) return "not a vehicle";
            LetGo(id, v.GetInstanceID());
            return Add(v, id) ? null : "unavailable";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool HeldFor(uint id, ModPlayer p)
        {
            var v = Entered(p);
            return v && held.TryGetValue(v.GetInstanceID(), out var h) && h.For.Contains(id);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PlayerVehicle Entered(ModPlayer p)
        {
            var interactor = ((PlayerController)p.GameController).GetPlayerControllerInteractor();
            var seat = ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction());
            return seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject ReadDriven(ModPlayer p)
        {
            var v = Entered(p);
            return v && v.GetDriverPlayerController() == (PlayerController)p.GameController ? v.gameObject : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Lock(PlayerVehicle v, bool allowed)
        {
            // A new vehicle is pinned by the game until this.
            if (!allowed) v.AddNotAllowedOptimizationHandle(handle());
            v.SetLockMovement(handle(), true);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Unlock(PlayerVehicle v)
        {
            v.SetLockMovement(handle(), false);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Disallow(PlayerVehicle v)
        {
            v.RemoveNotAllowedOptimizationHandle(handle());
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Push(PlayerVehicle v)
        {
            if (!v.GetComponent<PlayerPlaneInput>()) return false;
            var main = v.GetComponent<Rigidbody>();
            var velocity = main.rotation * Vector3.forward * PlaneSpeed;
            var bodies = v.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < bodies.Length; i++)
                if (!bodies[i].isKinematic) bodies[i].velocity = velocity;
            main.velocity = velocity;
            // A plane takes its speed from the body when it's switched on: the other order starts at 0.
            v.SetVehicleEnabled(false);
            v.SetVehicleEnabled(true);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Flying(GameObject vehicle)
        {
            if (!vehicle.GetComponent<PlayerPlaneInput>()) return false;
            var hits = Physics.RaycastAll(vehicle.transform.position, Vector3.down, AirMetres, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i].collider;
                if (!hit.transform.IsChildOf(vehicle.transform) && !hit.GetComponentInParent<PlayerCharacter>()) return false;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Ahead(GameObject vehicle)
        {
            var input = vehicle.GetComponent<PlayerPlaneInput>();
            return !input || Mathf.Abs(Mathf.DeltaAngle(input.GetLatestInput().yRotationAngle, vehicle.transform.eulerAngles.y)) <= LookDegrees;
        }
    }
}
