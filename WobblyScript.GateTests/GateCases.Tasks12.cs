using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // task for packs of 1.2: waits, cancel, and the limits on paused functions.
    internal static partial class GateCases
    {
        private static int Count(Rig rig, string line) => rig.Host.LogCount(line);

        // Whole frames: <see cref="Seconds"/> takes 0.1 s ones.
        private static void Play(Rig rig, double seconds) => rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));

        private static void Once(Rig rig, string line) => Check.Equal(1, Count(rig, line), line + "; " + rig.LastErrors());

        // Every item runs once, so nothing is left to do when this returns, except what sleeps or waits for its time.
        private static PackRuntime Loaded12(Rig rig, string id, string extra = "")
        {
            var pack = rig.Load12(id, "", extra);
            Check.Equal(PackState.Running, pack.Info.State, id + ": " + rig.LastErrors());
            return pack;
        }

        /// <summary>So many functions of this pack put to sleep, past the cap of the queue: a fired timer isn't counted in it.</summary>
        private static void Sleep(Rig rig, PackRuntime pack, int n, double seconds)
        {
            Keep(rig, pack, "for i = 1, " + n + " do task.delay(0, function() task.wait(" + seconds + ") woke = (woke or 0) + 1 end) end");
            rig.Run(10);
        }

        private static List<double> Numbers(PackRuntime pack, string name) =>
            pack.Script.Globals.Get(name).Table.Values.Select(v => v.Number).ToList();

        private static void Tasks12(List<GateCase> list)
        {
            Add(list, "CS1", () =>
            {
                var rig = new Rig();
                Loaded12(rig, "warm");
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.unseated:connect(function(p) task.wait(60) end)");
                long start = GC.GetTotalMemory(true);
                for (int i = 0; i < 256; i++) rig.S.RaisePlayer("players.unseated", (uint)(1000 + i), new PlayerInfo { Name = "P" + i });
                rig.Run(100);
                Check.Equal(256, pack.Paused, "asleep; " + rig.LastErrors());
                long asleep = GC.GetTotalMemory(true) - start;
                Play(rig, 62);
                long after = GC.GetTotalMemory(true) - start;
                Check.That(pack.Paused == 0 && pack.Info.State == PackState.Running, "still asleep: " + rig.LastErrors());
                string mb = "asleep +" + asleep / 1048576 + " MB, after +" + after / 1048576 + " MB";
                Check.That(asleep < 60 * 1048576 && after < 10 * 1048576, mb);
                return mb;
            });

            Add(list, "CS5", () =>
            {
                const string warning = "scripts can have 16 paused functions instead of 256: this MoonSharp has no m_ValueStack";
                var rig = new Rig(options: new Options { Stacks = new CoStacks("m_ValueStack") });
                var pack = Loaded12(rig, "case");
                Loaded12(rig, "second");
                Once(rig, warning);
                Sleep(rig, pack, 16, 5);
                Check.Equal(16, pack.Paused, "asleep; " + rig.LastErrors());
                Sleep(rig, pack, 1, 5);
                rig.Expect("task.wait: 16 functions of this script are waiting already");
                Check.Equal(16, pack.Paused, "asleep after the 17th");
                Play(rig, 6);
                Check.Equal(16.0, LuaNumber(pack, "woke"), "woke");
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                return "";
            });

            Add(list, "TK1", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/players.control");
                var dir = Rig.Dir12("case",
                    "util = require('shared/util') " +
                    "commands.register{ id = 'go', who = 'host', run = function() task.wait(0.1) print('in command') end } " +
                    "modes.register{ id = 'm', on_start = function() task.wait(0.1) print('in on_start') end } " +
                    "task.wait(0.1) print('in main')", Permits("players.control"));
                dir.Memory["shared/util.lua"] = System.Text.Encoding.UTF8.GetBytes(
                    "return { go = function() task.wait(0.1) print('in required') end }");
                rig.Host.TeleportsNow = true;
                var pack = rig.Start(dir);
                Play(rig, 1);
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                Keep(rig, pack,
                    "task.spawn(function() task.wait(0.1) print('in spawn') end) " +
                    "task.delay(0.1, function() task.wait(0.1) print('in delay') end) " +
                    "local e e = task.every(0.1, function() e:cancel() task.wait(0.1) print('in every') end) " +
                    "task.spawn(function() local ok, why = pcall(function() task.wait(0.1) error('after', 0) end) print('in pcall', ok, why) end) " +
                    "task.spawn(function() util.go() end) " +
                    "task.spawn(function() local t = setmetatable({}, { __index = function(_, k) task.wait(0.1) return k end }) print('in index', t.abc) end) " +
                    "task.spawn(function() table.sort({ 2, 1 }) task.wait(0.1) print('in after-sort') end) " +
                    "task.spawn(function() players.find('1'):teleport(position.new(1, 2, 3), { done = function() task.wait(0.1) print('in done') end }) end)");
                Cmd(rig, 1, "go", isHost: true);
                rig.S.RequestMode("case:m");
                Play(rig, 2);
                foreach (var line in new[] { "main", "command", "on_start", "spawn", "delay", "every", "pcall false after", "required", "index abc",
                    "after-sort", "done" })
                    Once(rig, "[case] in " + line);
                return "";
            });

            Add(list, "TK2", () =>
            {
                const string nested = "task.wait doesn't work inside table.sort, string.gsub or __tostring";
                const string top = "task.wait doesn't work at the top of a required file; put it in a function and call that from main.lua";
                var rig = new Rig();
                var dir = Rig.Dir12("case", "modes.register{ id = 'm', on_start = function() end, " +
                    "on_stop = function() print('stop', pcall(function() task.wait() end)) end }");
                dir.Memory["shared/top.lua"] = System.Text.Encoding.UTF8.GetBytes(
                    "local ok, why = pcall(function() task.wait() end) print('top', ok, why) return 1");
                var pack = rig.Start(dir);
                rig.Idle();
                rig.S.RequestMode("case:m");
                rig.Idle();
                rig.S.RequestMode("none");
                rig.Idle();
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] stop false") && l.EndsWith("task.wait doesn't work here: the mode or the world is ending")),
                    "on_stop: " + string.Join(" | ", rig.Host.Logs));
                Keep(rig, pack, "require('shared/top')");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] top false") && l.EndsWith(top)), "required: " + rig.LastErrors());
                Refuses(rig, pack, "coroutine.wrap(function() task.wait() end)()",
                    "task.wait doesn't work in a coroutine the script made; use task.spawn(fn) for a function that waits");
                Refuses(rig, pack, "table.sort({ 2, 1 }, function(a, b) task.wait() return a < b end)", nested);
                Refuses(rig, pack, "string.gsub('a', '.', function() task.wait() end)", nested);
                Refuses(rig, pack, "table.sort({ 2, 1 }, function(a, b) string.gsub('a', '.', function() return 'b' end) task.wait() return a < b end)",
                    nested);
                Keep(rig, pack, "task.spawn(function() string.gsub('a', '.', function() end) task.wait(0.1) print('went on') end)");
                // tostring hands __tostring back to MoonSharp as a tail call, so it isn't nested and can wait.
                Keep(rig, pack, "task.spawn(function() print(tostring(setmetatable({}, { __tostring = function() task.wait(0.1) " +
                    "return 'waited in __tostring' end }))) end)");
                Play(rig, 0.3);
                Once(rig, "[case] went on");
                Once(rig, "[case] waited in __tostring");
                Keep(rig, pack, "task.spawn(function() coroutine.yield() end)");
                rig.Expect("attempt to yield out of a handler");
                Check.Equal(0, Sleepers(pack), "a raw yield sleeps");
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                return "";
            });

            Add(list, "TK3", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "task.spawn(function() a = task.wait() end)");
                Check.Equal(1, Sleepers(pack), "asleep");
                rig.Frame();
                Check.That(Math.Abs(LuaNumber(pack, "a") - Rig.FrameSeconds) < 0.001, "one frame answered " + LuaNumber(pack, "a"));
                Keep(rig, pack, "task.spawn(function() b = task.wait(1) end)");
                Play(rig, 1.2);
                double b = LuaNumber(pack, "b");
                Check.That(b >= 1 && b <= 1.1, "waited 1: " + b);
                Keep(rig, pack, "task.spawn(function() c = task.wait(1) end)");
                rig.Host.Time += 3;
                rig.Frame();
                double c = LuaNumber(pack, "c");
                Check.That(c >= 3 && c <= 3.1, "a stalled frame: " + c);
                Keep(rig, pack, "task.spawn(function() n = 0 while task.wait(1) do n = n + 1 end end)");
                Play(rig, 3.5);
                Check.Equal(3.0, LuaNumber(pack, "n"), "turns of the loop");
                return "";
            });

            Add(list, "TK4", () =>
            {
                foreach (var takes in new[] { 0.4, 2.5 })
                {
                    var rig = new Rig();
                    var pack = Loaded12(rig, "case");
                    Keep(rig, pack, "starts, ends, running, most = {}, {}, 0, 0 local t0 = time.now() task.every(1, function() " +
                        "starts[#starts + 1] = time.now() - t0 running = running + 1 most = math.max(most, running) " +
                        "task.wait(" + takes.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") " +
                        "running = running - 1 ends[#ends + 1] = time.now() - t0 end)");
                    Play(rig, 9.5);
                    var starts = Numbers(pack, "starts");
                    var want = takes < 1 ? new double[] { 1, 2, 3 } : new double[] { 1, 3.5, 6, 8.5 };
                    Check.That(starts.Count >= want.Length, takes + ": " + string.Join(" ", starts));
                    for (int i = 0; i < want.Length; i++)
                        Check.That(Math.Abs(starts[i] - want[i]) < 0.15, takes + ": started at " + string.Join(" ", starts));
                    Check.Equal(1.0, LuaNumber(pack, "most"), takes + ": at once");
                }
                return "";
            });

            Add(list, "TK5", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                // Before it ran; each has a twin that isn't cancelled.
                Keep(rig, pack, "local t = task.spawn(function() print('spawned') end) task.spawn(function() print('spawned-twin') end) " +
                    "t:cancel() t:cancel() " +
                    "local d = task.delay(0.1, function() print('delayed') end) task.delay(0.1, function() print('delayed-twin') end) d:cancel()");
                // Queued: the two timers fire in the same frame, and the first cancels the second's run.
                Keep(rig, pack, "local q task.delay(0.1, function() q:cancel() end) q = task.delay(0.1, function() print('queued') end) " +
                    "task.delay(0.1, function() print('queued-twin') end)");
                // Paused.
                Keep(rig, pack, "paused = task.spawn(function() task.wait(1) print('paused') end) " +
                    "task.spawn(function() task.wait(1) print('paused-twin') end)");
                // Woken, not yet run: both wake in one frame, the first one's run cancels the second's.
                Keep(rig, pack, "local w task.spawn(function() task.wait(1) w:cancel() end) w = task.spawn(function() task.wait(1) print('woken') end) " +
                    "task.spawn(function() task.wait(1) print('woken-twin') end)");
                // From inside its own run: that run goes on, waits included, and there is no other.
                Keep(rig, pack, "local s s = task.every(0.1, function() print('self-start') s:cancel() task.wait(0.2) print('self-end') end) " +
                    "local o o = task.spawn(function() o:cancel() task.wait(0.2) print('once-end') end)");
                Keep(rig, pack, "paused:cancel()");
                Play(rig, 2);
                foreach (var name in new[] { "spawned", "delayed", "queued", "paused", "woken" })
                {
                    Check.Equal(0, rig.Host.Logs.Count(l => l.EndsWith("[case] " + name)), name + " went on");
                    Once(rig, "[case] " + name + "-twin");
                }
                Once(rig, "[case] self-start");
                Once(rig, "[case] self-end");
                Once(rig, "[case] once-end");
                Keep(rig, pack, "paused:cancel()");        // twice, and after its scope ended
                var t = "local t = task.spawn(function() end) ";
                Refuses(rig, pack, t + "t.cancel()", "call it with ':' like task:cancel()");
                Refuses(rig, pack, t + "local _ = t.cancle", "task has no member 'cancle', did you mean 'cancel'?");
                Refuses(rig, pack, t + "t.x = 1", "task can't be changed");
                Says(rig, pack, t + "return tostring(t) .. ' ' .. type(t)", "task userdata", "tostring");
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error")), rig.LastErrors());
                return "";
            });

            Add(list, "TK6", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                rig.Module("test.lib").Function("end_mode", c => rig.S.SwitchMode("none"));
                var pack = rig.Load12("case",
                    "modes.register{ id = 'm', on_start = function() world.spawn('flag', position.new(0, 0, 0)) task.wait(1) print('mode went on') end } " +
                    "modes.register{ id = 'n', on_start = function() " +
                    "task.spawn(function() task.wait(1) use('test.lib').end_mode() end) " +
                    "task.spawn(function() task.wait(1) print('woken went on') end) end }", Permits("world.spawn") + Uses(("test.lib", 1)));
                rig.S.RequestMode("case:m");
                rig.Idle();
                Check.Equal(1, rig.Host.AliveObjects, "spawned; " + rig.LastErrors());
                var scope = rig.S.ActiveMode.Scope;
                Check.Equal(1, scope.Sleepers.Count, "asleep");
                Keep(rig, pack, "task.spawn(function() task.wait(1) print('own went on') end)");
                rig.S.RequestMode("none");
                rig.Idle();
                Check.Equal(0, scope.Sleepers.Count, "still held");
                Check.Equal(0, rig.Host.AliveObjects, "not undone");
                Play(rig, 1.5);
                Once(rig, "[case] own went on");
                Check.Equal(0, Count(rig, "mode went on"), "the mode's function went on");

                rig.S.RequestMode("case:n");
                rig.Idle();
                Keep(rig, pack, "task.spawn(function() task.wait(1) print('other went on') end)");
                Play(rig, 1.5);
                Check.That(rig.S.ActiveMode == null, "the mode is still on: " + rig.LastErrors());
                Once(rig, "[case] other went on");
                Check.Equal(0, Count(rig, "woken went on"), "woken in the same frame");
                return "";
            });

            Add(list, "TK7", () =>
            {
                var ends = new (string Name, Action<Rig, PackRuntime> End)[]
                {
                    ("stopped", (r, p) => p.Stop("test", true)),
                    ("reloaded", (r, p) => r.S.UnloadAll("reload")),
                    ("faulted", (r, p) => p.Fault("test")),
                };
                foreach (var (name, end) in ends)
                {
                    var rig = new Rig();
                    var pack = Loaded12(rig, "case");
                    var twinRig = new Rig();
                    var twin = Loaded12(twinRig, "case");
                    const string code = "task.spawn(function() task.wait(1) print('went on') end)";
                    Keep(rig, pack, code);
                    Keep(twinRig, twin, code);
                    var scope = pack.Scopes.Last();
                    Check.Equal(1, scope.Sleepers.Count, name + ": asleep");
                    end(rig, pack);
                    Check.Equal(0, scope.Sleepers.Count, name + ": still held");
                    Play(rig, 1.5);
                    Play(twinRig, 1.5);
                    Check.Equal(0, Count(rig, "went on"), name);
                    Once(twinRig, "[case] went on");
                    Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error") && !l.Contains("faulted")), name + ": " + rig.LastErrors());
                }
                return "";
            });

            Add(list, "TK8", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "order = {} task.spawn(function() task.wait(0.3) order[#order + 1] = 3 end) " +
                    "task.spawn(function() task.wait(0.2) order[#order + 1] = 2 end)");
                rig.Host.Time += 1;
                rig.Frame();
                Check.Equal("2 3", string.Join(" ", Numbers(pack, "order")), "due first");
                Keep(rig, pack, "order = {} players.died:connect(function(i) task.wait(1) order[#order + 1] = i end)");
                for (int i = 1; i <= 100; i++)
                {
                    int n = i;
                    rig.S.RaiseCore("players.died", null, null, null, null, p => new[] { DynValue.NewNumber(n) }, true);
                }
                rig.Idle();
                Check.Equal(100, pack.Paused, "asleep; " + rig.LastErrors());
                Play(rig, 1.2);
                Check.Equal(string.Join(" ", Enumerable.Range(1, 100)), string.Join(" ", Numbers(pack, "order")), "the order they went to sleep in");
                return "";
            });

            Add(list, "TK9", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "task.spawn(function() local s = 0 for i = 1, 100000 do s = s + i end local a = task.wait(1) " +
                    "local r = 0 for i = 1, 100000 do r = r + i end first, second, waited = s, r, a end)");
                Play(rig, 6);
                Check.That(pack.Pauses > 4, "pauses " + pack.Pauses);
                Check.Equal(5000050000.0, LuaNumber(pack, "first"), "first sum; " + rig.LastErrors());
                Check.Equal(5000050000.0, LuaNumber(pack, "second"), "second sum");
                double a = LuaNumber(pack, "waited");
                Check.That(a >= 1 && a <= 1.1, "waited " + a);
                return "pauses " + pack.Pauses;
            });

            Add(list, "TK10", () =>
            {
                const string mine = "task.wait: 256 functions of this script are waiting already";
                const string everybody = "task.wait: 512 functions of all scripts are waiting already";
                var rig = new Rig(options: new Options { DevMode = () => true });
                var a = Loaded12(rig, "a");
                var b = Loaded12(rig, "b");
                var c = Loaded12(rig, "c");
                Sleep(rig, a, 276, 8);
                Check.Equal(256, a.Paused, "asleep; " + rig.LastErrors());
                Once(rig, mine);
                Once(rig, "[a] most of them come from task.delay");
                Sleep(rig, b, 256, 8);
                Check.Equal(256, b.Paused, "b asleep; " + rig.LastErrors());
                Sleep(rig, c, 1, 8);
                Check.Equal(0, c.Paused, "c asleep");
                Once(rig, everybody);
                Play(rig, 9);
                Check.Equal(256.0, LuaNumber(a, "woke"), "a woke");
                Check.Equal(256.0, LuaNumber(b, "woke"), "b woke");
                Check.That(rig.S.Packs.All(p => p.Info.State == PackState.Running), rig.LastErrors());

                rig.Host.AddPlayer(2, "Bob", false);
                Keep(rig, a, "woke = 0");
                var d = rig.Load12("d", "commands.register{ id = 'many', who = 'everyone', run = function() " +
                    "for i = 1, 130 do task.spawn(function() task.wait(8) end) end end }");
                Cmd(rig, 2, "many", true);
                rig.Run(10);
                Check.Equal(128, d.Paused, "a joined player's; " + rig.LastErrors());
                Once(rig, "task.wait: joined players' commands have 128 functions waiting already");
                Sleep(rig, d, 5, 8);
                Check.Equal(133, d.Paused, "the pack's own");
                return "";
            });

            Add(list, "TK11", () =>
            {
                var rig = new Rig();
                rig.Module("test.lib").Function("raise", c => rig.S.RaiseCore("players.died", null, null, null, null, p => new DynValue[0], true));
                var pack = rig.Load12("case", "", Uses(("test.lib", 1)));
                // Runs of a handler, not of a timer: the queue's cap leaves fired timers out anyway. The first to wake raises the
                // event while the 255 others are still in the queue.
                Keep(rig, pack, "players.died:connect(function() print('heard') end) " +
                    "players.unseated:connect(function() task.wait(5) if not raised then raised = true use('test.lib').raise() end " +
                    "woke = (woke or 0) + 1 end)");
                for (int i = 0; i < 256; i++) rig.S.RaisePlayer("players.unseated", (uint)(1000 + i), new PlayerInfo { Name = "P" + i });
                rig.Run(10);
                Check.Equal(256, pack.Paused, "asleep; " + rig.LastErrors());
                Play(rig, 6);
                Check.Equal(256.0, LuaNumber(pack, "woke"), "woke; " + rig.LastErrors());
                Once(rig, "[case] heard");
                return "";
            });

            Add(list, "TK12", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                const string loop = "local s = 0 for i = 1, 120000 do s = s + i end ";
                Keep(rig, pack, "task.spawn(function() " + loop + "task.wait() " + loop + "print('both') end)");
                Play(rig, 3);
                Once(rig, "[case] both");
                Keep(rig, pack, "task.spawn(function() " + loop + loop + "print('unbroken') end)");
                Play(rig, 3);
                rig.Expect("aborted: budget");
                Check.Equal(0, Count(rig, "[case] unbroken"), "it ran to its end");
                return "";
            });

            Add(list, "TK13", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/players.control");
                rig.Host.AddPlayer(2, "Bob", false);
                var pack = rig.Load12("case", "commands.register{ id = 'go', who = 'everyone', run = function(p) task.wait(1) " +
                    "local ok, why = p:teleport(position.new(1, 2, 3)) print('tp', ok, why, p.position) end }", Permits("players.control"));
                Cmd(rig, 2, "go", true);
                Check.Equal(1, Sleepers(pack), "asleep; " + rig.LastErrors());
                rig.Host.RemovePlayer(2);
                Play(rig, 1.5);
                Once(rig, "[case] tp false player left nil");
                return "";
            });

            Add(list, "TK14", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Sleep(rig, pack, 256, 60);
                Check.Equal(256, pack.Paused, "asleep; " + rig.LastErrors());
                // Kept, not Eval: the coroutines stay with their scope.
                // Held: what nobody holds can be collected.
                Keep(rig, pack, "held = {} for i = 1, 64 do held[i] = coroutine.create(function() end) end print('made')");
                Once(rig, "[case] made");
                Refuses(rig, pack, "coroutine.create(function() end)", "too many live coroutines (max 64)");
                Refuses(rig, pack, "coroutine.wrap(function() end)", "too many live coroutines (max 64)");
                return "";
            });
        }
    }
}
