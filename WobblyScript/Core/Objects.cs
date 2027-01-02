using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>A prop or vehicle a scope spawned, from the call until it's gone.</summary>
    internal sealed class ObjectRef
    {
        /// <summary><see cref="Away"/>: between two tries of one that comes back.</summary>
        public enum Life { Pending, Live, Away, Gone }

        /// <summary>The host's name for it; 0 until the host answered the spawn call.</summary>
        public long Key;
        public long Number;
        /// <summary>What a script reads as <c>id</c>: never used twice, over packs and reloads too.</summary>
        public string Id;
        public PackRuntime Pack;
        public Scope Scope;
        public SpawnRow Row;
        public Life State;
        /// <summary>The joined player whose cmd spawned it, or null.</summary>
        public uint? RemoteFrom;
        public DynValue Handle;
        /// <summary>Where it was at the look before last and at the last one; no <see cref="Was"/>, no path between them.</summary>
        public Vec3? Was, Now;
        /// <summary>Somebody holds it; and the player who last did, with when.</summary>
        public bool Held;
        public uint? Holder;
        public double HeldAt = double.NegativeInfinity;

        /// <summary>A number board's number as the script set it, whether it has yet to be shown, and when one last was.</summary>
        public double Reading;
        public bool Unshown;
        public double ShownAt = double.NegativeInfinity;

        /// <summary>The name of the call that spawned it, for the log.</summary>
        public string Name;
        /// <summary>Told once: why it didn't come, or null. Null after that.</summary>
        public Action<ObjectRef, string> Arrived;
        public bool Anchored;

        /// <summary>It comes back at <see cref="Home"/> when the game takes it, or wouldn't take it there.</summary>
        public bool Respawns;
        public ScriptPosition Home;
        public double NextTry;
        /// <summary>Since when it hasn't stood in the world; and whether the host was told about that.</summary>
        public double? AwaySince;
        public bool Told;

        public bool Vehicle => Row.Kind == SpawnRow.VehicleKind;
        public bool Board => Row.Kind == SpawnRow.BoardKind;
    }

    /// <summary>
    /// The things every pack spawned, on the host. Each belongs to the scope that spawned it and goes with it. One the game
    /// can't delete yet (a vehicle someone sits in) waits on the leaving list and is asked for again.
    /// </summary>
    internal sealed class ObjectTable
    {
        private sealed class Leaving
        {
            public ObjectRef Ref;
            /// <summary>Its own: a thing that comes back has another one by then.</summary>
            public long Key;
            public double NextTry;
        }

        private readonly Scheduler scheduler;
        private readonly List<ObjectRef> live = new List<ObjectRef>();
        private readonly List<Leaving> leaving = new List<Leaving>();
        private double next;
        private long ids;
        // Each look's working lists, kept so that looking allocates nothing while nothing changes.
        private readonly List<ObjectRef> looked = new List<ObjectRef>();
        private readonly List<Leaving> due = new List<Leaving>();
        private readonly List<ObjectRef> returning = new List<ObjectRef>();

        public ObjectTable(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        /// <summary>Spawned and not gone, pending and away ones included.</summary>
        public int Count => live.Count;
        /// <summary>Gone for their pack, still in the world.</summary>
        public int LeavingCount => leaving.Count;

        /// <summary>The spawned thing the host knows by this key, of any pack; null once it's gone.</summary>
        internal ObjectRef ByKey(long key) => key == 0 ? null : live.Find(o => o.Key == key);

        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));
        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        // ---------------------------------------------------------------- the table

        private IReadOnlyList<SpawnRow> Rows => scheduler.Options.Spawnables?.Invoke() ?? Array.Empty<SpawnRow>();

        private bool Known(SpawnRow row)
        {
            try { return Host.PrefabKnown(row.Prefab); }
            catch (Exception e)
            {
                scheduler.Once.Log(LogLevel.Warning, "object known", e.GetType().Name,
                    "reading the game's prefabs failed: " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        /// <returns>The first row of the id whose prefab this game version has, and whether there is a row at all.</returns>
        private SpawnRow? Find(string id, out bool listed)
        {
            listed = false;
            foreach (var row in Rows)
            {
                if (row.Id != id) continue;
                listed = true;
                if (Known(row)) return row;
            }
            return null;
        }

        /// <summary>What can be spawned here, a row per id, sorted; only ids that contain <paramref name="filter"/>.</summary>
        public List<SpawnRow> Listed(string filter)
        {
            var part = filter.ToLowerInvariant();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return Rows.Where(r => r.Id.IndexOf(part, StringComparison.Ordinal) >= 0 && Known(r))
                .Where(r => seen.Add(r.Id)).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        }

        public DynValue Spawnables(CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var row in Listed(c.OptString(0, "")))
            {
                var entry = new Table(c.Exec.GetScript());
                entry["kind"] = row.Id;
                entry["is_vehicle"] = row.Kind == SpawnRow.VehicleKind;
                entry["group"] = row.Group;
                entry["label"] = row.Label;
                list.Append(DynValue.NewTable(entry));
            }
            return DynValue.NewTable(list);
        }

        public DynValue Objects(CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var o in live)
                if (o.Pack == c.Pack && o.State == ObjectRef.Life.Live) list.Append(o.Handle);
            return DynValue.NewTable(list);
        }

        // ---------------------------------------------------------------- spawn

        /// <summary>The row of the kind a call names; null with why not, or a script error for a kind nobody has.</summary>
        internal SpawnRow? Kind(string id, out string why)
        {
            why = null;
            var found = Find(id, out bool listed);
            if (found.HasValue) return found;
            if (listed) why = Reasons.OtherVersion;
            else
                throw new ScriptRuntimeException("no kind '" + Texts.Cut(id, Limits.TraceNameChars) + "'" +
                    Members.DidYouMean(id, Rows.Select(r => r.Id)));
            return null;
        }

        /// <summary>Whether the pack can have no further thing of this sort.</summary>
        internal bool Full(PackRuntime pack, bool vehicle) =>
            CountPack(pack) >= Limits.MaxObjects || CountAll() >= Limits.MaxObjectsAll
            || vehicle && (CountPack(pack, true) >= Limits.MaxVehicles || CountAll(true) >= Limits.MaxVehiclesAll);

        /// <summary>Whether a spawned vehicle, of any pack, is at a place that passes the test.</summary>
        internal bool VehicleAt(Func<Vec3, bool> there) => live.Any(o =>
        {
            if (!o.Vehicle) return false;
            var p = At(o);
            return p.HasValue && there(p.Value);
        });

        /// <summary>A vehicle that <c>player:drive</c> has changed goes, once it's empty.</summary>
        internal void Discard(ObjectRef o)
        {
            if (o.State == ObjectRef.Life.Gone) return;
            if (!o.Respawns)
            {
                Take(o);
                Raise(o, "replaced");
            }
            // It only goes from the world, and comes back. One that isn't standing is not the one that was driven.
            else if (o.State == ObjectRef.Life.Live)
            {
                RemoveFromWorld(o);
                SetAway(o, null);
            }
        }

        internal DynValue Spawn(CallCtx c, string id, ScriptPosition at, bool anchored, bool respawns, DynValue done)
        {
            var pack = c.Pack;
            var scope = c.Scope;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return None(denied);
            if (!Host.IsAuthority) return None(Reasons.NotHost);
            if (scope.Ended) return None(Reasons.Stopped);
            if (!Host.ObjectsAvailable) return None(Reasons.NotNow);
            var found = Kind(id, out var unknown);
            if (!found.HasValue) return None(unknown);
            var row = found.Value;
            if (!Fits(at.X) || !Fits(at.Y) || !Fits(at.Z) || double.IsNaN(at.Yaw) || double.IsInfinity(at.Yaw)) return None(Reasons.OutOfRange);
            bool vehicle = row.Kind == SpawnRow.VehicleKind;
            if (vehicle && anchored) return None(Reasons.NoVehicles);
            uint? remote = pack.CurrentRemote;
            if (Full(pack, vehicle)) return None(Reasons.TooMany);
            if (remote.HasValue && CountRemote(pack, remote.Value) >= Limits.RemoteObjects) return None(Reasons.TooMany);
            // The answer may come before SpawnObject returns: the queue needs its own limit, as for a teleport.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return None(Reasons.Busy);
            if (!pack.SpawnBucket.Take(Host.RealTime)) return None(Reasons.TooSoon);     // last: a refused call costs no token

            uint? actor = pack.CurrentActor;
            bool fromRemote = pack.FromRemote;
            uint? about = pack.CurrentAbout;
            var what = c.Name + " done" + CoreApi.Where(c);
            Action<ObjectRef, string> arrived = (o, why) =>
            {
                if (done == null || scope.Ended || !pack.Live) return;
                // Always queued: the game may answer before SpawnObject returns.
                pack.Scheduler.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote, FromRemote = fromRemote, About = about,
                    Args = new[]
                    {
                        o.Handle, DynValue.NewBoolean(why == null), why == null ? DynValue.Nil : DynValue.NewString(Reasons.FromGame(why)),
                    },
                });
            };
            var made = Create(pack, scope, row, at, anchored, arrived, remote, c.Name, respawns);
            return made == null ? None(Reasons.NotNow) : made.Handle;
        }

        /// <summary>
        /// Puts a thing in the world, without the checks of a call; null when the game failed. <paramref name="arrived"/> gets
        /// the thing and why it didn't come, or null, maybe before this returns; nothing when the thing was removed first. One
        /// that <paramref name="respawns"/> is never refused: it is tried again, and only arrives.
        /// </summary>
        internal ObjectRef Create(PackRuntime pack, Scope scope, SpawnRow row, ScriptPosition at, bool anchored,
            Action<ObjectRef, string> arrived, uint? remote, string name, bool respawns = false)
        {
            var o = new ObjectRef
            {
                Number = ++pack.ObjectNumber, Id = (++ids).ToString(CultureInfo.InvariantCulture), Pack = pack, Scope = scope, Row = row, RemoteFrom = remote,
                Name = name, Arrived = arrived, Anchored = anchored, Respawns = respawns, Home = at,
            };
            o.Handle = UserData.Create(o, ObjectDescriptor.Instance);
            live.Add(o);
            if (!scope.ObjectUndo)
            {
                scope.ObjectUndo = true;        // one undo per scope, however many things it spawns
                scope.OnEnd(() => Drop(scope));
            }
            try
            {
                Request(o);
            }
            catch (Exception e)
            {
                o.State = ObjectRef.Life.Gone;
                live.Remove(o);
                Failed(pack, name, e);
                return null;
            }
            return o;
        }

        // Asks the game for the thing; the answer may come before this returns. A call that throws leaves the thing pending.
        private void Request(ObjectRef o)
        {
            var pack = o.Pack;
            var at = o.Home;
            bool answered = false;
            long began = pack.Clock.Ticks();
            o.State = ObjectRef.Life.Pending;
            try
            {
                long key = Host.SpawnObject(o.Row, (float)at.X, (float)at.Y, (float)at.Z, (float)at.Yaw, o.Anchored, why =>
                {
                    if (answered) return;
                    answered = true;
                    Answered(o, why);
                });
                if (o.State != ObjectRef.Life.Away) o.Key = key;       // refused at once: an away thing has no key
            }
            catch
            {
                answered = true;
                throw;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        private void Answered(ObjectRef o, string why)
        {
            if (o.State != ObjectRef.Life.Pending) return;     // removed, or its scope ended, before it arrived
            if (why != null && o.Respawns)
            {
                SetAway(o, why);
                return;
            }
            if (why == null)
            {
                o.State = ObjectRef.Life.Live;
                o.AwaySince = null;
            }
            else
            {
                // It never came, so nothing is raised: the caller's function hears why.
                o.State = ObjectRef.Life.Gone;
                live.Remove(o);
                o.Pack.Listeners.EndTarget(o);
            }
            var arrived = o.Arrived;
            o.Arrived = null;
            arrived?.Invoke(o, why);
        }

        // ---------------------------------------------------------------- coming back

        // Nothing of it is in the world until the next try. why is null when it was there and went.
        private void SetAway(ObjectRef o, string why)
        {
            double now = Host.RealTime;
            o.State = ObjectRef.Life.Away;
            o.Key = 0;
            o.Was = o.Now = null;
            o.Held = false;
            o.Holder = null;
            o.HeldAt = double.NegativeInfinity;
            o.Unshown = o.Board;
            o.NextTry = now + Limits.RespawnRetrySeconds;
            if (!o.AwaySince.HasValue) o.AwaySince = now;
            if (why == null || now - o.AwaySince.Value < Limits.RespawnTellSeconds) return;
            if (why == "blocked") o.NextTry = now + Limits.RespawnBlockedSeconds;
            if (o.Told) return;
            o.Told = true;
            Host.Log(LogLevel.Warning, "[" + o.Pack.Info.Id + "] " + o.Row.Id + " at " + o.Home + " can't appear yet: " +
                (why == "blocked" ? "something is in its place" : "that part of the map isn't loaded, or the game refused") +
                ". It appears once it can");
        }

        // The ones that have waited longest, a few per look.
        private void TryAway(double now)
        {
            returning.Clear();
            foreach (var o in live)
            {
                if (o.State != ObjectRef.Life.Away || now < o.NextTry) continue;
                // The host may have taken the permission back: nothing new appears until it's allowed again.
                if (CorePermissions.Check(o.Pack, CorePermissions.Spawn, o.Name) == null) returning.Add(o);
                else o.NextTry = now + Limits.RespawnRetrySeconds;
            }
            returning.Sort((a, b) => a.NextTry.CompareTo(b.NextTry));
            for (int i = 0; i < returning.Count && i < Limits.RespawnsPerLook; i++)
            {
                var o = returning[i];
                try { Request(o); }
                catch (Exception e)
                {
                    Failed(o.Pack, o.Name, e);
                    SetAway(o, "failed");
                }
            }
        }

        // ---------------------------------------------------------------- the handle's calls

        internal DynValue Move(ObjectRef o, CallCtx c, ScriptPosition at, double? yaw)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return No(denied);
            if (c.Scope.Ended) return No(Reasons.Stopped);
            if (o.State == ObjectRef.Life.Gone) return No(Reasons.Gone);
            if (o.State != ObjectRef.Life.Live) return No(Reasons.Busy);
            if (!Fits(at.X) || !Fits(at.Y) || !Fits(at.Z) || yaw.HasValue && (double.IsNaN(yaw.Value) || double.IsInfinity(yaw.Value)))
                return No(Reasons.OutOfRange);
            // A vehicle is made anew at the new place, so moving one counts as a spawn.
            if (!(o.Vehicle ? pack.SpawnBucket : pack.MoveBucket).Take(Host.RealTime)) return No(Reasons.TooSoon);
            return Ask(pack, c.Name, () =>
            {
                var why = Host.MoveObject(o.Key, (float)at.X, (float)at.Y, (float)at.Z, (float?)yaw);
                if (why == null)
                {
                    o.Now = null;               // no path from where it was
                    o.Unshown = o.Board;        // a board is made anew there, without its number
                }
                return why;
            });
        }

        public DynValue Fix(ObjectRef o, CallCtx c, bool fix)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return No(denied);
            if (o.State == ObjectRef.Life.Gone) return No(Reasons.Gone);
            if (o.Vehicle) return No(Reasons.NoVehicles);
            if (o.State == ObjectRef.Life.Away) return No(Reasons.Busy);
            if (o.Board) return DynValue.True;     // it always stands where it is
            if (o.State == ObjectRef.Life.Pending) return No(Reasons.Busy);
            return Ask(pack, c.Name, () =>
            {
                var why = Host.FixObject(o.Key, fix);
                if (why == null) o.Anchored = fix;
                return why;
            });
        }

        // ---------------------------------------------------------------- number boards

        private ObjectRef Numbered(ObjectRef o)
        {
            if (!o.Board)
                throw new ScriptRuntimeException(o.Row.Id + " has no number. These have one: " +
                    string.Join(", ", Rows.Where(r => r.Kind == SpawnRow.BoardKind).Select(r => r.Id).OrderBy(id => id, StringComparer.Ordinal)));
            if (o.State == ObjectRef.Life.Gone) throw new ScriptRuntimeException(o.Row.Id + " is gone");
            return o;
        }

        internal DynValue Number(ObjectRef o) => DynValue.NewNumber(Numbered(o).Reading);

        internal void SetNumber(ObjectRef o, Script script, DynValue value)
        {
            Numbered(o);
            double number = 0;
            if (!value.IsNil())
            {
                const string wanted = "board.number: a whole number, got ";
                if (value.Type == DataType.String) throw new ScriptRuntimeException(wanted + "\"" + Texts.Cut(value.String, Limits.TraceNameChars) + "\"");
                if (value.Type != DataType.Number) throw new ScriptRuntimeException(wanted + value.Type.ToLuaTypeString());
                number = value.Number;
                var text = number.ToString(CultureInfo.InvariantCulture);
                if (double.IsNaN(number) || double.IsInfinity(number)) throw new ScriptRuntimeException(wanted + text);
                if (number != Math.Floor(number))
                    throw new ScriptRuntimeException(wanted + text + "; math.floor(" + text + ") gives " +
                        Math.Floor(number).ToString(CultureInfo.InvariantCulture));
            }
            o.Reading = number;
            o.Unshown = true;
            if (number >= sbyte.MinValue && number <= sbyte.MaxValue) return;
            var told = "the board shows " + Shown(o) + (number > 0 ? ", the most it can" : ", the least it can") +
                "; the script set " + number.ToString(CultureInfo.InvariantCulture);
            var pack = o.Pack;
            pack.Guard.AtLine(script, line => scheduler.Once.Log(LogLevel.Warning, "board number " + pack.Info.Id, line ?? "",
                "[" + pack.Info.Id + "] " + line + ": " + told));
        }

        private static sbyte Shown(ObjectRef o) => (sbyte)Math.Max(sbyte.MinValue, Math.Min(sbyte.MaxValue, o.Reading));

        // At most a few a second, the newest number; one the board can't take yet is tried again on the next look.
        private void Show(ObjectRef o, double now)
        {
            if (!o.Unshown || now - o.ShownAt < Limits.BoardNumberSeconds) return;
            try
            {
                if (!Host.ShowNumber(o.Key, Shown(o))) return;
            }
            catch (Exception e) { Failed(o.Pack, "board.number", e); }
            o.Unshown = false;
            o.ShownAt = now;
        }

        // A game call that answers null, or why not.
        private DynValue Ask(PackRuntime pack, string name, Func<string> call)
        {
            long began = pack.Clock.Ticks();
            try
            {
                var why = call();
                return why == null ? DynValue.True : No(Reasons.FromGame(why));
            }
            catch (Exception e)
            {
                Failed(pack, name, e);
                return No(Reasons.GameRefused);
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        public DynValue Remove(ObjectRef o, CallCtx c)
        {
            if (o.State == ObjectRef.Life.Gone) return DynValue.True;
            Take(o);
            Raise(o, "removed");
            return DynValue.True;
        }

        private T? Read<T>(ObjectRef o, Func<T?> read) where T : struct
        {
            if (o.State != ObjectRef.Life.Live) return null;
            try { return read(); }
            catch (Exception e)
            {
                Failed(o.Pack, "object", e);
                return null;
            }
        }

        /// <summary>Where it is and the way it faces, as a script gets it; null when it isn't valid.</summary>
        public ScriptPosition? Place(ObjectRef o)
        {
            long began = o.Pack.Clock.Ticks();
            try
            {
                var at = At(o);
                if (!at.HasValue) return null;
                var yaw = Read(o, () => Host.ObjectYaw(o.Key)) ?? 0;
                return new ScriptPosition(at.Value.X, at.Value.Y, at.Value.Z, yaw);
            }
            finally { PlayerActions.Excuse(o.Pack, began); }
        }

        /// <summary>Where it is, or null when it isn't valid.</summary>
        public Vec3? At(ObjectRef o) => Read(o, () => Host.ObjectPosition(o.Key));

        // ---------------------------------------------------------------- going

        // Gone for the pack; the world's part is asked for, again later if it can't go yet.
        private void Take(ObjectRef o)
        {
            bool away = o.State == ObjectRef.Life.Away;
            o.State = ObjectRef.Life.Gone;
            live.Remove(o);
            if (!away) RemoveFromWorld(o);
        }

        private void RemoveFromWorld(ObjectRef o)
        {
            if (!TryRemove(o, o.Key)) leaving.Add(new Leaving { Ref = o, Key = o.Key, NextTry = Host.RealTime + Limits.LeavingRetrySeconds });
        }

        private bool TryRemove(ObjectRef o, long key)
        {
            try { return Host.RemoveObject(key); }
            catch (Exception e)
            {
                Failed(o.Pack, "object.remove", e);
                return false;
            }
        }

        // The scope ended: its things go. Its own handlers are already off, so only the pack's other scopes hear of it.
        private void Drop(Scope scope)
        {
            foreach (var o in live.Where(o => o.Scope == scope).ToList())
            {
                Take(o);
                Raise(o, "stopped");
            }
        }

        private void Raise(ObjectRef o, string why)
        {
            scheduler.RaiseCore("object.gone", o, null, o.Pack, pack => new[] { DynValue.NewString(why) },
                pack => new[] { o.Handle, DynValue.NewString(why) }, true);
            o.Pack.Listeners.EndTarget(o);
        }

        public void Tick()
        {
            if (live.Count == 0 && leaving.Count == 0) return;
            double now = Host.RealTime;
            if (now < next) return;
            next = now + Limits.LookSeconds;
            looked.Clear();
            foreach (var o in live)
                if (o.State == ObjectRef.Life.Live) looked.Add(o);
            foreach (var o in looked)
            {
                Vec3? at;
                try { at = Host.ObjectPosition(o.Key); }
                catch (Exception e)
                {
                    o.Was = o.Now = null;
                    Failed(o.Pack, "object", e);
                    continue;
                }
                if (at.HasValue)
                {
                    o.Was = o.Now;
                    o.Now = at;
                    Show(o, now);
                    continue;
                }
                if (o.Respawns)
                {
                    SetAway(o, null);
                    continue;
                }
                o.State = ObjectRef.Life.Gone;
                live.Remove(o);
                Raise(o, "lost");
            }
            scheduler.Areas.LookAtObjects(looked, now);
            TryAway(now);
            due.Clear();
            foreach (var l in leaving)
                if (now >= l.NextTry) due.Add(l);
            foreach (var l in due)
                if (TryRemove(l.Ref, l.Key)) leaving.Remove(l);
                else l.NextTry = now + Limits.LeavingRetrySeconds;
        }

        public void Clear()
        {
            foreach (var o in live) o.State = ObjectRef.Life.Gone;
            live.Clear();
            leaving.Clear();
            next = 0;
        }

        // ---------------------------------------------------------------- counts

        // A pack's caps count what it still has; the caps over all packs count what is still in the world.
        private int CountPack(PackRuntime pack, bool vehicles = false) =>
            live.Count(o => o.Pack == pack && (!vehicles || o.Vehicle));

        private int CountAll(bool vehicles = false) =>
            live.Count(o => !vehicles || o.Vehicle) + leaving.Count(l => !vehicles || l.Ref.Vehicle);

        internal int CountRemote(PackRuntime pack, uint player) =>
            live.Count(o => o.Pack == pack && o.RemoteFrom == player) + scheduler.Pieces.CountRemote(pack, player)
            + scheduler.Columns.CountRemote(pack, player);

        // False for NaN.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;

        private void Failed(PackRuntime pack, string name, Exception e) =>
            scheduler.Once.Log(LogLevel.Warning, "object " + name, e.GetType().Name, "[" + pack.Info.Id + "] " + name + " failed: " + e);
    }
}
