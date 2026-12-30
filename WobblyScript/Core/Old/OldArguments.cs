using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// How 1.0 and 1.1 spell the arguments of the calls that take a place or a colour. Each reads them and hands over to
    /// the part that both forms share.
    /// </summary>
    internal static class OldArguments
    {
        public static DynValue Spawn(CallCtx c)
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
                    else if (key == "done") done = Done(c, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            return c.Pack.Scheduler.Objects.Spawn(c, id, new ScriptPosition(x, y, z, yaw), fixedInPlace, done);
        }

        public static DynValue Move(ObjectTable objects, ObjectRef o, CallCtx c)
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
            return objects.Move(o, c, new ScriptPosition(x, y, z), yaw);
        }

        public static DynValue Circle(CallCtx c)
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
            return c.Pack.Scheduler.Areas.AddCircle(c, x, z, radius, y, height ?? Limits.DefaultAreaHeight);
        }

        public static DynValue Box(CallCtx c)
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
            return c.Pack.Scheduler.Areas.AddBox(c, x, y, z, sx, sy, sz, yaw);
        }

        public static DynValue Teleport(PlayerRef p, CallCtx c)
        {
            double x = c.ArgNumber(0), y = c.ArgNumber(1), z = c.ArgNumber(2);
            float? yaw = null;
            DynValue done = null;
            if (!c.Args[3].IsNil())
                foreach (var pair in c.ArgTable(3).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "yaw") yaw = (float)Number(c, key, pair.Value);
                    else if (key == "done") done = Done(c, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            return PlayerActions.TeleportTo(p, c, new ScriptPosition(x, y, z), yaw, done);
        }

        public static DynValue Respawn(PlayerRef p, CallCtx c)
        {
            double? x = null, y = null, z = null;
            float? yaw = null;
            DynValue done = null;
            if (!c.Args[0].IsNil())
                foreach (var pair in c.ArgTable(0).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "x") x = Number(c, key, pair.Value);
                    else if (key == "y") y = Number(c, key, pair.Value);
                    else if (key == "z") z = Number(c, key, pair.Value);
                    else if (key == "yaw") yaw = (float)Number(c, key, pair.Value);
                    else if (key == "done") done = Done(c, pair.Value);
                    else throw Unknown(c, pair.Key);
                }
            // A place with a part missing is out of range, and the shared part says so after the permission check.
            ScriptPosition? at = null;
            if (x.HasValue || y.HasValue || z.HasValue)
                at = new ScriptPosition(x ?? double.NaN, y ?? double.NaN, z ?? double.NaN);
            return PlayerActions.RespawnAt(p, c, at, yaw, done);
        }

        public static DynValue FreeSpots(PlayerRef p, CallCtx c)
        {
            var spots = PlayerActions.Spots(p, c, out var refusal);
            if (spots == null) return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(refusal));
            var list = new Table(c.Exec.GetScript());
            foreach (var spot in spots)
            {
                var t = new Table(c.Exec.GetScript());
                t.Set("x", DynValue.NewNumber(spot.X));
                t.Set("y", DynValue.NewNumber(spot.Y));
                t.Set("z", DynValue.NewNumber(spot.Z));
                list.Append(DynValue.NewTable(t));
            }
            return DynValue.NewTable(list);
        }

        public static DynValue Tint(PlayerRef p, CallCtx c)
        {
            Rgb? colour = null;
            if (c.Args[0].IsNil())
            {
                if (!c.Args[1].IsNil() || !c.Args[2].IsNil())       // a colour with a part missing, not "take it back"
                    throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (number expected, got nil)");
            }
            else colour = new Rgb(Part(c, 0), Part(c, 1), Part(c, 2));
            return PlayerActions.TintTo(p, c, colour);
        }

        private static float Part(CallCtx c, int i) => PlayerActions.Number(c, i, 0f, 1f);

        private static DynValue Done(CallCtx c, DynValue value) => value.Type == DataType.Function
            ? value : throw new ScriptRuntimeException(c.Name + ": done must be a function");

        private static double Number(CallCtx c, string key, DynValue value) => value.Type == DataType.Number
            ? value.Number : throw new ScriptRuntimeException(c.Name + ": " + key + " must be a number");

        private static ScriptRuntimeException Unknown(CallCtx c, DynValue key) =>
            new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(key.ToPrintString(), Limits.TraceNameChars));
    }
}
