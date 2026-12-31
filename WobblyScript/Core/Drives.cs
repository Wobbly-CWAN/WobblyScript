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
        private enum Phase { Arriving, Waiting, Seating, Camera }

        private sealed class Job
        {
            public MoveQueue.Move Move;
            public Action<string> Answer;
            public Phase Phase;
            /// <summary>Where the vehicle is to appear, and the place among <see cref="Around"/> that this is.</summary>
            public Vec3 At;
            public int Place, Tries;
            public float Yaw;
            /// <summary>Waiting to be out of the way before the vehicle appears.</summary>
            public bool Jumping;
            public ObjectRef New, Old;
            public bool Arrived, Prepared, Sat;
            public string Why;
            public double Began, Until;
        }

        // Steps to the right and back from the place: the place, right, left, two right, two left, then the same a step behind.
        private static readonly (int Right, int Back)[] Around =
        {
            (0, 0), (1, 0), (-1, 0), (2, 0), (-2, 0), (0, 1), (1, 1), (-1, 1), (2, 1), (-2, 1),
        };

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

        public DynValue Drive(PlayerRef p, CallCtx c, string kind, Spot? place, string refusal)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name)
                ?? CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (!Host.IsAuthority) return No(Reasons.NotHost);
            if (Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            if (c.Scope.Ended) return No(Words.For(pack, Refusal.Stopped));
            if (!Host.ObjectsAvailable) return No(Words.For(pack, Refusal.Unavailable));
            var row = scheduler.Objects.Kind(c, kind, out var why);
            if (!row.HasValue) return No(why);
            if (row.Value.Kind != SpawnRow.VehicleKind)
                throw new ScriptRuntimeException(c.Name + ": \"" + kind + "\" can't be driven. These can: the kinds in world.kinds() with is_vehicle");
            if (refusal != null) return No(refusal);
            if (place.HasValue && !place.Value.At.InRange) return No(Words.For(pack, Refusal.BadPosition));
            if (scheduler.Objects.Full(pack, true)) return No(Words.For(pack, Refusal.TooMany));
            long began = pack.Clock.Ticks();
            why = scheduler.Moves.Add(p.Id, new MoveQueue.Move
            {
                Pack = pack, Scope = c.Scope, Kind = MoveQueue.MoveKind.Drive, At = place, Row = row.Value, Remote = pack.CurrentRemote,
                Name = c.Name, Done = _ => { },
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
            if (job.Phase != Phase.Camera && now - job.Began > Limits.DriveSeconds)
            {
                Fail(id, job, "failed");
                return false;
            }
            switch (job.Phase)
            {
                case Phase.Arriving: return Arriving(id, job);
                case Phase.Waiting:
                    if (job.New.State == ObjectRef.Life.Gone) return Again(id, job, "gone");
                    if (scheduler.Moves.NoBody(id))
                    {
                        // They drive once they have a body.
                        Abandon(job, true);
                        jobs.Remove(id);
                        scheduler.Moves.Wait(id);
                        return false;
                    }
                    if (now < job.Until) return false;
                    Seat(id, job);
                    return true;
                case Phase.Seating:
                    if (!job.Sat) return false;
                    if (job.Why == "seat taken" || job.Why == "gone") return Again(id, job, job.Why);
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

        private bool Arriving(uint id, Job job)
        {
            if (job.New == null)
            {
                if (job.Jumping) return false;
                if (scheduler.Objects.Full(job.Move.Pack, true))
                {
                    Fail(id, job, Words.For(job.Move.Pack, Refusal.TooMany));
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
                Fail(id, job, Words.For(job.Move.Pack, Refusal.Unavailable));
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

        // The first free place from job.Place on; false when there is none.
        private bool Pick(uint id, Job job)
        {
            var feet = Places.Feet(job.Move.Pack, id);
            var asked = job.Move.At;
            if (!asked.HasValue && !feet.HasValue) return false;
            var from = asked?.At ?? feet.Value;
            double yaw = asked?.Faces == true || !feet.HasValue ? from.Yaw : feet.Value.Yaw;
            double sin = Math.Sin(yaw * Math.PI / 180), cos = Math.Cos(yaw * Math.PI / 180);
            double step = job.Move.Row.Group == "air vehicles" ? Limits.DriveStepAir
                : job.Move.Row.Group == "sea vehicles" ? Limits.DriveStepSea : Limits.DriveStepLand;
            for (; job.Place < Around.Length; job.Place++)
            {
                double right = Around[job.Place].Right * step, back = Around[job.Place].Back * step;
                var at = new Vec3 { X = (float)(from.X + right * cos - back * sin), Y = (float)from.Y, Z = (float)(from.Z - right * sin - back * cos) };
                if (!Free(id, job, at, step)) continue;
                job.At = at;
                job.Yaw = (float)yaw;
                job.Phase = Phase.Arriving;
                // Somebody standing there goes up first, so that the vehicle doesn't appear inside them.
                if (feet.HasValue && Host.State(id, PlayerState.Seated) != true
                    && Near(new Vec3 { X = (float)feet.Value.X, Y = (float)feet.Value.Y, Z = (float)feet.Value.Z }, at, Limits.DriveNearMeters))
                {
                    job.Jumping = true;
                    Host.Teleport(id, at.X, at.Y + Limits.DriveAboveMeters, at.Z, job.Yaw, _ => job.Jumping = false);
                }
                return true;
            }
            return false;
        }

        // No other player stands there, and no spawned vehicle is there or on its way.
        private bool Free(uint id, Job job, Vec3 at, double step)
        {
            foreach (var other in Host.Players())
            {
                if (other.Id == id) continue;
                var feet = Places.Feet(job.Move.Pack, other.Id);
                if (feet.HasValue && Near(new Vec3 { X = (float)feet.Value.X, Y = (float)feet.Value.Y, Z = (float)feet.Value.Z }, at,
                    Limits.DriveClearMeters)) return false;
            }
            return !jobs.Values.Any(j => j != job && Near(j.At, at, step - 0.1))
                && !scheduler.Objects.VehicleWithin(at, step - 0.1);
        }

        private static bool Near(Vec3 a, Vec3 b, double metres)
        {
            double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
            return x * x + y * y + z * z < metres * metres;
        }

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

        private void Abandon(Job job, bool remove)
        {
            if (job.New == null) return;
            if (job.Prepared) Host.Free(job.New.Key, false);
            job.Prepared = false;
            if (remove) scheduler.Objects.Discard(job.New);
        }

        private void Fail(uint id, Job job, string why)
        {
            jobs.Remove(id);
            Abandon(job, true);
            Host.Log(LogLevel.Warning, "[" + job.Move.Pack.Info.Id + "] player:drive: " + Texts.CleanName(Host.PlayerById(id)?.Name) +
                " couldn't be put in " + job.Move.Row.Id + ": " + why);
            job.Answer(why);
        }

        private void End(uint id, Job job)
        {
            jobs.Remove(id);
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
