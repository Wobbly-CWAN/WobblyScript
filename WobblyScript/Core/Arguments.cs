using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Reads the arguments of the calls that take a place, a colour or a camera, and hands over to the part that does it.
    /// </summary>
    internal static class Arguments
    {
        public static DynValue Spawn(CallCtx c)
        {
            var id = c.ArgString(0);
            bool placed = Places.Read(c, 1, out var spot, out var refusal);
            bool anchored = false, respawns = false;
            DynValue done = null;
            if (!c.Args[2].IsNil())
                foreach (var pair in c.ArgTable(2).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "anchored") anchored = Flag(c, key, pair.Value);
                    else if (key == "respawn") respawns = Flag(c, key, pair.Value);
                    else if (key == "done") done = Done(c, pair.Value);
                    else if (key == "yaw") throw Yaw(c);
                    else if (key == "fixed") throw new ScriptRuntimeException("world.spawn: fixed is called anchored since 1.2");
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(3, true);
            if (!placed)
            {
                c.Pack.Scheduler.Objects.Kind(id, out _);      // throws for a kind nobody has: the typo comes first
                return None(refusal);
            }
            return c.Pack.Scheduler.Objects.Spawn(c, id, spot.At, anchored, respawns, done);
        }

        // world.pieces(kind, places, options?)
        public static DynValue Pieces(CallCtx c)
        {
            var id = c.ArgString(0);
            if (c.Args[1].Type != DataType.Table) c.ArgTable(1);
            var places = PlaceList(c.Name + ": places", c.Args[1], out var refusal);
            ScriptColor? color = null;
            DynValue done = null;
            if (!c.Args[2].IsNil())
                foreach (var pair in c.ArgTable(2).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "color") color = PieceColor(c.Name + ": color", pair.Value);
                    else if (key == "done") done = Done(c, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(3, true);
            return c.Pack.Scheduler.Pieces.Make(c, id, places, refusal, color, done);
        }

        // world.light_column(place, options?)
        public static DynValue LightColumn(CallCtx c)
        {
            Places.Read(c, 0, out var spot, out var refusal);
            var look = ColumnLook.Green;
            if (!c.Args[1].IsNil())
                foreach (var pair in c.ArgTable(1).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "look") look = Look(c.Name + ": look", pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(2, true);
            return c.Pack.Scheduler.Columns.Make(c, spot.At, refusal, look);
        }

        // light_column:set_look(look or nil, player?)
        internal static DynValue SetColumnLook(LightColumnRef column, CallCtx c)
        {
            ColumnLook? look = c.Args[0].IsNil() ? (ColumnLook?)null : Look(c.Name, c.Args[0]);
            var player = c.Args[1].IsNil() ? null : c.ArgPlayer(1);
            if (look == null && player == null)
                throw new ScriptRuntimeException(c.Name + ": nil needs a player, who then sees what everybody sees");
            return c.Pack.Scheduler.Columns.SetLook(column, look, player);
        }

        // light_column:ding(player)
        internal static DynValue DingColumn(LightColumnRef column, CallCtx c) =>
            c.Pack.Scheduler.Columns.Ding(column, c.ArgPlayer(0));

        private const string Looks = "\"green\", \"yellow\", \"red\", \"finish\" or \"hidden\"";

        private static ColumnLook Look(string what, DynValue v)
        {
            switch (v.Type == DataType.String ? v.String : null)
            {
                case "green": return ColumnLook.Green;
                case "yellow": return ColumnLook.Yellow;
                case "red": return ColumnLook.Red;
                case "finish": return ColumnLook.Finish;
                case "hidden": return ColumnLook.Hidden;
                default:
                    throw new ScriptRuntimeException(what + " is " + Looks + ", not " + (v.Type == DataType.String
                        ? "\"" + Texts.Cut(v.String, Limits.TraceNameChars) + "\"" : ColorDescriptor.What(v)));
            }
        }

        internal static ScriptColor PieceColor(string what, DynValue v) => v.UserData?.Object is ColorRef color
            ? color.Color
            : throw new ScriptRuntimeException(what + " takes a color like color.red, not " + ColorDescriptor.What(v));

        /// <summary>
        /// A list of places: positions, or tables with <c>place</c> and <c>roll</c>. Equal places once. Anything else is a
        /// script error; a place out of range is the refusal. Stops reading once there are more than can ever stand.
        /// </summary>
        internal static List<PieceAt> PlaceList(string what, DynValue value, out string refusal)
        {
            refusal = null;
            if (value.Type != DataType.Table)
                throw new ScriptRuntimeException(what + " must be a list, got " + ColorDescriptor.What(value));
            var table = value.Table;
            int length = table.Length, entries = 0;
            foreach (var pair in table.Pairs)
                if (!pair.Value.IsNil()) entries++;
            // With a gap Length may reach past it, and the gap is then an entry that is wrong.
            if (entries > length) throw new ScriptRuntimeException(what + " must be a list");
            var places = new List<PieceAt>();
            var seen = new HashSet<(long, long, long, long, long)>();
            for (int i = 1; i <= length && places.Count <= Limits.MaxPieces; i++)
            {
                var at = Place(what + "[" + i + "]", table.Get(i));
                if (!at.InRange) refusal = Reasons.OutOfRange;
                else if (seen.Add(at.Spot)) places.Add(at);
            }
            return places;
        }

        private static PieceAt Place(string what, DynValue v)
        {
            var roll = DynValue.Nil;
            if (v.Type == DataType.Table)
            {
                var entry = v.Table;
                foreach (var pair in entry.Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key != "place" && key != "roll" && !pair.Value.IsNil())
                        throw new ScriptRuntimeException(what + ": unknown key " +
                            Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
                }
                v = entry.Get("place");
                roll = entry.Get("roll");
            }
            if (!(v.UserData?.Object is PositionRef position))
                throw new ScriptRuntimeException(what + ": " + (
                    v.UserData?.Object is PlayerRef ? "a position, not a player: use player.position" :
                    v.UserData?.Object is ObjectRef ? "a position, not an object: use object.position" :
                    "a position, got " + ColorDescriptor.What(v)));
            if (!roll.IsNil() && roll.Type != DataType.Number) throw new ScriptRuntimeException(what + ": roll must be a number");
            var at = position.At;
            return new PieceAt
            {
                X = at.X, Y = at.Y, Z = at.Z, Yaw = position.Faces ? at.Yaw : 0, Roll = roll.IsNil() ? 0 : roll.Number,
                Faces = position.Faces,
            };
        }

        private static bool Flag(CallCtx c, string key, DynValue value) =>
            value.Type == DataType.Boolean ? value.Boolean : throw new ScriptRuntimeException(c.Name + ": " + key + " must be true or false");

        public static DynValue Move(ObjectTable objects, ObjectRef o, CallCtx c)
        {
            bool placed = Places.Read(c, 0, out var spot, out var refusal);
            c.NoMore(1, true);
            return placed ? objects.Move(o, c, spot.At, spot.Yaw) : No(refusal);
        }

        public static DynValue Circle(CallCtx c)
        {
            bool placed = Places.Read(c, 0, out var spot, out var refusal);
            var at = spot.At;
            double radius = c.ArgNumber(1);
            double? height = null;
            if (!c.Args[2].IsNil())
                foreach (var pair in c.ArgTable(2).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "height") height = Number(c, key, pair.Value);
                    else if (key == "y") throw new ScriptRuntimeException("areas.circle: y is part of the position");
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(3, true);
            Size(c, "radius", radius, Limits.MaxAreaRadius);
            if (height.HasValue) Size(c, "height", height.Value, Limits.MaxAreaSize);
            if (!placed) return None(refusal);
            return c.Pack.Scheduler.Areas.AddCircle(c, at.X, at.Z, radius, height.HasValue ? at.Y : (double?)null,
                height ?? Limits.DefaultAreaHeight);
        }

        public static DynValue Box(CallCtx c)
        {
            bool placed = Places.Read(c, 0, out var spot, out var refusal);
            var at = spot.At;
            double width = c.ArgNumber(1), height = c.ArgNumber(2), depth = c.ArgNumber(3);
            c.NoMore(4, true);
            Size(c, "width", width, Limits.MaxAreaSize);
            Size(c, "height", height, Limits.MaxAreaSize);
            Size(c, "depth", depth, Limits.MaxAreaSize);
            if (!placed) return None(refusal);
            // The position is the middle of the floor.
            return c.Pack.Scheduler.Areas.AddBox(c, at.X, at.Y + height / 2, at.Z, width, height, depth, at.Yaw, at.Y);
        }

        public static DynValue Teleport(PlayerRef p, CallCtx c)
        {
            bool placed = Places.Read(c, 0, out var spot, out var refusal);
            DynValue done = null;
            if (!c.Args[1].IsNil())
                foreach (var pair in c.ArgTable(1).Pairs)
                {
                    if (pair.Key.Type == DataType.String && pair.Key.String == "done") done = Done(c, pair.Value);
                    else if (pair.Key.Type == DataType.String && pair.Key.String == "yaw") throw Yaw(c);
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(2, true);
            if (!placed) return No(refusal);
            var why = PlayerActions.Move(p, c, spot.At, spot.Yaw, done);
            return why == null ? DynValue.True : No(why);
        }

        public static DynValue Anchor(PlayerRef p, CallCtx c)
        {
            Spot? spot = null;
            string refusal = null;
            if (!c.Args[0].IsNil() && Places.Read(c, 0, out var read, out refusal)) spot = read;
            c.NoMore(1, true);
            if (refusal != null) return No(refusal);
            return PlayerActions.Anchor(p, c, spot?.At, spot?.Yaw);
        }

        // set_camera("fixed", from, at) and set_camera("player", other?).
        public static DynValue SetCamera(PlayerRef p, CallCtx c)
        {
            var mode = c.ArgString(0);
            if (mode == "player")
            {
                var v = c.Args[1];
                var other = v.UserData?.Object as PlayerRef;
                if (other == null && !v.IsNil())
                    throw new ScriptRuntimeException("bad argument #2 to '" + c.Name + "' (a player)");
                c.NoMore(2, true);
                return PlayerActions.Camera(p, c, other == null ? (View?)null : new View { Other = other.Id }, null);
            }
            if (mode != "fixed") throw new ScriptRuntimeException(c.Name + ": the mode is \"fixed\" or \"player\"");
            if (c.Args.Count < 3) throw new ScriptRuntimeException(c.Name + ": \"fixed\" needs from and at");
            c.NoMore(3, true);
            var from = Point(c, 1, "from", out var refusal);
            var at = Point(c, 2, "at", out var atRefusal);
            refusal = refusal ?? atRefusal;
            var view = new View();
            if (refusal == null)
            {
                double x = at.X - from.X, y = at.Y - from.Y, z = at.Z - from.Z;
                if (Math.Sqrt(x * x + y * y + z * z) < Limits.MinCameraLookMeters)
                    throw new ScriptRuntimeException(string.Format(CultureInfo.InvariantCulture,
                        "{0}: from and at are closer than {1} m", c.Name, Limits.MinCameraLookMeters));
                view.From = new Vec3 { X = (float)from.X, Y = (float)from.Y, Z = (float)from.Z };
                view.At = new Vec3 { X = (float)at.X, Y = (float)at.Y, Z = (float)at.Z };
            }
            return PlayerActions.Camera(p, c, view, refusal);
        }

        // A position or a thing that a camera takes.
        private static ScriptPosition Point(CallCtx c, int i, string where, out string refusal)
        {
            if (c.Args[i].IsNil()) CoreApi.LogRefusal(c, Reasons.NoPosition);
            var spot = c.Args[i].IsNil() ? null : Places.Spot(c, c.Args[i], where);
            refusal = !spot.HasValue ? Reasons.NoPosition : spot.Value.At.InRange ? null : Reasons.OutOfRange;
            return spot?.At ?? default;
        }

        // drive(kind, place?, options?)
        public static DynValue Drive(PlayerRef p, CallCtx c)
        {
            var kind = c.ArgString(0);
            Spot? place = null;
            string refusal = null;
            if (!c.Args[1].IsNil())
            {
                place = Places.Spot(c, c.Args[1], "place");
                if (!place.HasValue) refusal = Reasons.NoPosition;
            }
            DynValue done = null;
            bool keep = false;
            if (!c.Args[2].IsNil())
                foreach (var pair in c.ArgTable(2).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "done") done = Done(c, pair.Value);
                    else if (key == "keep_speed") keep = Flag(c, key, pair.Value);
                    else if (key == "yaw") throw Yaw(c);
                    else throw Unknown(c, pair.Key);
                }
            c.NoMore(3, true);
            return c.Pack.Scheduler.Drives.Drive(p, c, kind, place, refusal, done, keep);
        }

        // respawn(position?, options?). A position is never a table, so a table in first place is the options.
        public static DynValue Respawn(PlayerRef p, CallCtx c)
        {
            Spot? spot = null;
            string refusal = null;
            int options = 1;
            if (c.Args[0].Type == DataType.Table)
            {
                if (!c.Args[1].IsNil())
                    throw new ScriptRuntimeException("bad argument #2 to '" + c.Name + "' (nothing goes after the options)");
                options = 0;
            }
            else if (!c.Args[0].IsNil() && Places.Read(c, 0, out var read, out refusal)) spot = read;
            DynValue done = null;
            if (!c.Args[options].IsNil())
            {
                var given = c.ArgTable(options);
                // First, whatever order the table has: 1.1's form with a yaw needs one hint, not two.
                if (!given.Get("x").IsNil() || !given.Get("y").IsNil() || !given.Get("z").IsNil())
                    throw new ScriptRuntimeException("player:respawn: use player:respawn(position.new(x, y, z" +
                        (given.Get("yaw").IsNil() ? "" : ", yaw") + "))");
                foreach (var pair in given.Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "done") done = Done(c, pair.Value);
                    else if (key == "yaw") throw Yaw(c);
                    else throw Unknown(c, pair.Key);
                }
            }
            c.NoMore(options + 1, true);
            if (refusal != null) return No(refusal);
            return PlayerActions.RespawnAt(p, c, spot?.At, spot?.Yaw, done);
        }

        public static DynValue FreeSpots(PlayerRef p, CallCtx c)
        {
            var spots = PlayerActions.Spots(p, c, out var refusal);
            if (spots == null) return None(refusal);
            var list = new Table(c.Exec.GetScript());
            foreach (var spot in spots) list.Append(PositionRef.Make(c.Pack, new ScriptPosition(spot.X, spot.Y, spot.Z), faces: false));
            return DynValue.NewTable(list);
        }

        // player:tint(color or nil)
        public static DynValue Tint(PlayerRef p, CallCtx c)
        {
            var v = c.Args[0];
            Rgb? colour = null;
            if (v.UserData?.Object is ColorRef color)
                colour = new Rgb(color.Color.R / 255f, color.Color.G / 255f, color.Color.B / 255f);
            else if (v.Type == DataType.Number)
                throw new ScriptRuntimeException("use player:tint(color.rgb(" + Numbers(c.Args) + "))");
            else if (!v.IsNil())
                throw new ScriptRuntimeException("player:tint takes a color like color.red, not " + ColorDescriptor.What(v));
            c.NoMore(1);
            return PlayerActions.TintTo(p, c, colour);
        }

        // 1.1's three numbers, put into the new call when they are a colour.
        private static string Numbers(CallbackArguments a)
        {
            if (a.Count != 3) return "r, g, b";
            var parts = new string[3];
            for (int i = 0; i < 3; i++)
            {
                if (a[i].Type != DataType.Number || !(a[i].Number >= 0 && a[i].Number <= 1)) return "r, g, b";
                parts[i] = a[i].Number.ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(", ", parts);
        }

        internal static ScriptRuntimeException Yaw(CallCtx c) => new ScriptRuntimeException(c.Name +
            ": yaw is part of the position, use spot:facing(90) for a position called spot, or position.new(x, y, z, 90)");

        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));
        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        // Both comparisons fail for NaN.
        private static void Size(CallCtx c, string what, double value, double max)
        {
            if (value >= Limits.MinAreaSize && value <= max) return;
            throw new ScriptRuntimeException(string.Format(CultureInfo.InvariantCulture, "{0}: {1} is {2} to {3}, got {4}",
                c.Name, what, Limits.MinAreaSize, max, value));
        }

        private static DynValue Done(CallCtx c, DynValue value)
        {
            var fn = c.Pack.LuaFunction(value);
            return fn.Type == DataType.Function ? fn : throw new ScriptRuntimeException(c.Name + ": done must be a function");
        }

        private static double Number(CallCtx c, string key, DynValue value) => value.Type == DataType.Number
            ? value.Number : throw new ScriptRuntimeException(c.Name + ": " + key + " must be a number");

        private static ScriptRuntimeException Unknown(CallCtx c, DynValue key) =>
            new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(key.ToPrintString(), Limits.TraceNameChars));
    }
}
