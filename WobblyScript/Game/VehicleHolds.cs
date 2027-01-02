using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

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
        private const double SettleSeconds = 0.3, CarrySeconds = 0.25, PassSeconds = 0.3;
        private sealed class Held
        {
            public PlayerVehicle Vehicle;
            public long Key;                                    // the spawned object's, for Free
            public double Since;                                // a new one: when it was prepared
            public float? Speed;                                // what a plane is sent off with; null: 50 m/s
            public string Said;                                 // why it didn't change, as last logged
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

        /// <summary>A vehicle whose speed along the way is kept up for a moment.</summary>
        private sealed class Carried
        {
            public PlayerVehicle Vehicle;
            public Vector3 Way;                                 // level, length 1
            public float Speed;
            public float Given;                                 // what was set back so far
            public double Until;
        }

        /// <summary>Colliders that ignore each other for a moment.</summary>
        private struct Passing
        {
            public GameObject Vehicle, Body;
            public List<(Collider A, Collider B)> Pairs;
            public double Until;
        }

        private readonly List<Carried> carried = new List<Carried>();
        private readonly List<Passing> passing = new List<Passing>();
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

        public void Turn(long key, float yaw)
        {
            var h = Of(key);
            if (h != null && h.Vehicle) host.Guarded("turning a vehicle that waits", () => TurnTo(h.Vehicle, yaw), false);
        }

        public void Free(long key, bool fly)
        {
            foreach (var entry in held)
            {
                if (entry.Value.Key != key) continue;
                Remove(entry.Key, New, fly);
                return;
            }
        }

        /// <summary>Of a new vehicle: when it was prepared.</summary>
        public double? Since(long key) => Of(key)?.Since;

        /// <summary>The speed a held plane is sent off with.</summary>
        public void SendAt(long key, float speed)
        {
            var h = Of(key);
            if (h != null) h.Speed = speed;
        }

        /// <summary>True when this isn't what was said of this vehicle last.</summary>
        public bool News(long key, string why)
        {
            var h = Of(key);
            if (h == null) return true;
            if (h.Said == why) return false;
            h.Said = why;
            return true;
        }

        private Held Of(long key)
        {
            foreach (var h in held.Values)
                if (h.Key == key) return h;
            return null;
        }

        /// <summary>The speed over the ground is set back while only a little of it is missing.</summary>
        public void Carry(GameObject vehicle, Vector3 velocity)
        {
            var level = new Vector3(velocity.x, 0f, velocity.z);
            float speed = level.magnitude;
            if (speed < 0.5f) return;
            host.Guarded("keeping a vehicle's speed", () => AddCarried(vehicle, level / speed, speed), false);
        }

        /// <summary>The body's colliders and the vehicle's ignore each other for a moment.</summary>
        public void LetPass(GameObject vehicle, GameObject body) =>
            host.Guarded("letting a driver and a vehicle pass", () => Ignore(vehicle, body), false);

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

            for (int i = carried.Count - 1; i >= 0; i--)
            {
                var c = carried[i];
                if (!c.Vehicle || host.RealTime >= c.Until || !host.Guarded("keeping a vehicle's speed", () => GiveBack(c), false))
                    carried.RemoveAt(i);
            }
            for (int i = passing.Count - 1; i >= 0; i--)
            {
                var p = passing[i];
                if (p.Vehicle && p.Body && host.RealTime < p.Until) continue;
                passing.RemoveAt(i);
                Restore(p);
            }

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
            foreach (var p in passing) Restore(p);
            passing.Clear();
            carried.Clear();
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
            if (fly) host.Guarded("sending a plane off", () => Push(v, h.Speed ?? PlaneSpeed), false);
            freed[key] = new Freed { Vehicle = v, Until = host.RealTime + SettleSeconds, From = from, Flew = fly };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string PrepareNew(GameObject vehicle, long key)
        {
            var v = vehicle.GetComponent<PlayerVehicle>();
            if (!v || !Add(v, New)) return "not a vehicle";
            held[v.GetInstanceID()].Key = key;
            held[v.GetInstanceID()].Since = host.RealTime;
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
        private static bool TurnTo(PlayerVehicle v, float yaw)
        {
            v.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            foreach (var body in v.GetComponentsInChildren<Rigidbody>())
            {
                body.position = body.transform.position;
                body.rotation = body.transform.rotation;
            }
            return true;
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
        private static bool Push(PlayerVehicle v, float speed)
        {
            if (!v.GetComponent<PlayerPlaneInput>()) return false;
            var main = v.GetComponent<Rigidbody>();
            var velocity = main.rotation * Vector3.forward * speed;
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
        private bool AddCarried(GameObject vehicle, Vector3 way, float speed)
        {
            var v = vehicle.GetComponent<PlayerVehicle>();
            if (!v) return false;
            carried.Add(new Carried { Vehicle = v, Way = way, Speed = speed, Until = host.RealTime + CarrySeconds });
            return true;
        }

        // False: nothing more is given back.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GiveBack(Carried c)
        {
            var main = c.Vehicle.GetComponent<Rigidbody>();
            float missing = c.Speed - Vector3.Dot(main.velocity, c.Way);
            if (!ChangeRules.GiveBack(missing, ref c.Given)) return false;
            if (missing <= 0.01f) return true;
            var bodies = c.Vehicle.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < bodies.Length; i++)
                if (!bodies[i].isKinematic) bodies[i].velocity += c.Way * missing;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Ignore(GameObject vehicle, GameObject body)
        {
            var ours = vehicle.GetComponentsInChildren<Collider>();
            var theirs = body.GetComponentsInChildren<Collider>();
            var pairs = new List<(Collider, Collider)>();
            // Listed first, so that a throw half way leaves nothing ignored for good.
            passing.Add(new Passing { Vehicle = vehicle, Body = body, Pairs = pairs, Until = host.RealTime + PassSeconds });
            for (int i = 0; i < theirs.Length; i++)
            {
                var a = theirs[i];
                if (!a.enabled || a.isTrigger) continue;
                for (int j = 0; j < ours.Length; j++)
                {
                    var b = ours[j];
                    if (!b.enabled || b.isTrigger || Physics.GetIgnoreCollision(a, b)) continue;
                    Physics.IgnoreCollision(a, b, true);
                    pairs.Add((a, b));
                }
            }
            return true;
        }

        // The game ignores the pairs of somebody in a seat itself, until they get out: those are left to it.
        private void Restore(Passing p)
        {
            if (p.Vehicle && p.Body && host.Guarded("looking who sits in a vehicle", () => SitsIn(p.Vehicle, p.Body), false)) return;
            foreach (var (a, b) in p.Pairs)
                host.Guarded("letting a driver and a vehicle touch again", () => Touch(a, b), false);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool SitsIn(GameObject vehicle, GameObject body)
        {
            var seats = vehicle.GetComponent<PlayerVehicle>().GetActionEnterExitInteract().GetSeats();
            for (int i = 0; i < seats.Length; i++)
            {
                var rider = seats[i] ? seats[i].GetOccupier() : null;
                var character = rider ? rider.GetPlayerCharacter() : null;
                if (character && character.gameObject == body) return true;
            }
            return false;
        }

        // One that is gone or switched off has forgotten the pair already.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Touch(Collider a, Collider b)
        {
            if (a && b && a.enabled && b.enabled && a.gameObject.activeInHierarchy && b.gameObject.activeInHierarchy)
                Physics.IgnoreCollision(a, b, false);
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
