using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>A circle or a box in the world that a scope made, and who was inside at the last look.</summary>
    internal sealed class AreaRef
    {
        public long Number;
        public PackRuntime Pack;
        public Scope Scope;
        public bool Box;
        /// <summary>A circle's middle, with Y its bottom when <see cref="HasY"/>; a box's centre.</summary>
        public double X, Y, Z;
        public double Radius, Height;
        public bool HasY;
        /// <summary>A box's full sizes, and its turn about the vertical.</summary>
        public double Sx, Sy, Sz, Cos, Sin;
        public bool Removed;
        public readonly HashSet<uint> Inside = new HashSet<uint>();
        public DynValue Handle;

        public bool Contains(double x, double y, double z)
        {
            double dx = x - X, dz = z - Z;
            if (!Box) return dx * dx + dz * dz <= Radius * Radius && (!HasY || y >= Y && y <= Y + Height);
            // Into the box's own axes: turned back by its yaw, as Unity turns.
            double lx = dx * Cos - dz * Sin, lz = dx * Sin + dz * Cos;
            return Math.Abs(lx) <= Sx / 2 && Math.Abs(y - Y) <= Sy / 2 && Math.Abs(lz) <= Sz / 2;
        }
    }

    /// <summary>
    /// The areas of every pack, looked at <see cref="Limits.LookSeconds"/> apart on the host: <c>area_entered</c> and
    /// <c>area_left</c> go to the pack that made the area. A player is inside with a position and not dead.
    /// </summary>
    internal sealed class AreaTable
    {
        private readonly Scheduler scheduler;
        private readonly List<AreaRef> areas = new List<AreaRef>();
        private double next;
        // Who the packs were told about: PlayerDiff's last look. Null until it has looked (then everyone counts).
        private HashSet<uint> announced;
        // Each look's working lists, kept so that looking allocates nothing per area.
        private readonly HashSet<uint> dead = new HashSet<uint>(), here = new HashSet<uint>();
        private readonly List<uint> gone = new List<uint>();

        public AreaTable(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        public int Count => areas.Count;

        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));

        public DynValue Circle(CallCtx c)
        {
            double x = c.ArgNumber(0), z = c.ArgNumber(1), radius = c.ArgNumber(2);
            double? y = null, height = null;
            if (!c.Args[3].IsNil())
                foreach (var pair in c.ArgTable(3).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "y") y = Number(c, key, pair.Value);
                    else if (key == "height") height = Number(c, key, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            if (height.HasValue && !y.HasValue) throw new ScriptRuntimeException(c.Name + ": height needs y");
            var why = Refused(c);
            if (why != null) return None(why);
            if (!Fits(x) || !Fits(z) || y.HasValue && !Fits(y.Value)) return None("bad position");
            double tall = height ?? Limits.DefaultAreaHeight;
            if (!Within(radius, Limits.MaxAreaRadius) || !Within(tall, Limits.MaxAreaSize)) return None("bad size");
            return Add(c, new AreaRef { X = x, Z = z, Radius = radius, HasY = y.HasValue, Y = y ?? 0, Height = tall });
        }

        public DynValue Box(CallCtx c)
        {
            double x = c.ArgNumber(0), y = c.ArgNumber(1), z = c.ArgNumber(2);
            double sx = c.ArgNumber(3), sy = c.ArgNumber(4), sz = c.ArgNumber(5);
            double yaw = 0;
            if (!c.Args[6].IsNil())
                foreach (var pair in c.ArgTable(6).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "yaw") yaw = Number(c, key, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            var why = Refused(c);
            if (why != null) return None(why);
            if (!Fits(x) || !Fits(y) || !Fits(z) || double.IsNaN(yaw) || double.IsInfinity(yaw)) return None("bad position");
            if (!Within(sx, Limits.MaxAreaSize) || !Within(sy, Limits.MaxAreaSize) || !Within(sz, Limits.MaxAreaSize)) return None("bad size");
            double turn = yaw * Math.PI / 180;
            return Add(c, new AreaRef { Box = true, X = x, Y = y, Z = z, Sx = sx, Sy = sy, Sz = sz, Cos = Math.Cos(turn), Sin = Math.Sin(turn) });
        }

        private static double Number(CallCtx c, string key, DynValue value) => value.Type == DataType.Number
            ? value.Number : throw new ScriptRuntimeException(c.Name + ": " + key + " must be a number");

        private static ScriptRuntimeException Unknown(CallCtx c, DynValue key) =>
            new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(key.ToPrintString(), Limits.TraceNameChars));

        private string Refused(CallCtx c) => !Host.IsAuthority ? "not the host" : c.Scope.Ended ? "stopped" : null;

        // Both false for NaN.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;
        private static bool Within(double v, double max) => v >= Limits.MinAreaSize && v <= max;

        private DynValue Add(CallCtx c, AreaRef area)
        {
            var pack = c.Pack;
            var scope = c.Scope;
            if (areas.Count(a => a.Pack == pack) >= Limits.MaxAreas) return None("too many");
            area.Pack = pack;
            area.Scope = scope;
            area.Number = ++pack.AreaNumber;
            area.Handle = UserData.Create(area, AreaDescriptor.Instance);
            areas.Add(area);
            if (!scope.AreaUndo)
            {
                scope.AreaUndo = true;      // one undo per scope, however many areas it makes
                scope.OnEnd(() => Drop(scope));
            }
            return area.Handle;
        }

        // The scope ended: its areas go without events.
        private void Drop(Scope scope)
        {
            foreach (var a in areas)
                if (a.Scope == scope) a.Removed = true;
            areas.RemoveAll(a => a.Scope == scope);
        }

        public void Remove(AreaRef area)
        {
            area.Removed = true;
            areas.Remove(area);
        }

        public void Clear()
        {
            foreach (var a in areas) a.Removed = true;
            areas.Clear();
            next = 0;
            announced = null;
        }

        /// <summary>PlayerDiff's look. Areas see nobody else, so area_entered never comes before player_joined.</summary>
        public void See(IEnumerable<uint> ids) => announced = new HashSet<uint>(ids);

        /// <summary>A player left the game: area_left for every area that held them. PlayerDiff calls it before player_left.</summary>
        public void Left(uint id, PlayerInfo info)
        {
            foreach (var area in areas)
            {
                if (!area.Inside.Remove(id)) continue;
                var pack = area.Pack;
                if (pack.Live && pack.Info.State == PackState.Running) Raise("area_left", area, id, info);
            }
        }

        /// <summary>Whether this player is in the area now, as the next look would judge it.</summary>
        public bool Holds(AreaRef area, PlayerInfo p) =>
            !area.Removed && p.HasPosition && area.Contains(p.X, p.Y, p.Z) && !Dead(p.Id);

        /// <summary>By where the object is now; false when it isn't valid.</summary>
        public bool Holds(AreaRef area, ObjectRef o)
        {
            var at = scheduler.Objects.At(o);
            return !area.Removed && at.HasValue && area.Contains(at.Value.X, at.Value.Y, at.Value.Z);
        }

        private bool Dead(uint id)
        {
            try { return Host.State(id, PlayerState.Dead) == true; }
            catch (Exception e)
            {
                scheduler.Once.Log(LogLevel.Warning, "areas", e.GetType().Name,
                    "reading whether a player is dead failed: " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        public void Tick()
        {
            if (areas.Count == 0 || !Host.IsAuthority) return;
            double now = Host.RealTime;
            if (now < next) return;
            next = now + Limits.LookSeconds;
            var players = Host.Players();
            dead.Clear();
            foreach (var p in players)
                if (Dead(p.Id)) dead.Add(p.Id);
            foreach (var area in areas)
            {
                var pack = area.Pack;
                if (!pack.Live || pack.Info.State != PackState.Running) continue;
                here.Clear();
                foreach (var player in players)
                {
                    var p = player;
                    if (!p.HasPosition || dead.Contains(p.Id) || announced != null && !announced.Contains(p.Id) || !area.Contains(p.X, p.Y, p.Z)) continue;
                    here.Add(p.Id);
                    if (area.Inside.Add(p.Id)) Raise("area_entered", area, p.Id, p);
                }
                gone.Clear();
                foreach (var id in area.Inside)
                    if (!here.Contains(id)) gone.Add(id);
                gone.Sort();
                foreach (var id in gone)
                {
                    area.Inside.Remove(id);
                    PlayerInfo? info = null;
                    foreach (var p in players)
                        if (p.Id == id) { info = p; break; }
                    Raise("area_left", area, id, info);        // a player who left keeps what the handle last saw
                }
            }
        }

        private void Raise(string name, AreaRef area, uint id, PlayerInfo? info) =>
            scheduler.RaiseCore(name, area.Pack, pack => new[] { area.Handle, pack.Handles.Get(id, info) }, true);
    }

    /// <summary>What Lua sees of an area: <c>contains(player or object)</c>, <c>players()</c>, <c>remove()</c> and <c>valid()</c>.</summary>
    internal sealed class AreaDescriptor : IUserDataDescriptor
    {
        public static readonly AreaDescriptor Instance = new AreaDescriptor();

        private static readonly string[] Names = { "contains", "players", "remove", "valid" };

        public string Name => "area";
        public Type Type => typeof(AreaRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var area = (AreaRef)obj;
            var name = index.Type == DataType.String ? index.String : null;
            switch (name)
            {
                case "contains": return Method(area, "area.contains", "box:contains(p)", Contains);
                case "players": return Method(area, "area.players", "box:players()", Players);
                case "remove": return Method(area, "area.remove", "box:remove()", Remove);
                case "valid": return Method(area, "area.valid", "box:valid()", (a, c) => DynValue.NewBoolean(!a.Removed));
                default: throw Members.Unknown("area", index, Names);
            }
        }

        // a:name(...) passes the area first; anything else is an error.
        private static DynValue Method(AreaRef area, string name, string example, Func<AreaRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = area.Pack;
                pack.Charge();
                if (pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, area, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                return f(area, new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        private static DynValue Contains(AreaRef area, CallCtx c)
        {
            var kind = c.Args.AsType(0, c.Name, DataType.UserData, false).UserData.Object;
            if (kind is ObjectRef) return DynValue.NewBoolean(c.Pack.Scheduler.Areas.Holds(area, c.ArgObject(0)));
            if (!(kind is PlayerRef)) throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (player or object expected)");
            var player = c.ArgPlayer(0);
            var info = player.Host.PlayerById(player.Id);
            return DynValue.NewBoolean(info.HasValue && c.Pack.Scheduler.Areas.Holds(area, info.Value));
        }

        private static DynValue Players(AreaRef area, CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var p in CoreApi.Sorted(c))
                if (c.Pack.Scheduler.Areas.Holds(area, p)) list.Append(c.Pack.Handles.Get(p.Id, p));
            return DynValue.NewTable(list);
        }

        private static DynValue Remove(AreaRef area, CallCtx c)
        {
            c.Pack.Scheduler.Areas.Remove(area);
            return DynValue.Nil;
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => "area#" + ((AreaRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var area = (AreaRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) => DynValue.NewString(AsString(area)), "area.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is AreaRef x && x == a[1].UserData?.Object as AreaRef), "area.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
