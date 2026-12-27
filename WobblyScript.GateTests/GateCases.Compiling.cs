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
                Check.That(rig.Start(Rig.Dir("big", Padded(262144))) != null, "256 KB refused: " + rig.Last.Reason);
                Check.That(rig.Start(Rig.Dir("over", Padded(262145))) == null && rig.Last.Reason.Contains("file too big"),
                    "one byte over: " + rig.Last.Reason);
                var files = Enumerable.Range(0, 5).Select(i => ("server/f" + i + ".lua", Padded(262144))).ToArray();
                Check.That(rig.Start(Rig.Dir("heavy", "", "", files)) == null && rig.Last.Reason.Contains("pack too big"),
                    "over 1 MB: " + rig.Last.Reason);
                return "";
            });
            Add(list, "D4", () =>
            {
                var rig = new Rig();
                Check.That(rig.Start(Rig.Dir("bad", "local a = 1\nlocal = 2\n")) == null, "it started");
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
        }
    }
}
