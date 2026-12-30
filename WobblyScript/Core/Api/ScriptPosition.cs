using System;
using System.Globalization;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>A place in the world, at the feet, and the way it faces.</summary>
    public readonly partial struct ScriptPosition : IEquatable<ScriptPosition>
    {
        public readonly double X, Y, Z, Yaw;

        public ScriptPosition(double x, double y, double z, double yaw = 0)
        {
            X = x;
            Y = y;
            Z = z;
            Yaw = yaw;
        }

        /// <summary>No NaN or infinity, and x, y and z no further out than the world goes.</summary>
        public bool InRange => Near(X) && Near(Y) && Near(Z) && !double.IsNaN(Yaw) && !double.IsInfinity(Yaw);

        // NaN and infinity fail the comparison.
        private static bool Near(double v) => Math.Abs(v) <= Limits.MaxCoordinate;

        public bool Equals(ScriptPosition other) =>
            X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z) && Yaw.Equals(other.Yaw);
        public override bool Equals(object obj) => obj is ScriptPosition p && Equals(p);
        public override int GetHashCode() =>
            ((X.GetHashCode() * 397 ^ Y.GetHashCode()) * 397 ^ Z.GetHashCode()) * 397 ^ Yaw.GetHashCode();

        /// <summary>"(100.0, 20.0, -50.0)".</summary>
        public override string ToString() => "(" + One(X) + ", " + One(Y) + ", " + One(Z) + ")";

        private static string One(double v) => v.ToString("F1", CultureInfo.InvariantCulture);
    }
}
