using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>Ends a module's function when a position it asked for is missing or out of range.</summary>
    internal sealed class NoPosition : ScriptRuntimeException
    {
        public NoPosition(string call, string reason) : base(call + ": " + reason) { }
    }

    /// <summary>
    /// What a position's userdata holds. No Equals: two equal positions are two table keys, though <c>==</c> says yes.
    /// </summary>
    internal sealed class PositionRef
    {
        public readonly PackRuntime Pack;
        public readonly ScriptPosition At;
        /// <summary>"player" or "object" when it was read from one's <c>position</c>, <see cref="Body"/>, else null.</summary>
        public readonly string Source;
        /// <summary>False for a place without a direction: <see cref="ScriptPosition.Yaw"/> is then 0 and turns nobody.</summary>
        public readonly bool Faces;

        public const string Body = "player.body_position";

        private PositionRef(PackRuntime pack, ScriptPosition at, string source, bool faces)
        {
            Pack = pack;
            At = at;
            Source = source;
            Faces = faces;
        }

        public static DynValue Make(PackRuntime pack, ScriptPosition at, string source = null, bool faces = true) =>
            UserData.Create(new PositionRef(pack, at, source, faces), PositionDescriptor.Instance);
    }

    /// <summary><c>x y z yaw</c>, <c>:offset</c>, <c>:forward</c>, <c>:right</c>, <c>:facing</c>, <c>:distance_to</c>, <c>==</c> by value; strict and read-only.</summary>
    internal sealed class PositionDescriptor : IUserDataDescriptor
    {
        public static readonly PositionDescriptor Instance = new PositionDescriptor();

        internal static readonly string[] Names = { "distance_to", "facing", "forward", "offset", "right", "x", "y", "yaw", "z" };

        public string Name => "position";
        public Type Type => typeof(PositionRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var p = (PositionRef)obj;
            p.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "x": return DynValue.NewNumber(p.At.X);
                case "y": return DynValue.NewNumber(p.At.Y);
                case "z": return DynValue.NewNumber(p.At.Z);
                case "yaw": return p.Faces ? DynValue.NewNumber(p.At.Yaw) : DynValue.Nil;
                case "offset":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        Members.Colon(a, p, "pos:offset(x, y, z)");
                        var args = new CallbackArguments(a.GetArray(1), false);
                        double x = Number(args, 0, "position.offset"), y = Number(args, 1, "position.offset"),
                            z = Number(args, 2, "position.offset");
                        new CallCtx { Args = args, Name = "position.offset" }.NoMore(3);
                        return PositionRef.Make(p.Pack, new ScriptPosition(p.At.X + x, p.At.Y + y, p.At.Z + z, p.At.Yaw), faces: p.Faces);
                    }, "position.offset");
                case "facing":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        Members.Colon(a, p, "pos:facing(yaw)");
                        var args = new CallbackArguments(a.GetArray(1), false);
                        double yaw = Number(args, 0, "position.facing");
                        new CallCtx { Args = args, Name = "position.facing" }.NoMore(1);
                        return PositionRef.Make(p.Pack, new ScriptPosition(p.At.X, p.At.Y, p.At.Z, yaw));
                    }, "position.facing");
                case "forward": return Step(p, "forward", 0);
                case "right": return Step(p, "right", 90);       // a quarter turn clockwise, seen from above
                case "distance_to":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        Members.Colon(a, p, "pos:distance_to(target)");
                        new CallCtx { Args = new CallbackArguments(a.GetArray(1), false), Name = "position.distance_to" }.NoMore(1);
                        return DynValue.NewNumber(Distance.Between(p.At, a[1], "distance_to"));
                    }, "position.distance_to");
                default: throw Members.Unknown("position", index, Names);
            }
        }

        // The position that many metres further, turned so far from the way this one faces.
        private static DynValue Step(PositionRef p, string name, double turned)
        {
            var call = "position." + name;
            return DynValue.NewCallback((c, a) =>
            {
                p.Pack.Charge();
                Members.Colon(a, p, "pos:" + name + "(metres)");
                var args = new CallbackArguments(a.GetArray(1), false);
                if (!p.Faces)
                    throw new ScriptRuntimeException("position:" + name + ": this position has no direction; use :facing(degrees) first");
                if (args[0].Type != DataType.Number)
                    throw new ScriptRuntimeException("position:" + name + ": a number of metres, got " + args[0].Type.ToLuaTypeString());
                double metres = args[0].Number, turn = (p.At.Yaw + turned) * Math.PI / 180;
                new CallCtx { Args = args, Name = call }.NoMore(1);
                return PositionRef.Make(p.Pack, new ScriptPosition(
                    p.At.X + metres * Math.Sin(turn), p.At.Y, p.At.Z + metres * Math.Cos(turn), p.At.Yaw));
            }, call);
        }

        private static double Number(CallbackArguments a, int i, string name) =>
            a.AsType(i, name, DataType.Number, false).Number;

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) =>
            throw new ScriptRuntimeException(
                "a position can't be changed, use pos:offset(x, y, z) or position.new(x, y, z, yaw)");

        public string AsString(object obj) => ((PositionRef)obj).At.ToString();

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var p = (PositionRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    return DynValue.NewString(p.At.ToString());
                }, "position.__tostring");
            if (metaname == "__call")
                // p:position() of 1.1 finds the value and calls it.
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    throw new ScriptRuntimeException(p.Source == null ? "a position can't be called"
                        : p.Source == PositionRef.Body ? PositionRef.Body + " is a field, no brackets"
                        : p.Source + ".position is a field since 1.2, no brackets");
                }, "position.__call");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is PositionRef x && a[1].UserData?.Object is PositionRef y
                        && x.Faces == y.Faces && x.At.Equals(y.At));
                }, "position.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary>The library <c>position</c>.</summary>
    internal static class PositionLibrary
    {
        public static ModuleDef Make()
        {
            var def = new ModuleDef { Name = "position", Major = 1, Owner = ModuleRegistry.CoreOwner };
            // Any number is taken here; a place that is no place is refused where it is used.
            def.Functions["new"] = new ModuleFn(c => PositionRef.Make(c.Pack, new ScriptPosition(
                c.ArgNumber(0), c.ArgNumber(1), c.ArgNumber(2), c.Args[3].IsNil() ? 0 : c.ArgNumber(3)),
                faces: !c.Args[3].IsNil()), true, 4);
            return def;
        }
    }
}
