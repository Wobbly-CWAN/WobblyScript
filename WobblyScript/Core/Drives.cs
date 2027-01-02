using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// <c>player:drive</c>: from the move's start until the player sits at the wheel of the new vehicle. The vehicle is one of the
    /// pack's objects. It's held by the host from its arrival, and every way out of a job ends that hold.
    /// </summary>
    internal sealed class Drives
    {
        private enum Phase { Loading, Arriving, Waiting, Seating, Camera }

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

        /// <summary>A drive of theirs is under way.</summary>
        public bool Under(uint id) => jobs.ContainsKey(id);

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
            var job = new Job { Move = move, Answer = answer, Began = Host.RealTime };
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
                    if (now < job.Until) return false;
                    Seat(id, job);
                    return true;
                case Phase.Seating:
                    if (!job.Sat) return false;
                    if (job.Why == "seat taken" || job.Why == "gone") return Again(id, job, job.Why);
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

        // They drive once they have a body.
        private bool BackToWaiting(uint id, Job job)
        {
            Abandon(job, true);
            jobs.Remove(id);
            scheduler.Moves.Wait(id);
            return false;
        }

        // The places beside the asked one can lie higher or lower, and a land vehicle would appear inside a hill.
        private bool Ground(uint id, Job job)
        {
            if (job.Place > 0 && Spacing(job).Land)
            {
                var there = Host.GroundAt(job.Asked.X, job.Asked.Y, job.Asked.Z);
                // None: the place was asked in the air, and the height stays.
                if (there.HasValue)
                {
                    var here = Host.GroundAt(job.At.X, job.At.Y, job.At.Z);
                    if (!here.HasValue)
                    {
                        job.Place++;
                        if (Pick(id, job)) return true;
                        Fail(id, job, "blocked");
                        return false;
                    }
                    job.At.Y = here.Value + (job.Asked.Y - there.Value);
                }
            }
            job.Phase = Phase.Arriving;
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
        private static (double Side, double Back, bool Land) Spacing(Job job) =>
            job.Move.Row.Group == "air vehicles" ? (Limits.DriveSideAir, Limits.DriveBackAir, false)
            : job.Move.Row.Group == "sea vehicles" ? (Limits.DriveSideSea, Limits.DriveBackSea, false)
            : (Limits.DriveSideLand, Limits.DriveBackLand, true);

        // The first free place from job.Place on; false when there is none.
        private bool Pick(uint id, Job job)
        {
            var feet = Places.Feet(job.Move.Pack, id);
            var asked = job.Move.At;
            if (!asked.HasValue && !feet.HasValue) return false;
            var from = asked?.At ?? feet.Value;
            double yaw = asked?.Faces == true || !feet.HasValue ? from.Yaw : feet.Value.Yaw;
            double sin = Math.Sin(yaw * Math.PI / 180), cos = Math.Cos(yaw * Math.PI / 180);
            var (side, back, _) = Spacing(job);
            job.Asked = At(from);
            for (; job.Place < Around.Length; job.Place++)
            {
                double right = Around[job.Place].Right * side, behind = Around[job.Place].Back * back;
                var at = new Vec3 { X = (float)(from.X + right * cos - behind * sin), Y = (float)from.Y, Z = (float)(from.Z - right * sin - behind * cos) };
                if (!Free(id, job, at, yaw, side, back)) continue;
                job.At = at;
                job.Yaw = (float)yaw;
                // Somebody standing there goes up first, so that the vehicle doesn't appear inside them.
                if (feet.HasValue && Host.State(id, PlayerState.Seated) != true && Standing(At(feet.Value), at, yaw, side, back))
                {
                    job.Jumping = true;
                    Host.Teleport(id, at.X, at.Y + Limits.DriveAboveMeters, at.Z, job.Yaw, _ => job.Jumping = false);
                }
                // Last: a call that throws leaves nothing loaded.
                Leave(job);
                job.Hold = Host.KeepPlace(at.X, at.Y, at.Z);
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
            Host.Free(job.New.Key, !held && Host.InTheAir(job.New.Key));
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
