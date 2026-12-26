using System.Collections.Generic;

namespace WobblyScript
{
    /// <summary>A C# copy of a table, never a live Lua table. Keys are strings, numbers or booleans.</summary>
    public sealed class ScriptTable
    {
        private readonly Dictionary<ScriptValue, ScriptValue> entries = new Dictionary<ScriptValue, ScriptValue>();

        /// <summary>Nil when there is no such key; setting nil removes it.</summary>
        public ScriptValue this[string key]
        {
            get => key == null ? ScriptValue.Nil : Get(ScriptValue.Of(key));
            set { if (key != null) Set(ScriptValue.Of(key), value); }
        }

        /// <summary>A number key, counted from 1 as in Lua.</summary>
        public ScriptValue this[int index]
        {
            get => Get(ScriptValue.Of((double)index));
            set => Set(ScriptValue.Of((double)index), value);
        }

        /// <summary>How many of the keys 1, 2, 3 and so on are there without a gap.</summary>
        public int Length
        {
            get
            {
                int n = 0;
                while (entries.ContainsKey(ScriptValue.Of((double)(n + 1)))) n++;
                return n;
            }
        }

        public IEnumerable<KeyValuePair<ScriptValue, ScriptValue>> Pairs => entries;

        private ScriptValue Get(ScriptValue key) => entries.TryGetValue(key, out var v) ? v : ScriptValue.Nil;

        internal void Set(ScriptValue key, ScriptValue value)
        {
            if (value.Type == ScriptValueType.Nil) entries.Remove(key);
            else entries[key] = value;
        }
    }
}
