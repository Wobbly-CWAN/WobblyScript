using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group B: loops and the guard.
    internal static partial class GateCases
    {
        internal const string SortLoop = "local t={3,2,1} table.sort(t, function(a,b) while true do end end)";

        private static string SortInSort(int depth) =>
            "local function f(n) if n==0 then return end local done=false local t={1,2} table.sort(t, function(a,b) " +
            "if not done then done=true f(n-1) end return a<b end) end f(" + depth + ")";

        private const string Forever = "while true do end";

        private static void Loops(List<GateCase> list)
        {
            // code, and whether it pauses (at least 30 times) or never
            var shapes = new (string Name, string Code, bool Pauses)[]
            {
                ("B1", SortLoop, false),
                ("B2", "string.gsub('abc', '.', function(c) " + Forever + " end)", false),
                ("B3", "local t=setmetatable({}, {__tostring=function() " + Forever + " end}) return tostring(t)", true),
                ("B4", "local t=setmetatable({}, {__index=function() " + Forever + " end}) return t.x", true),
                ("B5", Forever, true),
                ("B6", "local c=coroutine.create(function() " + Forever + " end) coroutine.resume(c)", false),
                ("B7", "return pcall(function() " + Forever + " end)", true),
                ("B8", "return xpcall(function() " + Forever + " end, function(m) return 'caught '..tostring(m) end)", true),
                ("B9", "local c=coroutine.create(function() " + Forever + " end) return coroutine.resume(c)", false),
            };
            foreach (var shape in shapes)
            {
                var s = shape;
                Add(list, s.Name, () =>
                {
                    var rig = new Rig();
                    var pack = rig.Case(s.Code);
                    rig.Expect("aborted: budget");
                    if (s.Pauses) Check.That(pack.Pauses >= 30, "paused only " + pack.Pauses + " times");
                    else Check.Equal(0L, pack.Pauses, "pauses");
                    return "pauses " + pack.Pauses;
                });
            }

            Add(list, "B10", () =>
            {
                var rig = new Rig(realClock: true);
                var watch = Stopwatch.StartNew();
                var pack = rig.Start(Rig.Dir("case", Rig.AddOn(SortLoop)));
                rig.Frame();
                var loadMs = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                rig.Idle();
                double ms = watch.Elapsed.TotalMilliseconds;
                rig.Expect("aborted: deadline");
                Check.That(ms < 120, "took " + ms + " ms");
                return "aborted in " + ms.ToString("F0") + " ms (load " + loadMs.ToString("F0") + " ms)";
            });

            Add(list, "B11", () =>
            {
                var rig = new Rig();
                var other = rig.Load("other", Rig.AddOn("timer.every(0, function() log.info('other ran') end)"));
                var pack = rig.Start(Rig.Dir("case",
                    Rig.AddOn("local s=0 for i=1,30000 do s=s+i end log.info(s)") + Rig.AddOn("log.info('behind')", "second")));
                rig.Idle();
                var log = rig.Host.Logs;
                int sum = log.FindIndex(l => l.Contains("[case] 450015000"));
                int behind = log.FindIndex(l => l.Contains("[case] behind"));
                int compiled = log.FindIndex(l => l.Contains("[case] compiled"));
                Check.That(sum >= 0, "no sum: " + rig.LastErrors());
                Check.That(behind > sum, "the work behind it didn't run after it");
                Check.That(log.Skip(compiled).Take(sum - compiled).Any(l => l.Contains("[other] other ran")), "the other pack didn't run in between");
                long resumes = pack.Pauses + 1;
                Check.That(resumes >= 6 && resumes <= 8, "resumes " + resumes);
                return "resumes " + resumes;
            });

            Add(list, "B12", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(SortInSort(100000));
                rig.Expect("aborted: stack");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "B13", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(
                    "local function f(n) if n==0 then return end local c=coroutine.create(function() f(n-1) end) " +
                    "local ok,e=coroutine.resume(c) if not ok then error(e,0) end end f(10000)");
                rig.Expect("too many live coroutines");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "B14", () => RawRecursion("local function f(n) if n==0 then return 0 end return 1+f(n-1) end f(200000)", false));

            Add(list, "B15", () => RawRecursion(
                "local function f(n) if n==0 then return 0 end return select(2, pcall(f, n-1)) end f(100000)", true));

            Add(list, "B16", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(SortLoop);
                rig.Expect("aborted: budget");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "B17", () =>
            {
                // The deepest nesting of sort in sort that stays under the cap, then the deepest pattern inside it.
                int low = 1, high = 4000;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    var probe = new Rig();
                    probe.Case(SortInSort(mid) + " log.info('fits')");
                    if (probe.Host.Logged("[case] fits")) low = mid;
                    else high = mid - 1;
                }
                var rig = new Rig();
                var pack = rig.Case(
                    "local function f(n) if n==0 then log.info(string.find(('a'):rep(500), ('a?'):rep(199)..('a'):rep(100))) return end " +
                    "local done=false local t={1,2} table.sort(t, function(a,b) if not done then done=true f(n-1) end return a<b end) end " +
                    "f(" + low + ") log.info('done')");
                bool normal = rig.Host.Logged("[case] done");
                if (!normal) Check.That(rig.Host.Logged("aborted: stack") || rig.Host.Logged("pattern too complex"), rig.LastErrors());
                return "depth " + low + (normal ? " ran" : " " + rig.LastErrors());
            });
        }

        // A stack of Lua frames that fills the value stack: a raw exception, so the pack is dropped.
        private static string RawRecursion(string code, bool budgetToo)
        {
            var rig = new Rig();
            var other = rig.Load("other", Rig.AddOn("timer.every(0, function() log.info('tick') end)"));
            var dir = Rig.Dir("case", Rig.AddOn("if time.game() == 0 then " + code + " end log.info('ran')"));
            var pack = rig.Start(dir);
            rig.Idle();
            string outcome;
            if (pack.Info.State == PackState.Faulted)
            {
                Check.That(pack.Info.Reason.StartsWith("internal error in the script engine"), pack.Info.Reason);
                Check.That(pack.Script == null, "the Script is kept");
                outcome = "faulted: " + pack.Info.Reason;
            }
            else
            {
                Check.That(budgetToo, "not faulted: " + rig.LastErrors());
                rig.Expect("aborted: budget");
                outcome = "aborted: budget";
            }
            int ticks = rig.Host.LogCount("[other] tick");
            rig.Run(3);
            Check.That(rig.Host.LogCount("[other] tick") >= ticks + 3, "the other pack stopped ticking");

            rig.Host.GameTime = 1;
            var fresh = rig.S.Packs.FirstOrDefault(p => p.Info.Id == "case");
            fresh?.Stop("world unloading", true);
            var again = rig.Start(dir);
            rig.Idle();
            Check.That(again != null && again.Info.State == PackState.Running && rig.Host.Logged("[case] ran"), "a fresh load doesn't run");
            return outcome;
        }
    }
}
