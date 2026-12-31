using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group T: tasks and commands.
    internal static partial class GateCases
    {
        private static int Sleepers(PackRuntime pack) => pack.Scopes.Sum(s => s.Sleepers.Count);

        /// <summary>Runs code as a work item whose scope stays, so what it spawns lives on.</summary>
        private static void Keep(Rig rig, PackRuntime pack, string code)
        {
            rig.S.Enqueue(new WorkItem
            {
                Pack = pack, Scope = pack.NewScope("addon:keep" + rig.Frames), Fn = pack.Script.LoadString(code, null, "keep"), What = "keep",
            });
            rig.Idle();
        }

        /// <summary><c>cmd words...</c> as this player, then the queues run.</summary>
        private static string Cmd(Rig rig, uint? player, string line, bool remote = false, bool isHost = false)
        {
            var words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var answer = rig.S.Commands.Run(words, player, remote, isHost, out bool error);
            rig.Idle();
            return (error ? "error: " : "") + answer;
        }

        private static double LuaNumber(PackRuntime pack, string name) => pack.Script.Globals.Get(name).CastToNumber() ?? 0;

        private static void Timers(List<GateCase> list)
        {
            // Waiting timers: a frame looks at the next one only.
            Add(list, "TM1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "for i=1,10000 do task.delay(1000 + i, function() ran=(ran or 0)+1 end) end");
                Check.Equal(10000, pack.Timers.Count, "waiting");
                long looks = rig.S.TimerLooks;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                rig.Run(1000);
                double frame = watch.Elapsed.TotalMilliseconds / 1000;
                Check.Equal(1000L, rig.S.TimerLooks - looks, "looks in 1000 frames");
                Check.That(frame < 1, "a frame took " + frame + " ms");
                // All due in one frame (the fake clock stands still inside it, so the budget never runs out).
                rig.Host.Time += 20000;
                watch.Restart();
                rig.Frame();
                double drain = watch.Elapsed.TotalMilliseconds;
                Check.Equal(10000.0, LuaNumber(pack, "ran"), "ran");
                return "frame with 10000 waiting " + frame.ToString("0.0000") + " ms; 10000 due run in " + drain.ToString("0") + " ms";
            });

            // Many due at once: in the order they were made, over several frames, and another pack keeps its turn.
            Add(list, "TM2", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "last=0 for i=1,2000 do task.delay(1 + (i % 7) * 0.001, function() " +
                    "if i ~= last + 1 then bad = 1 end last = i end) end");
                var other = rig.Load12("other", "beats=0 task.every(0, function() beats = beats + 1 end)");
                rig.Idle();
                rig.Clock.Ticks = () => rig.Clock.Now += 100;      // 0.01 ms a look, so the budget is the same on every PC
                rig.Host.Time += 2;
                double beats = LuaNumber(other, "beats");
                int frames = 0;
                do
                {
                    rig.Frame();
                    frames++;
                }
                while (pack.Queue.Count > 0 && frames < 2000);
                Check.That(frames > 10, "all in " + frames + " frames");
                Check.Equal(2000.0, LuaNumber(pack, "last"), "ran");
                Check.Equal(0.0, LuaNumber(pack, "bad"), "out of order");
                Check.That(LuaNumber(other, "beats") - beats >= frames - 2, "the other pack: " + (LuaNumber(other, "beats") - beats) + " of " + frames);
                return "2000 due over " + frames + " frames";
            });

            // Repeating timers: behind, they fire once and go on from now; busy, they are skipped.
            Add(list, "TM3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "n=0 task.every(1, function() n = n + 1 end)");
                rig.Host.Time += 10;
                rig.Run(2);
                Check.Equal(1.0, LuaNumber(pack, "n"), "behind");
                rig.Run(55);        // 0.9 s
                Check.Equal(1.0, LuaNumber(pack, "n"), "early");
                rig.Run(10);
                Check.Equal(2.0, LuaNumber(pack, "n"), "a second after the late one");

                rig = new Rig();
                pack = rig.Load12("case", "n=0 task.every(0, function() n = n + 1 for i=1,200000 do end end)");
                for (int i = 0; i < 40; i++)
                {
                    rig.Frame();
                    Check.That(pack.Queue.Count <= 1, "queued again while busy: " + pack.Queue.Count);
                }
                Check.That(LuaNumber(pack, "n") >= 2, "didn't go on: " + LuaNumber(pack, "n"));

                // Made in any order, each fires at its own time.
                rig = new Rig();
                pack = rig.Load12("case", "n=0 for _, s in ipairs({ 50, 40, 9, 30, 2, 20, 7, 1, 60, 3 }) do task.delay(s, function() n = n + 1 end) end");
                foreach (var (at, ran) in new[] { (1.5, 1), (5.0, 3), (8.0, 4), (25.0, 6), (45.0, 8), (65.0, 10) })
                {
                    rig.Host.Time = at;
                    rig.Idle();
                    Check.Equal((double)ran, LuaNumber(pack, "n"), "after " + at + " s");
                }
                return "";
            });

            // Cancel and the end of a scope take timers out, whether they wait or are queued already.
            Add(list, "TM4", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "odd=0 even=0 local t={} for i=1,10000 do t[i] = task.delay(1 + i % 5, function() " +
                    "if i % 2 == 1 then odd = odd + 1 else even = even + 1 end end) end for i=1,10000,2 do t[i]:cancel() end");
                Check.Equal(5000, pack.Timers.Count, "waiting after cancel");
                Check.Equal(5000, pack.TimerCount, "counted after cancel");
                rig.Host.Time += 10;
                rig.Idle();
                Check.Equal(0.0, LuaNumber(pack, "odd"), "cancelled ran");
                Check.Equal(5000.0, LuaNumber(pack, "even"), "kept");
                Check.Equal(0, pack.Timers.Count + pack.TimerCount, "left");

                rig = new Rig();
                pack = rig.Load12("case", "local b task.delay(1, function() b:cancel() end) b = task.delay(1, function() late=1 end) " +
                    "local e e = task.every(1, function() e:cancel() end)");
                rig.Host.Time += 2;
                rig.Idle();
                Check.Equal(0.0, LuaNumber(pack, "late"), "cancelled while queued");
                Check.Equal(0, pack.Timers.Count + pack.TimerCount, "a timer that cancelled itself came back");

                rig = new Rig();
                pack = rig.Load12("case", "modes.register{ id='m', on_start=function() for i=1,100 do task.every(i, function() end) end end }");
                rig.S.RequestMode("case:m");
                rig.Idle();
                Check.Equal(100, pack.Timers.Count, "the mode's");
                rig.S.RequestMode("none");
                rig.Idle();
                Check.Equal(0, pack.Timers.Count, "left after the mode");
                return "";
            });
        }

        private static void TimerQueue(List<GateCase> list)
        {
            // Hundreds of timers due at once don't make the pack busy for anything else.
            Add(list, "TM5", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "commands.register{ id='say', run=function() said = said + 1 end }\n" +
                    "ran=0 died=0 said=0 " +
                    "players.died:connect(function() died = died + 1 end) " +
                    "for i=1,400 do task.delay(1, function() ran = ran + 1 " +
                    "if i == 1 then task.spawn(function() spawned = 1 end) " +
                    "local ok = players.all()[1]:teleport(position.new(1, 2, 3), { done = function() end }) moved = ok and 1 or 0 end end) end", Permits("players.control"));
                rig.Idle();
                rig.Clock.Ticks = () => rig.Clock.Now += 100;
                rig.Host.Time += 2;
                rig.Frame();
                Check.That(pack.Queue.Count > 300, "queued: " + pack.Queue.Count);
                rig.S.RaiseCore("player_died", null, null, pack, null, p => new DynValue[0], true);
                var answer = rig.S.Commands.Run(new[] { "say" }, 1, false, true, out bool error);
                Check.That(!error, "the command: " + answer);
                for (int i = 0; i < 2000 && pack.Queue.Count > 0; i++) rig.Frame();
                Check.Equal(400.0, LuaNumber(pack, "ran"), "timers");
                Check.Equal(1.0, LuaNumber(pack, "died"), "the event");
                Check.Equal(1.0, LuaNumber(pack, "said"), "the command ran");
                Check.Equal(1.0, LuaNumber(pack, "spawned"), "the task: " + rig.LastErrors());
                Check.Equal(1.0, LuaNumber(pack, "moved"), "teleport with done");
                Check.Equal(PackState.Running, pack.Info.State, pack.Info.Reason);
                Check.Equal(0, pack.Queue.Capped, "counted");
                Check.Equal(0, pack.Queue.Fired, "fired");
                return "";
            });

            // Fired callbacks still waiting count towards the backstop: a timer that makes two can't grow the queue for ever.
            Add(list, "TM6", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "for i=1,10000 do task.delay(1, function() " +
                    "if i == 1 then more = pcall(task.delay, 100, function() end) and 1 or 0 end end) end");
                rig.Clock.Ticks = () => rig.Clock.Now += 100;
                rig.Host.Time += 2;
                rig.Frame();
                Check.Equal(0.0, LuaNumber(pack, "more"), "a timer past the backstop");
                for (int i = 0; i < 2000 && pack.Queue.Count > 0; i++) rig.Frame();
                rig.NextCallWorks(pack);
                Check.That(rig.Eval(pack, "return task.delay(1, function() end)") != null, "after the drain: " + rig.LastErrors());
                return "";
            });
        }

        private static void Tasks(List<GateCase> list)
        {
            Add(list, "T1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case",
                    "task.spawn(function() print('task') task.wait(1) print('woke') end) print('spawned')");
                var logs = rig.Host.Logs;
                Check.That(logs.FindIndex(l => l.EndsWith("spawned")) < logs.FindIndex(l => l.EndsWith("task")), "it ran inside spawn");
                Check.Equal(1, Sleepers(pack), "asleep");
                Check.That(pack.Queue.Count == 0, "a sleeper is queued");
                rig.Run((int)(0.9 / Rig.FrameSeconds));
                Check.That(!rig.Host.Logged("woke"), "woke early");
                rig.Run((int)(0.2 / Rig.FrameSeconds));
                Logged(rig, "woke");
                Check.Equal(0, Sleepers(pack), "left asleep");

                // negative and NaN are 0; each wake has its own budget; pcall is no obstacle
                Keep(rig, pack,
                    "task.spawn(function() task.wait(-5) task.wait(0/0) print('zero') end) " +
                    "task.spawn(function() for i = 1, 5 do for j = 1, 300000 do end task.wait(0) end print('long done') end) " +
                    "task.spawn(function() print('pcall', (pcall(function() task.wait(0) end)), (pcall(task.wait, 0))) end)");
                rig.Run(300);
                Logged(rig, "zero");
                Logged(rig, "long done");
                Logged(rig, "pcall true true");
                Check.That(!rig.Host.Logged("aborted"), "aborted: " + rig.LastErrors());

                // A function that ends its own scope and then waits isn't kept among that scope's sleepers.
                rig = new Rig();
                Scope ending = null;
                PackRuntime owner = null;
                rig.Module("t.end").Function("scope", c => owner.EndScope(ending, "test", false));
                owner = rig.Load12("case", "", Uses(("t.end", 1)));
                ending = Open(owner, "own");
                In(rig, owner, ending, "task.spawn(function() use('t.end').scope() task.wait(1) print('woke') end)");
                Check.That(ending.Ended, "the scope didn't end; " + rig.LastErrors());
                Check.Equal(0, ending.Sleepers.Count, "kept after its scope ended");

                // Goes in 3c: an old pack's wait is only for the task's own function, and its 16 coroutines.
                rig = new Rig();
                var older = rig.Case("");
                rig.Eval(older, "local ok, e = pcall(wait, 1) log.info('item', ok, e)");
                Keep(rig, older, "timer.after(0, function() local ok, e = pcall(wait, 1) log.info('timer', ok, e) end)");
                Keep(rig, older, "task.spawn(function() local c = coroutine.create(function() wait(1) end) local ok, e = coroutine.resume(c) " +
                    "log.info('made', ok, e) end)");
                rig.Run(5);
                foreach (var where in new[] { "item", "timer", "made" })
                    Check.That(rig.Host.Logs.Any(l => l.Contains("[case] " + where + " false") && l.Contains("only works in a task")), where + ": " + Lines(rig));
                Keep(rig, older, "task.spawn(function() table.sort({2,1}, function() wait(1) end) end)");
                rig.Run(3);
                rig.Expect("yield");
                Check.That(Sleepers(older) == 0 && !rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), "wait in a comparator: " + Lines(rig));
                rig.Host.Time += 61;
                Keep(rig, older, "task.spawn(function() coroutine.yield() end)");
                rig.Run(3);
                rig.Expect("attempt to yield out of a handler");
                Check.That(Sleepers(older) == 0, "a raw yield sleeps");
                Check.Equal(PackState.Running, older.Info.State, "state");

                // 16 with the coroutines, queued and sleeping alike
                rig = new Rig();
                older = rig.Case(
                    "local n = 0 for i = 1, 20 do if pcall(task.spawn, function() wait(5) end) then n = n + 1 end end " +
                    "log.info('queued', n, (pcall(coroutine.create, function() end)))");
                Logged(rig, "queued 16 false");
                Check.Equal(16, Sleepers(older), "asleep");
                Check.Equal(16, older.LiveCoroutines(), "sleepers count");
                var r = rig.Eval(older, "local ok, e = pcall(task.spawn, function() end) return tostring(e)");
                Check.That(r != null && r.String.Contains("too many live coroutines"), "17th: " + Lines(rig));
                rig.Run((int)(6 / Rig.FrameSeconds));
                rig.Eval(older, "local n = 0 for i = 1, 6 do coroutine.create(function() end) end " +
                    "for i = 1, 20 do if pcall(task.spawn, function() end) then n = n + 1 end end log.info('mixed', n)");
                Logged(rig, "mixed 10");

                // the scope's end takes its tasks, asleep or queued; 100 switches leave nothing
                rig = new Rig();
                pack = rig.Load12("case",
                    "modes.register{ id='m', on_start=function() " +
                    "task.spawn(function() task.wait(3) print('late') end) " +
                    "task.spawn(function() while true do task.wait(0) end end) " +
                    "task.spawn(function() task.wait(1000) end) end, " +
                    "on_stop=function() local ok = pcall(task.wait, 1) print('stop wait', ok) task.spawn(function() print('after stop') end) end }");
                int scopes = pack.Scopes.Count;
                for (int i = 0; i < 100; i++)
                {
                    rig.S.RequestMode("case:m");
                    rig.Run(3);
                    var mode = rig.S.ActiveMode.Scope;
                    Check.Equal(3, pack.LiveCoroutines(), "while on, cycle " + i);
                    rig.S.RequestMode("none");
                    rig.Run(2);
                    CheckEmpty(mode, rig.S.Banners);
                    Check.That(Sleepers(pack) == 0 && pack.LiveCoroutines() == 0 && pack.Queue.Count == 0 && pack.Scopes.Count == scopes,
                        "left after cycle " + i);
                    rig.Host.Time += 1;
                }
                rig.Run((int)(5 / Rig.FrameSeconds));
                Check.That(!rig.Host.Logged("[case] late") && !rig.Host.Logged("after stop"), "an ended scope's task ran");
                Logged(rig, "stop wait false");
                Check.Equal(PackState.Running, pack.Info.State, "state after the cycles: " + rig.LastErrors());
                return "";
            });

            Add(list, "T2", () =>
            {
                var rig = new Rig();
                rig.Host.AddPlayer(2, "Bob", false, primary: true);
                rig.Host.AddPlayer(3, "Cat", false, primary: true);
                rig.Host.Permissions.Add("2 t.act.go");
                var asked = new List<bool>();
                var m = rig.Module("t.act");
                m.Function("check", c => asked.Add(c.Require("t.act.go")));
                string main =
                    "commands.register{ id='hostonly', help='for the\\nhost', run=function(p, a) print('hostonly', p.name) end }\n" +
                    "commands.register{ id='echo', who='everyone', run=function(p, a) print('echo', p.name, #a, table.concat(a, '|')) " +
                    "pcall(use('t.act').check) end }\n" +
                    "commands.register{ id='boom', who='everyone', run=function() error('boom') end }\n" +
                    "commands.register{ id='spin', who='everyone', run=function() while true do end end }\n" +
                    "commands.register{ id='later', who='everyone', run=function() task.every(0, function() error('later') end) end }\n" +
                    "commands.register{ id='go', who='everyone', mode='m', run=function() print('go') task.delay(1, function() print('mode timer') end) end }\n" +
                    "modes.register{ id='m', on_start=function() end }\n" +
                    "task.delay(0, function() local ok, e = pcall(commands.register, { id='x', run=function() end }) " +
                    "print('late', ok, e) end)";
                var pack = rig.Load12("case", main, Uses(("t.act", 1)));
                rig.Run(3);
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] late false") && l.Contains("at the top of main.lua")), Lines(rig));
                Check.Equal(6, pack.Commands.Count, "commands");

                // who, words, the player and the actor
                Check.Equal("error: only the host can use hostonly", Cmd(rig, 2, "hostonly", remote: true), "a joined player");
                Check.Equal("error: only the host can use hostonly", Cmd(rig, 4, "hostonly"), "a split-screen player");
                Check.Equal("sent to case", Cmd(rig, 1, "hostonly", isHost: true), "the host");
                Logged(rig, "hostonly Alice");
                Check.Equal("sent to case", Cmd(rig, 2, "echo one two", remote: true), "echo");
                Logged(rig, "echo Bob 2 one|two");
                Cmd(rig, 1, "echo", isHost: true);
                Logged(rig, "echo Alice 0 ");
                Check.Equal("True False", string.Join(" ", asked), "it acts for who typed it, the host too");
                Check.Equal("error: join a world first", Cmd(rig, null, "echo"), "no player");
                Check.Equal("error: unknown command nothing", Cmd(rig, 1, "nothing"), "unknown");
                Check.Equal("error: too many words (max 16)", Cmd(rig, 1, "echo " + string.Join(" ", Enumerable.Repeat("w", 17))), "17 words");
                Check.Equal("sent to case", Cmd(rig, 1, "echo " + string.Join(" ", Enumerable.Repeat("w", 16))), "16 words");
                Check.Equal("error: a word is too long (max 200 characters)", Cmd(rig, 1, "echo " + new string('w', 201)), "201 characters");

                // a mode's command only while it is on, and in its scope
                Check.Equal("error: go only works in game mode case:m", Cmd(rig, 2, "go", remote: true), "mode off");
                Check.That(!Cmd(rig, 1, "", isHost: true).Contains("go"), "listed while off");
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Check.Equal("sent to case", Cmd(rig, 2, "go", remote: true), "mode on");
                Logged(rig, "go");
                Check.Equal(1, rig.S.ActiveMode.Scope.Timers.Count, "the command's timer is the mode's");
                Check.That(Cmd(rig, 1, "", isHost: true).Contains("go"), "not listed while on");
                rig.S.RequestMode("none");
                rig.Run(3);

                // the list is what this player may run
                Check.Equal("echo\nboom\nspin\nlater", Cmd(rig, 2, "", remote: true), "a joined player's list");
                Check.Equal("hostonly: for the host\necho\nboom\nspin\nlater", Cmd(rig, 1, "", isHost: true), "the host's list");

                PackRuntime Remote(string body, string addOn = "")
                {
                    rig = new Rig();
                    rig.Host.AddPlayer(2, "Bob", false, primary: true);
                    rig.Module("t.slow").Function("go", c => rig.Clock.Advance(60));
                    return rig.Load12("case", "local function f(n) if n == 0 then return 0 end return 1 + f(n - 1) end\n" +
                        "commands.register{ id='x', who='everyone', run=function() " + body + " end }\n" +
                        "commands.register{ id='ok', who='everyone', run=function() print('ok ran') end }\n" +
                        addOn, Uses(("t.slow", 1)));
                }
                // what joined players' commands leave waiting never takes the pack's own tasks and timers
                foreach (var (left, own, cap) in new[]
                {
                    ("task.spawn(function() task.wait(1000) end)", "task.spawn(function() task.wait(1) end)", "functions waiting already"),
                    ("task.delay(1000, function() end)", "task.delay(1, function() end)", "too many timers (max 128)"),
                    ("task.every(1000, function() end)", "task.delay(1, function() end)", "too many timers (max 128)"),
                })
                {
                    pack = Remote(left, "task.every(5, function() " + own + " end)");
                    for (int i = 0; i < 240; i++)
                    {
                        Cmd(rig, 2, "x", remote: true);
                        rig.Host.Time += 0.5;
                    }
                    Check.Equal(PackState.Running, pack.Info.State, left + ": " + pack.Info.Reason);
                    Check.That(rig.Host.Logs.Any(l => l.Contains("joined players' commands have") && l.Contains(cap)), left + ": no cap " + string.Join(" / ", rig.Host.Logs.Where(l => !l.StartsWith("Info")).Take(2)));
                }

                // two packs with one name; a full queue
                rig = new Rig();
                var a = rig.Load12("pa", "commands.register{ id='x', run=function() print('A') end }");
                rig.Load12("pb", "commands.register{ id='x', run=function() print('B') end }");
                Check.Equal("error: more than one pack has x: pa:x, pb:x", Cmd(rig, 1, "x", isHost: true), "clash");
                Check.Equal("sent to pb", Cmd(rig, 1, "pb:x", isHost: true), "by pack");
                Check.That(rig.Host.Logged("[pb] B") && !rig.Host.Logged("[pa] A"), "the wrong one");
                Check.Equal("pa:x\npb:x", Cmd(rig, 1, "", isHost: true), "list");
                for (int i = 0; i < 256; i++) rig.S.Commands.Run(new[] { "pa:x" }, 1, false, true, out _);
                Check.Equal("pa is busy", rig.S.Commands.Run(new[] { "pa:x" }, 1, false, true, out bool busy), "busy");
                Check.That(busy, "not an error");

                // what a load refuses
                void Refused(string code, string reason)
                {
                    var bad = new Rig();
                    bad.Start(Rig.Dir12("case", code));
                    var info = bad.Last;
                    bad.Idle();
                    Check.That(info.State == PackState.Faulted && info.Reason.Contains(reason), code + ": " + info.State + " " + info.Reason);
                }
                Refused("commands.register{ id='x', mode='gone', run=function() end }", "failed to load: command x: no mode gone");
                Refused("commands.register{ id='X', run=function() end }", "must match");
                Refused("commands.register{ id='x', who='all', run=function() end }", "who must be");
                Refused("commands.register{ id='x' }", "run must be a function");
                Refused("commands.register{ id='x', run=function() end } commands.register{ id='x', run=function() end }", "already registered");
                Refused("for i = 1, 33 do commands.register{ id='c' .. i, run=function() end } end", "too many commands");
                // Goes in 3c: an old pack's plain errors shut a joined player out and drop the pack when the host makes them
                // (1.2: they don't, RE5 and Errors12).
                {
                rig = new Rig();
                rig.Host.AddPlayer(2, "Bob", false, primary: true);
                rig.Host.AddPlayer(3, "Cat", false, primary: true);
                rig.Host.Permissions.Add("2 t.act.go");
                asked = new List<bool>();
                m = rig.Module("t.act");
                m.Function("check", c => asked.Add(c.Require("t.act.go")));
                main =
                    "commands.register{ name='hostonly', help='for the\\nhost', run=function(p, a) log.info('hostonly', p.name) end }\n" +
                    "commands.register{ name='echo', who='everyone', run=function(p, a) log.info('echo', p.name, #a, table.concat(a, '|')) " +
                    "pcall(use('t.act', 1).check) end }\n" +
                    "commands.register{ name='boom', who='everyone', run=function() error('boom') end }\n" +
                    "commands.register{ name='spin', who='everyone', run=function() while true do end end }\n" +
                    "commands.register{ name='later', who='everyone', run=function() timer.every(0, function() error('later') end) end }\n" +
                    "commands.register{ name='go', who='everyone', mode='m', run=function() log.info('go') timer.after(1, function() log.info('mode timer') end) end }\n" +
                    "modes.register{ id='m', on_start=function() end }\n" +
                    "addons.register{ id='a', start=function() local ok, e = pcall(commands.register, { name='x', run=function() end }) " +
                    "log.info('late', ok, e) end }";
                pack = rig.Load("case", main, Uses(("t.act", 1)));
                // a joined player's errors and aborts don't count, and three shut that player out of this pack
                for (int i = 0; i < 3; i++) Check.Equal("sent to case", Cmd(rig, 2, "boom", remote: true), "failure " + i);
                double shut = rig.Host.Time;
                Check.That(Cmd(rig, 2, "echo", remote: true).Contains("refuses your commands"), "4th");
                foreach (var cmd in new[] { "boom", "boom", "spin" }) Check.Equal("sent to case", Cmd(rig, 3, cmd, remote: true), "another player: " + cmd);
                Check.Equal(PackState.Running, pack.Info.State, "5 errors by joined players: " + rig.LastErrors());
                Check.That(Cmd(rig, 3, "echo", remote: true).Contains("refuses your commands"), "errors and aborts add up");
                rig.Host.AddPlayer(5, "Dan", false, primary: true);
                for (int i = 0; i < 3; i++) Check.Equal("sent to case", Cmd(rig, 5, "spin", remote: true), "abort " + i);
                Check.Equal(PackState.Running, pack.Info.State, "joined players can't fault it: " + rig.LastErrors());
                Check.That(rig.Host.Logged("command spin aborted") && rig.Host.Logged("command boom: "), "not logged");
                rig.Host.Time = shut + 59;
                Check.That(Cmd(rig, 2, "echo", remote: true).Contains("refuses your commands"), "after 59 s");
                rig.Host.Time = shut + 61;
                Check.Equal("sent to case", Cmd(rig, 2, "echo", remote: true), "after 61 s");
                // what a command left behind counts as usual
                Check.Equal("sent to case", rig.S.Commands.Run(new[] { "later" }, 2, true, false, out _), "later");
                rig.Run(10);
                Check.Equal(PackState.Faulted, pack.Info.State, "its repeating timers count");

                // nor do a joined player's slow module calls, an engine overflow, or the tasks and one-shot timers they start
                PackRuntime OldRemote(string body, string addOn = "")
                {
                    rig = new Rig();
                    rig.Host.AddPlayer(2, "Bob", false, primary: true);
                    rig.Module("t.slow").Function("go", c => rig.Clock.Advance(60));
                    return rig.Load("case", "local function f(n) if n == 0 then return 0 end return 1 + f(n - 1) end\n" +
                        "commands.register{ name='x', who='everyone', run=function() " + body + " end }\n" +
                        "commands.register{ name='ok', who='everyone', run=function() log.info('ok ran') end }\n" +
                        "addons.register{ id='a', start=function() " + addOn + " end }", Uses(("t.slow", 1)));
                }
                var bodies = new[]
                {
                    ("use('t.slow', 1).go()", 10), ("f(200000)", 3), ("task.spawn(function() error('in a task') end)", 3),
                    ("timer.after(0, function() error('in a timer') end)", 3), ("timer.after(0, function() f(200000) end)", 3),
                };
                foreach (var (body, limit) in bodies)
                {
                    pack = OldRemote(body);
                    for (int i = 0; i < limit; i++)
                    {
                        Check.Equal("sent to case", Cmd(rig, 2, "x", remote: true), body + " " + i);
                        rig.Run(20);      // an overflow takes several frames
                    }
                    Check.That(Cmd(rig, 2, "x", remote: true).Contains("refuses your commands"), body + ": not shut out");
                    Check.Equal(PackState.Running, pack.Info.State, body + ": " + rig.LastErrors());
                    Cmd(rig, 1, "ok", isHost: true);
                    Logged(rig, "ok ran");
                }

                // the host's own errors do
                rig = new Rig();
                pack = rig.Load("case", "commands.register{ name='boom', run=function() error('boom') end }");
                for (int i = 0; i < 5; i++) Cmd(rig, 1, "boom", isHost: true);
                Check.Equal(PackState.Faulted, pack.Info.State, "host errors");

                }
                return "";
            });
        }
    }
}
