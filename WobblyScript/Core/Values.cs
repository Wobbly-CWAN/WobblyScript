using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Copies between Lua and <see cref="ScriptValue"/>. Tables are read raw: no metamethod runs, metatables aren't copied.
    /// </summary>
    internal static class Values
    {
        /// <summary>A module passed one pack's function to another.</summary>
        internal sealed class ForeignFunction : InvalidOperationException
        {
            public ForeignFunction(string message) : base(message) { }
        }

        /// <summary>What one direction of one call may hold. A script's fault is a script error, a module's an exception.</summary>
        private sealed class Budget
        {
            private readonly string name;
            private readonly bool fromScript;
            private int values, chars;

            private readonly string gave;
            private readonly int maxValues, maxKeys;

            // answer: what a module gives back to a script that waits for it.
            public Budget(string name, bool fromScript, string gave = " returned", bool answer = false)
            {
                maxValues = answer ? Limits.MaxGivenValues : Limits.MaxValues;
                maxKeys = answer ? Limits.MaxGivenValues : Limits.MaxTableKeys;
                this.name = name;
                this.fromScript = fromScript;
                this.gave = gave;
            }

            public Exception Fail(string what) => fromScript
                ? new ScriptRuntimeException(name + ": " + what)
                : (Exception)new InvalidOperationException(name + gave + " a bad value: " + what);

            public Exception Foreign() => new ForeignFunction(name + gave + " a bad value: a function of another pack");

            public void Value()
            {
                if (++values > maxValues) throw Fail("too many values (max " + maxValues + ")");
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
                if (keys > maxKeys) throw Fail("too many keys in a table (max " + maxKeys + ")");
            }
        }

        public static ScriptValue[] Arguments(CallCtx c)
        {
            var budget = new Budget(c.Name, true);
            var list = new ScriptValue[Math.Min(c.Args.Count, Limits.MaxValues + 1)];
            for (int i = 0; i < list.Length; i++)
            {
                budget.Value();
                list[i] = From(c, c.Args[i], budget, 1);
            }
            return list;
        }

        private static ScriptValue From(CallCtx c, DynValue v, Budget budget, int depth)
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
                    return ScriptValue.Of(FromTable(c, v.Table, budget, depth));
                case DataType.UserData:
                    if (v.UserData.Object is PlayerRef player) return ScriptValue.PlayerWithId(player.Id);
                    if (v.UserData.Object is HandleRef handle) return ScriptValue.OfHandle(handle.Value);
                    if (v.UserData.Object is PartRef part) return ScriptValue.OfHandle(new HandleValue(part.Part.Kind, part));
                    if (v.UserData.Object is ColorRef color) return ScriptValue.Of(color.Color);
                    if (v.UserData.Object is PositionRef position) return ScriptValue.Of(position.At);
                    if (v.UserData.Object is ObjectRef o) return ScriptValue.OfObject(o.State == ObjectRef.Life.Away ? ScriptValue.AwayKey : o.Key);
                    if (v.UserData.Object is LibraryRef library) throw budget.Fail("the library " + library.Name + " can't be passed");
                    throw budget.Fail("a value of this kind can't be passed");
                case DataType.Function:
                case DataType.ClrFunction:
                    return ScriptValue.Of(new ScriptFunction(c, c.Pack.LuaFunction(v)));
                default:
                    throw budget.Fail("a " + v.Type.ToLuaTypeString() + " can't be passed");
            }
        }

        // Pairs also returns keys that were set to nil: they count, so that the walk stays bounded.
        private static ScriptTable FromTable(CallCtx c, Table table, Budget budget, int depth)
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
                copy.Set(From(c, pair.Key, budget, depth + 1), From(c, pair.Value, budget, depth + 1));
            }
            return copy;
        }

        /// <summary>What the call hands back: nil when the module returned nothing at all.</summary>
        public static DynValue Returns(CallCtx c, ScriptValue[] values)
        {
            if (values == null) return DynValue.Nil;
            var list = List(c.Pack, c.Exec.GetScript(), values, new Budget(c.Name, false, answer: true));
            return list.Length == 1 ? list[0] : DynValue.NewTuple(list);
        }

        /// <summary>One value a mod's member gave.</summary>
        public static DynValue One(PackRuntime pack, string name, ScriptValue value) =>
            List(pack, pack.Script, new[] { value }, new Budget(name, false, answer: true))[0];

        /// <summary>A module's arguments for a call that is queued into a pack.</summary>
        public static DynValue[] Queued(PackRuntime pack, string what, ScriptValue[] values) =>
            List(pack, pack.Script, values, new Budget(what, false, " was given"));

        private static DynValue[] List(PackRuntime pack, Script script, ScriptValue[] values, Budget budget)
        {
            // Side by side they lie on Lua's stack: the bigger limit is for what is in a table.
            if (values.Length > Limits.MaxValues) throw budget.Fail("too many values (max " + Limits.MaxValues + ")");
            var list = new DynValue[values.Length];
            for (int i = 0; i < list.Length; i++)
            {
                budget.Value();
                list[i] = To(pack, script, values[i], budget, 1);
            }
            return list;
        }

        /// <summary>Whether an event with this value is for this pack: an object of another one without a stand-in isn't.</summary>
        internal static bool Reaches(PackRuntime pack, ScriptValue v, int depth = 1)
        {
            if (v.Type == ScriptValueType.Object)
                return Owns(pack, v) || !v.OnlyOwner && Reaches(pack, v.Otherwise, depth);
            // Too deep for To too, which then reports the table.
            if (v.Type != ScriptValueType.Table || depth > Limits.MaxValueDepth) return true;
            foreach (var pair in v.AsTable.Pairs)
                if (!Reaches(pack, pair.Value, depth + 1)) return false;
            return true;
        }

        private static bool Owns(PackRuntime pack, ScriptValue v) => pack.Scheduler.Objects.ByKey(v.ObjectKey)?.Pack == pack;

        // What this pack gets for the value: another pack's object is its stand-in, or nil.
        private static ScriptValue Settled(PackRuntime pack, ScriptValue v)
        {
            while (v.Type == ScriptValueType.Object && !Owns(pack, v)) v = v.Otherwise;
            return v;
        }

        private static DynValue To(PackRuntime pack, Script script, ScriptValue v, Budget budget, int depth)
        {
            v = Settled(pack, v);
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
                    return pack.Handles.Get(v.PlayerId.Value);
                case ScriptValueType.Handle:
                    return pack.ObjectHandles.Get(v.AsHandle);
                case ScriptValueType.Color:
                    return ColorRef.Make(pack, v.AsColor.Value);
                case ScriptValueType.Position:
                    return PositionRef.Make(pack, v.AsPosition.Value);
                case ScriptValueType.Function:
                    if (v.AsFunction.Pack != pack) throw budget.Foreign();
                    return v.AsFunction.Fn;
                case ScriptValueType.Object:
                    return pack.Scheduler.Objects.ByKey(v.ObjectKey).Handle;
                case ScriptValueType.Table:
                    budget.Depth(depth);
                    var from = v.AsTable;
                    var table = new Table(script);
                    int keys = 0, length = from.Length, kept = 0;
                    // The list first: what is left out of it leaves no gap, so # and ipairs still work.
                    for (int i = 1; i <= length; i++)
                    {
                        budget.Keys(++keys);
                        budget.Value();
                        var entry = Settled(pack, from[i]);
                        if (entry.Type != ScriptValueType.Nil)
                            table.Set(DynValue.NewNumber(++kept), To(pack, script, entry, budget, depth + 1));
                    }
                    foreach (var pair in from.Pairs)
                    {
                        double at = pair.Key.AsNumber;
                        if (at >= 1 && at <= length && at == Math.Floor(at)) continue;
                        budget.Keys(++keys);
                        budget.Value();
                        var value = Settled(pack, pair.Value);
                        if (value.Type != ScriptValueType.Nil)
                            table.Set(To(pack, script, pair.Key, budget, depth + 1), To(pack, script, value, budget, depth + 1));
                    }
                    return DynValue.NewTable(table);
                default:
                    return DynValue.Nil;
            }
        }
    }
}
