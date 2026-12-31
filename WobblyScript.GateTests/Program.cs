using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>
    /// --list, --case &lt;name&gt; (one line, exit 0 or 1), --release (fails while a case is parked), or all cases in one process.
    /// The list and the full run leave parked cases out; --case still runs one.
    /// </summary>
    internal static class Program
    {
        private const string HostTools = "waits for Host Tools 0.4.0";
        private const string Manual = "reads or loads the 1.1 manual";

        // Cases that can't pass until something outside this piece is there. A release has none.
        internal static readonly (string Name, string Reason)[] Parked =
            Enumerable.Range(1, 16).Select(i => ("VK" + i, HostTools))
                .Concat(new[] { ("LT1", HostTools), ("LT2H", HostTools) })
                .Concat(new[] { "CALLS1", "CALLS2", "CALLS3", "LUA2", "DOC2", "DOC3", "LT2E" }.Select(n => (n, Manual)))
                .ToArray();

        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--release")
            {
                foreach (var (name, reason) in Parked) Console.WriteLine("parked " + name + ": " + reason);
                return Parked.Length == 0 ? 0 : 1;
            }
            var cases = GateCases.All();
            var run = cases.Where(c => !Parked.Any(p => p.Name == c.Name)).ToList();
            if (args.Length == 1 && args[0] == "--list")
            {
                foreach (var c in run) Console.WriteLine(c.Name);
                Console.Error.WriteLine("parked: " + Parked.Length);
                return 0;
            }
            MoonSharpSetup.Init(_ => { });
            if (args.Length == 2 && args[0] == "--case")
            {
                var one = cases.FirstOrDefault(c => c.Name == args[1]);
                if (one == null)
                {
                    Console.WriteLine("FAIL " + args[1] + " 0 no such case");
                    return 1;
                }
                return Run(one) ? 0 : 1;
            }
            int failed = run.Count(c => !Run(c));
            Console.WriteLine("cases " + run.Count + ", failed " + failed + ", parked " + Parked.Length);
            return failed == 0 ? 0 : 1;
        }

        // On a 1 MB thread, the size of the game's main-thread stack.
        private static bool Run(GateCase c)
        {
            bool ok = false;
            string detail = "";
            var watch = new Stopwatch();
            var thread = new Thread(() =>
            {
                watch.Start();
                try
                {
                    detail = c.Run();
                    ok = true;
                }
                catch (GateFailure e) { detail = e.Message; }
                catch (Exception e) { detail = e.ToString(); }
                watch.Stop();
            }, 1 << 20);
            thread.Start();
            thread.Join();
            Console.WriteLine((ok ? "PASS " : "FAIL ") + c.Name + " " + watch.ElapsedMilliseconds + " " +
                (detail ?? "").Replace("\r", "").Replace("\n", " | "));
            return ok;
        }
    }

    internal static partial class GateCases
    {
        static partial void ParkedCases(List<GateCase> list)
        {
            Add(list, "PK1", () =>
            {
                var names = All().Select(c => c.Name).ToList();
                foreach (var (name, _) in Program.Parked) Check.Equal(1, names.Count(n => n == name), "cases named " + name);
                Check.Equal(Program.Parked.Length, Program.Parked.Select(p => p.Name).Distinct().Count(), "parked twice");
                return Program.Parked.Length + " parked";
            });
        }
    }
}
