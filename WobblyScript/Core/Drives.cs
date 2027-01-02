using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// <c>player:drive</c>: from the move's start until the player sits at the wheel of the new vehicle. The vehicle is one of the
    /// pack's objects. It's held by the host from its arrival, and every way out of a job ends that hold.
    /// With <c>keep_speed</c> the new vehicle waits high over the driver, who drives on until it changes places with theirs.
    /// </summary>
    internal sealed class Drives
    {
        private enum Phase { Loading, Arriving, Waiting, Moving, Seating, Camera }

        private sealed class Job
        {
            public MoveQueue.Move Move;
            public Action<string> Answer;
            public Phase Phase;
            /// <summary>Where the vehicle is to appear, and the place among <see cref="Around"/> that this is.</summary>
            public Vec3 At, Asked;
            public int Place, Tries;
            /// <summary>The host's number for the loaded map at <see cref="At"/>, 0 for none, and since when it's awaited.</summary>
            public long Hold;
            public double LoadFrom;
            public float Yaw;
            /// <summary>Waiting to be out of the way before the vehicle appears.</summary>
            public bool Jumping;
            public ObjectRef New, Old;
            public bool Arrived, Prepared, Sat;
            public string Why;
            public double Began, Until;
            /// <summary>Keeps the speed: they drive on in the old vehicle until the change.</summary>
            public bool Keep;
            /// <summary>They got out while we waited for a change.</summary>
            public bool Out;
            /// <summary>The change went to the asked place, not to where the old vehicle was.</summary>
            public bool Moved;
            /// <summary>The host's number for the loaded map at the asked place, 0 for none.</summary>
            public long There;
            public double MovingFrom;
            /// <summary>When the waiting vehicle is turned next.</summary>
            public double AimAt;
            /// <summary>The next of <see cref="Around"/> to try at the asked place.</summary>
            public int Beside;
        }

        // Steps to the right and back from the place: row by row, each from the middle outwards, right first.
        private static readonly (int Right, int Back)[] Around = Enumerable.Range(0, Limits.DriveRows)
            .SelectMany(back => Enumerable.Range(0, Limits.DriveColumns).Select(i => (i % 2 == 1 ? (i + 1) / 2 : -i / 2, back)))
            .ToArray();

        private readonly Scheduler scheduler;
        private readonly Dictionary<uint, Job> jobs = new Dictionary<uint, Job>();
        /// <summary>The vehicle each player got last, per pack.</summary>
        private readonly Dictionary<(uint Id, PackRuntime Pack), ObjectRef> last = new Dictionary<(uint, PackRuntime), ObjectRef>();
        private readonly List<(ObjectRef Vehicle, double At)> replaced = new List<(ObjectRef, double)>();

        public Drives(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        /// <summary>A drive of theirs is moving them from seat to seat. Not while they drive on until a change, nor once they
        /// got out during that wait.</summary>
        public bool Under(uint id) => jobs.TryGetValue(id, out var job) && (job.Phase >= Phase.Seating || !job.Keep && !job.Out);

        /// <summary>A drive that keeps the speed still waits to change the two vehicles.</summary>
        public bool Waits(uint id) => jobs.TryGetValue(id, out var job) && job.Keep && job.Phase < Phase.Seating;

        /// <summary>Ends such a wait without an answer: <see cref="MoveQueue"/> gives it.</summary>
        public void Stop(uint id)
        {
            var job = jobs[id];
            jobs.Remove(id);
            Abandon(job, true);
        }

        /// <summary>Whether this drive keeps the speed: they drive a vehicle of this pack, and nobody holds them.</summary>
        public bool Keeps(uint id, MoveQueue.Move move) =>
            move.KeepSpeed && !move.Scope.Ended && Driven(id, move.Pack) != null;

        // The vehicle of this pack that they drive and can change out of with its speed.
        private ObjectRef Driven(uint id, PackRuntime pack)
        {
            if (scheduler.Anchors.Holds(id) || scheduler.Moves.NoBody(id)) return null;
            var key = Host.Drives(id);
            var vehicle = key.HasValue ? scheduler.Objects.ByKey(key.Value) : null;
            return vehicle?.Pack == pack ? vehicle : null;
        }

        // ---------------------------------------------------------------- the call

        public DynValue Drive(PlayerRef p, CallCtx c, string kind, Spot? place, string refusal, DynValue done, bool keepSpeed)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name)
                ?? CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (!Host.IsAuthority) return No(Reasons.NotHost);
            if (Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            if (c.Scope.Ended) return No(Reasons.Stopped);
            if (!Host.ObjectsAvailable) return No(Reasons.NotNow);
            var row = scheduler.Objects.Kind(kind, out var why);
            if (!row.HasValue) return No(why);
            if (row.Value.Kind != SpawnRow.VehicleKind)
                throw new ScriptRuntimeException(c.Name + ": \"" + kind + "\" can't be driven. These can: the kinds in world.kinds() with is_vehicle");
            if (refusal != null) return No(refusal);
            if (place.HasValue && !place.Value.At.InRange) return No(Reasons.OutOfRange);
            if (scheduler.Objects.Full(pack, true)) return No(Reasons.TooMany);
            // As for a teleport: the answer may be queued before this returns.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return No(Reasons.Busy);
            long began = pack.Clock.Ticks();
            why = scheduler.Moves.Add(p.Id, new MoveQueue.Move
            {
                Pack = pack, Scope = c.Scope, Kind = MoveQueue.MoveKind.Drive, At = place, Row = row.Value, Remote = pack.CurrentRemote,
                Name = c.Name, Done = PlayerActions.Answer(c, p.Id, done), KeepSpeed = keepSpeed,
            });
            PlayerActions.Excuse(pack, began);
            return why == null ? DynValue.True : No(why);
        }

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        // ---------------------------------------------------------------- the job

        /// <summary>The player's move starts.</summary>
        public void Begin(uint id, MoveQueue.Move move, Action<string> answer)
        {
            var scope = move.Scope;
            if (scope.Ended)
            {
                answer(Reasons.Stopped);
                return;
            }
            if (!scope.DriveUndo)
            {
                scope.DriveUndo = true;
                scope.OnEnd(() => Drop(scope));
            }
            var job = new Job { Move = move, Answer = answer, Began = Host.RealTime, Keep = move.Quiet };
            if (Pick(id, job)) jobs[id] = job;
            else Fail(id, job, "blocked");
        }

        public void Tick()
        {
            if (jobs.Count == 0 && replaced.Count == 0) return;
            foreach (var id in jobs.Keys.ToList())
            {
                if (!jobs.TryGetValue(id, out var job)) continue;
                try
                {
                    while (jobs.TryGetValue(id, out var now) && now == job && Step(id, job)) { }
                }
                catch (Exception e)
                {
                    PlayerActions.Failed(job.Move.Pack, job.Move.Name, e);
                    Fail(id, job, "failed");
                }
            }
            for (int i = replaced.Count - 1; i >= 0; i--)
            {
                if (Host.RealTime < replaced[i].At) continue;
                var vehicle = replaced[i].Vehicle;
                replaced.RemoveAt(i);
                scheduler.Objects.Discard(vehicle);
            }
        }

        // One step of the job; true when the next one can follow in this frame.
        private bool Step(uint id, Job job)
        {
            double now = Host.RealTime;
            // Loading the map has a limit of its own, the host's.
            if (job.Phase != Phase.Camera && job.Phase != Phase.Loading && now - job.Began > Limits.DriveSeconds)
            {
                Fail(id, job, "failed");
                return false;
            }
            switch (job.Phase)
            {
                case Phase.Loading:
                    var ready = Host.PlaceReady(job.Hold);
                    if (ready == false) return false;
                    if (ready == null)
                    {
                        Fail(id, job, "failed");
                        return false;
                    }
                    job.Began += now - job.LoadFrom;
                    return Ground(id, job);
                case Phase.Arriving: return Arriving(id, job);
                case Phase.Waiting:
                    if (job.New.State == ObjectRef.Life.Gone) return Again(id, job, "gone");
                    if (scheduler.Moves.NoBody(id)) return BackToWaiting(id, job);
                    Aim(id, job);
                    if (now < job.Until) return false;
                    if (!job.Keep)
                    {
                        Seat(id, job);
                        return true;
                    }
                    job.Phase = Phase.Moving;
                    job.MovingFrom = job.Until = now;
                    job.Beside = 0;
                    return true;
                case Phase.Moving:
                    Aim(id, job);
                    if (now < job.Until) return false;
                    job.Until = now + Limits.DriveChangeEvery;
                    return Change(id, job);
                case Phase.Seating:
                    if (!job.Sat) return false;
                    if (job.Why == "seat taken" || job.Why == "gone")
                    {
                        // After a change they aren't in the old one any more.
                        if (job.Keep) Loud(id, job);
                        job.Keep = false;
                        return Again(id, job, job.Why);
                    }
                    if (job.Why == "dead" || job.Why == "no character") return BackToWaiting(id, job);
                    if (job.Why != null)
                    {
                        Fail(id, job, job.Why);
                        return false;
                    }
                    job.Phase = Phase.Camera;
                    job.Until = now + Limits.DriveCameraSeconds;
                    return true;
                default:
                    // A plane flies where its pilot looks, so it's let go once they look ahead; a script's camera
                    // looks elsewhere for good.
                    if (now < job.Until && !scheduler.Anchors.Holds(id) && !scheduler.Cameras.Has(id) &&
                        Host.InTheAir(job.New.Key) && !Host.LooksAhead(job.New.Key))
                        return false;
                    End(id, job);
                    return false;
            }
        }

        // A joined player's camera takes the new vehicle's direction when they change, before its new place has reached them.
        private void Aim(uint id, Job job)
        {
            if (!job.Keep || !job.Prepared || Host.RealTime < job.AimAt) return;
            job.AimAt = Host.RealTime + Limits.DriveChangeEvery;
            var old = Driven(id, job.Move.Pack);
            if (old == null) return;
            float? yaw = FinalYaw(id, job, old), now = Host.ObjectYaw(job.New.Key);
            // Any turn costs the friend's camera its short wait for the new place, so a small difference stays.
            if (yaw.HasValue && now.HasValue && Math.Abs(Math.IEEERemainder(yaw.Value - now.Value, 360)) > Limits.DriveAimDegrees)
                Host.Turn(job.New.Key, yaw.Value);
        }

        // The direction the new vehicle will have once they've changed out of the old one.
        private float? FinalYaw(uint id, Job job, ObjectRef old)
        {
            var asked = job.Move.At;
            bool here = !asked.HasValue || Host.FitsHere(old.Key, job.Move.Row, At(asked.Value.At));
            return here ? Host.ObjectYaw(old.Key)
                : asked.Value.Faces ? (float?)asked.Value.At.Yaw : (float?)Places.Feet(job.Move.Pack, id)?.Yaw;
        }

        // They drive once they have a body.
        private bool BackToWaiting(uint id, Job job)
        {
            Abandon(job, true);
            jobs.Remove(id);
            scheduler.Moves.Wait(id);
            return false;
        }

        // One try to change the two vehicles; true when the next step can follow in this frame.
        private bool Change(uint id, Job job)
        {
            if (job.New.State == ObjectRef.Life.Gone) return Again(id, job, "gone");
            var old = Driven(id, job.Move.Pack);
            if (old == null) return Ordinary(id, job);
            double waited = Host.RealTime - job.MovingFrom;
            var asked = job.Move.At;
            bool late = waited >= Limits.DriveHereSeconds;
            if (waited >= Limits.DriveMovingSeconds || late && !asked.HasValue)
            {
                Fail(id, job, "blocked");
                return false;
            }
            var place = asked.HasValue ? At(asked.Value.At) : (Vec3?)null;
            bool here = !late && Host.FitsHere(old.Key, job.Move.Row, place);
            float yaw = 0;
            if (!here)
            {
                // Nowhere else to go yet: they drive on, maybe into water.
                if (!place.HasValue) return false;
                var ready = Host.PlaceReady(job.There);
                if (ready != true) return false;
                var feet = Places.Feet(job.Move.Pack, id);
                yaw = (float)(asked.Value.Faces || !feet.HasValue ? asked.Value.At.Yaw : feet.Value.Yaw);
                var spot = Beside(job, place.Value, yaw);
                job.Beside = (job.Beside + 1) % Around.Length;
                if (!spot.HasValue) return false;
                place = spot;
            }
            job.Old = old;
            job.Phase = Phase.Seating;
            job.Sat = false;
            var vehicle = job.New;
            var why = Host.Change(id, old.Key, vehicle.Key, here ? null : place, yaw, waited < Limits.DriveRoomSeconds, answer =>
            {
                if (job.New != vehicle) return;
                job.Sat = true;
                job.Why = answer;
            });
            if (why == null)
            {
                // A plane put in the air stays held until its pilot looks ahead; the host has let the others go.
                job.Moved = !here;
                if (!job.Moved || !Host.InTheAir(vehicle.Key)) job.Prepared = false;
                Leave(job);
                if (job.Moved) Loud(id, job);
                return true;
            }
            job.Phase = Phase.Moving;
            if (why == "gone") return Again(id, job, "gone");
            return why == "not driving" && Ordinary(id, job);
        }

        // The place of this number beside the asked one, on the ground there; null when there's none.
        private Vec3? Beside(Job job, Vec3 asked, double yaw)
        {
            var (side, back, land) = Spacing(job.Move.Row);
            var (right, behind) = Around[job.Beside];
            var at = Offset(asked, yaw, right * side, behind * back);
            if (job.Beside > 0 && land && !OnGround(asked, ref at)) return null;
            return at;
        }

        // They aren't in the old vehicle any more, or can't change out of it: an ordinary drive from here on.
        private bool Ordinary(uint id, Job job)
        {
            Abandon(job, true);
            job.New = null;
            job.Keep = false;
            job.Out = true;
            job.Place = 0;
            Loud(id, job);
            if (Pick(id, job)) return true;
            Fail(id, job, "blocked");
            return false;
        }

        // From here on it's a move under way: no path from where they were.
        private void Loud(uint id, Job job)
        {
            job.Move.Quiet = false;
            scheduler.Areas.Moved(id);
        }

        // The places beside the asked one can lie higher or lower, and a land vehicle would appear inside a hill.
        private bool Ground(uint id, Job job)
        {
            if (job.Place > 0 && Spacing(job).Land && !OnGround(job.Asked, ref job.At))
            {
                job.Place++;
                if (Pick(id, job)) return true;
                Fail(id, job, "blocked");
                return false;
            }
            job.Phase = Phase.Arriving;
            return true;
        }

        // Puts a place beside the asked one as high over its ground as the asked one is over its own. False: no ground there.
        private bool OnGround(Vec3 asked, ref Vec3 at)
        {
            var there = Host.GroundAt(asked.X, asked.Y, asked.Z);
            // None: the place was asked in the air, and the height stays.
            if (!there.HasValue) return true;
            var here = Host.GroundAt(at.X, at.Y, at.Z);
            if (!here.HasValue) return false;
            at.Y = here.Value + (asked.Y - there.Value);
            return true;
        }

        private bool Arriving(uint id, Job job)
        {
            if (job.New == null)
            {
                if (job.Jumping) return false;
                if (scheduler.Objects.Full(job.Move.Pack, true))
                {
                    Fail(id, job, Reasons.TooMany);
                    return false;
                }
                job.Arrived = false;
                job.New = scheduler.Objects.Create(job.Move.Pack, job.Move.Scope, job.Move.Row,
                    new ScriptPosition(job.At.X, job.At.Y, job.At.Z, job.Yaw), false, (_, why) =>
                    {
                        job.Arrived = true;
                        job.Why = why;
                    }, job.Move.Remote, job.Move.Name);
                if (job.New != null) return true;
                Fail(id, job, Reasons.NotNow);
                return false;
            }
            if (!job.Arrived) return job.New.State == ObjectRef.Life.Gone && Again(id, job, "gone");
            if (job.Why == "blocked")
            {
                job.New = null;
                job.Place++;
                if (Pick(id, job)) return true;
                Fail(id, job, "blocked");
                return false;
            }
            var refused = job.Why ?? (job.New.State == ObjectRef.Life.Gone ? "gone" : Host.Prepare(job.New.Key));
            if (refused == "gone") return Again(id, job, "gone");
            if (refused != null)
            {
                Fail(id, job, refused);
                return false;
            }
            job.Prepared = true;
            job.Phase = Phase.Waiting;
            job.Until = Host.RealTime + Limits.DriveSettleSeconds;
            return false;
        }

        // How far apart the places of this vehicle are.
        private static (double Side, double Back, bool Land) Spacing(SpawnRow row) =>
            row.Group == "air vehicles" ? (Limits.DriveSideAir, Limits.DriveBackAir, false)
            : row.Group == "sea vehicles" ? (Limits.DriveSideSea, Limits.DriveBackSea, false)
            : (Limits.DriveSideLand, Limits.DriveBackLand, true);

        // Vehicles that wait in the air are as far apart as planes.
        private static (double Side, double Back, bool Land) Spacing(Job job) =>
            job.Keep ? (Limits.DriveSideAir, Limits.DriveBackAir, false) : Spacing(job.Move.Row);

        private static Vec3 Offset(Vec3 from, double yaw, double right, double behind)
        {
            double sin = Math.Sin(yaw * Math.PI / 180), cos = Math.Cos(yaw * Math.PI / 180);
            return new Vec3 { X = (float)(from.X + right * cos - behind * sin), Y = from.Y, Z = (float)(from.Z - right * sin - behind * cos) };
        }

        // The first free place from job.Place on; false when there is none.
        private bool Pick(uint id, Job job)
        {
            var feet = Places.Feet(job.Move.Pack, id);
            // A drive that keeps the speed waits over them, wherever it's asked to.
            var asked = job.Keep ? null : job.Move.At;
            if (!asked.HasValue && !feet.HasValue) return false;
            var from = asked?.At ?? feet.Value;
            double yaw = asked?.Faces == true || !feet.HasValue ? from.Yaw : feet.Value.Yaw;
            var (side, back, _) = Spacing(job);
            // With keep_speed it's made facing the way it will go.
            var old = job.Keep ? Driven(id, job.Move.Pack) : null;
            var facing = old == null ? null : FinalYaw(id, job, old);
            job.Asked = At(from);
            if (job.Keep) job.Asked.Y += Limits.DriveParkMeters;
            for (; job.Place < Around.Length; job.Place++)
            {
                var at = Offset(job.Asked, yaw, Around[job.Place].Right * side, Around[job.Place].Back * back);
                if (!Free(id, job, at, yaw, side, back)) continue;
                job.At = at;
                job.Yaw = facing ?? (float)yaw;
                // Somebody standing there goes up first, so that the vehicle doesn't appear inside them.
                if (!job.Keep && feet.HasValue && Host.State(id, PlayerState.Seated) != true && Standing(At(feet.Value), at, yaw, side, back))
                {
                    job.Jumping = true;
                    Host.Teleport(id, at.X, at.Y + Limits.DriveAboveMeters, at.Z, job.Yaw, _ => job.Jumping = false);
                }
                // Last: a call that throws leaves nothing loaded.
                Leave(job);
                job.Hold = Host.KeepPlace(at.X, at.Y, at.Z);
                // The map where it goes if it can't change here.
                if (job.Keep && job.Move.At.HasValue)
                {
                    var there = job.Move.At.Value.At;
                    try { job.There = Host.KeepPlace((float)there.X, (float)there.Y, (float)there.Z); }
                    catch
                    {
                        Leave(job);
                        throw;
                    }
                }
                job.LoadFrom = Host.RealTime;
                job.Phase = Phase.Loading;
                return true;
            }
            return false;
        }

        // No other player stands there, and no spawned vehicle is there or on its way.
        private bool Free(uint id, Job job, Vec3 at, double yaw, double side, double back)
        {
            foreach (var other in Host.Players())
            {
                if (other.Id == id) continue;
                var feet = Places.Feet(job.Move.Pack, other.Id);
                if (feet.HasValue && Standing(At(feet.Value), at, yaw, side, back)) return false;
            }
            bool Taken(Vec3 p) => Within(p, at, yaw, side - 0.1, back - 0.1);
            return !jobs.Values.Any(j => j != job && Taken(j.At)) && !scheduler.Objects.VehicleAt(Taken);
        }

        // Whether somebody with their feet there is in the way of a vehicle at the place.
        private static bool Standing(Vec3 feet, Vec3 place, double yaw, double side, double back) =>
            Within(feet, place, yaw, side / 2 + Limits.DrivePlayerMeters, back / 2 + Limits.DrivePlayerMeters);

        // Whether a point lies within so far to the side and ahead or back of a place, seen the way its vehicle faces.
        private static bool Within(Vec3 point, Vec3 place, double yaw, double side, double back)
        {
            double sin = Math.Sin(yaw * Math.PI / 180), cos = Math.Cos(yaw * Math.PI / 180);
            double x = point.X - place.X, z = point.Z - place.Z;
            return Math.Abs(x * cos - z * sin) < side && Math.Abs(x * sin + z * cos) < back
                && Math.Abs(point.Y - place.Y) < Limits.DriveHeightMeters;
        }

        private static Vec3 At(ScriptPosition p) => new Vec3 { X = (float)p.X, Y = (float)p.Y, Z = (float)p.Z };

        private void Seat(uint id, Job job)
        {
            scheduler.Anchors.BeforeSeat(id);
            var driven = Host.Drives(id);
            job.Old = driven.HasValue ? scheduler.Objects.ByKey(driven.Value) : null;
            if (job.Old?.Pack != job.Move.Pack) job.Old = null;
            job.Phase = Phase.Seating;
            job.Sat = false;
            var vehicle = job.New;
            Host.Seat(id, job.Old?.Key, vehicle.Key, why =>
            {
                if (job.New != vehicle) return;
                job.Sat = true;
                job.Why = why;
            });
        }

        // Another vehicle, at most so often. One that somebody else took stays theirs.
        private bool Again(uint id, Job job, string why)
        {
            Abandon(job, why != "seat taken");
            job.New = null;
            if (++job.Tries >= Limits.DriveTries) Fail(id, job, why);
            else if (!Pick(id, job)) Fail(id, job, "blocked");
            else return true;
            return false;
        }

        private void Leave(Job job)
        {
            Host.LeavePlace(job.Hold);
            job.Hold = 0;
            Host.LeavePlace(job.There);
            job.There = 0;
        }

        private void Abandon(Job job, bool remove)
        {
            Leave(job);
            if (job.New == null) return;
            if (job.Prepared) Host.Free(job.New.Key, false);
            job.Prepared = false;
            if (remove) scheduler.Objects.Discard(job.New);
        }

        private void Fail(uint id, Job job, string why)
        {
            jobs.Remove(id);
            Abandon(job, true);
            // A change of vehicle that failed halfway has switched the old one off.
            if (job.Phase == Phase.Seating && why == "failed" && job.Old != null) scheduler.Objects.Discard(job.Old);
            Host.Log(LogLevel.Warning, "[" + job.Move.Pack.Info.Id + "] player:drive: " + Texts.CleanName(Host.PlayerById(id)?.Name) +
                " couldn't be put in " + job.Move.Row.Id + ": " + why);
            job.Answer(Reasons.FromGame(why));
        }

        private void End(uint id, Job job)
        {
            jobs.Remove(id);
            Leave(job);
            // Held before our own hold ends, so that it never moves.
            bool held = scheduler.Anchors.HoldSeated(id);
            // A vehicle that changed over is held no more, except a plane in the air.
            if (job.Prepared) Host.Free(job.New.Key, !held && Host.InTheAir(job.New.Key));
            // Not at once: the player's camera would stay with the vehicle that goes.
            double due = Host.RealTime + Limits.DriveDiscardSeconds;
            if (job.Old != null) replaced.Add((job.Old, due));
            var mine = (id, job.Move.Pack);
            if (last.TryGetValue(mine, out var before) && before != job.Old) replaced.Add((before, due));
            last[mine] = job.New;
            job.Answer(null);
        }

        // ---------------------------------------------------------------- ends

        // The scope ended. Somebody who sits in their new vehicle keeps it until they get out.
        private void Drop(Scope scope)
        {
            foreach (var pair in jobs.Where(p => p.Value.Move.Scope == scope).ToList())
            {
                if (pair.Value.Phase == Phase.Camera)
                {
                    End(pair.Key, pair.Value);
                    continue;
                }
                jobs.Remove(pair.Key);
                Abandon(pair.Value, true);
                pair.Value.Answer(Reasons.Stopped);
            }
            foreach (var key in last.Where(p => p.Value.Scope == scope).Select(p => p.Key).ToList()) last.Remove(key);
        }

        /// <summary>A player left the game; <see cref="MoveQueue"/> answers their moves.</summary>
        public void Left(uint id)
        {
            if (jobs.TryGetValue(id, out var job))
            {
                jobs.Remove(id);
                Abandon(job, true);
            }
            foreach (var key in last.Keys.Where(k => k.Id == id).ToList())
            {
                scheduler.Objects.Discard(last[key]);
                last.Remove(key);
            }
        }

        /// <summary>The host or the world is gone: nothing is answered.</summary>
        public void Clear()
        {
            jobs.Clear();
            last.Clear();
            replaced.Clear();
        }
    }
}
