using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Caps on the builtins where one instruction can do unbounded work. Each wrapper checks its input, then calls the
    /// original, which is kept where Lua can't reach it. Arguments of the wrong type go straight to the original, which
    /// raises its own error.
    /// </summary>
    internal static class Wrappers
    {
        private const int MaxIndex = 1 << 30;   // beyond this the originals' int loops overflow and never end

        private delegate DynValue Body(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments args);

        public static void Install(Script s, PackRuntime pack)
        {
            var g = s.Globals;
            var str = g.Get("string").Table;
            var tab = g.Get("table").Table;
            var co = g.Get("coroutine").Table;

            Wrap(str, "rep", "string.rep", Rep);
            Wrap(str, "format", "string.format", Format);
            Wrap(str, "byte", "string.byte", ByteRange);
            Wrap(str, "unicode", "string.unicode", ByteRange);
            Wrap(str, "char", "string.char", Char);
            Wrap(str, "find", "string.find", Find);
            Wrap(str, "match", "string.match", (o, c, a) => Pattern("string.match", o, a));
            Wrap(str, "gmatch", "string.gmatch", (o, c, a) =>
            {
                var it = Pattern("string.gmatch", o, a);
                if (it.Type != DataType.ClrFunction) return it;
                var inner = it.Callback;
                var charged = DynValue.NewCallback((c2, a2) => pack.Enter(inner, c2, a2), inner.Name);
                charged.Callback.AdditionalData = inner.AdditionalData;     // the original reads its state from the running callback
                pack.Charged.Add(charged.Callback);
                return charged;
            });
            // By hand: gsub passes changed arguments on.
            var gsubOriginal = str.Get("gsub").Callback;
            str.Set("gsub", DynValue.NewCallback((ctx, a) => WithTailCalls(pack, int.MaxValue, () => Gsub(gsubOriginal, ctx, a, pack)), "string.gsub"));

            // MoonSharp calls a CLR function given to pcall directly: no callback data, no yield, and an error under a nested
            // Lua call leaves the VM's stack wrong. A Lua shim makes it an ordinary call.
            var shim = s.Call(s.LoadString("return function(f, ...) return f(...) end", null, "pcall"));
            foreach (var name in new[] { "pcall", "xpcall" })
            {
                int at = name == "pcall" ? 1 : 2;
                var original = g.Get(name).Callback;
                g.Set(name, DynValue.NewCallback((ctx, a) =>
                {
                    // Upstream sizes an array with Count - 1 here: a raw exception.
                    if (a.Count == 0) throw new ScriptRuntimeException("bad argument #1 to '" + name + "' (value expected)");
                    if (a.Count < at || !NeedsShim(ctx, a[0])) return original.Invoke(ctx, a.GetArray());
                    var list = new List<DynValue>(a.GetArray());
                    list.Insert(at, list[0]);
                    list[0] = shim;
                    return original.Invoke(ctx, list);
                }, name));
            }

            Wrap(tab, "concat", "table.concat", Concat);
            Wrap(tab, "unpack", "table.unpack", (o, c, a) => Unpack("table.unpack", o, a));
            Wrap(g, "unpack", "unpack", (o, c, a) => Unpack("unpack", o, a));
            Wrap(tab, "insert", "table.insert", (o, c, a) => Shift("table.insert", o, a, a.Count >= 3));
            Wrap(tab, "remove", "table.remove", (o, c, a) => Shift("table.remove", o, a, a.Count >= 2));
            tab.Set("sort", DynValue.NewCallback((ctx, a) => WithTailCalls(pack, int.MaxValue, () => Sort(ctx, a, pack)), "table.sort"));

            Wrap(co, "create", "coroutine.create", (o, c, a) =>
            {
                LuaFunctionOnly("coroutine.create", a);
                CheckCoroutines(pack);
                var r = pack.Old ? o() : pack.Scheduler.Stacks.Create(pack.Script, a[0]);
                pack.CurrentScope?.AddCoroutine(r.Coroutine);
                return r;
            });
            // The original's wrapper function, which reads the coroutine from the running callback. A 1.2 pack's coroutines
            // are its own, so the original is asked only once, for that function: each call of it makes a 2 MB coroutine.
            CallbackFunction wrapper = null;
            Wrap(co, "wrap", "coroutine.wrap", (o, c, a) =>
            {
                LuaFunctionOnly("coroutine.wrap", a);
                CheckCoroutines(pack);
                var r = pack.Old || wrapper == null || !pack.Scheduler.Stacks.Small ? o() : null;
                var inner = r == null ? wrapper : wrapper = r.Callback;
                var handle = pack.Old || !pack.Scheduler.Stacks.Small ? inner.AdditionalData as DynValue : pack.Scheduler.Stacks.Create(pack.Script, a[0]);
                if (!pack.Old && pack.Scheduler.Stacks.Small) inner.AdditionalData = null;
                if (handle == null) throw new InvalidOperationException("coroutine.wrap has no coroutine");
                pack.CurrentScope?.AddCoroutine(handle.Coroutine);
                var guarded = DynValue.NewCallback((c2, a2) =>
                {
                    CheckResumable(pack, handle.Coroutine);
                    return Watched(pack, handle.Coroutine, a2.Count, () => pack.Enter(inner, c2, a2));
                }, inner.Name);
                guarded.Callback.AdditionalData = handle;     // the original reads it from the running callback
                return guarded;
            });

            Wrap(co, "resume", "coroutine.resume", (o, c, a) =>
            {
                if (a[0].Type != DataType.Thread) return o();
                CheckResumable(pack, a[0].Coroutine);
                return Watched(pack, a[0].Coroutine, a.Count, o);
            });
        }

        // Whether pcall needs the shim: a CLR function, or a value whose __call is one. Not error and assert, which run no Lua:
        // through the shim their message would gain "pcall:1:". Not a __call that is pcall or xpcall: that calls itself for ever,
        // and on the direct path the stack cap ends it (B18, B19).
        private static bool NeedsShim(ScriptExecutionContext ctx, DynValue f)
        {
            if (f.Type == DataType.ClrFunction) return f.Callback.Name != "error" && f.Callback.Name != "assert";
            if (f.Type == DataType.Function) return false;
            var call = ctx.GetMetamethod(f, "__call");
            return call != null && call.Type == DataType.ClrFunction && call.Callback.Name != "pcall" && call.Callback.Name != "xpcall";
        }

        // MoonSharp's frame reuse drops the mark of the frame C# entered at: no reuse while C# is calling Lua.
        private static DynValue WithTailCalls(PackRuntime pack, int depth, Func<DynValue> run)
        {
            if (pack.Old || !pack.Scheduler.Stacks.Small) return run();
            var options = pack.Script.Options;
            int before = options.TailCallOptimizationThreshold;
            options.TailCallOptimizationThreshold = depth;
            try { return run(); }
            finally { options.TailCallOptimizationThreshold = before; }
        }

        // A script's own coroutine running out of stack is the same as the scheduler's doing it.
        private static DynValue Watched(PackRuntime pack, Coroutine co, int args, Func<DynValue> resume)
        {
            if (pack.Old) return resume();
            string overflow = null;
            try { return WithTailCalls(pack, Limits.TailCallDepth + args, resume); }
            catch (Exception e) when ((overflow = pack.Scheduler.Stacks.Overflow(co, e)) != null) { }     // no throw in here
            throw pack.StackOverflow(overflow, pack.CurrentRemote);
        }

        // Only a live scope's own coroutines: never the scheduler's (coroutine.running() hands it out) or an ended
        // scope's. A dead one goes to the original, which says so.
        private static void CheckResumable(PackRuntime pack, Coroutine c)
        {
            // A finished handler's coroutine that the pool reused is "Recycled": upstream would throw a raw exception.
            if (c.Type != Coroutine.CoroutineType.Recycled && c.State == CoroutineState.Dead) return;
            foreach (var scope in pack.Scopes)
                if (scope.Holds(c)) return;
            throw new ScriptRuntimeException("coroutine.resume: this coroutine can't be resumed here (its scope ended, or it runs an event)");
        }

        private static void Wrap(Table table, string name, string label, Body body)
        {
            var original = table.Get(name).Callback;
            if (original == null) throw new InvalidOperationException("MoonSharp has no " + label);
            table.Set(name, DynValue.NewCallback((ctx, args) => body(() => original.Invoke(ctx, args.GetArray()), ctx, args), label));
        }

        private static ScriptRuntimeException TooLong(string name, string what, long max) =>
            new ScriptRuntimeException(name + ": " + what + " too long (max " + max + ")");

        private static ScriptRuntimeException TooMany(string name, string what, long max) =>
            new ScriptRuntimeException(name + ": " + what + " too many (max " + max + ")");

        // A string or a number, as the originals accept them.
        private static bool Text(DynValue v, out string s)
        {
            s = v.Type == DataType.String || v.Type == DataType.Number ? v.CastToString() : null;
            return s != null;
        }

        private static DynValue Rep(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (!Text(a[0], out var s)) return original();
            double? n = a[1].CastToNumber();
            if (n == null) return original();
            if (double.IsNaN(n.Value) || double.IsInfinity(n.Value)) throw TooLong("string.rep", "result", Limits.MaxString);
            if (s.Length == 0 || n.Value < 1) return DynValue.NewString("");
            string sep = Text(a[2], out var p) ? p : "";
            double length = s.Length * n.Value + sep.Length * Math.Max(n.Value - 1, 0);
            if (length > Limits.MaxString) throw TooLong("string.rep", "result", Limits.MaxString);
            return original();
        }

        private static DynValue Format(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (!Text(a[0], out var fmt)) return original();
            long length = (long)fmt.Length * 50 + 32L * a.Count;
            for (int i = 1; i < a.Count; i++)
                if (a[i].Type == DataType.String) length += a[i].String.Length;
            if (length > Limits.MaxString) throw TooLong("string.format", "result", Limits.MaxString);
            if (HasQuoted(fmt))
            {
                long quoted = 0;
                for (int i = 1; i < a.Count; i++)
                    if (a[i].Type == DataType.String) quoted += a[i].String.Length;
                if (quoted > Limits.MaxString / 8) throw new ScriptRuntimeException("string.format: %q argument too long");
            }
            return original();
        }

        // Whether the format has a %q spec (with any flags, width or precision); "%%" is skipped.
        private static bool HasQuoted(string fmt)
        {
            for (int k = 0; k + 1 < fmt.Length; k++)
            {
                if (fmt[k] != '%') continue;
                int j = k + 1;
                while (j < fmt.Length && "-+ #.0123456789".IndexOf(fmt[j]) >= 0) j++;
                if (j < fmt.Length && fmt[j] == 'q') return true;
                k = j;
            }
            return false;
        }

        private static DynValue ByteRange(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (!Text(a[0], out var s)) return original();
            double i = a[1].CastToNumber() ?? 1;
            double j = a[2].CastToNumber() ?? i;
            if (i < 0) i += s.Length + 1;
            if (j < 0) j += s.Length + 1;
            if (Math.Min(j, s.Length) - Math.Max(i, 1) + 1 > Limits.MaxUnpack)
                throw TooMany("string.byte", "values", Limits.MaxUnpack);
            return original();
        }

        private static DynValue Char(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (a.Count > Limits.MaxUnpack) throw TooMany("string.char", "values", Limits.MaxUnpack);
            return original();
        }

        // MoonSharp can't resume a coroutine made from a CLR function: it throws a raw exception that drops the pack.
        private static void LuaFunctionOnly(string name, CallbackArguments a)
        {
            if (a[0].Type == DataType.ClrFunction) throw new ScriptRuntimeException(name + ": needs a Lua function, not a builtin");
        }

        // KopiLua's matcher runs to the end inside one call, out of the guard's reach: bound its work before it starts.
        private static void PatternWork(string name, string s, string p)
        {
            if (p.Contains("%b") && s.Length > Limits.MaxBalanceSubject)
                throw new ScriptRuntimeException(name + ": subject too long for a %b pattern (at most " + Limits.MaxBalanceSubject + " characters)");
            if ((long)s.Length * (p.Length + Limits.PatternWorkPerChar) > Limits.MaxPatternWork)
                throw new ScriptRuntimeException(name + ": subject too long for this pattern (#subject * (#pattern + " +
                    Limits.PatternWorkPerChar + ") is over " + Limits.MaxPatternWork + ")");
        }

        private static void PatternSize(string name, string p)
        {
            if (p.Length > Limits.MaxPattern) throw TooLong(name, "pattern", Limits.MaxPattern);
        }

        private static void SubjectSize(string name, string s)
        {
            if (s.Length > Limits.MaxPatternSubject) throw TooLong(name, "subject", Limits.MaxPatternSubject);
        }

        private static readonly char[] Specials = "^$*+?.([%-".ToCharArray();     // KopiLua's SPECIALS

        private static DynValue Find(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (!Text(a[0], out var s) || !Text(a[1], out var p)) return original();
            PatternSize("string.find", p);
            if (a[3].CastToBool())
            {
                if ((long)s.Length * p.Length > Limits.MaxPlainWork)
                    throw new ScriptRuntimeException("string.find: subject too long for this plain search (#subject * #pattern is over " +
                        Limits.MaxPlainWork + ")");
                return original();
            }
            SubjectSize("string.find", s);
            if (p.IndexOfAny(Specials) >= 0) PatternWork("string.find", s, p);     // no specials: a plain search
            return original();
        }

        private static DynValue Pattern(string name, Func<DynValue> original, CallbackArguments a)
        {
            if (!Text(a[0], out var s) || !Text(a[1], out var p)) return original();
            PatternSize(name, p);
            SubjectSize(name, s);
            PatternWork(name, s, p);
            return original();
        }

        private static DynValue Gsub(CallbackFunction original, ScriptExecutionContext ctx, CallbackArguments a, PackRuntime pack)
        {
            var array = a.GetArray();
            if (!Text(a[0], out var s) || !Text(a[1], out var p)) return original.Invoke(ctx, array);
            PatternSize("string.gsub", p);
            SubjectSize("string.gsub", s);
            var repl = a[2];
            if (Text(repl, out var r))
            {
                long escapes = 0;                       // %0-%9; "%%" is skipped
                for (int k = 0; k + 1 < r.Length; k++)
                    if (r[k] == '%') { if (char.IsDigit(r[k + 1])) escapes++; k++; }
                if (s.Length + (s.Length + 1L) * (r.Length + 10 * escapes) > Limits.MaxString)
                    throw TooLong("string.gsub", "result", Limits.MaxString);
                PatternWork("string.gsub", s, p);
                return original.Invoke(ctx, array);
            }
            if (repl.Type == DataType.Table || repl.Type == DataType.Function || repl.Type == DataType.ClrFunction)
            {
                long total = s.Length;                  // unmatched and kept text together are at most #s
                array[2] = DynValue.NewCallback((c2, a2) =>
                {
                    pack.Charge();
                    var v = repl.Type == DataType.Table ? repl.Table.Get(a2[0])          // raw, as upstream
                                                        : c2.Call(repl, a2.GetArray()).ToScalar();
                    if (v.Type == DataType.String) total += v.String.Length;
                    else if (v.Type == DataType.Number) total += 24;
                    if (total > Limits.MaxString) throw TooLong("string.gsub", "result", Limits.MaxString);
                    return v;
                }, "string.gsub replacement");
                PatternWork("string.gsub", s, p);
                return original.Invoke(ctx, array);
            }
            if (repl.Type == DataType.UserData)
                throw new ScriptRuntimeException("bad argument #3 to 'gsub' (string/function/table expected)");
            return original.Invoke(ctx, array);
        }

        private static bool Has(Table t, string metamethod) =>
            t.MetaTable != null && t.MetaTable.RawGet(metamethod) != null;

        private static void Refuse(string name, Table t, bool index)
        {
            if (Has(t, "__len") || (index && Has(t, "__index")))
                throw new ScriptRuntimeException(name + ": tables with " + (index ? "__len or __index" : "__len") + " aren't supported");
        }

        // An index argument; the fallback when it's nil. False when it isn't a number at all.
        private static bool Index(string name, DynValue v, long fallback, long max, out long result)
        {
            result = fallback;
            if (v.IsNil()) return true;
            double? d = v.CastToNumber();
            if (d == null) return false;
            if (double.IsNaN(d.Value) || Math.Abs(d.Value) >= MaxIndex) throw TooMany(name, "items", max);
            result = (long)d.Value;
            return true;
        }

        private static DynValue Concat(Func<DynValue> original, ScriptExecutionContext ctx, CallbackArguments a)
        {
            if (a[0].Type != DataType.Table) return original();
            var t = a[0].Table;
            Refuse("table.concat", t, index: true);
            string sep = a[1].IsNil() ? "" : Text(a[1], out var x) ? x : null;
            if (sep == null || !Index("table.concat", a[2], 1, Limits.MaxConcatItems, out long i)
                || !Index("table.concat", a[3], t.Length, Limits.MaxConcatItems, out long j))
                return original();
            if (j - i + 1 > Limits.MaxConcatItems) throw TooMany("table.concat", "items", Limits.MaxConcatItems);
            long length = 0;
            for (long k = i; k <= j; k++)
            {
                var v = t.RawGet((int)k);
                if (v == null) break;                       // the original raises there, having built no more
                if (v.Type == DataType.String) length += v.String.Length;
                else if (v.Type == DataType.Number) length += 24;
                else break;
                if (k > i) length += sep.Length;
                if (length > Limits.MaxString) throw TooLong("table.concat", "result", Limits.MaxString);
            }
            return original();
        }

        private static DynValue Unpack(string name, Func<DynValue> original, CallbackArguments a)
        {
            if (a[0].Type != DataType.Table) return original();
            var t = a[0].Table;
            if (a[2].IsNil()) Refuse(name, t, index: false);
            if (!Index(name, a[1], 1, Limits.MaxUnpack, out long i) || !Index(name, a[2], t.Length, Limits.MaxUnpack, out long j))
                return original();
            if (j - i + 1 > Limits.MaxUnpack) throw TooMany(name, "values", Limits.MaxUnpack);
            if (j < i) return DynValue.NewTuple();   // the original builds a negative array
            return original();
        }

        // insert and remove honour __len, whose value their loops trust, so it is refused with or without a position.
        private static DynValue Shift(string name, Func<DynValue> original, CallbackArguments a, bool positional)
        {
            if (a[0].Type != DataType.Table) return original();
            var t = a[0].Table;
            Refuse(name, t, index: false);
            if (positional && t.Length > Limits.MaxShift) throw TooMany(name, "items", Limits.MaxShift);
            return original();
        }

        // A stable bottom-up merge sort: no recursion, one comparator call per comparison, nothing caught.
        private static DynValue Sort(ScriptExecutionContext ctx, CallbackArguments a, PackRuntime pack)
        {
            var list = a.AsType(0, "sort", DataType.Table, false).Table;
            var lt = a[1];
            if (lt.Type != DataType.Function && lt.Type != DataType.ClrFunction && lt.IsNotNil())
                a.AsType(1, "sort", DataType.Function, false);
            Refuse("table.sort", list, index: true);
            int n = list.Length;
            if (n > Limits.MaxSort) throw TooMany("table.sort", "items", Limits.MaxSort);

            var from = new DynValue[n];
            var to = new DynValue[n];
            for (int i = 0; i < n; i++) from[i] = list.Get(i + 1);
            for (int width = 1; width < n; width *= 2)
            {
                for (int lo = 0; lo < n; lo += 2 * width)
                {
                    int mid = Math.Min(lo + width, n), hi = Math.Min(lo + 2 * width, n);
                    int l = lo, r = mid, k = lo;
                    while (l < mid && r < hi)
                        to[k++] = Less(ctx, pack, lt, from[r], from[l]) ? from[r++] : from[l++];
                    while (l < mid) to[k++] = from[l++];
                    while (r < hi) to[k++] = from[r++];
                }
                var swap = from; from = to; to = swap;
            }
            for (int i = 0; i < n; i++) list.Set(i + 1, from[i]);
            return a[0];
        }

        private static bool Less(ScriptExecutionContext ctx, PackRuntime pack, DynValue lt, DynValue x, DynValue y)
        {
            if (lt.IsNotNil())
            {
                pack.Charge();
                return ctx.Call(lt, x, y).CastToBool();
            }
            var meta = ctx.GetBinaryMetamethod(x, y, "__lt");
            if (meta != null && meta.IsNotNil())
            {
                pack.Charge();
                return ctx.Call(meta, x, y).CastToBool();
            }
            if (x.Type == DataType.Number && y.Type == DataType.Number) return x.Number.CompareTo(y.Number) < 0;
            if (x.Type == DataType.String && y.Type == DataType.String)
            {
                pack.Charge();      // long strings take ms each: looked at as often as a script's own a < b
                return x.String.CompareTo(y.String) < 0;
            }
            throw ScriptRuntimeException.CompareInvalidType(x, y);
        }

        private static void CheckCoroutines(PackRuntime pack)
        {
            // 1.2 counts the script's own alone; without the small stacks everything shares the old 16.
            bool alone = !pack.Old && pack.Scheduler.Stacks.Small;
            int max = alone ? Limits.MaxOwnCoroutines : Limits.MaxCoroutines;
            int live = alone ? pack.OwnCoroutines() : pack.LiveCoroutines();
            // A joined player's cmd can fill only its share: then that call fails, and nothing is collected for it.
            if (alone && pack.FromRemote)
            {
                if (live < max && pack.RemoteCoroutines() < Limits.RemoteCoroutines) return;
                throw new PausedFull(live >= max ? "too many live coroutines (max " + max + ")"
                    : "joined players' commands have too many live coroutines (max " + Limits.RemoteCoroutines + ")");
            }
            else
            {
                if (live < max) return;
                if (alone)
                {
                    pack.Scheduler.CollectCoroutines(pack);
                    if (pack.OwnCoroutines() < max) return;
                }
            }
            throw new ScriptRuntimeException("too many live coroutines (max " + max + ")");
        }
    }
}
