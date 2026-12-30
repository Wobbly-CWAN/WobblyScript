using System;
using System.Globalization;

namespace WobblyScript
{
    /// <summary>A colour as scripts and modules pass it: red, green and blue, a byte each.</summary>
    public readonly partial struct ScriptColor : IEquatable<ScriptColor>
    {
        public readonly byte R, G, B;

        public ScriptColor(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        /// <summary>From 0 to 1 each, clamped and rounded to the nearest byte; NaN is 0.</summary>
        public static ScriptColor FromFloats(double r, double g, double b) => new ScriptColor(Byte(r), Byte(g), Byte(b));

        /// <summary>"#ff8800" or "ff8800", in any case.</summary>
        public static bool FromHex(string text, out ScriptColor color)
        {
            color = default;
            if (text == null) return false;
            var hex = text.StartsWith("#", StringComparison.Ordinal) ? text.Substring(1) : text;
            if (hex.Length != 6) return false;
            foreach (var c in hex)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F')) return false;
            int rgb = int.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            color = new ScriptColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        public bool Equals(ScriptColor other) => R == other.R && G == other.G && B == other.B;
        public override bool Equals(object obj) => obj is ScriptColor c && Equals(c);
        public override int GetHashCode() => R << 16 | G << 8 | B;

        /// <summary>"#ff8800".</summary>
        public override string ToString() => "#" + GetHashCode().ToString("x6", CultureInfo.InvariantCulture);

        private static byte Byte(double v) =>
            double.IsNaN(v) ? (byte)0 : (byte)Math.Round(Math.Max(0, Math.Min(1, v)) * 255, MidpointRounding.AwayFromZero);
    }
}
