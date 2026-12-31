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

        internal static readonly string[] Names = { "b", "g", "r" };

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
                default: throw Members.Unknown("color", index, Names, old: c.Pack.Old);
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

        /// <summary>The value as an error names it.</summary>
        internal static string What(DynValue v) => v.Type == DataType.Nil || v.Type == DataType.Void ? "nil"
            : Texts.A(v.UserData?.Descriptor.Name ?? v.Type.ToLuaTypeString());

        // A number is written with a point, whatever the PC's culture.
        private static string Part(DynValue v)
        {
            if (v.Type == DataType.String) return v.String;
            if (v.Type == DataType.Number) return v.Number.ToString(CultureInfo.InvariantCulture);
            if (v.UserData?.Object is ColorRef c) return c.Color.ToString();
            throw new ScriptRuntimeException("can't join a color and " + What(v));
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary>The library <c>color</c> of a pack of 1.2.</summary>
    internal static class ColorLibrary
    {
        // Placeholders until there is a picture of tinted players.
        private static readonly (string Name, int Rgb)[] Named =
        {
            ("red", 0xe53935), ("orange", 0xfb8c00), ("yellow", 0xfdd835), ("green", 0x43a047), ("cyan", 0x00bcd4),
            ("blue", 0x1e88e5), ("purple", 0x8e24aa), ("pink", 0xf06292), ("brown", 0x795548), ("white", 0xffffff),
            ("gray", 0x9e9e9e), ("black", 0x212121),
        };

        private static ScriptColor Of(int rgb) => new ScriptColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        public static ModuleDef Make()
        {
            var def = new ModuleDef { Name = "color", Major = 1, Owner = ModuleRegistry.CoreOwner };
            foreach (var (name, rgb) in Named)
            {
                var color = Of(rgb);
                def.Facts[name] = pack => ColorRef.Make(pack, color);
            }
            def.Functions["rgb"] = new ModuleFn(Rgb, true, 3);
            def.Functions["from_string"] = new ModuleFn(FromString, true, 1);
            def.Functions["text"] = new ModuleFn(Text, true, 2);
            return def;
        }

        private static DynValue Rgb(CallCtx c) =>
            ColorRef.Make(c.Pack, ScriptColor.FromFloats(Part(c, 0), Part(c, 1), Part(c, 2)));

        private static double Part(CallCtx c, int i)
        {
            double v = c.ArgNumber(i);
            if (v >= 0 && v <= 1) return v;     // NaN fails both
            throw new ScriptRuntimeException("color.rgb takes 0 to 1, got " + v.ToString(CultureInfo.InvariantCulture) +
                "; divide a value up to 255 by 255");
        }

        // The text comes from people, so what isn't a colour is an answer, not an error.
        private static DynValue FromString(CallCtx c)
        {
            var v = c.Args[0];
            if (v.Type != DataType.String)
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (string expected, got " + v.Type.ToLuaTypeString() + ")");
            var text = v.String.Trim().ToLowerInvariant();
            if (text == "grey") text = "gray";
            foreach (var (name, rgb) in Named)
                if (name == text) return ColorRef.Make(c.Pack, Of(rgb));
            return ScriptColor.FromHex(text, out var color) ? ColorRef.Make(c.Pack, color)
                : DynValue.NewTuple(DynValue.Nil, DynValue.NewString("not a color name or #rrggbb"));
        }

        // The words lose < and >, so that typed text can't close the tag.
        private static DynValue Text(CallCtx c)
        {
            var color = c.Args[0].UserData?.Object as ColorRef
                ?? throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (a color like color.red, not " +
                    ColorDescriptor.What(c.Args[0]) + ")");
            var v = c.Args[1];
            var words = v.Type == DataType.String ? v.String
                : v.Type == DataType.Number ? v.Number.ToString(CultureInfo.InvariantCulture)
                : throw new ScriptRuntimeException("bad argument #2 to '" + c.Name + "' (string expected, got " + v.Type.ToLuaTypeString() + ")");
            return DynValue.NewString("<color=" + color.Color + ">" + words.Replace("<", "").Replace(">", "") + "</color>");
        }
    }
}
