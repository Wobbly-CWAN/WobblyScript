using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Copies between Lua and <see cref="ScriptValue"/>. Tables are read raw: no metamethod runs, metatables aren't copied.
    /// </summary>
    internal static class Values
    {
        /// <summary>What one direction of one call may hold. A script's fault is a script error, a module's an exception.</summary>
        private sealed class Budget
        {
            private readonly string name;
            private readonly bool fromScript;
            private int values, chars;

            public Budget(string name, bool fromScript)
            {
                this.name = name;
                this.fromScript = fromScript;
            }

            public Exception Fail(string what) => fromScript
                ? new ScriptRuntimeException(name + ": " + what)
                : (Exception)new InvalidOperationException(name + " returned a bad value: " + what);

            public void Value()
            {
                if (++values > Limits.MaxValues) throw Fail("too many values (max " + Limits.MaxValues + ")");
            }

            public void Text(string s)
            {
                if (s.Length > Limits.MaxValueChars - chars) throw Fail("strings too long (max " + Limits.MaxValueChars + " characters)");
                chars += s.Length;
            }

            public void Depth(int depth)
            {
                if (depth > Limits.MaxValueDepth) throw Fail("tables nested too deep (max " + Limits.MaxValueDepth + ")");
            }

            public void Keys(int keys)
            {
                if (keys > Limits.MaxTableKeys) throw Fail("too many keys in a table (max " + Limits.MaxTableKeys + ")");
            }
        }

        public static ScriptValue[] Arguments(CallCtx c)
        {
            var budget = new Budget(c.Name, true);
            var list = new ScriptValue[Math.Min(c.Args.Count, Limits.MaxValues + 1)];
            for (int i = 0; i < list.Length; i++)
            {
                budget.Value();
                list[i] = From(c.Args[i], budget, 1);
            }
            return list;
        }

        private static ScriptValue From(DynValue v, Budget budget, int depth)
        {
            switch (v.Type)
            {
                case DataType.Nil:
                case DataType.Void:
                    return ScriptValue.Nil;
                case DataType.Boolean:
                    return ScriptValue.Of(v.Boolean);
                case DataType.Number:
                    return ScriptValue.Of(v.Number);
                case DataType.String:
                    budget.Text(v.String);
                    return ScriptValue.Of(v.String);
                case DataType.Table:
                    return ScriptValue.Of(FromTable(v.Table, budget, depth));
                case DataType.UserData:
                    if (v.UserData.Object is PlayerRef player) return ScriptValue.PlayerWithId(player.Id);
                    throw budget.Fail("a value of this kind can't be passed");
                default:
                    throw budget.Fail("a " + v.Type.ToLuaTypeString() + " can't be passed");
            }
        }

        // Pairs also returns keys that were set to nil: they count, so that the walk stays bounded.
        private static ScriptTable FromTable(Table table, Budget budget, int depth)
        {
            budget.Depth(depth);
            var copy = new ScriptTable();
            int keys = 0;
            foreach (var pair in table.Pairs)
            {
                budget.Keys(++keys);
                budget.Value();
                if (pair.Value.IsNil()) continue;
                var type = pair.Key.Type;
                if (type != DataType.String && type != DataType.Number && type != DataType.Boolean)
                    throw budget.Fail("a table key must be a string, number or boolean");
                copy.Set(From(pair.Key, budget, depth + 1), From(pair.Value, budget, depth + 1));
            }
            return copy;
        }

        /// <summary>What the call hands back: nil when the module returned nothing at all.</summary>
        public static DynValue Returns(CallCtx c, ScriptValue[] values)
        {
            if (values == null) return DynValue.Nil;
            var budget = new Budget(c.Name, false);
            var list = new DynValue[Math.Min(values.Length, Limits.MaxValues + 1)];
            for (int i = 0; i < list.Length; i++)
            {
                budget.Value();
                list[i] = To(c, values[i], budget, 1);
            }
            return list.Length == 1 ? list[0] : DynValue.NewTuple(list);
        }

        private static DynValue To(CallCtx c, ScriptValue v, Budget budget, int depth)
        {
            switch (v.Type)
            {
                case ScriptValueType.Boolean:
                    return DynValue.NewBoolean(v.AsBool);
                case ScriptValueType.Number:
                    return DynValue.NewNumber(v.AsNumber);
                case ScriptValueType.Text:
                    budget.Text(v.AsText);
                    return DynValue.NewString(v.AsText);
                case ScriptValueType.Player:
                    return c.Pack.Handles.Get(v.PlayerId, c.Pack.Host);
                case ScriptValueType.Table:
                    budget.Depth(depth);
                    var table = new Table(c.Exec.GetScript());
                    int keys = 0;
                    foreach (var pair in v.AsTable.Pairs)
                    {
                        budget.Keys(++keys);
                        budget.Value();
                        table.Set(To(c, pair.Key, budget, depth + 1), To(c, pair.Value, budget, depth + 1));
                    }
                    return DynValue.NewTable(table);
                default:
                    return DynValue.Nil;
            }
        }
    }
}
