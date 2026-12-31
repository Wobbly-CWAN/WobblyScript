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

        // Comparing two long strings is one slow instruction and no call, so only the clock can stop this loop in time. The
        // lengths make an instruction cost about 2.5 microseconds on the 2026 desktop: the budget is seconds away. Mono
        // compares about 60 times slower than .NET. B28 has the strings of millions of characters.
        internal static string SlowSortLoop => "local a, b = string.rep('x', N), string.rep('x', N) ".Replace("N", OnMono ? "5000" : "200000")
            + "local t={3,2,1} table.sort(t, function() while a == b do end end)";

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
                    var pack = Case12(rig, s.Code);
                    rig.Expect("aborted: budget");
                    if (s.Pauses) Check.That(pack.Pauses >= 30, "paused only " + pack.Pauses + " times");
                    else Check.Equal(0L, pack.Pauses, "pauses");
                    return "pauses " + pack.Pauses;
                });
            }

            Add(list, "B10", () =>
            {
                // In a loaded pack, so that the loop has frames of its own whatever the load took.
                string Stopped(string code, string key, params string[] by)
                {
                    var rig = new Rig(realClock: true);
                    var pack = rig.Load12("case", "");
                    var watch = Stopwatch.StartNew();
                    rig.Eval(pack, code);
                    double ms = watch.Elapsed.TotalMilliseconds;
                    Check.That(by.Any(kind => rig.Host.Logged("aborted: " + kind)), "not stopped by " + string.Join(" or ", by) + ": " + rig.LastErrors());
                    TimeLimit(key, ms, 250, true, "");
                    return ms.ToString("F0") + " ms";
                }
                // Slow instructions: the clock has to do it, the budget is seconds away on any PC.
                string slow = Stopped(SlowSortLoop, "b10_ms", "deadline");
                // An empty loop: the budget on a fast PC, the clock on a slow one, in time either way.
                string empty = Stopped(SortLoop, "b10_empty_ms", "budget", "deadline");
                return "by the clock in " + slow + ", an empty loop in " + empty;
            });

            // The clock is looked at before every instruction, so a call that calls nothing and ends within 1,024 instructions
            // is cut as well. Every look takes 1 ms here: the 101st instruction is past the 100 ms.
            Add(list, "B27", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                rig.Clock.Ticks = () => rig.Clock.Now += rig.Clock.TicksPerMs;
                rig.Eval(pack, "local n = 0 for i = 1, 60 do n = n + i end");
                rig.Clock.Ticks = () => rig.Clock.Now;
                var cut = rig.Host.Logs.Select(l => System.Text.RegularExpressions.Regex.Match(l, @"eval aborted: deadline \(after (\d+) instructions\)"))
                    .FirstOrDefault(m => m.Success);
                Check.That(cut != null, "not cut: " + rig.LastErrors());
                Check.Equal("101", cut.Groups[1].Value, "instructions before the cut");
                var whole = rig.Eval(pack, "local n = 0 for i = 1, 60 do n = n + i end return n");
                Check.That(whole != null && pack.FrameInstructions < 1024, "the loop is longer than the old gap: " + pack.FrameInstructions);
                return "cut after " + cut.Groups[1].Value + " of " + pack.FrameInstructions + " instructions";
            });

            // One instruction that is slow by itself, in a loop that calls nothing: the cut comes at 100 ms plus one of them.
            // On the 2026 desktop one takes 0.5 ms (==), 2 ms (<=) and 3 ms (#t recounted) on .NET, and 14, 5 and 5 ms on Mono.
            Add(list, "B28", () =>
            {
                // Two chunks: in the game one call's time is not much for 24 MB of strings.
                var strings = new[] { "A = string.rep('x', 4000000)", "B = string.rep('x', 3999999) .. 'x'" };
                var details = new List<string>();
                foreach (var (name, setup, made, size, loop) in new[]
                {
                    ("eq", strings, "return #A + #B", 8000000, "local a, b = A, B while a == b do end"),
                    ("le", strings, "return #A + #B", 8000000, "local a, b = A, B while a <= b do end"),
                    ("len", new[] { "T = {} for i = 1, 100000 do T[i] = i end" }, "return #T", 100000,
                        "local t, n = T while true do t[100000] = nil n = #t t[100000] = 1 end"),
                })
                {
                    var rig = new Rig(realClock: true);
                    var resume = HoldClock(rig);
                    var pack = rig.Load12("case", setup[0]);
                    foreach (var more in setup.Skip(1)) rig.Eval(pack, more);
                    CheckSetup(rig, pack, made, size, name + ", ");
                    resume();
                    var watch = Stopwatch.StartNew();
                    rig.Eval(pack, loop);
                    double ms = watch.Elapsed.TotalMilliseconds;
                    Check.That(rig.Host.Logged("eval aborted: deadline"), name + " not stopped by the clock: " + rig.LastErrors());
                    TimeLimit("b28_" + name + "_ms", ms, 250, true, name + " ");
                    details.Add(name + " " + ms.ToString("F0") + " ms");
                }
                return string.Join(", ", details);
            });

            // table.sort without a comparator compares strings in C#: each comparison is looked at like a script's own.
            Add(list, "B29", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "T = {} for i = 1, 400 do T[i] = (i % 2 == 0) and 'a' or 'b' end");
                rig.Clock.Ticks = () => rig.Clock.Now += rig.Clock.TicksPerMs;
                rig.Eval(pack, "table.sort(T)");
                rig.Clock.Ticks = () => rig.Clock.Now;
                rig.Expect("eval aborted: deadline");
                rig.NextCallWorks(pack);

                rig = new Rig(realClock: true);
                var resume = HoldClock(rig);
                pack = rig.Load12("case", "A = string.rep('x', 4000000)");
                rig.Eval(pack, "local a, b = A, string.rep('x', 3999999) .. 'x' T = {} for i = 1, 200 do T[i] = (i % 2 == 0) and a or b end");
                CheckSetup(rig, pack, "return #T * 10000000 + #T[1] + #T[2]", 2008000000, "");
                resume();
                var watch = Stopwatch.StartNew();
                rig.Eval(pack, "table.sort(T)");
                double ms = watch.Elapsed.TotalMilliseconds;
                rig.Expect("eval aborted: deadline");
                TimeLimit("b29_ms", ms, 250, true, "the sort ");
                return "200 strings of 4 million characters: cut after " + ms.ToString("F0") + " ms";
            });

            Add(list, "B11", () =>
            {
                var rig = new Rig();
                var other = rig.Load12("other", Task12("task.every(0, function() print('other ran') end)"));
                var pack = rig.Start(Rig.Dir12("case",
                    Task12("local s=0 for i=1,30000 do s=s+i end print(s)") + Task12("print('behind')")));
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
                var pack = Case12(rig, SortInSort(100000));
                rig.Expect("aborted: stack");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "B13", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, 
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
                var pack = Case12(rig, SortLoop);
                rig.Expect("aborted: budget");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "B17", () =>
            {
                // The pattern is 498 chars: 199 "a?" is the most KopiLua recurses below MAXCCALLS = 200.
                // The deepest nesting of sort in sort that stays under the cap, then the deepest pattern inside it.
                int low = 1, high = 4000;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    var probe = new Rig();
                    Case12(probe, SortInSort(mid) + " print('fits')");
                    if (probe.Host.Logged("[case] fits")) low = mid;
                    else high = mid - 1;
                }
                var rig = new Rig();
                var pack = Case12(rig, 
                    "local function f(n) if n==0 then print(string.find(('a'):rep(500), ('a?'):rep(199)..('a'):rep(100))) return end " +
                    "local done=false local t={1,2} table.sort(t, function(a,b) if not done then done=true f(n-1) end return a<b end) end " +
                    "f(" + low + ") print('done')");
                bool normal = rig.Host.Logged("[case] done");
                if (!normal) Check.That(rig.Host.Logged("aborted: stack") || rig.Host.Logged("pattern too complex"), rig.LastErrors());
                return "depth " + low + (normal ? " ran" : " " + rig.LastErrors());
            });

            // CLR calling CLR runs no instruction: the charge on every CLR function has to end these.
            Add(list, "B18", () =>
            {
                Aborts("local t=setmetatable({}, {__call=pcall}) pcall(t)", "stack");
                return Aborts("local t=setmetatable({}, {__call=xpcall}) xpcall(t, nil, unpack({}, 1, 1500))", "stack");
            });
            Add(list, "B19", () => Aborts("getmetatable('').__call = pcall; pcall('x')", "stack"));
            Add(list, "B20", () =>
            {
                Aborts("for k in pairs(setmetatable({}, {__pairs=pairs})) do end", "stack");
                return Aborts("for k in ipairs(setmetatable({}, {__ipairs=ipairs})) do end", "stack");
            });
            Add(list, "B21", () => Aborts("tostring(setmetatable({}, {__tostring=tostring}))", "stack"));
            Add(list, "B22", () => Aborts("local x={} for i=1,20000 do x={table.sort,x} end table.sort(x, table.sort)", "stack"));
            Add(list, "B23", () =>
            {
                var rig = new Rig(realClock: true);
                rig.Start(Rig.Dir12("case", Task12("local t=setmetatable({}, {__pairs=pairs}) table.sort({t,t}, pairs)")));
                rig.Frame();    // the main chunk
                var watch = Stopwatch.StartNew();
                rig.Idle();
                double ms = watch.Elapsed.TotalMilliseconds;
                // The clock on most PCs; a fast one uses up the resume's 64 MB first (141 ms on the 2026 desktop with no clock).
                Check.That(rig.Host.Logged("aborted: deadline") || rig.Host.Logged("aborted: memory"), "not stopped: " + rig.LastErrors());
                Check.That(OnMono || ms < 220, "took " + ms + " ms");
                return ms.ToString("F0") + " ms";
            });
            Add(list, "B24", () =>
            {
                var rig = new Rig(realClock: true);
                var pack = rig.Start(Rig.Dir12("case", Task12(
                    "local t={} for i=1,50000 do t[i]=50000-i end for i=1,300 do table.sort(t) end")));
                double longest = 0;
                for (int i = 0; i < 200 && (i == 0 || rig.Busy); i++)
                {
                    var watch = Stopwatch.StartNew();
                    rig.Frame();
                    longest = Math.Max(longest, watch.Elapsed.TotalMilliseconds);
                }
                Check.That(!rig.Busy && pack != null, "still busy");
                rig.Expect("aborted: deadline");
                Check.That(OnMono || longest < 250, "a resume took " + longest + " ms");
                return longest.ToString("F0") + " ms";
            });
        }

        // For gates that time one loop: their setup runs on a stopped clock, so a busy PC can't cut it. The real clock runs
        // again from the call of the returned action.
        private static System.Action HoldClock(Rig rig)
        {
            var real = rig.Clock.Ticks;
            long held = real();
            rig.Clock.Ticks = () => held;
            return () => rig.Clock.Ticks = real;
        }

        // The setup must have run to its end and made what the timed loop works on: two nils are equal too.
        private static void CheckSetup(Rig rig, PackRuntime pack, string made, double size, string name)
        {
            Check.That(pack.Live && !rig.Host.Logged("aborted"), name + "the setup was cut: " + rig.LastErrors());
            var r = rig.Eval(pack, made);
            Check.That(r != null && r.Type == MoonSharp.Interpreter.DataType.Number && r.Number == size,
                name + "the setup didn't make its data (" + made + "): " + rig.LastErrors());
        }

        private static string Aborts(string code, string kind)
        {
            var rig = new Rig();
            var pack = Case12(rig, code);
            rig.Expect("aborted: " + kind);
            rig.NextCallWorks(pack);
            return "";
        }

        // Goes in 3c or moves then: the raw exception needs old packs, 1.2 gives a script error (Stacks12).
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
            rig.S.SessionFaults.Clear();      // the session ended: a faulted pack stays dropped until then
            var again = rig.Start(dir);
            rig.Idle();
            Check.That(again != null && again.Info.State == PackState.Running && rig.Host.Logged("[case] ran"), "a fresh load doesn't run");
            return outcome;
        }
    }
}
