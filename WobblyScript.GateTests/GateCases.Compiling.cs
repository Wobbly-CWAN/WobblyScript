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
                Check.That(OnMono || ms < 100, "took " + ms + " ms");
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
        }
    }
}
