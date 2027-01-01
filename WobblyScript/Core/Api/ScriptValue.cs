using System;

namespace WobblyScript
{
    /// <summary>A value that goes between a script and a module: the only currency between the two.</summary>
    public partial struct ScriptValue : IEquatable<ScriptValue>
    {
        private readonly ScriptValueType type;
        private readonly double number;     // also a boolean, a player's id or a colour's bytes
        // A string, a ScriptTable, a ScriptFunction, a handle, a boxed position, or an object's boxed stand-in for other packs.
        private readonly object reference;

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

        public static ScriptValue Of(ScriptFunction value) => value == null ? Nil : new ScriptValue(ScriptValueType.Function, 0, value);

        public static ScriptValue Of(ScriptColor value) => new ScriptValue(ScriptValueType.Color, value.GetHashCode(), null);

        public static ScriptValue Of(ScriptPosition value) => new ScriptValue(ScriptValueType.Position, 0, value);

        /// <summary>A handle to an object of a registered kind; nil for null or for a kind that didn't register.</summary>
        public static ScriptValue Of<T>(ScriptHandleKind<T> kind, T item) where T : class =>
            kind == null || !kind.Registered || item == null ? Nil : OfHandle(new Core.HandleValue(kind, item));

        internal static ScriptValue OfHandle(Core.HandleValue handle) => new ScriptValue(ScriptValueType.Handle, 0, handle);

        internal static ScriptValue PlayerWithId(uint id) => new ScriptValue(ScriptValueType.Player, id, null);

        // A spawned thing by the host's key, for the pack that spawned it only. Key 0 belongs to nobody, so no pack hears it.
        internal static ScriptValue OfObject(long key) => new ScriptValue(ScriptValueType.Object, key, null);

        internal static ScriptValue OfObject(long key, ScriptValue otherwise) =>
            key == 0 ? otherwise : new ScriptValue(ScriptValueType.Object, key, otherwise);

        /// <summary>The key of a thing that comes back, while it is away. Nobody's, like 0, but not gone for good.</summary>
        internal const long AwayKey = -1;

        public ScriptValueType Type => type;
        /// <summary>False unless the value is a boolean.</summary>
        public bool AsBool => type == ScriptValueType.Boolean && number != 0;
        /// <summary>0 unless the value is a number.</summary>
        public double AsNumber => type == ScriptValueType.Number ? number : 0;
        /// <summary>null unless the value is a string.</summary>
        public string AsText => reference as string;
        /// <summary>null unless the value is a table.</summary>
        public ScriptTable AsTable => reference as ScriptTable;
        /// <summary>null unless the value is a function.</summary>
        public ScriptFunction AsFunction => reference as ScriptFunction;
        /// <summary>null unless the value is a colour.</summary>
        public ScriptColor? AsColor => type == ScriptValueType.Color
            ? new ScriptColor((byte)((int)number >> 16), (byte)((int)number >> 8), (byte)(int)number) : (ScriptColor?)null;
        /// <summary>null unless the value is a position.</summary>
        public ScriptPosition? AsPosition => reference as ScriptPosition?;
        /// <summary>The object behind a handle of this kind; null for anything else, and when the object is gone.</summary>
        public T AsHandleOf<T>(ScriptHandleKind<T> kind) where T : class
        {
            Core.IHandleKind wanted = kind;
            var handle = AsHandle;
            return handle != null && wanted != null && handle.Kind == wanted && wanted.IsValid(handle.Item) ? (T)handle.Item : null;
        }
        internal Core.HandleValue AsHandle => reference as Core.HandleValue;
        /// <summary>null unless the value is a player. 0 is a player: the host's first in the first world after the game starts.</summary>
        internal uint? PlayerId => type == ScriptValueType.Player ? (uint)number : (uint?)null;
        /// <summary>True for an object that other packs get nothing for.</summary>
        internal bool OnlyOwner => type == ScriptValueType.Object && reference == null;
        /// <summary>0 unless the value is an object.</summary>
        internal long ObjectKey => type == ScriptValueType.Object ? (long)number : 0;
        /// <summary>What a pack gets that didn't spawn the object; nil for anything else.</summary>
        internal ScriptValue Otherwise => reference is ScriptValue v ? v : Nil;

        public bool Equals(ScriptValue other) => type == other.type && number.Equals(other.number) && Equals(reference, other.reference);
        public override bool Equals(object obj) => obj is ScriptValue v && Equals(v);
        public override int GetHashCode() => ((int)type * 397) ^ number.GetHashCode() ^ (reference?.GetHashCode() ?? 0);
    }
}
