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
        /// <summary>Until its first look: what crossed the place before doesn't count.</summary>
        public bool New = true;
        public readonly HashSet<uint> Inside = new HashSet<uint>();
        public DynValue Handle;
        /// <summary>The spawned things that were inside at the last look; null while nobody listens for them.</summary>
        public HashSet<ObjectRef> Things;

        public bool Contains(double x, double y, double z)
        {
            double dx = x - X, dz = z - Z;
            if (!Box) return dx * dx + dz * dz <= Radius * Radius && (!HasY || y >= Y && y <= Y + Height);
            // Into the box's own axes: turned back by its yaw, as Unity turns.
            double lx = dx * Cos - dz * Sin, lz = dx * Sin + dz * Cos;
            return Math.Abs(lx) <= Sx / 2 && Math.Abs(y - Y) <= Sy / 2 && Math.Abs(lz) <= Sz / 2;
        }

        /// <summary>Whether the straight line from one place to the other touches the area.</summary>
        public bool Crosses(double ax, double ay, double az, double bx, double by, double bz)
        {
            double dx = ax - X, dz = az - Z, ex = bx - ax, ez = bz - az, from = 0, to = 1;
            if (Box)
                // In the box's own axes, as in Contains.
                return Clip(dx * Cos - dz * Sin, ex * Cos - ez * Sin, -Sx / 2, Sx / 2, ref from, ref to)
                    && Clip(ay - Y, by - ay, -Sy / 2, Sy / 2, ref from, ref to)
                    && Clip(dx * Sin + dz * Cos, ex * Sin + ez * Cos, -Sz / 2, Sz / 2, ref from, ref to);
            // |start + t * step - middle|^2 <= radius^2 across the ground.
            double a = ex * ex + ez * ez, b = 2 * (dx * ex + dz * ez), c = dx * dx + dz * dz - Radius * Radius;
            if (a == 0)
            {
                if (c > 0) return false;        // straight up or down, beside it
            }
            else
            {
                double under = b * b - 4 * a * c;
                if (under < 0) return false;
                from = Math.Max(from, (-b - Math.Sqrt(under)) / (2 * a));
                to = Math.Min(to, (-b + Math.Sqrt(under)) / (2 * a));
                if (from > to) return false;
            }
            return !HasY || Clip(ay, by - ay, Y, Y + Height, ref from, ref to);
        }

        // Narrows from..to to where start + t * step lies between min and max; false when nothing is left.
        private static bool Clip(double start, double step, double min, double max, ref double from, ref double to)
        {
            if (step == 0) return start >= min && start <= max;
            double one = (min - start) / step, other = (max - start) / step;
            from = Math.Max(from, Math.Min(one, other));
            to = Math.Min(to, Math.Max(one, other));
            return from <= to;
        }
    }

    /// <summary>
    /// The areas of every pack, looked at <see cref="Limits.LookSeconds"/> apart on the host: <c>area_entered</c> and
    /// <c>area_left</c> go to the pack that made the area. A player is inside with a position and not dead.
    /// <c>area_object_entered</c> and <c>area_object_left</c> are for the props that pack spawned.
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
        private readonly HashSet<PackRuntime> listening = new HashSet<PackRuntime>();
        private const string ObjectEntered = "area_object_entered", ObjectLeft = "area_object_left";
        // Where everyone alive with a position was at the last look and at this one, for the path between the two.
        private Dictionary<uint, Last> last = new Dictionary<uint, Last>(), seen = new Dictionary<uint, Last>();

        private struct Last
        {
            public double X, Y, Z;
            public int? Body;
            public bool? Seated;
        }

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
            last.Clear();
            next = 0;
            announced = null;
        }

        /// <summary>The player was moved, not on their own way: no path from where they were.</summary>
        internal void Moved(uint id) => last.Remove(id);

        /// <summary>PlayerDiff's look. Areas see nobody else, so area_entered never comes before player_joined.</summary>
        public void See(IEnumerable<uint> ids) => announced = new HashSet<uint>(ids);

        /// <summary>A player left the game: area_left for every area that held them. PlayerDiff calls it before player_left.</summary>
        public void Left(uint id, PlayerInfo info)
        {
            Moved(id);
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
                Failed("whether a player is dead", e);
                return false;
            }
        }

        // What this look remembers of a player; a read that fails leaves them without a path, and so does a move under way:
        // the game gets them there some frames after it is asked, and answers later still.
        private void Remember(PlayerInfo p)
        {
            if (scheduler.Moves.Moving(p.Id)) return;
            try
            {
                seen[p.Id] = new Last { X = p.X, Y = p.Y, Z = p.Z, Body = Host.BodyId(p.Id), Seated = Host.State(p.Id, PlayerState.Seated) };
            }
            catch (Exception e) { Failed("a player's body", e); }
        }

        private void Failed(string what, Exception e) =>
            scheduler.Once.Log(LogLevel.Warning, "areas", e.GetType().Name, "reading " + what + " failed: " + e.GetType().Name + ": " + e.Message);

        // Whether they went through the area since the last look, on the same body, sitting or not as before, and no further
        // than somebody gets by themselves.
        private bool Passed(AreaRef area, uint id)
        {
            if (!last.TryGetValue(id, out var a) || !seen.TryGetValue(id, out var b) || a.Body != b.Body || a.Seated != b.Seated) return false;
            return Step(b.X - a.X, b.Y - a.Y, b.Z - a.Z) && area.Crosses(a.X, a.Y, a.Z, b.X, b.Y, b.Z);
        }

        // Short enough to have been made on its own way.
        private static bool Step(double x, double y, double z) => x * x + y * y + z * z <= Limits.MaxPathMeters * Limits.MaxPathMeters;

        private static bool Passed(AreaRef area, ObjectRef o)
        {
            if (!o.Was.HasValue) return false;
            Vec3 a = o.Was.Value, b = o.Now.Value;
            return Step(b.X - a.X, b.Y - a.Y, b.Z - a.Z) && area.Crosses(a.X, a.Y, a.Z, b.X, b.Y, b.Z);
        }

        private static bool Runs(PackRuntime pack) => pack.Live && pack.Info.State == PackState.Running;

        private static bool Counts(ObjectRef o) => o.State == ObjectRef.Life.Live && !o.Vehicle && o.Now.HasValue;

        private static bool Gone(ObjectRef o) => o.State == ObjectRef.Life.Gone;

        private static bool ListensForObjects(AreaRef a) =>
            a.Pack.Listeners.Any(new EventKey(ObjectEntered, a)) || a.Pack.Listeners.Any(new EventKey(ObjectLeft, a));

        /// <summary>ObjectTable's look, right after it read where everything is.</summary>
        internal void LookAtObjects(List<ObjectRef> things, double now)
        {
            if (areas.Count == 0 || !Host.IsAuthority) return;
            listening.Clear();
            foreach (var a in areas)
                if (!Runs(a.Pack)) continue;
                else if (ListensForObjects(a)) listening.Add(a.Pack);
                else a.Things = null;
            if (listening.Count == 0) return;
            foreach (var o in things)
                if (Counts(o) && listening.Contains(o.Pack)) ReadHolder(o, now);
            foreach (var a in areas)
            {
                if (!Runs(a.Pack) || !ListensForObjects(a)) continue;
                bool first = a.Things == null;
                if (first) a.Things = new HashSet<ObjectRef>();
                else a.Things.RemoveWhere(Gone);        // no event: object.gone tells
                foreach (var o in things)
                {
                    if (o.Pack != a.Pack || !Counts(o)) continue;
                    var p = o.Now.Value;
                    bool inside = a.Contains(p.X, p.Y, p.Z);
                    if (a.Things.Contains(o))
                    {
                        if (inside) continue;
                        a.Things.Remove(o);
                        RaiseLeft(a, o);
                    }
                    else if (o.Held) continue;
                    else if (inside)
                    {
                        a.Things.Add(o);
                        if (!first || !o.Was.HasValue) RaiseEntered(a, o, now);
                    }
                    else if (!first && Passed(a, o))
                    {
                        RaiseEntered(a, o, now);
                        RaiseLeft(a, o);
                    }
                }
            }
        }

        private void ReadHolder(ObjectRef o, double now)
        {
            try
            {
                o.Held = Host.ObjectHeld(o.Key, out var by);
                if (!o.Held) return;
                o.Holder = by;
                o.HeldAt = now;
            }
            catch (Exception e)
            {
                o.Held = false;
                Failed("who holds a thing", e);
            }
        }

        // The player who brought it, or nil.
        private DynValue By(PackRuntime pack, ObjectRef o, double now)
        {
            if (!o.Holder.HasValue || now - o.HeldAt > Limits.HeldSeconds) return DynValue.Nil;
            var info = Host.PlayerById(o.Holder.Value);
            return info.HasValue ? pack.Handles.Get(o.Holder.Value, info) : DynValue.Nil;
        }

        private void RaiseEntered(AreaRef area, ObjectRef o, double now) =>
            scheduler.RaiseCore(ObjectEntered, area, null, area.Pack, pack => new[] { o.Handle, By(pack, o, now) }, null, true);

        private void RaiseLeft(AreaRef area, ObjectRef o) =>
            scheduler.RaiseCore(ObjectLeft, area, null, area.Pack, pack => new[] { o.Handle }, null, true);

        public void Tick()
        {
            if (areas.Count == 0 || !Host.IsAuthority) return;
            double now = Host.RealTime;
            if (now < next) return;
            next = now + Limits.LookSeconds;
            var players = Host.Players();
            dead.Clear();
            seen.Clear();
            foreach (var p in players)
                if (Dead(p.Id)) dead.Add(p.Id);
                else if (p.HasPosition) Remember(p);
            foreach (var area in areas)
            {
                var pack = area.Pack;
                if (!pack.Live || pack.Info.State != PackState.Running) continue;
                here.Clear();
                foreach (var player in players)
                {
                    var p = player;
                    if (!p.HasPosition || dead.Contains(p.Id) || announced != null && !announced.Contains(p.Id)) continue;
                    if (area.Contains(p.X, p.Y, p.Z))
                    {
                        here.Add(p.Id);
                        if (area.Inside.Add(p.Id)) Raise("area_entered", area, p.Id, p);
                    }
                    else if (!pack.Old && !area.New && !area.Inside.Contains(p.Id) && Passed(area, p.Id))
                    {
                        Raise("area_entered", area, p.Id, p);
                        Raise("area_left", area, p.Id, p);
                    }
                }
                area.New = false;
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
            var before = last;
            last = seen;
            seen = before;
        }

        private void Raise(string name, AreaRef area, uint id, PlayerInfo? info) =>
            scheduler.RaiseCore(name, area, id, area.Pack, pack => new[] { pack.Handles.Get(id, info) },
                pack => new[] { area.Handle, pack.Handles.Get(id, info) }, true);
    }
}
