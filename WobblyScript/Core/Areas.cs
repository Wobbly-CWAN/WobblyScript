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

        /// <summary>The calls as 1.1 spells them. The gates call these two.</summary>
        public DynValue Circle(CallCtx c) => OldArguments.Circle(c);
        public DynValue Box(CallCtx c) => OldArguments.Box(c);

        internal DynValue AddCircle(CallCtx c, double x, double z, double radius, double? y, double height)
        {
            var why = Refused(c);
            if (why != null) return None(why);
            if (!Fits(x) || !Fits(z) || y.HasValue && !Fits(y.Value)) return None(Words.For(c.Pack, Refusal.BadPosition));
            if (!Within(radius, Limits.MaxAreaRadius) || !Within(height, Limits.MaxAreaSize)) return None("bad size");
            return Add(c, new AreaRef { X = x, Z = z, Radius = radius, HasY = y.HasValue, Y = y ?? 0, Height = height });
        }

        internal DynValue AddBox(CallCtx c, double x, double y, double z, double sx, double sy, double sz, double yaw, double? floor = null)
        {
            var why = Refused(c);
            if (why != null) return None(why);
            // A 1.2 box is placed by its floor: half a tall one's height may be beyond the world, the place isn't.
            if (!Fits(x) || !Fits(floor ?? y) || !Fits(z) || double.IsNaN(yaw) || double.IsInfinity(yaw)) return None(Words.For(c.Pack, Refusal.BadPosition));
            if (!Within(sx, Limits.MaxAreaSize) || !Within(sy, Limits.MaxAreaSize) || !Within(sz, Limits.MaxAreaSize)) return None("bad size");
            double turn = yaw * Math.PI / 180;
            return Add(c, new AreaRef { Box = true, X = x, Y = y, Z = z, Sx = sx, Sy = sy, Sz = sz, Cos = Math.Cos(turn), Sin = Math.Sin(turn) });
        }

        private string Refused(CallCtx c) => !Host.IsAuthority ? Reasons.NotHost : c.Scope.Ended ? Words.For(c.Pack, Refusal.Stopped) : null;

        // Both false for NaN.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;
        private static bool Within(double v, double max) => v >= Limits.MinAreaSize && v <= max;

        private DynValue Add(CallCtx c, AreaRef area)
        {
            var pack = c.Pack;
            var scope = c.Scope;
            if (areas.Count(a => a.Pack == pack) >= Limits.MaxAreas) return None(Words.For(c.Pack, Refusal.TooMany));
            area.Pack = pack;
            area.Scope = scope;
            area.Number = ++pack.AreaNumber;
            IUserDataDescriptor descriptor = AreaDescriptor.Instance;
            if (pack.Old) descriptor = OldAreaDescriptor.Instance;
            area.Handle = UserData.Create(area, descriptor);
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
            {
                if (a.Scope != scope) continue;
                a.Removed = true;
                a.Pack.Listeners.EndTarget(a);
            }
            areas.RemoveAll(a => a.Scope == scope);
        }

        public void Remove(AreaRef area)
        {
            area.Removed = true;
            areas.Remove(area);
            area.Pack.Listeners.EndTarget(area);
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
            scheduler.RaiseCore(name, area, id, area.Pack, pack => new[] { pack.Handles.Get(id, info) },
                pack => new[] { area.Handle, pack.Handles.Get(id, info) }, true);
    }
}
