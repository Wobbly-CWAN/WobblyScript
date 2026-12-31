using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // From the review of the small stacks and the task library: what worked in 1.1 and broke, and what no case noticed.
    internal static partial class GateCases
    {
        private const string Deep = "local function deep(n, f) if n == 0 then return f() end local r = deep(n - 1, f) return r end ";

        // The script's own lines for a 1.1 pack and a 1.2 pack: the same, and these.
        private static void AsOld(string code, params string[] lines)
        {
            foreach (var old in new[] { true, false })
            {
                var rig = new Rig();
                var pack = old ? rig.Load("case", "") : rig.Load12("case", "");
                Keep(rig, pack, old ? code.Replace("print(", "log.info(") : code);
                Play(rig, 0.5);
                string api = old ? "1.1" : "1.2";
                Running(rig, pack);
                var said = rig.Host.Logs.Where(l => l.StartsWith("Info [case] ") && !l.Contains("compiled")).Select(l => l.Substring(12)).ToList();
                Check.Equal(string.Join("|", lines), string.Join("|", said), api + "; " + rig.LastErrors());
            }
        }

        private static (Rig, PackRuntime) Code12(string code, double seconds)
        {
            var rig = new Rig();
            var pack = Loaded12(rig, "case");
            Keep(rig, pack, code);
            Play(rig, seconds);
            return (rig, pack);
        }

        private static void Review12(List<GateCase> list)
        {
            Add(list, "XR1-700", () =>
            {
                AsOld(Deep + "print(deep(700, function() local s = string.gsub('abc', '.', function(c) return string.upper(c) end) return s end))", "ABC");
                AsOld(Deep + "print(deep(700, function() local t = {3,1,2} table.sort(t, function(a, b) return rawequal(a, 1) end) return #t end))", "3");
                return "";
            });

            Add(list, "XR2-700", () =>
            {
                AsOld(Deep + "local function less(a, b) error('bad', 0) end print(deep(700, function() local n = 0 " +
                    "local ok, e = pcall(function() table.sort({3,1,2}, function(a, b) return less(a, b) end) end) n = n + 1 print('after', n, ok) " +
                    "return 5 end)) print('end')", "after 1 false", "5", "end");
                return "";
            });

            const string many = "local t = {} for i = 1, 3000 do t[i] = i end ";

            Add(list, "XR3", () =>
            {
                AsOld(many + "print(coroutine.wrap(function(...) return select('#', ...) end)(table.unpack(t)))", "3000");
                return "";
            });

            Add(list, "XR3c", () =>
            {
                AsOld(many + "local function f(...) local a = {...} table.sort(a, function(x, y) return rawequal(x, 1) end) return #a end " +
                    "print(pcall(f, table.unpack(t)))", "true 3000");
                return "";
            });

            Add(list, "XR4", () =>
            {
                var (rig, _) = Code12("local t t = task.every(0.1, function() t:cancel() print('self') task.wait(1) print('STILL WENT ON') end) " +
                    "task.delay(0.5, function() print('outside') t:cancel() end)", 3);
                Says(rig, "[case] self");
                Says(rig, "[case] outside");
                Check.That(!rig.Host.Logged("STILL WENT ON"), "a second cancel didn't end the run");
                return "";
            });

            Add(list, "XR8", () =>
            {
                GC.Collect();
                var rigs = new List<(Rig Rig, PackRuntime Pack)>();
                for (int i = 0; i < 8; i++)
                {
                    var rig = new Rig();
                    rigs.Add((rig, Loaded12(rig, "case")));
                }
                long before = GC.GetTotalMemory(true);
                foreach (var (rig, pack) in rigs) Keep(rig, pack, "coroutine.wrap(function() end)()");
                long grown = GC.GetTotalMemory(true) - before;
                GC.KeepAlive(rigs);
                Check.That(grown < 6 * 1048576, "8 packs with one wrap each: +" + grown / 1048576 + " MB");
                return "+" + grown / 1048576 + " MB";
            });

            const string nothing = "string.gsub('a', '.', function() end) ";

            Add(list, "XR17", () =>
            {
                var (rig, pack) = Code12("task.spawn(function() for k in setmetatable({}, {__iterator = function() " + nothing +
                    "task.wait(0.1) return next, {b=1} end}) do end print('end') end)", 1);
                rig.Expect("task.wait doesn't work inside table.sort, string.gsub or __tostring");
                Check.That(!rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), rig.LastErrors());
                Running(rig, pack);
                return "";
            });

            Add(list, "XR18", () =>
            {
                var (rig, pack) = Code12("task.spawn(function() xpcall(function() error('x') end, function(e) " + nothing +
                    "task.wait(0.1) print('in h') return 'h' end) end)", 1);
                rig.Expect("aborted: stack");
                Check.That(!rig.Host.Logged("[case] in h") && !rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), rig.LastErrors());
                Running(rig, pack);
                return "";
            });

            Add(list, "XR-reload", () =>
            {
                const string main = "task.wait(1) print('went on')";
                var rig = new Rig();
                Started12(rig, "case", main);
                rig.S.UnloadAll("reload");
                var again = Started12(rig, "case", main);
                Running(rig, again);
                Play(rig, 1.5);
                Once(rig, "[case] went on");
                return "";
            });

            // What a joined player's command makes is theirs, however it comes to run.
            Add(list, "XR-remote", () =>
            {
                const string waits = "function() task.wait(60) end";
                var shapes = new (string Name, string Code)[]
                {
                    ("a delay", "task.delay(0.1, " + waits + ")"),
                    ("a handler", "players.left:connect(" + waits + ")"),
                    ("a teleport's done", "players.find('2'):teleport(position.new(1, 2, 3), { done = " + waits + " })"),
                };
                foreach (var (name, code) in shapes)
                {
                    var rig = new Rig();
                    rig.Approved.Add("case/players.control");
                    rig.Host.AddPlayer(2, "Bob", false);
                    rig.Host.TeleportsNow = true;
                    var pack = Started12(rig, "case", "commands.register{ id = 'go', who = 'everyone', run = function() " + code + " end }",
                        Permits("players.control"));
                    Check.Equal("sent to case", Cmd(rig, 2, "go", true), name);
                    Play(rig, 0.5);
                    if (name == "a handler")
                    {
                        rig.S.RaisePlayer("player_left", 9, new PlayerInfo { Name = "N" });
                        rig.Idle();
                    }
                    Check.Equal(1, pack.PausedRemote, name + "; " + rig.LastErrors());
                }
                // A timer that hasn't fired says whose it is, too.
                var last = new Rig();
                last.Host.AddPlayer(2, "Bob", false);
                var made = Started12(last, "case", "commands.register{ id = 'go', who = 'everyone', run = function() task.delay(60, " + waits + ") end }");
                Cmd(last, 2, "go", true);
                Check.That(made.Scopes.SelectMany(s => s.Timers.Values).Single().FromRemote, "the timer");
                return "";
            });

            Add(list, "XR-raw", () =>
            {
                // MoonSharp's math.random throws a raw ArgumentOutOfRangeException for this range: nothing to do with the stack.
                var (rig, pack) = Code12("math.random(1, 2147483647)", 0.1);
                Check.Equal("internal error in the script engine: ArgumentOutOfRangeException", pack.Info.Reason, rig.LastErrors());
                return "";
            });

            Add(list, "XR-stop", () =>
            {
                var rig = new Rig();
                var pack = Started12(rig, "case", "modes.register{ id = 'm', on_start = function() end, " +
                    "on_stop = function() local function f(n) return 1 + f(n + 1) end f(1) end }");
                SwitchTo(rig, "case:m");
                SwitchTo(rig, "none");
                Check.Equal("case/server/main.lua:1: stack overflow (a function that keeps calling itself?)", pack.Info.Reason, rig.LastErrors());
                return "";
            });

            Add(list, "XR-clock", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.unseated:connect(function() end)");
                pack.Pool.Clear();
                rig.S.RaisePlayer("player_unseated", 9, new PlayerInfo { Name = "N" });
                rig.Frame();
                Check.That(pack.FrameAlloc > 150_000, "the frame's allocations: " + pack.FrameAlloc);
                return pack.FrameAlloc / 1024 + " KB";
            });

            Add(list, "XR-fallback", () =>
            {
                var rig = new Rig(options: new Options { Stacks = new CoStacks("m_ValueStack") });
                var packs = Enumerable.Range(1, 5).Select(i => Loaded12(rig, "p" + i)).ToList();
                for (int i = 0; i < 4; i++) Sleep(rig, packs[i], 16, 100);
                Check.Equal(64, packs.Sum(p => p.Paused), "asleep; " + rig.LastErrors());
                Sleep(rig, packs[4], 1, 100);
                rig.Expect("task.wait: 64 functions of all scripts are waiting already");
                var other = new Rig(options: new Options { Stacks = new CoStacks("m_ValueStack") });
                other.Host.AddPlayer(2, "Bob", false);
                var pack = Started12(other, "case", "commands.register{ id = 'go', who = 'everyone', run = function() " +
                    "for i = 1, 9 do task.spawn(function() task.wait(100) end) end end }");
                Cmd(other, 2, "go", true);
                Play(other, 0.5);
                Check.Equal(8, pack.PausedRemote, "of a joined player; " + other.LastErrors());
                other.Expect("task.wait: joined players' commands have 8 functions waiting already");
                return "";
            });

            const string leftover = "for x in coroutine.wrap(function() for i = 1, 9 do coroutine.yield(i) end end) do break end ";

            (Rig, PackRuntime) Joined(string body)
            {
                var rig = new Rig();
                rig.Host.AddPlayer(2, "Bob", false);
                var pack = Started12(rig, "case", "commands.register{ id = 'gen', who = 'everyone', run = function() " + body + " end }");
                for (int i = 0; i < 100; i++) Cmd(rig, 2, "gen", true);
                return (rig, pack);
            }

            // A joined player's commands leave coroutines behind: the pack's own code can still make some.
            Add(list, "XR-co-joined", () =>
            {
                var (rig, pack) = Joined(leftover);
                Keep(rig, pack, "print('own', (pcall(coroutine.create, function() end)))");
                Says(rig, "[case] own true");
                // Held ones can't be collected: they stop at the joined players' share, and the rest is the pack's.
                var (held, other) = Joined("kept = kept or {} kept[#kept + 1] = coroutine.create(function() end)");
                Check.Equal(32, other.OwnCoroutines(), "of joined players; " + held.LastErrors());
                held.Expect("joined players' commands have too many live coroutines (max 32)");
                Keep(held, other, "own = {} for i = 1, 32 do own[i] = coroutine.create(function() end) end print('made')");
                Says(held, "[case] made");
                Refuses(held, other, "coroutine.create(function() end)", "too many live coroutines (max 64)");
                Running(held, other);
                return "";
            });

            Add(list, "XR-co-own", () =>
            {
                // The script holds each coroutine until core asks for a collection, so none can go before that: a collection
                // .NET or Mono happens to make by itself frees nothing, and without core's the limit is reached every time.
                var options = new Options();
                var rig = new Rig(options: options);
                var pack = Loaded12(rig, "case");
                int asked = 0;
                options.Collect = () =>
                {
                    asked++;
                    pack.Script.Globals.Get("held").Table.Clear();
                    GC.Collect();
                };
                Keep(rig, pack, "held = {} for i = 1, 100 do held[i] = coroutine.wrap(function() for n = 1, 9 do " +
                    "coroutine.yield(n) end end) for x in held[i] do break end end print('looped', 100)");
                Says(rig, "[case] looped 100");
                Check.Equal(1, asked, "collections");
                return pack.OwnCoroutines() + " left";
            });

            Add(list, "XR-woken", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Sleep(rig, pack, 256, 5);
                Keep(rig, pack, "players.unseated:connect(function() task.wait(1) end)");
                // The event is queued ahead of the 256 that wake in the same frame: they still count.
                rig.Host.Time += 10;
                rig.S.RaisePlayer("player_unseated", 9, new PlayerInfo { Name = "N" });
                rig.Idle();
                rig.Expect("task.wait: 256 functions of this script are waiting already");
                Check.Equal(256.0, LuaNumber(pack, "woke"), "woke");
                return "";
            });
        }
    }
}
