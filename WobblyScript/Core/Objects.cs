using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>A prop or vehicle a scope spawned, from the call until it's gone.</summary>
    internal sealed class ObjectRef
    {
        public enum Life { Pending, Live, Gone }

        /// <summary>The host's name for it; 0 until the host answered the spawn call.</summary>
        public long Key;
        public long Number;
        public PackRuntime Pack;
        public Scope Scope;
        public SpawnRow Row;
        public Life State;
        /// <summary>The joined player whose cmd spawned it, or null.</summary>
        public uint? RemoteFrom;
        public DynValue Handle;

        public bool Vehicle => Row.Kind == SpawnRow.VehicleKind;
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
            public double NextTry;
        }

        private readonly Scheduler scheduler;
        private readonly List<ObjectRef> live = new List<ObjectRef>();
        private readonly List<Leaving> leaving = new List<Leaving>();
        private double next;
        // Each look's working lists, kept so that looking allocates nothing while nothing changes.
        private readonly List<ObjectRef> looked = new List<ObjectRef>();
        private readonly List<Leaving> due = new List<Leaving>();

        public ObjectTable(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        /// <summary>Spawned and not gone, pending ones included.</summary>
        public int Count => live.Count;
        /// <summary>Gone for their pack, still in the world.</summary>
        public int LeavingCount => leaving.Count;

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

        public DynValue Spawn(CallCtx c)
        {
            var id = c.ArgString(0);
            double x = c.ArgNumber(1), y = c.ArgNumber(2), z = c.ArgNumber(3);
            double yaw = 0;
            bool fixedInPlace = false;
            DynValue done = null;
            if (!c.Args[4].IsNil())
                foreach (var pair in c.ArgTable(4).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "yaw") yaw = Number(c, key, pair.Value);
                    else if (key == "fixed")
                    {
                        if (pair.Value.Type != DataType.Boolean) throw new ScriptRuntimeException(c.Name + ": fixed must be true or false");
                        fixedInPlace = pair.Value.Boolean;
                    }
                    else if (key == "done")
                    {
                        if (pair.Value.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": done must be a function");
                        done = pair.Value;
                    }
                    else throw Unknown(c, pair.Key);
                }

            var pack = c.Pack;
            var scope = c.Scope;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return None(denied);
            if (!Host.IsAuthority) return None("not the host");
            if (scope.Ended) return None("stopped");
            if (!Host.ObjectsAvailable) return None("unavailable");
            var found = Find(id, out bool listed);
            if (!found.HasValue) return None(listed ? "not in this game version" : "unknown thing");
            var row = found.Value;
            if (!Fits(x) || !Fits(y) || !Fits(z) || double.IsNaN(yaw) || double.IsInfinity(yaw)) return None("bad position");
            bool vehicle = row.Kind == SpawnRow.VehicleKind;
            if (vehicle && fixedInPlace) return None("vehicles can't be fixed");
            uint? remote = pack.CurrentRemote;
            if (CountPack(pack) >= Limits.MaxObjects || CountAll() >= Limits.MaxObjectsAll) return None("too many");
            if (vehicle && (CountPack(pack, true) >= Limits.MaxVehicles || CountAll(true) >= Limits.MaxVehiclesAll)) return None("too many");
            if (remote.HasValue && CountRemote(pack, remote.Value) >= Limits.RemoteObjects) return None("too many");
            // The answer may come before SpawnObject returns: the queue needs its own limit, as for a teleport.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return None("busy");
            if (!pack.SpawnBucket.Take(Host.RealTime)) return None("too fast");     // last: a refused call costs no token

            var o = new ObjectRef
            {
                Number = ++pack.ObjectNumber, Pack = pack, Scope = scope, Row = row, RemoteFrom = remote,
            };
            o.Handle = UserData.Create(o, ObjectDescriptor.Instance);
            live.Add(o);
            if (!scope.ObjectUndo)
            {
                scope.ObjectUndo = true;        // one undo per scope, however many things it spawns
                scope.OnEnd(() => Drop(scope));
            }
            uint? actor = pack.CurrentActor;
            var what = c.Name + " done" + CoreApi.Where(c);
            bool answered = false;
            long began = pack.Clock.Ticks();
            try
            {
                o.Key = Host.SpawnObject(row, (float)x, (float)y, (float)z, (float)yaw, fixedInPlace, why =>
                {
                    if (answered) return;
                    answered = true;
                    if (o.State == ObjectRef.Life.Gone) return;     // removed, or its scope ended, before it arrived
                    if (why == null) o.State = ObjectRef.Life.Live;
                    else
                    {
                        o.State = ObjectRef.Life.Gone;
                        live.Remove(o);
                    }
                    if (done == null || scope.Ended || !pack.Live) return;
                    // Always queued: the game may answer before SpawnObject returns.
                    pack.Scheduler.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote,
                        Args = new[]
                        {
                            o.Handle, DynValue.NewBoolean(why == null), why == null ? DynValue.Nil : DynValue.NewString(why),
                        },
                    });
                });
            }
            catch (Exception e)
            {
                answered = true;
                o.State = ObjectRef.Life.Gone;
                live.Remove(o);
                Failed(pack, c.Name, e);
                return None("unavailable");
            }
            finally { PlayerActions.Excuse(pack, began); }
            return o.Handle;
        }

        // ---------------------------------------------------------------- the handle's calls

        public DynValue Move(ObjectRef o, CallCtx c)
        {
            double x = c.ArgNumber(0), y = c.ArgNumber(1), z = c.ArgNumber(2);
            double? yaw = null;
            if (!c.Args[3].IsNil())
                foreach (var pair in c.ArgTable(3).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "yaw") yaw = Number(c, key, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return No(denied);
            if (c.Scope.Ended) return No("stopped");
            if (o.State == ObjectRef.Life.Gone) return No("gone");
            if (o.State == ObjectRef.Life.Pending) return No("busy");
            if (!Fits(x) || !Fits(y) || !Fits(z) || yaw.HasValue && (double.IsNaN(yaw.Value) || double.IsInfinity(yaw.Value)))
                return No("bad position");
            // A vehicle is made anew at the new place, so moving one counts as a spawn.
            if (!(o.Vehicle ? pack.SpawnBucket : pack.MoveBucket).Take(Host.RealTime)) return No("too fast");
            return Ask(pack, c.Name, () => Host.MoveObject(o.Key, (float)x, (float)y, (float)z, (float?)yaw));
        }

        public DynValue Fix(ObjectRef o, CallCtx c, bool fix)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return No(denied);
            if (o.State == ObjectRef.Life.Gone) return No("gone");
            if (o.Vehicle) return No("not for vehicles");
            if (o.State == ObjectRef.Life.Pending) return No("busy");
            return Ask(pack, c.Name, () => Host.FixObject(o.Key, fix));
        }

        // A game call that answers null, or why not.
        private DynValue Ask(PackRuntime pack, string name, Func<string> call)
        {
            long began = pack.Clock.Ticks();
            try
            {
                var why = call();
                return why == null ? DynValue.True : No(why);
            }
            catch (Exception e)
            {
                Failed(pack, name, e);
                return No("failed");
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

        public DynValue Position(ObjectRef o, CallCtx c)
        {
            var at = Read(o, () => Host.ObjectPosition(o.Key));
            return at.HasValue
                ? DynValue.NewTuple(DynValue.NewNumber(at.Value.X), DynValue.NewNumber(at.Value.Y), DynValue.NewNumber(at.Value.Z))
                : DynValue.Nil;
        }

        public DynValue Yaw(ObjectRef o, CallCtx c)
        {
            var yaw = Read(o, () => Host.ObjectYaw(o.Key));
            return yaw.HasValue ? DynValue.NewNumber(yaw.Value) : DynValue.Nil;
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

        /// <summary>Where it is, or null when it isn't valid.</summary>
        public Vec3? At(ObjectRef o) => Read(o, () => Host.ObjectPosition(o.Key));

        // ---------------------------------------------------------------- going

        // Gone for the pack; the world's part is asked for, again later if it can't go yet.
        private void Take(ObjectRef o)
        {
            o.State = ObjectRef.Life.Gone;
            live.Remove(o);
            if (!TryRemove(o)) leaving.Add(new Leaving { Ref = o, NextTry = Host.RealTime + Limits.LeavingRetrySeconds });
        }

        private bool TryRemove(ObjectRef o)
        {
            try { return Host.RemoveObject(o.Key); }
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

        private void Raise(ObjectRef o, string why) =>
            scheduler.RaiseCore("object_gone", o.Pack, pack => new[] { o.Handle, DynValue.NewString(why) }, true);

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
                bool lost;
                try { lost = Host.ObjectPosition(o.Key) == null; }
                catch (Exception e)
                {
                    Failed(o.Pack, "object", e);
                    continue;
                }
                if (!lost) continue;
                o.State = ObjectRef.Life.Gone;
                live.Remove(o);
                Raise(o, "lost");
            }
            due.Clear();
            foreach (var l in leaving)
                if (now >= l.NextTry) due.Add(l);
            foreach (var l in due)
                if (TryRemove(l.Ref)) leaving.Remove(l);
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

        private int CountRemote(PackRuntime pack, uint player) => live.Count(o => o.Pack == pack && o.RemoteFrom == player);

        private static double Number(CallCtx c, string key, DynValue value) => value.Type == DataType.Number
            ? value.Number : throw new ScriptRuntimeException(c.Name + ": " + key + " must be a number");

        private static ScriptRuntimeException Unknown(CallCtx c, DynValue key) =>
            new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(key.ToPrintString(), Limits.TraceNameChars));

        // False for NaN.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;

        private void Failed(PackRuntime pack, string name, Exception e) =>
            scheduler.Once.Log(LogLevel.Warning, "object " + name, e.GetType().Name, "[" + pack.Info.Id + "] " + name + " failed: " + e);
    }

    /// <summary>
    /// What Lua sees of a spawned thing: <c>kind</c>, <c>is_vehicle</c>, <c>valid()</c>, <c>position()</c>, <c>yaw()</c>,
    /// <c>move(x, y, z, options)</c>, <c>fix()</c>, <c>loosen()</c> and <c>remove()</c>.
    /// </summary>
    internal sealed class ObjectDescriptor : IUserDataDescriptor
    {
        public static readonly ObjectDescriptor Instance = new ObjectDescriptor();

        private static readonly string[] Names =
            { "kind", "is_vehicle", "valid", "position", "yaw", "move", "fix", "loosen", "remove" };

        public string Name => "object";
        public Type Type => typeof(ObjectRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var o = (ObjectRef)obj;
            var name = index.Type == DataType.String ? index.String : null;
            switch (name)
            {
                case "kind": return DynValue.NewString(o.Row.Id);
                case "is_vehicle": return DynValue.NewBoolean(o.Vehicle);
                case "valid": return Method(o, "object.valid", "thing:valid()", (t, a, c) => DynValue.NewBoolean(a.State == ObjectRef.Life.Live));
                case "position": return Method(o, "object.position", "thing:position()", (t, a, c) => t.Position(a, c));
                case "yaw": return Method(o, "object.yaw", "thing:yaw()", (t, a, c) => t.Yaw(a, c));
                case "move": return Method(o, "object.move", "thing:move(x, y, z)", (t, a, c) => t.Move(a, c));
                case "fix": return Method(o, "object.fix", "thing:fix()", (t, a, c) => t.Fix(a, c, true));
                case "loosen": return Method(o, "object.loosen", "thing:loosen()", (t, a, c) => t.Fix(a, c, false));
                case "remove": return Method(o, "object.remove", "thing:remove()", (t, a, c) => t.Remove(a, c));
                default: throw Members.Unknown("object", index, Names);
            }
        }

        // o:name(...) passes the object first; anything else is an error.
        private static DynValue Method(ObjectRef o, string name, string example, Func<ObjectTable, ObjectRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = o.Pack;
                pack.Charge();
                if (pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, o, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                return f(pack.Scheduler.Objects, o,
                    new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => "object#" + ((ObjectRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var o = (ObjectRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) => DynValue.NewString(AsString(o)), "object.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is ObjectRef x && x == a[1].UserData?.Object as ObjectRef), "object.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
