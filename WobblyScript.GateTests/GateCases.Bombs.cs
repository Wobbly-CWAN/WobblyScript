using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group C: single-instruction bombs.
    internal static partial class GateCases
    {
        private const string Doubling = "local x='a' for i=1,40 do x=x..x end";

        private static bool OnMono => Type.GetType("Mono.Runtime") != null;

        private static string Task12(string code) => "task.spawn(function()\n" + code + "\nend)\n";

        /// <summary>A 1.2 pack that runs the code in a task of its own, so an error there leaves the pack running.</summary>
        private static PackRuntime Case12(Rig rig, string code)
        {
            var pack = Started12(rig, "case", Task12(code));
            Check.That(!rig.Busy, "still busy after 200 frames");
            return pack;
        }

        // The code must end with a script error containing the text, and leave the pack usable.
        private static string Refused(string code, string text)
        {
            var rig = new Rig();
            var pack = Case12(rig, code);
            rig.Expect(text);
            rig.NextCallWorks(pack);
            return "";
        }

        private static string Outcome(Rig rig) =>
            rig.Host.Logged("aborted: memory") ? "memory" : rig.Host.Logged("aborted: budget") ? "budget" : "none: " + rig.LastErrors();

        private static string Bomb(Options options, string code, params string[] allowed)
        {
            var rig = new Rig(options: options);
            var pack = Case12(rig, code);
            var outcome = Outcome(rig);
            Check.That(allowed.Contains(outcome), outcome);
            rig.NextCallWorks(pack);
            return outcome;
        }

        // Runs the code in a fresh pack and notes it unless the script logged exactly these lines and the pack still works.
        private static void Differs(List<string> wrong, string label, string code, params string[] expected)
        {
            var rig = new Rig();
            var pack = Case12(rig, code);
            var got = rig.Host.Logs.Where(l => l.StartsWith("Info [case] ") && !l.Contains("] compiled ")).Select(l => l.Substring(5)).ToList();
            if (!got.SequenceEqual(expected) || pack.Info.State != PackState.Running)
                wrong.Add(label + " -> " + string.Join(" / ", got) + " (" + pack.Info.State + ") " + rig.LastErrors());
        }

        private static void Bombs(List<GateCase> list)
        {
            Add(list, "C1", () => Refused("string.rep('x',1e9)", "too long"));
            Add(list, "C2", () => Refused("('ab'):rep(2^30)", "too long"));
            Add(list, "C3", () =>
            {
                var rig = new Rig();
                var watch = Stopwatch.StartNew();
                Case12(rig, "print('[' .. string.rep('',1e9) .. ']')");
                Check.That(rig.Host.Logged("[case] []"), rig.LastErrors());
                Check.That(watch.ElapsedMilliseconds < 2000, "slow: " + watch.ElapsedMilliseconds);
                return "";
            });
            // Mono's collector says nothing about Boehm's: there the outcome is only recorded.
            Add(list, "C4", () => Bomb(null, Doubling, OnMono ? new[] { "memory", "budget" } : new[] { "memory" }));
            Add(list, "C4b", () =>
            {
                var options = new Options { MeterKind = MeterKind.Heap };
                if (!OnMono) return Bomb(options, Doubling, "memory");
                var rig = new Rig(options: options);
                Case12(rig, "local x='a' for i=1,26 do x=x..x end print(#x)");
                return "recorded: " + Outcome(rig);
            });
            Add(list, "C5", () =>
            {
                Refused("unpack({},1,1e7)", "too many");
                return Refused("table.unpack({},1,1e7)", "too many");
            });
            Add(list, "C6", () => Refused("string.byte(('x'):rep(100000),1,-1)", "too many"));
            Add(list, "C7", () => Refused("local t={} for i=1,50001 do t[i]=i end table.sort(t)", "too many"));
            Add(list, "C8", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "T={} for i=1,50000 do T[i]=(i*7919)%50021 end");
                var watch = Stopwatch.StartNew();
                rig.Eval(pack, "table.sort(T)");
                long ms = watch.ElapsedMilliseconds;
                var sorted = rig.Eval(pack, "for i=2,#T do if T[i-1] > T[i] then return false end end return #T");
                Check.That(sorted != null && sorted.Number == 50000, "not sorted: " + rig.LastErrors());
                TimeLimit("c8_ms", ms, 1500, !OnMono, "");
                return ms + " ms";
            });
            Add(list, "C9", () =>
            {
                var rig = new Rig();
                Case12(rig, "local t={} for i=1,1000 do t[i]=i%7 end table.sort(t, function() return true end) print('finished')");
                Check.That(rig.Host.Logged("[case] finished"), rig.LastErrors());
                return "";
            });
            Add(list, "C10", () => Refused("local s=('x'):rep(64) local t={} for i=1,70000 do t[i]=s end table.concat(t)", "too long"));
            Add(list, "C11", () => Refused("table.concat(setmetatable({}, {__index=function() return 'x' end}), '', 1, 3)", "aren't supported"));
            Add(list, "C12", () => Refused("table.insert(setmetatable({}, {__len=function() return 2^31 end}), 1)", "aren't supported"));
            Add(list, "C13", () => Refused("local t={} for i=1,100001 do t[i]=i end table.insert(t, 1, 0)", "too many"));
            Add(list, "C14", () => Refused(
                "local s=('x'):rep(100000) local big={} for i=1,1000 do big[i]=s end string.format(('%s'):rep(1000), unpack(big))", "too long"));
            Add(list, "C15", () =>
            {
                var details = new List<string>();
                foreach (var call in new[]
                {
                    "string.find(s, '.-.-.-.-.-.-.-.-b')", "string.match(s, '(a*)*b')", "string.gsub(s, '(a*)*b', '')",
                })
                {
                    var rig = new Rig();
                    var pack = Case12(rig, "S=('a'):rep(19000)");
                    var watch = Stopwatch.StartNew();
                    rig.Eval(pack, "local s=S " + call);
                    long ms = watch.ElapsedMilliseconds;
                    details.Add(ms + " ms");
                    TimeLimit("c15_" + details.Count + "_ms", ms, 100, !OnMono, call + " ");
                }
                Refused("string.find(('a'):rep(65537), 'b.')", "too long");
                return string.Join(", ", details);
            });
            Add(list, "C16", () => Refused("local s=('x'):rep(65536) string.gsub(s, '.', ('y'):rep(64))", "too long"));
            Add(list, "C17", () => Refused("local t={} for i=1,10000 do t[i]=coroutine.create(function() end) end", "too many live coroutines"));
            Add(list, "C18", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "local t={} for i=1,1e8 do t[i]=i end");
                var outcome = Outcome(rig);
                Check.That(OnMono || outcome == "memory" || outcome == "budget", outcome);
                rig.NextCallWorks(pack);
                return outcome;
            });

            Add(list, "C19", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "string.gsub(('x'):rep(100), 'x', {x = ('v'):rep(1000000)})");
                rig.Expect("too long");
                Check.That(OnMono || pack.TotalAlloc < 64L << 20, "allocated " + pack.TotalAlloc);
                rig.NextCallWorks(pack);
                return (pack.TotalAlloc >> 20) + " MB";
            });
            Add(list, "C20", () => Refused("string.gsub(('x1000000'):rep(300), '(x)(%d+)', string.rep)", "too long"));
            Add(list, "C21", () => Refused("string.gsub(('y'):rep(65536), '()', ('%1'):rep(31))", "too long"));
            Add(list, "C22", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "");
                var r = rig.Eval(pack,
                    "local r, n = string.gsub('hello world from lua', '(%w+)', {hello = 'HI', lua = 5.5}) " +
                    "local r2 = string.gsub('abc', '%w', function(c) return c:upper() .. '.' end) " +
                    "local r3 = ('x = $x, y = $y'):gsub('%$(%w+)', {x = 1}) " +
                    "local r4 = string.gsub('abc', '()', '%1') " +
                    "return r .. ' ' .. n .. ' | ' .. r2 .. ' | ' .. r3 .. ' | ' .. r4");
                Check.That(r != null, rig.LastErrors());
                Check.Equal("HI world from 5.5 4 | A.B.C. | x = 1, y = $y | 1a2b3c4", r.String, "gsub");
                return "";
            });
            Add(list, "C23", () => Refused("string.gsub('a', 'a', players.all()[1])", "string/function/table expected"));
            Add(list, "C24", () =>
            {
                Refused("string.format('%q', ('\\0'):rep(600000))", "too long");
                var rig = new Rig();
                var pack = Case12(rig, "local s = string.format('%q', ('\\0'):rep(400000)) print(#s > 400000)");
                Check.That(rig.Host.Logged("[case] true"), "400 KB: " + rig.LastErrors());
                return "";
            });
            Add(list, "C25", () =>
            {
                Refused("string.find(('a'):rep(4097), '%bab')", "for a %b pattern");
                var rig = new Rig(realClock: true);
                var pack = Case12(rig, "S=('a'):rep(4096)");
                MoonSharp.Interpreter.DynValue r = null;
                long ms = long.MaxValue;
                for (int i = 0; i < 3 && (i == 0 || ms >= 150); i++)     // the best of three: a busy PC isn't a slow matcher
                {
                    var watch = Stopwatch.StartNew();
                    r = rig.Eval(pack, "return S:find('%bab')");
                    ms = Math.Min(ms, watch.ElapsedMilliseconds);
                }
                Check.That(!rig.Host.Logged("subject too long"), "refused at 4096: " + rig.LastErrors());
                // In the game's Mono one search takes long enough that either guard can be the first to stop it.
                bool late = OnMono && rig.Host.Logged("aborted: deadline");
                Check.That(r != null || rig.Host.Logged("aborted: memory") || late, "4096: " + rig.LastErrors());
                Check.That(OnMono || ms < 150, "%b on 4096 took " + ms + " ms");
                return ms + " ms " + (r != null ? "finished" : late ? "deadline" : "memory");
            });
            Add(list, "C26", () =>
            {
                var details = new List<string>();
                foreach (var (subject, call) in new[]
                {
                    ("('a'):rep(65536)", "string.match(S, ('a'):rep(511)..'b')"),
                    ("(('a'):rep(150)..'c'):rep(430)", "string.find(S, 'a*b')"),
                    ("('a'):rep(65536)", "string.gsub(S, 'a*b', '')"),
                    ("('a'):rep(65536)", "string.gmatch(S, 'a*b')"),
                })
                {
                    var rig = new Rig();
                    var pack = Case12(rig, "S=" + subject);
                    var watch = Stopwatch.StartNew();
                    rig.Eval(pack, call);
                    long ms = watch.ElapsedMilliseconds;
                    details.Add(ms + " ms");
                    rig.Expect("subject too long for this pattern");
                    Check.That(ms < 100, call + " took " + ms + " ms");
                    rig.NextCallWorks(pack);
                }
                return string.Join(", ", details);
            });
            Add(list, "C32", () =>
            {
                Refused("local s = ('a'):rep(65537) return s:find(('a'):rep(511)..'b', 1, true)", "for this plain search");
                Refused("local s = ('a'):rep(4000000) return s:find('aaaaaaaab', 1, true)", "for this plain search");
                var rig = new Rig();
                var pack = Case12(rig, "");
                var r = rig.Eval(pack, "return ((('a'):rep(4000000) .. 'bc'):find('bc', 1, true))");
                Check.That(r != null && r.Number == 4000001, "a short pattern in a long subject: " + rig.LastErrors());
                return "";
            });
            Add(list, "C27", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "");
                var r = rig.Eval(pack,
                    "local a = ('a'):rep(65536):find(('a'):rep(511)..'b', 1, true) " +
                    "local b = ('a'):rep(65536):find('ab') " +
                    "local n = select(2, ('word '):rep(3800):gsub('%s+', ' ')) " +
                    "local words = {} for w in string.gmatch('a bb c', '%a+') do words[#words+1] = w end " +
                    "return tostring(a) .. ' ' .. tostring(b) .. ' ' .. n .. ' ' .. table.concat(words, ',')");
                Check.That(r != null, rig.LastErrors());
                Check.Equal("nil nil 3800 a,bb,c", r.String, "patterns");
                return "";
            });
            Add(list, "C28", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "");
                var r = rig.Eval(pack, "return string.gmatch('ab', 'a')");
                Check.That(r != null && r.Type == MoonSharp.Interpreter.DataType.ClrFunction, "no iterator: " + rig.LastErrors());
                Check.That(pack.Charged.Contains(r.Callback), "the gmatch iterator doesn't charge");
                // Listed isn't enough: called with the guard disarmed, its Charge() throws.
                var kind = "none";
                try { r.Callback.Invoke(null, new MoonSharp.Interpreter.DynValue[0]); }
                catch (ScriptAbort e) { kind = e.Kind; }
                Check.Equal("unarmed", kind, "the gmatch iterator with the guard disarmed");
                return "";
            });
            Add(list, "C29", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "");
                foreach (var call in new[] { "coroutine.create, pcall", "coroutine.wrap, tostring" })
                {
                    var r = rig.Eval(pack, "local ok, e = pcall(" + call + ") return tostring(ok) .. ' ' .. tostring(e)");
                    Check.That(r != null, rig.LastErrors());
                    Check.That(r.String.StartsWith("false ") && r.String.Contains("needs a Lua function"), call + ": " + r.String);
                }
                Check.Equal(PackState.Running, pack.Info.State, "state");
                rig.NextCallWorks(pack);
                return "";
            });
            // The script log: 100 lines at once, then 20 a second; what's dropped is counted and said once.
            Add(list, "C31", () =>
            {
                var rig = new Rig();
                var pack = Case12(rig, "");
                Func<string, int> lines = tag => rig.Host.LogCount("] " + tag + " ");
                rig.Eval(pack, "for i = 1, 101 do print('first ' .. i) end");
                Check.Equal(100, lines("first"), "a burst");
                Check.That(!rig.Host.Logged("first 101"), "the 101st line was logged");
                Check.Equal(0, rig.Host.LogCount("log lines dropped"), "dropped lines said at once");
                rig.Host.Time += 1.001 - Rig.FrameSeconds;     // the eval's frame is the rest
                rig.Eval(pack, "for i = 1, 30 do print('second ' .. i) end");
                Check.Equal(20, lines("second"), "after one second");
                Check.Equal(1, rig.Host.LogCount("1 log lines dropped"), "the dropped line");
                Check.Equal(1, rig.Host.LogCount("log lines dropped"), "dropped lines said");
                rig.Host.Time += 60;
                rig.Eval(pack, "for i = 1, 150 do print('third ' .. i) end");
                Check.Equal(100, lines("third"), "a long quiet time still allows one burst");
                Check.Equal(1, rig.Host.LogCount("10 log lines dropped"), "the second eval's drops");
                return "";
            });
            // pcall and xpcall given a builtin or module function: each case by exact output, in the task's own body and
            // inside a coroutine, with the caller's locals read back afterwards.
            Add(list, "C30", () =>
            {
                const string setup =
                    "local go = use('test.call').go " +
                    "local function f() error('boom') end " +
                    "local function h() return 'h' end " +
                    "local function saw(ok, e) return tostring(ok) .. ' ' .. tostring(tostring(e):find('boom') ~= nil) end ";
                var cases = new (string Code, string Out)[]
                {
                    ("print(saw(pcall(table.sort, {2,1}, f)))", "false true"),
                    ("print(saw(pcall(string.gsub, 'abc', 'b', f)))", "false true"),
                    ("print(saw(pcall(coroutine.wrap(f))))", "false true"),
                    ("print(pcall(('abc'):gmatch('b')))", "true b"),
                    ("print(saw(pcall(go, f)))", "false true"),
                    ("print(xpcall(table.sort, h, {2,1}, f))", "false h"),
                    ("print(xpcall(string.gsub, h, 'abc', 'b', f))", "false h"),
                    ("print(xpcall(coroutine.wrap(f), h))", "false h"),
                    ("print(xpcall(('abc'):gmatch('b'), h))", "true b"),
                    ("print(xpcall(go, h, f))", "false h"),
                    ("local ok, x, y = pcall(pcall, table.sort, {2,1}, f) print(ok, saw(x, y))", "true false true"),
                    ("local ok, x, y = pcall(xpcall, go, h, f) print(ok, x, y)", "true false h"),
                    ("local ok, x, y = xpcall(pcall, h, string.gsub, 'a', 'a', f) print(ok, x, y)", "true false h"),
                    ("print(pcall(function() local r = saw(pcall(go, f)) return r .. ' ' .. saw(pcall(table.sort, {2,1}, f)) end))",
                        "true false true false true"),
                    ("print(saw(pcall(table.sort, {2,1}, function() pcall(string.gsub, 'a', 'a', f) f() end)))", "false true"),
                    ("print(saw(pcall(go, function() pcall(go, f) f() end)))", "false true"),
                    ("print(pcall(string.gsub, 'abc', 'b', function() return 'X' end))", "true aXc 1"),
                    ("print(pcall(go, function() return 1, nil, 3 end))", "true 1 nil 3"),
                    ("print(xpcall(select, h, '#', nil, nil))", "true 2"),
                    // A callable table whose __call is a builtin or module function (the table comes first), and no arguments.
                    ("print(saw(pcall(setmetatable({2,1}, {__call=table.sort}), f)))", "false true"),
                    ("print(xpcall(setmetatable({2,1}, {__call=table.sort}), h, f))", "false h"),
                    ("print(saw(pcall(setmetatable({}, {__call=coroutine.wrap(f)}))))", "false true"),
                    ("print(pcall(setmetatable({}, {__call=coroutine.wrap(function(t, x) return type(t), x end)}), 7))", "true table 7"),
                    ("print(xpcall(setmetatable({}, {__call=coroutine.wrap(f)}), h))", "false h"),
                    ("print(pcall(setmetatable({}, {__call=rawlen}), 1))", "true 0"),
                    ("print(saw(pcall(setmetatable({}, {__call=function(_, g) return go(g) end}), f)))", "false true"),
                    ("print(pcall(error, 'x'))", "false x"),
                    ("print(pcall(assert, false, 'm'))", "false m"),
                    ("print(xpcall(error, function(m) return 'h:' .. m end, 'x'))", "false h:x"),
                    ("print(pcall(pcall))", "true false attempt to pcall a non-function"),
                    ("local ok, e = pcall(function() pcall() end) print(ok, e)", "false case/server/main.lua:2: bad argument #1 to 'pcall' (value expected)"),
                    ("local ok, e = pcall(function() xpcall() end) print(ok, e)", "false case/server/main.lua:2: bad argument #1 to 'xpcall' (value expected)"),
                    // Ordinary Lua functions: the values MoonSharp gave before the shim.
                    ("print(pcall(function() return 1, nil, 3 end))", "true 1 nil 3"),
                    ("print(pcall(function(...) return select('#', ...), ... end, nil, nil))", "true 2 nil nil"),
                    ("print(pcall(function() error('x') end))", "false case/server/main.lua:2: x"),
                    ("print(pcall(function() error('x', 0) end))", "false x"),
                    ("print(xpcall(function() error('x') end, function(m) return 'h:' .. m end))",
                        "false h:case/server/main.lua:2: x"),
                    ("print(xpcall(function(v) return v end, h, 5))", "true 5"),
                };
                var wrong = new List<string>();
                foreach (var (code, expected) in cases)
                    foreach (var inCoroutine in new[] { false, true })
                    {
                        var body = "local a, b = 'A', 'B' " + code + " print('END', a, b)";
                        if (inCoroutine) body = "coroutine.wrap(function() " + body + " end)()";
                        Differs(wrong, code + (inCoroutine ? " [coroutine]" : ""), setup + body, "[case] " + expected, "[case] END A B");
                    }
                Check.That(wrong.Count == 0, wrong.Count + " of " + cases.Length * 2 + " wrong: " + string.Join(" ;; ", wrong));

                // What a pack reaches as pcall and xpcall still charges the guard.
                var guarded = new Rig();
                var pack = Case12(guarded, "");
                foreach (var name in new[] { "pcall", "xpcall" })
                {
                    var r = guarded.Eval(pack, "return rawget(_G, '" + name + "')");
                    Check.That(r != null && pack.Charged.Contains(r.Callback), name + " doesn't charge");
                    var kind = "none";
                    try { r.Callback.Invoke(null, new MoonSharp.Interpreter.DynValue[0]); }
                    catch (ScriptAbort e) { kind = e.Kind; }
                    Check.Equal("unarmed", kind, name + " with the guard disarmed");
                }
                return cases.Length * 2 + " cases";
            });
        }
    }
}
