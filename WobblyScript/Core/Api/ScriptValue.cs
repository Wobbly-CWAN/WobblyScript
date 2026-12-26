using System;

namespace WobblyScript
{
    /// <summary>A value that goes between a script and a module: the only currency between the two.</summary>
    public partial struct ScriptValue : IEquatable<ScriptValue>
    {
        private readonly ScriptValueType type;
        private readonly double number;     // also a boolean, or a player's id
        private readonly object reference;  // a string or a ScriptTable

        private ScriptValue(ScriptValueType type, double number, object reference)
        {
            this.type = type;
            this.number = number;
            this.reference = reference;
        }

        public static ScriptValue Nil => default(ScriptValue);
        public static ScriptValue Of(bool value) => new ScriptValue(ScriptValueType.Boolean, value ? 1 : 0, null);
        public static ScriptValue Of(double value) => new ScriptValue(ScriptValueType.Number, value, null);
        public static ScriptValue Of(string value) => value == null ? Nil : new ScriptValue(ScriptValueType.Text, 0, value);
        public static ScriptValue Of(ScriptTable value) => value == null ? Nil : new ScriptValue(ScriptValueType.Table, 0, value);

        internal static ScriptValue PlayerWithId(uint id) => id == 0 ? Nil : new ScriptValue(ScriptValueType.Player, id, null);

        public ScriptValueType Type => type;
        /// <summary>False unless the value is a boolean.</summary>
        public bool AsBool => type == ScriptValueType.Boolean && number != 0;
        /// <summary>0 unless the value is a number.</summary>
        public double AsNumber => type == ScriptValueType.Number ? number : 0;
        /// <summary>null unless the value is a string.</summary>
        public string AsText => reference as string;
        /// <summary>null unless the value is a table.</summary>
        public ScriptTable AsTable => reference as ScriptTable;
        internal uint PlayerId => type == ScriptValueType.Player ? (uint)number : 0;

        public bool Equals(ScriptValue other) => type == other.type && number.Equals(other.number) && Equals(reference, other.reference);
        public override bool Equals(object obj) => obj is ScriptValue v && Equals(v);
        public override int GetHashCode() => ((int)type * 397) ^ number.GetHashCode() ^ (reference?.GetHashCode() ?? 0);
    }
}
