using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group D: compiling.
    internal static partial class GateCases
    {
        private static string Times(string s, int n) => new StringBuilder(s.Length * n).Insert(0, s, n).ToString();

        /// <summary>The review's nesting shapes.</summary>
        internal static string Shape(string kind, int n)
        {
            switch (kind)
            {
                case "paren": return "return " + new string('(', n) + "1" + new string(')', n);
                case "table": return "return " + new string('{', n) + new string('}', n);
                case "unary": return "return " + Times("- ", n) + "1";
                case "notnot": return "return " + Times("not ", n) + "true";
                case "concat": return "return " + string.Join("..", Enumerable.Repeat("'a'", n));
                case "plus": return "return " + string.Join("+", Enumerable.Repeat("1", n));
                case "pow": return "return " + string.Join("^", Enumerable.Repeat("1", n));
                case "doblock": return Times("do ", n) + Times("end ", n);
                case "func": return "return " + Times("function() return ", n) + "1" + Times(" end", n);
                case "index": return "local a={} return a" + Times(".b", n);
                case "call": return "local f f=function() return f end return f" + Times("()", n);
                default: throw new ArgumentException(kind);
            }
        }

        private static CompileResult Compile(string source) => Compiler.CompileAll(
            new Script(MoonSharpSetup.AllowedModules), "p", new[] { new PackFile { Path = "server/main.lua", Source = source } });

        /// <summary>A pack's files whose second reading throws: the first is the pre-scan's, the second the compile thread's.</summary>
        private sealed class Failing : IReadOnlyList<PackFile>
        {
            private readonly Func<Exception> thrown;
            private int reads;
            public Failing(Func<Exception> thrown) => this.thrown = thrown;
            public int Count => 1;
            public PackFile this[int i] => new PackFile { Path = "server/main.lua", Source = "return 1" };
            public IEnumerator<PackFile> GetEnumerator()
            {
                if (++reads > 1) throw thrown();
                return new List<PackFile> { this[0] }.GetEnumerator();
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static PackFile[] Largest() => new[]
            { new PackFile { Path = "server/main.lua", Source = Times("a=1 ", Limits.MaxFileBytes / 4) } };

        /// <summary>The calls CompileHold made to its switch while <paramref name="what"/> ran.</summary>
        private static string Switched(Action what)
        {
            var calls = new List<string>();
            var real = CompileHold.Switch;
            CompileHold.Switch = on => calls.Add(on ? "on" : "off");
            try { what(); }
            finally { CompileHold.Switch = real; }
            return string.Join(",", calls);
        }

        private static void Group(Action what)
        {
            CompileHold.Open();
            try { what(); }
            finally { CompileHold.Leave(); }
        }

        /// <summary>D9, in CollectorCases.cs: the gates only.</summary>
        static partial void CollectorSwitching(List<GateCase> list);

        private static void Compiling(List<GateCase> list)
        {
            Add(list, "D1", () =>
            {
                var details = new List<string>();
                var nested = new[] { "paren", "table", "doblock", "func" };
                foreach (var kind in new[] { "paren", "table", "unary", "notnot", "concat", "plus", "pow", "doblock", "func", "index", "call" })
                {
                    var r = Compile(Shape(kind, 100000));
                    if (nested.Contains(kind))
                        Check.That(r.Error != null && r.Error.Contains("nested deeper than 200"), kind + ": " + r.Error);
                    details.Add(kind + " " + (r.Error == null ? "compiled" : r.Error.Split('\n')[0]));
                }
                return string.Join("; ", details);
            });
            Add(list, "D2", () =>
            {
                Compile("return 1");    // the first compile pays for MoonSharp's warm-up
                var source = Shape("func", 199);
                var watch = Stopwatch.StartNew();
                var r = Compile(source);
                double ms = watch.Elapsed.TotalMilliseconds;
                Check.That(r.Error == null, r.Error);
                TimeLimit("d2_ms", ms, 100, !OnMono, "");
                return ms.ToString("F0") + " ms";
            });
            Add(list, "D3", () =>
            {
                var rig = new Rig();
                string Padded(int bytes) => "--" + new string('x', bytes - 2);
                Check.That(rig.Start(Rig.Dir12("big", Padded(262144))) != null, "256 KB refused: " + rig.Last.Reason);
                Check.That(rig.Start(Rig.Dir12("over", Padded(262145))) == null && rig.Last.Reason.Contains("file too big"),
                    "one byte over: " + rig.Last.Reason);
                var files = Enumerable.Range(0, 5).Select(i => ("server/f" + i + ".lua", Padded(262144))).ToArray();
                Check.That(rig.Start(Files12("heavy", "", files)) == null && rig.Last.Reason.Contains("pack too big"),
                    "over 1 MB: " + rig.Last.Reason);
                return "";
            });
            Add(list, "D4", () =>
            {
                var rig = new Rig();
                Check.That(rig.Start(Rig.Dir12("bad", "local a = 1\nlocal = 2\n")) == null, "it started");
                Check.Equal(PackState.Refused, rig.Last.State, "state");
                Check.That(rig.Last.Reason.Contains("server/main.lua:2"), rig.Last.Reason);
                return rig.Last.Reason;
            });
            // The runner's thread has the 1 MB stack; CompileAll brings its own.
            Add(list, "D5", () =>
            {
                var r = Compile(Shape("paren", 199));
                Check.That(r.Error == null, r.Error);
                return "";
            });
            // "local x" is nil everywhere, and MoonSharp still needs LocalNil for it.
            Add(list, "D6", () =>
            {
                string Run(string source)
                {
                    var script = new Script(MoonSharpSetup.AllowedModules);
                    var r = Compiler.CompileAll(script, "p", new[] { new PackFile { Path = "server/main.lua", Source = source } });
                    return r.Error ?? script.Call(r.Chunks["server/main.lua"]).ToPrintString();
                }
                string InLoop(string body) => "local t = {7, 8} for i, v in ipairs(t) do " + body + " end return 'end'";
                foreach (var declared in new[] { "local x", "local x;", "local\nx --[[ = 1 ]] -- = 2\n", "local y, x", "local x, y", "do local x end local x" })
                    Check.Equal("nil", Run(InLoop(declared + " do return type(x) end")), declared);
                Check.Equal("nil", Run(InLoop("if v then local x do return type(x) end end")), "in an if");
                Check.Equal("5", Run(InLoop("local x --[[ a comment ]] = 5 do return x end")), "a value after a comment");
                Check.Equal("3", Run(InLoop("local function x() return 3 end do return x() end")), "a local function");
                Check.Equal("4", Run(InLoop("local x (function() x = 4 end)() do return x end")), "a call on the next statement");
                Check.Equal("local x", Run("return 'local x'"), "a string");
                Check.Equal(" local x \\' local y", Run("return [[ local x \\' local y]]"), "a long string");
                Check.Equal("a' local x", Run("return 'a\\' local x'"), "an escaped quote");
                Check.Equal("nil", Run("#!it's\n" + InLoop("local x do return type(x) end")), "after a #! line");
                foreach (var bad in new[] { "local x - 1", "local x.y = 1", "local x == 1", "local 5", "local x, = 1", "local" })
                {
                    var error = Run("\n" + bad);
                    Check.That(error.StartsWith("p/server/main.lua:2:"), bad + ": " + error);
                }
                var plain = new Script(MoonSharpSetup.AllowedModules).DoString(InLoop("local x do return type(x) end")).String;
                Check.Equal("table", plain, "MoonSharp has fixed issue 263: delete LocalNil");
                return "";
            });
            // Collections are off while the compile thread lives, after one collection.
            Add(list, "D7", () =>
            {
                CompileResult r = null;
                Check.Equal("on,off", Switched(() => r = Compile("return 1")), "a good file");
                Check.That(r.Error == null && r.Chunks.Count == 1, "a good file: " + r.Error);
                Check.Equal("on,off", Switched(() => r = Compile("local = 2")), "a syntax error");
                Check.That(r.Error != null && r.Error.StartsWith("p/server/main.lua:1:"), "a syntax error: " + r.Error);
                Check.Equal("on,off", Switched(() => r = Compiler.CompileAll(null, "p",
                    new[] { new PackFile { Path = "server/main.lua", Source = "return 1" } })), "no script");
                Check.That(r.Error != null && r.Error.StartsWith("compile failed"), "no script: " + r.Error);
                Check.Equal("", Switched(() => r = Compile(Shape("paren", 300))), "nesting over 200");
                Check.That(r.Error != null && r.Error.Contains("nested deeper than 200"), "nesting over 200: " + r.Error);
                Check.Equal("on,off,on,off", Switched(() => { Compile("return 1"); Compile("return 2"); }), "two packs");
                Check.Equal("on,off", Switched(() => Group(() => { Compile("return 1"); Compile("return 2"); })), "a group of two");
                Check.Equal("", Switched(() => Group(() => { })), "a group without a compile");
                Check.Equal("on,off", Switched(() => r = Compiler.CompileAll(new Script(MoonSharpSetup.AllowedModules), "p",
                    Largest(), timeoutMs: 1)), "the time limit");
                Check.That(r.Error != null && r.Error.Contains("longer than"), "the time limit: " + r.Error);
                var own = CompileHold.Switch;
                CompileHold.Switch = null;
                try { Check.That(Compile("return 1").Error == null, "no switch"); }
                finally { CompileHold.Switch = own; }
                return "";
            });
            // Within a group, over 200 MB of growth since the last collection gets another one before the next pack.
            Add(list, "D8", () =>
            {
                Check.Equal(200L * 1024 * 1024, Limits.CompileRecollectBytes, "the limit");
                long step = Limits.CompileRecollectBytes, used = 1000;
                var real = CompileHold.UsedBytes;
                var own = CompileHold.Switch;
                var seen = new List<string>();
                CompileHold.UsedBytes = () => used;
                try
                {
                    var calls = new List<string>();
                    CompileHold.Switch = on => calls.Add(on ? "on" : "off");
                    void Next(long grown)
                    {
                        used += grown;
                        calls.Clear();
                        Check.That(Compile("return 1").Error == null, "compile");
                        seen.Add(string.Join(",", calls));
                    }
                    Group(() =>
                    {
                        Next(0);            // the first collects
                        Next(step);         // just at the limit
                        Next(1);            // over it
                        Next(step);         // counted from the last collection, not the first
                        Next(1);
                        calls.Clear();
                    });
                    Check.Equal("off", string.Join(",", calls), "the group's end");
                    Check.Equal("on||off,on||off,on", string.Join("|", seen), "a group");
                    seen.Clear();
                    Next(0);
                    Next(2 * step);
                    Check.Equal("on,off|on,off", string.Join("|", seen), "without a group");
                }
                finally { CompileHold.Switch = own; CompileHold.UsedBytes = real; }
                // The measure the game uses: it sees what a pack leaves behind.
                byte[] left = null;
                Check.Equal("on,off,on,off", Switched(() => Group(() =>
                {
                    Compile("return 1");
                    left = new byte[step + 32 * 1024 * 1024];
                    Compile("return 1");
                })), "real memory");
                GC.KeepAlive(left);
                return "";
            });
            CollectorSwitching(list);
        }
    }
}
