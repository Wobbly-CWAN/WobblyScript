using System;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What a colour's userdata holds: equal colours are the same table key.</summary>
    internal sealed class ColorRef
    {
        public readonly PackRuntime Pack;
        public readonly ScriptColor Color;

        private ColorRef(PackRuntime pack, ScriptColor color)
        {
            Pack = pack;
            Color = color;
        }

        public static DynValue Make(PackRuntime pack, ScriptColor color) =>
            UserData.Create(new ColorRef(pack, color), ColorDescriptor.Instance);

        public override bool Equals(object obj) => obj is ColorRef other && other.Color.Equals(Color);
        public override int GetHashCode() => Color.GetHashCode();
    }

    /// <summary><c>r g b</c> from 0 to 1, <c>==</c>, and <c>#rrggbb</c> as text; strict and read-only.</summary>
    internal sealed class ColorDescriptor : IUserDataDescriptor
    {
        public static readonly ColorDescriptor Instance = new ColorDescriptor();

        private static readonly string[] Names = { "b", "g", "r" };

        public string Name => "color";
        public Type Type => typeof(ColorRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var c = (ColorRef)obj;
            c.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "r": return DynValue.NewNumber(c.Color.R / 255.0);
                case "g": return DynValue.NewNumber(c.Color.G / 255.0);
                case "b": return DynValue.NewNumber(c.Color.B / 255.0);
                default: throw Members.Unknown("color", index, Names);
            }
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) =>
            throw new ScriptRuntimeException("a color can't be changed, use color.rgb(r, g, b)");

        public string AsString(object obj) => ((ColorRef)obj).Color.ToString();

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var color = (ColorRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    color.Pack.Charge();
                    return DynValue.NewString(color.Color.ToString());
                }, "color.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    color.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is ColorRef x && a[1].UserData?.Object is ColorRef y
                        && x.Equals(y));
                }, "color.__eq");
            if (metaname == "__concat")
                return DynValue.NewCallback((c, a) =>
                {
                    color.Pack.Charge();
                    return DynValue.NewString(Part(a[0]) + Part(a[1]));
                }, "color.__concat");
            return null;
        }

        // A number is written with a point, whatever the PC's culture.
        private static string Part(DynValue v)
        {
            if (v.Type == DataType.String) return v.String;
            if (v.Type == DataType.Number) return v.Number.ToString(CultureInfo.InvariantCulture);
            if (v.UserData?.Object is ColorRef c) return c.Color.ToString();
            string what = v.Type == DataType.Nil || v.Type == DataType.Void ? "nil"
                : "a " + (v.UserData?.Descriptor.Name ?? v.Type.ToLuaTypeString());
            throw new ScriptRuntimeException("can't join a color and " + what);
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
