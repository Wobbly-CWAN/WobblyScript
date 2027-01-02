using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>One place of a piece: its pivot, the way it faces and how far it is tilted, in degrees.</summary>
    internal struct PieceAt
    {
        public double X, Y, Z, Yaw, Roll;
        /// <summary>Whether the script's position had a direction; only for reading the places back.</summary>
        public bool Faces;

        /// <summary>The same millimetre and the same tenth of a degree.</summary>
        public (long, long, long, long, long) Spot => (Mm(X), Mm(Y), Mm(Z), Tenth(Yaw), Tenth(Roll));

        public bool Same(PieceAt other) => Spot == other.Spot;

        public bool InRange => Near(X) && Near(Y) && Near(Z) && Math.Abs(Yaw) <= float.MaxValue && Math.Abs(Roll) <= float.MaxValue;

        public double SquaredTo(PieceAt o) => (X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y) + (Z - o.Z) * (Z - o.Z);

        // NaN and infinity fail the comparison.
        private static bool Near(double v) => Math.Abs(v) <= Limits.MaxCoordinate;
        private static long Mm(double v) => (long)Math.Round(v * 1000);
        private static long Tenth(double degrees) => ((long)Math.Round(degrees % 360 * 10) + 3600) % 3600;
    }

    internal enum PieceState { Waiting, Asked, Standing }

    internal sealed class Piece
    {
        /// <summary>The host's name for it; 0 while waiting.</summary>
        public long Key;
        public PieceState State;
        /// <summary>Where it stands or was asked for, and where it belongs.</summary>
        public PieceAt At, Want;
        /// <summary>The colour it was asked with or last painted.</summary>
        public ScriptColor? Painted;
        public double NextMove;
        /// <summary>When it was last refused: the longest ago is asked for first.</summary>
        public long Refused;
        /// <summary>Which request an answer belongs to.</summary>
        public int Ask;
        /// <summary>No longer one of its set's.</summary>
        public bool Dropped;
    }

    /// <summary>What one call of <c>world.pieces</c> made, from the call until it's removed or its scope ends.</summary>
    internal sealed class PiecesRef
    {
        public PackRuntime Pack;
        public Scope Scope;
        public SpawnRow Row;
        public DynValue Handle;
        public ScriptColor? Color;
        public List<PieceAt> Wanted = new List<PieceAt>();
        public readonly List<Piece> Pieces = new List<Piece>();
        /// <summary>Told once whether the pieces came, and why not; null after that.</summary>
        public Action<bool, string> Done;
        public double Since, NextTry;
        /// <summary>The last spawn was refused: one piece is asked for at a time.</summary>
        public bool Probe;
        public string LastWhy;
        /// <summary>The joined player whose cmd made it or last set its places, or null.</summary>
        public uint? RemoteFrom;
        /// <summary>How many places that command gave it.</summary>
        public int RemoteCount;
        public bool Gone;
    }

    /// <summary>
    /// The pieces every pack built, on the host: many props of one kind without collision. A script says where they belong;
    /// <see cref="Tick"/> does the removing, moving and spawning, a few milliseconds a frame.
    /// </summary>
    internal sealed class PieceTable
    {
        private sealed class Leaving
        {
            public PackRuntime Pack;
            public long Key;
            public double NextTry;
            /// <summary>The host couldn't delete it at a try: it still counts.</summary>
            public bool Refused;
        }

        private readonly Scheduler scheduler;
        // In the order of their last change.
        private readonly List<PiecesRef> sets = new List<PiecesRef>();
        private readonly List<Leaving> leaving = new List<Leaving>();
        // The kinds that were painted once, to find out whether they take a colour.
        private readonly HashSet<string> painted = new HashSet<string>(StringComparer.Ordinal);
        private double nextLook;
        private long refusals, began;
        private int steps;

        public PieceTable(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        /// <summary>Gone for their pack, still in the world.</summary>
        public int LeavingCount => leaving.Count;

        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));

        // ---------------------------------------------------------------- the call

        /// <summary><paramref name="refusal"/> is why the places can't be built, or null.</summary>
        internal DynValue Make(CallCtx c, string id, List<PieceAt> places, string refusal, ScriptColor? color, DynValue done)
        {
            var pack = c.Pack;
            var scope = c.Scope;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return None(denied);
            if (!Host.IsAuthority) return None(Reasons.NotHost);
            if (scope.Ended) return None(Reasons.Stopped);
            if (!Host.ObjectsAvailable) return None(Reasons.NotNow);
            var found = scheduler.Objects.Kind(id, out var unknown);
            if (!found.HasValue) return None(unknown);
            var row = found.Value;
            if (row.Kind == SpawnRow.VehicleKind || row.Kind == SpawnRow.BoardKind)
                throw new ScriptRuntimeException(c.Name + ": pieces are props, " + row.Id + " is a " +
                    (row.Kind == SpawnRow.VehicleKind ? "vehicle" : "number board"));
            if (refusal != null) return None(refusal);
            uint? remote = pack.CurrentRemote;
            if (Total(null) + places.Count > Limits.MaxPieces) return None(Reasons.TooMany);
            if (remote.HasValue && scheduler.Objects.CountRemote(pack, remote.Value) + places.Count > Limits.RemoteObjects)
                return None(Reasons.TooMany);
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return None(Reasons.Busy);

            var set = new PiecesRef
            {
                Pack = pack, Scope = scope, Row = row, Color = color, Since = Host.RealTime, RemoteFrom = remote,
                RemoteCount = places.Count,
            };
            set.Handle = UserData.Create(set, PiecesDescriptor.Instance);
            if (done != null) set.Done = Answer(set, done, c);
            sets.Add(set);
            Change(set, places);
            if (!scope.PieceUndo)
            {
                scope.PieceUndo = true;        // one undo per scope
                scope.OnEnd(() => Drop(scope));
            }
            return set.Handle;
        }

        // Always queued, and not after the end of what called.
        private static Action<bool, string> Answer(PiecesRef set, DynValue done, CallCtx c)
        {
            var pack = set.Pack;
            var scope = set.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote, about = pack.CurrentAbout;
            bool fromRemote = pack.FromRemote;
            var what = c.Name + " done" + CoreApi.Where(c);
            return (ok, why) =>
            {
                if (scope.Ended || !pack.Live) return;
                pack.Scheduler.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote, FromRemote = fromRemote, About = about,
                    Args = new[] { set.Handle, DynValue.NewBoolean(ok), ok ? DynValue.Nil : DynValue.NewString(why) },
                });
            };
        }

        // ---------------------------------------------------------------- changes

        /// <summary>New places for a set. When they can't be had, the pieces stay as they were and the log says so.</summary>
        internal void SetPlaces(PiecesRef set, Script script, List<PieceAt> places, string refusal)
        {
            var pack = set.Pack;
            uint? remote = pack.CurrentRemote;
            if (refusal == null)
            {
                int total = Total(set) + places.Count;
                if (total > Limits.MaxPieces)
                    refusal = "too many pieces: " + total + " would be wanted, " + Limits.MaxPieces + " is the most";
                else if (remote.HasValue)
                {
                    int theirs = scheduler.Objects.CountRemote(pack, remote.Value) - (set.RemoteFrom == remote ? Math.Min(set.RemoteCount, set.Wanted.Count) : 0) + places.Count;
                    if (theirs > Limits.RemoteObjects)
                        refusal = "too many for one joined player's command: " + theirs + " would be wanted, " + Limits.RemoteObjects +
                            " is the most";
                }
            }
            if (refusal != null)
            {
                var why = refusal;
                pack.Guard.AtLine(script, line => scheduler.Once.Log(LogLevel.Warning, "pieces " + pack.Info.Id, line ?? "",
                    "[" + pack.Info.Id + "] " + line + ": " + why + ". The pieces stay as they were"));
                return;
            }
            if (remote.HasValue)
            {
                set.RemoteFrom = remote;
                set.RemoteCount = places.Count;
            }
            sets.Remove(set);
            sets.Add(set);
            Change(set, places);
        }

        // The fewest changes: a piece on a new place stays; each other place, in list order, takes the nearest spare piece,
        // one that is in the world before one that still waits.
        private void Change(PiecesRef set, List<PieceAt> places)
        {
            var open = new Dictionary<(long, long, long, long, long), int>();
            for (int i = 0; i < places.Count; i++) open[places[i].Spot] = i;
            var taken = new bool[places.Count];
            var spare = new List<Piece>();
            var kept = new List<Piece>();
            foreach (var piece in set.Pieces)
                if (open.TryGetValue(piece.Want.Spot, out int i) && !taken[i])
                {
                    taken[i] = true;
                    piece.Want = places[i];
                    kept.Add(piece);
                }
                else spare.Add(piece);
            for (int i = 0; i < places.Count; i++)
            {
                if (taken[i]) continue;
                var place = places[i];
                int best = -1;
                bool bestThere = false;
                double bestFar = 0;
                for (int s = 0; s < spare.Count; s++)
                {
                    bool there = spare[s].State != PieceState.Waiting;
                    double far = place.SquaredTo(there ? spare[s].At : spare[s].Want);
                    if (best >= 0 && (bestThere && !there || bestThere == there && far >= bestFar)) continue;
                    best = s;
                    bestThere = there;
                    bestFar = far;
                }
                Piece piece;
                if (best < 0) piece = new Piece();
                else
                {
                    piece = spare[best];
                    spare.RemoveAt(best);
                }
                piece.Want = place;
                piece.NextMove = 0;
                kept.Add(piece);
            }
            foreach (var piece in spare) Discard(set, piece);
            set.Pieces.Clear();
            set.Pieces.AddRange(kept);
            set.Wanted = places;
        }

        private void Discard(PiecesRef set, Piece piece)
        {
            piece.Dropped = true;
            if (piece.State != PieceState.Waiting && piece.Key != 0) leaving.Add(new Leaving { Pack = set.Pack, Key = piece.Key });
        }

        internal void Remove(PiecesRef set)
        {
            if (set.Gone) return;
            set.Gone = true;
            set.Done = null;
            foreach (var piece in set.Pieces) Discard(set, piece);
            set.Pieces.Clear();
            sets.Remove(set);
        }

        // The scope ended: its pieces go.
        private void Drop(Scope scope)
        {
            for (int i = sets.Count - 1; i >= 0; i--)
                if (sets[i].Scope == scope) Remove(sets[i]);
        }

        // ---------------------------------------------------------------- every frame

        public void Tick()
        {
            if (sets.Count == 0 && leaving.Count == 0) return;
            double now = Host.RealTime;
            if (now >= nextLook)
            {
                nextLook = now + Limits.PiecesLookSeconds;
                Look();
            }
            steps = 0;
            began = scheduler.Clock.Ticks();
            Removals(now);
            Changes(now);
            Spawns(now);
            Answers(now);
        }

        // At least one step a frame, then as many as fit.
        private bool Spent() =>
            steps > 0 && (scheduler.Clock.Ticks() - began) / (double)scheduler.Clock.TicksPerMs >= Limits.PiecesFrameMs;

        private void Removals(double now)
        {
            for (int i = 0; i < leaving.Count && !Spent(); i++)
            {
                var l = leaving[i];
                if (now < l.NextTry) continue;
                steps++;
                if (TryRemove(l.Pack, l.Key)) leaving.RemoveAt(i--);
                else
                {
                    l.Refused = true;
                    l.NextTry = now + Limits.LeavingRetrySeconds;
                }
            }
        }

        private bool TryRemove(PackRuntime pack, long key)
        {
            try { return Host.RemovePiece(key); }
            catch (Exception e)
            {
                Failed(pack, "remove", e);
                return false;
            }
        }

        private static bool Allowed(PiecesRef set) =>
            CorePermissions.Check(set.Pack, CorePermissions.Spawn, "world.pieces") == null;

        // Moves and colours.
        private void Changes(double now)
        {
            foreach (var set in sets)
            {
                bool? allowed = null;
                foreach (var piece in set.Pieces)
                {
                    if (piece.State != PieceState.Standing) continue;
                    bool move = !piece.At.Same(piece.Want) && now >= piece.NextMove;
                    bool paint = set.Color.HasValue && (!set.Color.Equals(piece.Painted) || !painted.Contains(set.Row.Id));
                    if (!move && !paint) continue;
                    if (Spent()) return;
                    if (!(allowed ?? (allowed = Allowed(set)).Value)) break;
                    if (move) Move(set, piece, now);
                    else Paint(set, piece);
                }
            }
        }

        private void Move(PiecesRef set, Piece piece, double now)
        {
            steps++;
            var to = piece.Want;
            try
            {
                if (Host.MovePiece(piece.Key, to))
                {
                    piece.At = to;
                    return;
                }
            }
            catch (Exception e) { Failed(set.Pack, "move", e); }
            if (!There(set, piece)) return;
            piece.NextMove = now + Limits.RespawnRetrySeconds;
            set.LastWhy = Reasons.GameRefused;
        }

        private void Paint(PiecesRef set, Piece piece)
        {
            steps++;
            var color = set.Color.Value;
            piece.Painted = color;
            try
            {
                if (Host.PaintPiece(piece.Key, Rgb(color)))
                {
                    painted.Add(set.Row.Id);
                    return;
                }
            }
            catch (Exception e)
            {
                Failed(set.Pack, "paint", e);
                return;
            }
            if (!There(set, piece)) return;
            painted.Add(set.Row.Id);
            scheduler.Once.Log(LogLevel.Warning, "pieces color", set.Row.Id, set.Row.Id + " takes no color");
        }

        private static Rgb Rgb(ScriptColor c) => new Rgb(c.R / 255f, c.G / 255f, c.B / 255f);

        // False when the game took it: it then waits to be spawned again.
        private bool There(PiecesRef set, Piece piece)
        {
            try
            {
                if (Host.HasPiece(piece.Key)) return true;
            }
            catch (Exception e)
            {
                Failed(set.Pack, "look", e);
                return true;
            }
            piece.State = PieceState.Waiting;
            piece.Key = 0;
            return false;
        }

        private void Look()
        {
            foreach (var set in sets)
                foreach (var piece in set.Pieces)
                    if (piece.State == PieceState.Standing) There(set, piece);
        }

        private void Spawns(double now)
        {
            int spawns = 0;
            foreach (var set in sets)
            {
                if (set.Probe && now < set.NextTry) continue;
                bool? allowed = null;
                Piece probe = null;
                bool asked = false;
                if (set.Probe)
                {
                    foreach (var piece in set.Pieces)
                        if (piece.State == PieceState.Asked) asked = true;
                        else if (piece.State == PieceState.Waiting && (probe == null || piece.Refused < probe.Refused)) probe = piece;
                    if (asked || probe == null) continue;
                }
                bool probing = set.Probe;
                foreach (var piece in set.Pieces)
                {
                    if (piece.State != PieceState.Waiting || probing && piece != probe) continue;
                    if (spawns >= Limits.PiecesPerFrame || Spent()) return;
                    if (!(allowed ?? (allowed = Allowed(set)).Value)) break;
                    steps++;
                    spawns++;
                    Request(set, piece, now);
                    if (probing || set.Probe) break;        // refused at once: the rest waits
                }
            }
        }

        // The answer may come before SpawnPiece returns.
        private void Request(PiecesRef set, Piece piece, double now)
        {
            int ask = ++piece.Ask;
            var at = piece.Want;
            piece.State = PieceState.Asked;
            piece.At = at;
            piece.Painted = set.Color;
            bool answered = false;
            try
            {
                long key = Host.SpawnPiece(set.Row, at, set.Color.HasValue ? Rgb(set.Color.Value) : (Rgb?)null, why =>
                {
                    if (answered) return;
                    answered = true;
                    Answered(set, piece, ask, why);
                });
                if (piece.State != PieceState.Waiting) piece.Key = key;
            }
            catch (Exception e)
            {
                answered = true;
                Failed(set.Pack, "spawn", e);
                Answered(set, piece, ask, "failed");
            }
        }

        private void Answered(PiecesRef set, Piece piece, int ask, string why)
        {
            if (set.Gone || piece.Dropped || piece.Ask != ask || piece.State != PieceState.Asked) return;
            if (why == null)
            {
                piece.State = PieceState.Standing;
                set.Probe = false;
                return;
            }
            piece.State = PieceState.Waiting;
            piece.Key = 0;
            piece.Refused = ++refusals;
            set.Probe = true;
            set.NextTry = Host.RealTime + Limits.RespawnRetrySeconds;
            set.LastWhy = Reasons.FromGame(why);
        }

        private void Answers(double now)
        {
            foreach (var set in sets)
            {
                if (set.Done == null) continue;
                bool all = true;
                foreach (var piece in set.Pieces)
                    if (piece.State != PieceState.Standing || !piece.At.Same(piece.Want)) all = false;
                if (!all && now - set.Since < Limits.PiecesDoneSeconds) continue;
                var done = set.Done;
                set.Done = null;
                done(all, all ? null : set.LastWhy ?? Reasons.GameRefused);
            }
        }

        /// <summary>Everything stops: what waits to be removed is asked for once, and all is forgotten.</summary>
        public void Clear()
        {
            while (sets.Count > 0) Remove(sets[sets.Count - 1]);
            foreach (var l in leaving) TryRemove(l.Pack, l.Key);
            leaving.Clear();
            painted.Clear();
            nextLook = 0;
        }

        // ---------------------------------------------------------------- counts

        // The places every set wants but one, and what the host couldn't delete.
        private int Total(PiecesRef but)
        {
            int n = 0;
            foreach (var set in sets)
                if (set != but) n += set.Wanted.Count;
            foreach (var l in leaving)
                if (l.Refused) n++;
            return n;
        }

        internal int CountRemote(PackRuntime pack, uint player)
        {
            int n = 0;
            foreach (var set in sets)
                if (set.Pack == pack && set.RemoteFrom == player) n += Math.Min(set.RemoteCount, set.Wanted.Count);
            return n;
        }

        private void Failed(PackRuntime pack, string what, Exception e) =>
            scheduler.Once.Log(LogLevel.Warning, "pieces " + what, e.GetType().Name,
                "[" + pack.Info.Id + "] world.pieces " + what + " failed: " + e);
    }
}
