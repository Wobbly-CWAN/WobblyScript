using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>The scripts' teleports and respawns: one at a time per player, over all packs, in the order they were asked for.</summary>
    internal sealed class MoveQueue
    {
        internal enum MoveKind { Teleport, Respawn, Drive }

        internal sealed class Move
        {
            public PackRuntime Pack;
            public Scope Scope;
            public MoveKind Kind;
            /// <summary>Null: a respawn where the game puts them.</summary>
            public Spot? At;
            /// <summary>A drive's vehicle, and the joined player whose cmd asked for it.</summary>
            public SpawnRow Row;
            public uint? Remote;
            /// <summary>A drive that keeps the speed of the vehicle they drive now.</summary>
            public bool KeepSpeed;
            /// <summary>They drive on by themselves: a drive that keeps the speed, until it moves them.</summary>
            public bool Quiet;
            /// <summary>The call's name, for the log.</summary>
            public string Name;
            /// <summary>The one answer: why not, or null.</summary>
            public Action<string> Done;
            public double Asked, NotBefore;
            /// <summary>The game was asked and hasn't answered.</summary>
            public bool Started;
            /// <summary>Asked for in on_stop: it goes out although its scope ends.</summary>
            public bool AtEnd;
            /// <summary>The hold this move belongs to; null for a script's own teleport or respawn.</summary>
            public Anchors.Entry Hold;
        }

        private readonly IHost host;
        /// <summary>The moves of each player who has any; only the first can be started.</summary>
        private readonly Dictionary<uint, List<Move>> queues = new Dictionary<uint, List<Move>>();
        private readonly List<uint> ids = new List<uint>();

        public event Action<uint, Move> Starting;
        public event Action<uint, Move, string> Finished;

        /// <summary>Carries out the drives.</summary>
        public Drives Drives;

        public MoveQueue(IHost host) => this.host = host;

        public bool Busy(uint id) => queues.ContainsKey(id);

        /// <summary>The game is moving them for a script right now.</summary>
        public bool Moving(uint id) => queues.TryGetValue(id, out var queue) && queue[0].Started && !queue[0].Quiet;

        public bool Driving(uint id) => queues.TryGetValue(id, out var queue) && queue.Exists(m => m.Kind == MoveKind.Drive);

        /// <summary>Dead, or without a body.</summary>
        public bool NoBody(uint id) => host.State(id, PlayerState.Dead) == true || !host.Look(id).HasValue;

        /// <summary>The drive under way goes back to waiting.</summary>
        public void Wait(uint id)
        {
            var move = queues[id][0];
            move.Started = false;
            move.NotBefore = host.RealTime + Limits.DriveBodySeconds;
        }

        // A drive waits for a body, however long that takes.
        private bool Waits(uint id, Move move)
        {
            if (move.Kind != MoveKind.Drive || !NoBody(id)) return false;
            move.NotBefore = host.RealTime + Limits.DriveBodySeconds;
            return true;
        }

        /// <summary>The pack's moves, started ones included.</summary>
        public int Waiting(PackRuntime pack) => queues.Values.Sum(q => q.Count(m => m.Pack == pack));

        /// <summary>Takes the move, and starts it at once when the player has no other. Null, or why not.</summary>
        public string Add(uint id, Move move)
        {
            var pack = move.Pack;
            queues.TryGetValue(id, out var queue);
            move.Asked = host.RealTime;
            move.AtEnd = move.Scope.Ending;
            int replaces = queue == null ? -1 : Replaced(id, queue, move);
            if (replaces < 0 && (queue?.Count >= Limits.MaxMovesPerPlayer || Waiting(pack) >= Limits.MaxPendingMoves)) return Reasons.TooMany;
            if (move.Kind == MoveKind.Respawn)
            {
                if (pack.RespawnAt.TryGetValue(id, out var last) && move.Asked - last < Limits.RespawnGapSeconds) return Reasons.TooSoon;
                pack.RespawnAt[id] = move.Asked;
            }
            if (replaces >= 0)
            {
                var old = queue[replaces];
                move.NotBefore = old.NotBefore;
                if (old.Started) Drives.Stop(id);
                queue[replaces] = move;
                End(id, old, Reasons.NewerMove);
                return null;
            }
            if (queue != null)
            {
                // A respawn doesn't wait behind a drive that waits, maybe for a body.
                if (move.Kind == MoveKind.Respawn && queue[0].Kind == MoveKind.Drive && !queue[0].Started) queue.Insert(0, move);
                else queue.Add(move);
                return null;
            }
            queues.Add(id, new List<Move> { move });
            if (Waits(id, move)) return null;
            var why = Start(id, move);
            if (why != null) Tell(id, move, why);
            return why;
        }

        // The waiting move this one takes the place of, or -1. A scope has at most one from its on_stop; else a teleport
        // replaces the teleport asked for just before it, and a drive the drive. A drive that only waits to change vehicles
        // is replaced too, though it has started.
        private int Replaced(uint id, List<Move> queue, Move move)
        {
            if (move.AtEnd) return queue.FindIndex(m => !m.Started && m.Scope == move.Scope);
            if (move.Kind == MoveKind.Drive && queue.Count == 1 && queue[0].Started && queue[0].Kind == MoveKind.Drive &&
                queue[0].Scope == move.Scope && Drives.Waits(id)) return 0;
            var last = queue[queue.Count - 1];
            return !last.Started && last.Kind == move.Kind && move.Kind != MoveKind.Respawn && last.Scope == move.Scope
                ? queue.Count - 1 : -1;
        }

        public void Tick()
        {
            if (queues.Count == 0) return;
            ids.AddRange(queues.Keys);
            double now = host.RealTime;
            foreach (var id in ids)
            {
                var move = queues[id][0];
                if (move.Started || now < move.NotBefore || Waits(id, move)) continue;
                var why = Start(id, move);
                if (why != null) End(id, move, why);
            }
            ids.Clear();
        }

        /// <summary>The scope is ending: its waiting moves go. A started one finishes.</summary>
        public void Drop(Scope scope)
        {
            foreach (var id in queues.Keys.ToList())
            {
                var queue = queues[id];
                foreach (var move in queue.Where(m => m.Scope == scope && !m.Started).ToList())
                {
                    queue.Remove(move);
                    // Never respawned: on_stop's own respawn isn't too soon after it.
                    if (move.Kind == MoveKind.Respawn) move.Pack.RespawnAt.Remove(id);
                }
                if (queue.Count == 0) queues.Remove(id);
            }
        }

        public void Left(uint id)
        {
            if (!queues.TryGetValue(id, out var queue)) return;
            queues.Remove(id);
            foreach (var move in queue) End(id, move, Reasons.PlayerLeft);
        }

        /// <summary>The host or the world is gone: nothing is answered.</summary>
        public void Clear() => queues.Clear();

        private void End(uint id, Move move, string why)
        {
            Tell(id, move, why);
            move.Done(why);
        }

        // Whoever listens can't keep the script from its answer.
        private void Tell(uint id, Move move, string why)
        {
            try { Finished?.Invoke(id, move, why); }
            catch (Exception e) { PlayerActions.Failed(move.Pack, move.Name, e); }
        }

        // Asks the game. Null, or why nothing was asked: the move is then out of the queue.
        private string Start(uint id, Move move)
        {
            bool answered = false;
            void Answer(string status)
            {
                if (answered) return;
                answered = true;
                Answered(id, move, status);
            }
            move.Started = true;
            try
            {
                move.Quiet = move.Kind == MoveKind.Drive && Drives.Keeps(id, move);
                Starting?.Invoke(id, move);
                var at = move.At?.At;
                if (move.Kind == MoveKind.Drive) Drives.Begin(id, move, Answer);
                else if (move.Kind == MoveKind.Teleport)
                    host.Teleport(id, (float)at.Value.X, (float)at.Value.Y, (float)at.Value.Z, move.At.Value.Yaw, Answer);
                else
                    host.Respawn(id, at.HasValue ? new Vec3 { X = (float)at.Value.X, Y = (float)at.Value.Y, Z = (float)at.Value.Z } : (Vec3?)null,
                        move.At?.Yaw, Answer);
                return null;
            }
            catch (Exception e)
            {
                PlayerActions.Failed(move.Pack, move.Name, e);
                if (answered) return null;
                answered = true;
                Remove(id, move);
                return Reasons.NotNow;
            }
        }

        private void Answered(uint id, Move move, string status)
        {
            // Not there any more: the player left, or the world.
            if (!queues.TryGetValue(id, out var queue) || queue[0] != move) return;
            double now = host.RealTime;
            // Another mod is moving them: asked again.
            if (status == "Busy" && (!move.Scope.Ended || move.AtEnd) && now - move.Asked < Limits.MoveWaitSeconds)
            {
                move.Started = false;
                move.NotBefore = now + Limits.MoveAgainSeconds;
                return;
            }
            Remove(id, move);
            // A drive's words are already the script's.
            End(id, move, status == null ? null : move.Kind == MoveKind.Drive ? status : Reasons.FromGame(
                move.Kind == MoveKind.Respawn ? PlayerActions.RespawnWhy(status) : PlayerActions.Why(status)));
        }

        private void Remove(uint id, Move move)
        {
            var queue = queues[id];
            queue.Remove(move);
            if (queue.Count == 0) queues.Remove(id);
        }
    }
}
