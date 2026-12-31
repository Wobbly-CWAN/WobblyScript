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
        /// <summary>"player" or "object" when it was read from one, else null.</summary>
        public readonly string Source;

        private PositionRef(PackRuntime pack, ScriptPosition at, string source)
        {
            Pack = pack;
            At = at;
            Source = source;
        }

        public static DynValue Make(PackRuntime pack, ScriptPosition at, string source = null) =>
            UserData.Create(new PositionRef(pack, at, source), PositionDescriptor.Instance);
    }

    /// <summary><c>x y z yaw</c>, <c>:offset</c>, <c>:facing</c>, <c>:distance_to</c>, <c>==</c> by value; strict and read-only.</summary>
    internal sealed class PositionDescriptor : IUserDataDescriptor
    {
        public static readonly PositionDescriptor Instance = new PositionDescriptor();

        internal static readonly string[] Names = { "distance_to", "facing", "offset", "x", "y", "yaw", "z" };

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
                case "yaw": return DynValue.NewNumber(p.At.Yaw);
                case "offset":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        Members.Colon(a, p, "pos:offset(x, y, z)");
                        var args = new CallbackArguments(a.GetArray(1), false);
                        double x = Number(args, 0, "position.offset"), y = Number(args, 1, "position.offset"),
                            z = Number(args, 2, "position.offset");
                        new CallCtx { Args = args, Name = "position.offset" }.NoMore(3);
                        return Make(p.Pack, new ScriptPosition(p.At.X + x, p.At.Y + y, p.At.Z + z, p.At.Yaw));
                    }, "position.offset");
                case "facing":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        Members.Colon(a, p, "pos:facing(yaw)");
                        var args = new CallbackArguments(a.GetArray(1), false);
                        double yaw = Number(args, 0, "position.facing");
                        new CallCtx { Args = args, Name = "position.facing" }.NoMore(1);
                        return Make(p.Pack, new ScriptPosition(p.At.X, p.At.Y, p.At.Z, yaw));
                    }, "position.facing");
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

        private static double Number(CallbackArguments a, int i, string name) =>
            a.AsType(i, name, DataType.Number, false).Number;

        private static DynValue Make(PackRuntime pack, ScriptPosition at) => PositionRef.Make(pack, at);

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
                        : p.Source + ".position is a field since 1.2, no brackets");
                }, "position.__call");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is PositionRef x && a[1].UserData?.Object is PositionRef y
                        && x.At.Equals(y.At));
                }, "position.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary>The library <c>position</c> of a pack of 1.2.</summary>
    internal static class PositionLibrary
    {
        public static ModuleDef Make()
        {
            var def = new ModuleDef { Name = "position", Major = 1, Owner = ModuleRegistry.CoreOwner };
            // Any number is taken here; a place that is no place is refused where it is used.
            def.Functions["new"] = new ModuleFn(c => PositionRef.Make(c.Pack, new ScriptPosition(
                c.ArgNumber(0), c.ArgNumber(1), c.ArgNumber(2), c.Args[3].IsNil() ? 0 : c.ArgNumber(3))), true, 4);
            return def;
        }
    }
}
