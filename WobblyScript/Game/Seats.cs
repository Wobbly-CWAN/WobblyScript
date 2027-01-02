using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace WobblyScript
{
    /// <summary>Puts players into vehicles. Ours until the toolkit does it.</summary>
    internal interface ISeats
    {
        /// <remarks><c>done</c> runs once: null when the host sees them drive, else "seat taken", "gone", "dead",
        /// "no character", "player left", "failed".</remarks>
        void Enter(ModPlayer player, GameObject vehicle, Action<string> done);

        /// <summary>Everyone changes over in this frame, the driver first. <c>done</c> as in Enter, for the driver.</summary>
        void Swap(GameObject from, GameObject to, Action<string> done);

        /// <summary>
        /// The new vehicle takes the old one's place, or <paramref name="place"/>, with its speed, and everyone changes over in
        /// this frame. Null: changed, <c>done</c> as in Enter. Else "no room", "gone" (the new one) or "not driving", and nothing
        /// changed. <paramref name="how"/> says how it was done. Never from FixedUpdate.
        /// </summary>
        string Change(ModPlayer driver, GameObject from, GameObject to, long key, Vector3? place, float yaw, bool room,
            Action<string> done, out string how);
    }

    /// <summary>The game's own seat and swap calls, one job per player.</summary>
    internal sealed class OwnSeats : ISeats
    {
        private const float BesideMetres = 3f, FarMetres = 100f;
        private const double OutSeconds = 0.5, SeatSeconds = 2;
        // A swap's "out" and "in" leave in the same millisecond, and a joined PC can drop "in". It is told once more, later.
        private const double TellSeconds = 0.15;
        private const string Going = "";
        // The new one starts so far over the old one's lowest point, or over the place; a plane in the air starts so fast.
        private const float Clearance = 0.1f, PlaneSpeed = 50f, AirMetres = 10f, TippedDegrees = 45f;

        private static readonly MethodInfo InformTransform =
            ModInterop.Method(typeof(PlayerController), "ServerInformPlayerTransform");

        // Seat and camera reach a joined PC before the new vehicle's place does (0.13 to 0.15 s measured): the view waits.
        private const double ViewSeconds = 0.2;

        private enum Step { Moving, Out, Entering }

        private sealed class View
        {
            public GameObject From, To;
            public readonly List<(PlayerController Rider, CameraFocus Old)> Riders = new List<(PlayerController, CameraFocus)>();
            public double At;
        }

        private sealed class Job
        {
            public ModPlayer Player;
            public GameObject Vehicle;
            public Action<string> Done;
            public Step Step;
            public double At;
            public double TellAt;       // 0: nothing to tell
        }

        private readonly GameHost host;
        private readonly WobblyScriptPlugin plugin;
        private readonly VehicleHolds vehicles;
        private readonly Dictionary<uint, Job> jobs = new Dictionary<uint, Job>();
        private readonly List<View> views = new List<View>();

        public OwnSeats(GameHost host, WobblyScriptPlugin plugin, VehicleHolds vehicles)
        {
            this.host = host;
            this.plugin = plugin;
            this.vehicles = vehicles;
        }

        public void Enter(ModPlayer player, GameObject vehicle, Action<string> done)
        {
            var job = Start(player, vehicle, done);
            Run(job, () => Begin(job));
        }

        public void Swap(GameObject from, GameObject to, Action<string> done)
        {
            var driver = host.Guarded("reading a vehicle's driver", () => DriverOf(from), null);
            if (driver == null)
            {
                done("failed");
                return;
            }
            var job = Start(driver, to, done);
            Run(job, () => Change(job, from));
        }

        public string Change(ModPlayer driver, GameObject from, GameObject to, long key, Vector3? place, float yaw, bool room,
            Action<string> done, out string how)
        {
            string said = null;
            var why = host.Guarded("changing a vehicle on the spot",
                () => Exchange(driver, from, to, key, place, yaw, room, done, out said), "not driving");
            how = said;
            return why;
        }

        public void Tick()
        {
            for (int i = views.Count - 1; i >= 0; i--)
            {
                var view = views[i];
                if (host.RealTime < view.At) continue;
                views.RemoveAt(i);
                host.Guarded("moving a view to the new vehicle", () => Follow(view), false);
                host.Guarded("switching a changed vehicle off", () => SwitchOff(view.From), false);
            }
            if (jobs.Count == 0) return;
            foreach (var job in jobs.Values.ToList()) Run(job, () => Next(job));
        }

        /// <summary>The world is going: nobody is waiting for an answer any more.</summary>
        public void Clear()
        {
            jobs.Clear();
            views.Clear();
        }

        private Job Start(ModPlayer player, GameObject vehicle, Action<string> done)
        {
            if (jobs.TryGetValue(player.NetworkId, out var earlier)) End(earlier, "failed");
            return jobs[player.NetworkId] = new Job { Player = player, Vehicle = vehicle, Done = done };
        }

        private void Run(Job job, Func<string> step)
        {
            var word = host.Guarded("seating a player", step, "failed");
            if (word != Going) End(job, word);
        }

        // Only once, also when an answer comes for a job that has ended.
        private void End(Job job, string word)
        {
            if (!jobs.TryGetValue(job.Player.NetworkId, out var current) || current != job) return;
            jobs.Remove(job.Player.NetworkId);
            job.Done(word);
        }

        private string Next(Job job)
        {
            if (!job.Player.IsValid) return "player left";
            if (job.Player.IsDead == true) return "dead";
            if (!job.Vehicle) return "gone";
            if (job.Step == Step.Out) return host.RealTime < job.At ? Going : Request(job);
            if (job.Step == Step.Moving) return Going;
            if (job.Player.IsSeated != true || !Drives(job)) return host.RealTime < job.At ? Going : "failed";
            if (host.RealTime < job.TellAt) return Going;
            if (job.TellAt > 0) host.Guarded("telling the other PCs about a swap", () => Tell(job.Vehicle));
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Begin(Job job)
        {
            var character = ((PlayerController)job.Player.GameController).GetPlayerCharacter();
            if (!character) return "no character";
            var ragdoll = character.GetRagdollController();
            if (ragdoll && !ragdoll.IsActiveRagdoll()) ragdoll.Wakeup(true);
            var vehicle = job.Vehicle.transform;
            var at = job.Player.Position;
            if (job.Player.IsSeated != true && !(at.HasValue && Vector3.Distance(at.Value, vehicle.position) > FarMetres))
                return Request(job);
            // The toolkit gets them out unhurt. "Out" and "in" are two messages, so a moment lies between.
            job.Step = Step.Moving;
            job.Player.Teleport(plugin, vehicle.position + vehicle.right * BesideMetres,
                Quaternion.Euler(0f, vehicle.eulerAngles.y, 0f), r =>
                {
                    if (r.Status != ModMoveStatus.Done)
                    {
                        End(job, Word(r.Status));
                        return;
                    }
                    job.Step = Step.Out;
                    job.At = host.RealTime + OutSeconds;
                });
            return Going;
        }

        private static string Word(ModMoveStatus status)
        {
            switch (status)
            {
                case ModMoveStatus.Dead: return "dead";
                case ModMoveStatus.NoCharacter: return "no character";
                case ModMoveStatus.TargetLeft: return "player left";
                default: return "failed";
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Request(Job job)
        {
            var controller = (PlayerController)job.Player.GameController;
            if (!controller.GetPlayerCharacter()) return "no character";
            var seats = SeatsOf(job.Vehicle);
            if (seats.GetDriversSeat().GetOccupier()) return "seat taken";
            seats.RequestEnter(controller);
            job.Step = Step.Entering;
            job.At = host.RealTime + SeatSeconds;
            return Going;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Change(Job job, GameObject from)
        {
            var old = SeatsOf(from);
            var next = SeatsOf(job.Vehicle);
            if (Riders(next).Count > 0) return "seat taken";
            old.SetShouldKnockoutbPlayerIfGoingFast(false);
            var riders = Riders(old);
            for (int i = riders.Count - 1; i >= next.GetSeatCount(); i--)
                riders[i].GetPlayerControllerInteractor().ForceRequestExit();
            ActionEnterExitInteract.Transfer(old, next);
            from.GetComponent<PlayerVehicle>().ServerSetGameObjectActive(false);
            job.Step = Step.Entering;
            job.At = host.RealTime + SeatSeconds;
            job.TellAt = host.RealTime + TellSeconds;
            return Going;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Exchange(ModPlayer driver, GameObject from, GameObject to, long key, Vector3? place, float yaw, bool room,
            Action<string> done, out string how)
        {
            how = null;
            var old = SeatsOf(from);
            var next = SeatsOf(to);
            var wheel = old.GetDriverController();
            var oldBody = from.GetComponent<Rigidbody>();
            if (!wheel || wheel != (PlayerController)driver.GameController || !oldBody) return "not driving";
            if (Riders(next).Count > 0)
            {
                vehicles.Free(key, false);
                done("seat taken");
                return null;
            }
            var shape = VehicleRoom.Of(to);
            var body = to.GetComponent<Rigidbody>();
            // One that would fall through the ground is thrown away.
            if (!to.activeInHierarchy || shape.Solid.Count == 0 || !body || !body.detectCollisions) return "gone";

            var oldShape = VehicleRoom.Of(from);
            // The body's place: the transform is drawn up to a physics step behind it.
            var oldAt = oldBody.position;
            var oldTurn = oldBody.rotation;
            var velocity = oldBody.velocity;
            var turning = oldBody.angularVelocity;
            var way = Level(velocity);
            if (way.magnitude < 0.5f) way = Level(oldTurn * Vector3.forward);
            way = way.sqrMagnitude > 0.0001f ? way.normalized : Vector3.forward;

            var wanted = new VehicleRoom.Spot();
            if (place.HasValue)
            {
                wanted.Turn = Quaternion.Euler(0f, yaw, 0f);
                wanted.At = place.Value + Vector3.up * (Clearance - shape.Bottom);
            }
            else
            {
                wanted.Turn = Vector3.Angle(oldTurn * Vector3.up, Vector3.up) > TippedDegrees ? Quaternion.LookRotation(way) : oldTurn;
                var up = wanted.Turn * Vector3.up;
                float low = oldShape.Low(oldAt, oldTurn, up);
                wanted.At = oldAt + up * (low - Vector3.Dot(oldAt, up) + Clearance - shape.Bottom);
            }

            var ignored = new HashSet<int>(shape.Ids);
            ignored.UnionWith(oldShape.Ids);
            var riders = Riders(old);
            foreach (var rider in riders)
            {
                var character = rider.GetPlayerCharacter();
                if (character) VehicleRoom.Ids(character.gameObject, ignored);
            }
            // Also what another driver's change has just put somewhere.
            Physics.SyncTransforms();
            var middle = place.HasValue ? (Vector3?)null : oldAt + oldTurn * oldShape.Middle;
            if (!VehicleRoom.Find(shape, wanted, way, middle, ignored, room, out var spot, out float higher, out float along))
                return "no room";

            bool plane = to.GetComponent<PlayerPlaneInput>();
            bool air = plane && VehicleRoom.HighUp(spot.At, AirMetres, ignored);
            // A plane put in the air at the place stays held, and is sent off once its pilot looks ahead.
            bool held = air && place.HasValue;
            float speed = velocity.magnitude;
            bool faster = air && !from.GetComponent<PlayerPlaneInput>();
            if (faster) speed = Mathf.Max(speed, PlaneSpeed);
            if (held) velocity = Vector3.zero;
            else if (place.HasValue || faster) velocity = spot.Turn * Vector3.forward * speed;
            if (place.HasValue) turning = Vector3.zero;

            if (held) vehicles.SendAt(key, speed);
            else vehicles.Free(key, false);
            Move(to, spot);

            old.SetShouldKnockoutbPlayerIfGoingFast(false);
            var putOut = new List<PlayerController>();
            for (int i = riders.Count - 1; i >= next.GetSeatCount(); i--)
            {
                riders[i].GetPlayerControllerInteractor().ForceRequestExit();
                putOut.Add(riders[i]);
            }
            ActionEnterExitInteract.Transfer(old, next);
            var view = new View { From = from, To = to, At = host.RealTime + ViewSeconds };
            views.Add(view);
            host.Guarded("keeping a view on the old vehicle", () => Stay(view), false);
            // Off here at once. The other PCs hear it together with the view, or nothing would be there for a moment.
            from.SetActive(false);

            var job = Start(driver, to, done);
            job.Step = Step.Entering;
            job.At = host.RealTime + SeatSeconds;
            job.TellAt = host.RealTime + TellSeconds;
            // They have changed over: a failure from here on doesn't undo that.
            var heading = Quaternion.Euler(0f, spot.Turn.eulerAngles.y, 0f);
            host.Guarded("putting the riders into their seats", () => Settle(to, heading, velocity), false);
            host.Guarded("putting down who has no seat", () => PutDown(to, putOut, heading), false);
            if (!held)
            {
                host.Guarded("giving a changed vehicle its speed", () => Send(to, velocity, turning), false);
                vehicles.Carry(to, velocity);
            }
            var c = CultureInfo.InvariantCulture;
            how = "at " + speed.ToString("0.0", c) + " m/s, " + (place.HasValue ? "at the place" : "here") + ", " +
                (Clearance + higher).ToString("0.#", c) + " m up, " +
                (along > 0f ? along.ToString("0.#", c) + " m ahead" : (0f - along).ToString("0.#", c) + " m back");
            return null;
        }

        private static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // The riders of the new vehicle on other PCs look at the old one a little longer.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Stay(View v)
        {
            var old = SeatsOf(v.From).GetCameraFocus();
            if (!old) return false;
            foreach (var rider in Riders(SeatsOf(v.To)))
            {
                if (rider.networkObject.IsOwner()) continue;          // the host's own players see it at once
                v.Riders.Add((rider, old));
                rider.SetOwnerCameraFocus(old, false);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Follow(View v)
        {
            var next = v.To ? SeatsOf(v.To).GetCameraFocus() : null;
            foreach (var (rider, old) in v.Riders)
            {
                // Something else has the view by now: they got out, a reset, a script's camera.
                if (!rider || rider.GetCurrentCameraFocus() != old) continue;
                var character = rider.GetPlayerCharacter();
                var focus = next ? next : character ? character.GetCameraFocus() : null;
                if (focus) rider.SetOwnerCameraFocus(focus, false);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool SwitchOff(GameObject vehicle)
        {
            if (vehicle) vehicle.GetComponent<PlayerVehicle>().ServerSetGameObjectActive(false);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Move(GameObject vehicle, VehicleRoom.Spot spot)
        {
            vehicle.transform.SetPositionAndRotation(spot.At, spot.Turn);
            var bodies = vehicle.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].position = bodies[i].transform.position;
                bodies[i].rotation = bodies[i].transform.rotation;
            }
            Physics.SyncTransforms();
        }

        // Also turns a joined player's camera: the game's own call sent the old exit's direction a moment ago.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Settle(GameObject vehicle, Quaternion heading, Vector3 velocity)
        {
            var seats = SeatsOf(vehicle).GetSeats();
            for (int i = 0; i < seats.Length; i++)
            {
                var rider = seats[i] ? seats[i].GetOccupier() : null;
                var character = rider ? rider.GetPlayerCharacter() : null;
                if (!character) continue;
                var seat = seats[i].GetSeatTransform();
                character.SetPlayerPositionAndRotation(seat.position, heading, false);
                var ragdoll = character.GetPlayerBody();
                if (ragdoll) ragdoll.SetRagdollVelocity(velocity);
                vehicles.LetPass(vehicle, character.gameObject);
            }
            return true;
        }

        // Those without a seat in the new one stand at its first seat's exit. The game's own exit found the new vehicle
        // standing at theirs, and put them at another one of the old vehicle, maybe inside the new one, or high up.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool PutDown(GameObject vehicle, List<PlayerController> riders, Quaternion heading)
        {
            var seats = SeatsOf(vehicle).GetSeats();
            var exit = seats.Length > 0 && seats[0] ? seats[0].GetSeatExitTransform() : null;
            if (!exit) return false;
            foreach (var rider in riders)
            {
                var character = rider.GetPlayerCharacter();
                if (!character) continue;
                character.SetPlayerPositionAndRotation(exit.position, heading, true);
                vehicles.LetPass(vehicle, character.gameObject);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Send(GameObject vehicle, Vector3 velocity, Vector3 turning)
        {
            var bodies = vehicle.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i].isKinematic) continue;
                bodies[i].velocity = velocity;
                bodies[i].angularVelocity = turning;
            }
            if (!vehicle.GetComponent<PlayerPlaneInput>()) return true;
            // A plane takes its speed from the body when it's switched on: the other order starts at 0.
            var v = vehicle.GetComponent<PlayerVehicle>();
            v.SetVehicleEnabled(false);
            v.SetVehicleEnabled(true);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Tell(GameObject vehicle)
        {
            if (InformTransform == null) throw new MissingMethodException("PlayerController.ServerInformPlayerTransform");
            foreach (var rider in Riders(SeatsOf(vehicle))) ModInterop.Call(InformTransform, rider);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ActionEnterExitInteract SeatsOf(GameObject vehicle) =>
            vehicle.GetComponent<PlayerVehicle>().GetActionEnterExitInteract();

        // In the order of the seats, the driver's first.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<PlayerController> Riders(ActionEnterExitInteract vehicle)
        {
            var riders = new List<PlayerController>();
            var seats = vehicle.GetSeats();
            for (int i = 0; i < seats.Length; i++)
            {
                var rider = seats[i] ? seats[i].GetOccupier() : null;
                if (rider) riders.Add(rider);
            }
            return riders;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ModPlayer DriverOf(GameObject vehicle)
        {
            var driver = SeatsOf(vehicle).GetDriverController();
            if (!driver) return null;
            foreach (var p in Net.Players)
                if (p.IsValid && (PlayerController)p.GameController == driver) return p;
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Drives(Job job) =>
            job.Vehicle.GetComponent<PlayerVehicle>().GetDriverPlayerController() == (PlayerController)job.Player.GameController;
    }
}
