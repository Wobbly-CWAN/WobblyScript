using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The rest of group B: what an error costs in stack while it crosses nested CLR calls. On Windows .NET that was 6 to 14
    // times what the calls themselves took, and it killed the Game Pass game. Linux doesn't show it: run these on win-x64 too.
    internal static partial class GateCases
    {
        private const string Sorts =
            "local function f(n) if n==0 then error('deep') end local t={1,2} " +
            "table.sort(t, function(a,b) f(n-1) return a<b end) end ";
        private const string Iterators =
            "local function f(n) if n==0 then error('deep') end " +
            "for _ in setmetatable({}, {__iterator=function() f(n-1) end}) do end end ";
        private const string Handlers = "local function h() xpcall(function() error('a') end, h) error('b') end xpcall(error, h) ";

        private const int MeasuredThreadBytes = 8 << 20;
        /// <summary>The most a resume may use, on a game thread with about 950 KB left.</summary>
        private const long MostStack = Limits.StackBytes + Limits.UnwindBytes + 96 * 1024;

        // Eight required files inside one another, six sorts in each, and an error in the last.
        private static (string, string)[] RequireChain() => Enumerable.Range(1, 8).Select(i => ("shared/r" + i + ".lua",
            "local function f(k) if k == 0 then " + (i < 8 ? "require('shared/r" + (i + 1) + "')" : "error('deep')") +
            " return end local t = {1,2} table.sort(t, function(a,b) f(k-1) return a<b end) end f(6)")).ToArray();

        private static void Stack(List<GateCase> list)
        {
            // code, and what the log must hold; null when either outcome is right on some runtime
            var shapes = new (string Name, string Code, string Expect)[]
            {
                ("sort", SortInSort(100000), "aborted: stack"),
                ("sort-budget", "local function f(n) if n==0 then " + Forever + " end table.sort({1,2}, function(a,b) f(n-1) end) end f(60)", "aborted: budget"),
                ("sort-error", Sorts + "f(60)", "deep"),
                ("sort-error-caught", Sorts + "local ok, e = pcall(f, 60) log.info('caught', ok, e)", "caught false case/server/main.lua:2: deep"),
                ("lt-sort", "local mt={} local function f() table.sort({setmetatable({},mt), setmetatable({},mt)}) end mt.__lt=function() f() end f()", "aborted: stack"),
                ("gsub", "local function f() string.gsub('a', '.', function() f() end) end f()", "aborted: stack"),
                ("gsub-error", "local function f(n) if n==0 then error('deep') end string.gsub('a', '.', function() f(n-1) end) end f(40)", "deep"),
                ("module-error", "local go=use('test.call',1).go local function f(n) if n==0 then error('deep') end go(function() f(n-1) end) end f(60)", "deep"),
                ("wrap", "local function f() coroutine.wrap(function() f() end)() end f()", "too many live coroutines"),
                ("wrap-sort", "local function s(n) table.sort({1,2}, function() if n>0 then s(n-1) else coroutine.wrap(function() s(5) end)() end end) end s(5)", null),
                ("iterator", Iterators + "f(100000)", "aborted: stack"),
                ("iterator-error", Iterators + "f(100)", null),
                ("handler", Handlers, "aborted: stack"),
                ("require-error", "require('shared/r1')", "deep"),
            };
            Add(list, "B25", () =>
            {
                var details = new List<string>();
                var over = new List<string>();
                foreach (var s in shapes)
                {
                    long used = StackUsed(() =>
                    {
                        var rig = new Rig();
                        var pack = s.Name.StartsWith("require") ? StartFiles(rig, Rig.AddOn(s.Code), RequireChain()) : rig.Case(s.Code);
                        if (s.Expect != null) Check.That(rig.Host.Logged(s.Expect), s.Name + ": no \"" + s.Expect + "\" in: " + rig.LastErrors());
                        rig.NextCallWorks(pack);
                    });
                    details.Add(s.Name + " " + used / 1024);
                    if (used > MostStack) over.Add(s.Name);
                    Record("b25_" + s.Name.Replace('-', '_') + "_kb", used / 1024);
                }
                string text = "KB: " + string.Join(", ", details);
                Check.That(over.Count == 0, "over " + MostStack / 1024 + " KB: " + string.Join(", ", over) + "; " + text);
                return text;
            });

            // Called from deep in someone else's code: less stack is left than when the runtime started.
            Add(list, "B26", () =>
            {
                long left = 1 << 20;
                var rig = new Rig(options: new Options { StackLeft = () => left });
                Check.Equal((long)Limits.StackBytes, rig.S.StackCap, "the cap at the start");
                var pack = rig.Case(SortInSort(60) + " log.info('fits')");
                Check.That(rig.Host.Logged("[case] fits"), "60 levels don't fit: " + rig.LastErrors());
                left = Limits.StackReserveBytes + 32 * 1024;
                rig.Eval(pack, SortInSort(60));
                rig.Expect("aborted: stack");
                left = Limits.StackReserveBytes - 1;
                Check.That(rig.Eval(pack, "log.info('ran') return 1") == null && !rig.Host.Logged("[case] ran"), "it ran with no stack left");
                left = 1 << 20;
                rig.NextCallWorks(pack);
                return "";
            });
        }

        /// <summary>
        /// Runs it on a thread of its own with a large stack and returns how much of that stack was touched: the unused part is
        /// filled with a pattern first.
        /// </summary>
        private static unsafe long StackUsed(Action run)
        {
            long used = 0;
            Exception failure = null;
            var thread = new Thread(() =>
            {
                const long pattern = 0x5AA5C33C5AA5C33C;
                long start;
                long top = (long)&start & ~7L;
                long* bottom = (long*)(top - MeasuredThreadBytes + 512 * 1024);
                for (long* p = (long*)(top - 4096); p >= bottom; p--) *p = pattern;     // downwards: Windows grows a stack page by page
                try { run(); }
                catch (Exception e) { failure = e; }
                long* low = bottom;
                while (*low == pattern) low++;
                used = top - (long)low;
            }, MeasuredThreadBytes);
            thread.Start();
            thread.Join();
            if (failure is GateFailure) throw new GateFailure(failure.Message);
            if (failure != null) throw new GateFailure(failure.ToString());
            return used;
        }
    }
}
