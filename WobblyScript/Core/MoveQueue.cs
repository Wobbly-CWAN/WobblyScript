using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>The scripts' teleports and respawns: one at a time per player, over all packs, in the order they were asked for.</summary>
    internal sealed class MoveQueue
    {
        internal enum MoveKind { Teleport, Respawn }

        internal sealed class Move
        {
            public PackRuntime Pack;
            public Scope Scope;
            public MoveKind Kind;
            /// <summary>Null: a respawn where the game puts them.</summary>
            public Spot? At;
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

        public MoveQueue(IHost host) => this.host = host;

        public bool Busy(uint id) => queues.ContainsKey(id);

        /// <summary>The game is moving them for a script right now.</summary>
        public bool Moving(uint id) => queues.TryGetValue(id, out var queue) && queue[0].Started;

        /// <summary>The pack's moves, started ones included.</summary>
        public int Waiting(PackRuntime pack) => queues.Values.Sum(q => q.Count(m => m.Pack == pack));

        /// <summary>Takes the move, and starts it at once when the player has no other. Null, or why not.</summary>
        public string Add(uint id, Move move)
        {
            var pack = move.Pack;
            queues.TryGetValue(id, out var queue);
            // A pack before 1.2 never waits.
            if (pack.Old && (queue != null || Waiting(pack) >= Limits.MaxPendingMoves)) return Words.For(pack, Refusal.Busy);
            move.Asked = host.RealTime;
            move.AtEnd = move.Scope.Ending;
            int replaces = queue == null ? -1 : Replaced(queue, move);
            if (replaces < 0 && (queue?.Count >= Limits.MaxMovesPerPlayer || Waiting(pack) >= Limits.MaxPendingMoves)) return Words.For(pack, Refusal.TooMany);
            if (move.Kind == MoveKind.Respawn)
            {
                if (pack.RespawnAt.TryGetValue(id, out var last) && move.Asked - last < Limits.RespawnGapSeconds) return Reasons.TooSoon;
                pack.RespawnAt[id] = move.Asked;
            }
            if (replaces >= 0)
            {
                var old = queue[replaces];
                move.NotBefore = old.NotBefore;
                queue[replaces] = move;
                End(id, old, Reasons.NewerMove);
                return null;
            }
            if (queue != null)
            {
                queue.Add(move);
                return null;
            }
            queues.Add(id, new List<Move> { move });
            var why = Start(id, move);
            if (why != null) Tell(id, move, why);
            return why;
        }

        // The waiting move this one takes the place of, or -1. A scope has at most one from its on_stop; else a teleport
        // replaces the teleport asked for just before it.
        private static int Replaced(List<Move> queue, Move move)
        {
            if (move.AtEnd) return queue.FindIndex(m => !m.Started && m.Scope == move.Scope);
            var last = queue[queue.Count - 1];
            return !last.Started && last.Kind == MoveKind.Teleport && move.Kind == MoveKind.Teleport && last.Scope == move.Scope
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
                if (move.Started || now < move.NotBefore) continue;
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
                Starting?.Invoke(id, move);
                var at = move.At?.At;
                if (move.Kind == MoveKind.Teleport)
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
                return Words.For(move.Pack, Refusal.Unavailable);
            }
        }

        private void Answered(uint id, Move move, string status)
        {
            // Not there any more: the player left, or the world.
            if (!queues.TryGetValue(id, out var queue) || queue[0] != move) return;
            double now = host.RealTime;
            // Another mod is moving them: asked again, unless the script is one that was never made to wait.
            if (status == "Busy" && !move.Pack.Old && (!move.Scope.Ended || move.AtEnd) && now - move.Asked < Limits.MoveWaitSeconds)
            {
                move.Started = false;
                move.NotBefore = now + Limits.MoveAgainSeconds;
                return;
            }
            Remove(id, move);
            End(id, move, status == null ? null : Words.FromGame(move.Pack,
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
