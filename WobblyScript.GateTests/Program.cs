using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>--list, --case &lt;name&gt; (one line, exit 0 or 1), or all cases in one process.</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var cases = GateCases.All();
            if (args.Length == 1 && args[0] == "--list")
            {
                foreach (var c in cases) Console.WriteLine(c.Name);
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
            int failed = cases.Count(c => !Run(c));
            Console.WriteLine("cases " + cases.Count + ", failed " + failed);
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
}
