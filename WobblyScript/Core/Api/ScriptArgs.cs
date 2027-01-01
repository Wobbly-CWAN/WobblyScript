using System.Globalization;
using MoonSharp.Interpreter;

namespace WobblyScript
{
    /// <summary>
    /// What the script passed, copied. <c>i</c> starts at 0; a wrong type is a script error. The Opt forms give the fallback
    /// for nil or a missing argument. After the function returned, they give nothing.
    /// </summary>
    public sealed partial class ScriptArgs
    {
        private readonly ScriptCall call;
        private readonly ScriptValue[] values;

        internal ScriptArgs(ScriptCall call, ScriptValue[] values)
        {
            this.call = call;
            this.values = values;
        }

        public int Count => call.Usable() ? values.Length : 0;

        /// <summary>The argument as it is, for functions that take more than one type; nil when it's missing.</summary>
        public ScriptValue this[int i] => call.Usable() ? At(i) : ScriptValue.Nil;

        /// <summary>Never NaN or infinite. Check the range yourself: math.huge arrives as double.MaxValue.</summary>
        public double Number(int i)
        {
            if (!call.Usable()) return 0;
            double n = Need(i, ScriptValueType.Number, "number").AsNumber;
            if (double.IsNaN(n) || double.IsInfinity(n)) throw Bad(i, "finite number expected");
            return n;
        }
        public double OptNumber(int i, double fallback) => call.Usable() && !Missing(i) ? Number(i) : fallback;
        public string Text(int i) => call.Usable() ? Need(i, ScriptValueType.Text, "string").AsText : null;
        public string OptText(int i, string fallback) => call.Usable() && !Missing(i) ? Text(i) : fallback;
        public bool Bool(int i) => call.Usable() && Need(i, ScriptValueType.Boolean, "boolean").AsBool;
        public bool OptBool(int i, bool fallback) => call.Usable() && !Missing(i) ? Bool(i) : fallback;
        public ScriptTable Table(int i) => call.Usable() ? Need(i, ScriptValueType.Table, "table").AsTable : null;
        public ScriptTable OptTable(int i, ScriptTable fallback) => call.Usable() && !Missing(i) ? Table(i) : fallback;

        public ScriptFunction Function(int i) => call.Usable() ? Need(i, ScriptValueType.Function, "function").AsFunction : null;
        public ScriptFunction OptFunction(int i, ScriptFunction fallback) => call.Usable() && !Missing(i) ? Function(i) : fallback;

        /// <summary>The object behind a handle of this kind; one that is gone is a script error.</summary>
        public T Handle<T>(ScriptHandleKind<T> kind, int i) where T : class
        {
            if (!call.Usable()) return null;
            Core.IHandleKind wanted = kind;
            var handle = Need(i, ScriptValueType.Handle, wanted.Name).AsHandle;
            if (handle.Kind is Core.PartKind) throw Bad(i, wanted.Name + " expected; use .thing");
            if (handle.Kind != wanted) throw Bad(i, wanted.Name + " expected");
            if (!wanted.IsValid(handle.Item)) throw Bad(i, wanted.Name + " is gone");
            return (T)handle.Item;
        }

        public T OptHandle<T>(ScriptHandleKind<T> kind, int i, T fallback) where T : class =>
            call.Usable() && !Missing(i) ? Handle(kind, i) : fallback;

        /// <summary>A colour like <c>color.red</c>.</summary>
        public ScriptColor Color(int i)
        {
            if (!call.Usable()) return default;
            var v = At(i);
            return v.AsColor ?? throw Bad(i, "a color like color.red, not " + A(v));
        }

        public ScriptColor OptColor(int i, ScriptColor fallback) => call.Usable() && !Missing(i) ? Color(i) : fallback;

        /// <summary>
        /// A position in the world. Nil and a position out of range end the function, and the script gets
        /// <c>nil, "no position"</c> or <c>nil, "position out of range"</c> instead of an error.
        /// </summary>
        public ScriptPosition Position(int i)
        {
            if (!call.Usable()) return default;
            var v = At(i);
            if (v.Type == ScriptValueType.Nil) throw call.Refuse(Core.Reasons.NoPosition);
            var at = v.AsPosition ?? throw Bad(i, v.Type == ScriptValueType.Player ? "a position, not a player: use player.position"
                : "a position like player.position or position.new(x, y, z)");
            return at.InRange ? at : throw call.Refuse(Core.Reasons.OutOfRange);
        }

        public ScriptPosition OptPosition(int i, ScriptPosition fallback) =>
            call.Usable() && !Missing(i) ? Position(i) : fallback;

        // The value's type as an error names it.
        internal static string A(ScriptValue v)
        {
            switch (v.Type)
            {
                case ScriptValueType.Nil: return "nil";
                case ScriptValueType.Text: return "a string";
                case ScriptValueType.Handle: return Core.Texts.A(v.AsHandle.Kind.Name);
                default: return Core.Texts.A(v.Type.ToString().ToLowerInvariant());
            }
        }

        private ScriptValue At(int i) => i >= 0 && i < values.Length ? values[i] : ScriptValue.Nil;

        private bool Missing(int i) => At(i).Type == ScriptValueType.Nil;

        private ScriptValue Need(int i, ScriptValueType type, string expected)
        {
            var v = At(i);
            if (v.Type != type) throw Bad(i, expected + " expected");
            return v;
        }

        // Also recorded on the call: a module that catches everything can't hide it from the script.
        private ScriptRuntimeException Bad(int i, string what)
        {
            var text = "bad argument #" + (i + 1).ToString(CultureInfo.InvariantCulture) + " to '" + call.Function + "' (" + what + ")";
            call.Fail(text);
            return new ScriptRuntimeException(text);
        }

        // The id behind a player argument; null after the function returned.
        internal uint? PlayerId(int i) => call.Usable() ? Need(i, ScriptValueType.Player, "player").PlayerId : null;

        internal bool OptPlayerId(int i, out uint? id)
        {
            id = null;
            if (!call.Usable() || Missing(i)) return false;
            id = PlayerId(i);
            return true;
        }

        internal ScriptRuntimeException Gone(int i) => Bad(i, "player is gone");

        // The key behind an object argument that is there to be used; 0 after the function returned.
        internal long ObjectKey(int i)
        {
            if (!call.Usable()) return 0;
            long key = Need(i, ScriptValueType.Object, "object").ObjectKey;
            var found = call.Spawned(key);
            if (found == null)
                throw Bad(i, key == ScriptValue.AwayKey ? "object is away right now, it comes back (check is_valid first)" : "object is gone");
            // Not the author's mistake: the script gets nil and why, as for a position that is missing.
            if (found.State == Core.ObjectRef.Life.Pending) throw call.Refuse(Core.Reasons.Busy);
            return key;
        }
    }
}
