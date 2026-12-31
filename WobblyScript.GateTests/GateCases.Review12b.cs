using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // From the review of errors, the main chunk and modes in packs of 1.2.
    internal static partial class GateCases
    {
        private static void Review12b(List<GateCase> list)
        {
            // The pack isn't dropped any more, so nothing else ends a flood of errors.
            Add(list, "XS-flood", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "n = 0 task.spawn(function() while true do for i = 1, 20 do task.spawn(function() n = n + 1 error('no thing ' .. n) end) end " +
                    "task.wait() end end)");
                Play(rig, 9);
                Running(rig, pack);
                Check.That(LuaNumber(pack, "n") > 5000, "errors: " + LuaNumber(pack, "n"));
                // Ten different texts, and the first of all the others.
                Check.Equal(11, rig.Host.Logs.Count(l => l.StartsWith("Error") && l.Contains("no thing ")), "errors in full");
                Check.That(rig.Host.Logs.Count < 30, "log lines: " + rig.Host.Logs.Count);
                // Another place still gets its own lines.
                Keep(rig, pack, "task.delay(0, function() error('elsewhere') end)");
                Play(rig, 0.2);
                rig.Expect("elsewhere");
                return rig.Host.Logs.Count + " lines";
            });

            Add(list, "XS-stopped", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "task.every(0.1, function() task.every(0, function() ran = (ran or 0) + 1 error('x') end) end)");
                Play(rig, 9);
                Check.That(LuaNumber(pack, "ran") > 300, "runs: " + LuaNumber(pack, "ran"));
                Check.Equal(1, rig.Host.Logs.Count(l => l.StartsWith("Error") && l.Contains(Stopped)), "stopped lines");
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                rig.Host.Time += 60;
                Play(rig, 1);
                Check.Equal(2, rig.Host.Feeds.Count, "feed lines a minute later");
                return "";
            });

            // A connection to a module's event counts like one to core's.
            Add(list, "XS-module", () =>
            {
                var rig = new Rig();
                var events = rig.Module("t.ev");
                events.Event("hit");
                var pack = Started12(rig, "case", "use('t.ev', 1).hit:connect(function() n = (n or 0) + 1 error('x') end)", Uses(("t.ev", 1)));
                for (int i = 0; i < 7; i++)
                {
                    events.Raise("hit");
                    rig.Idle();
                }
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(1, Stops(rig), "stopped lines");
                return "";
            });

            // What others have waiting doesn't keep a pack from loading, or a mode from starting.
            Add(list, "XS-start", () =>
            {
                var rig = new Rig();
                foreach (var id in new[] { "a", "b" }) Sleep(rig, Loaded12(rig, id), 256, 1000);
                var pack = Started12(rig, "case", "modes.register{ id = 'm', on_start = function() task.wait(0.1) log.info('mode on') task.wait(0.1) end } " +
                    "task.spawn(function() task.wait(1) end) task.wait(0.1) log.info('went on')");
                Running(rig, pack);
                rig.Expect("task.wait: 512 functions of all scripts are waiting already");      // the spawned one
                Play(rig, 1);
                Says(rig, "[case] went on");
                SwitchTo(rig, "case:m");
                Play(rig, 1);
                Says(rig, "[case] mode on");
                Check.That(rig.S.ActiveMode == null, "its second wait has no such right");
                return "";
            });

            // The forced collection takes as long as the game's heap is big: that isn't the script's time.
            Add(list, "XS-collect", () =>
            {
                Rig rig = null;
                int collections = 0;
                rig = new Rig(options: new Options { Collect = () => { collections++; rig.Clock.Advance(400); } });
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "held = {} for i = 1, 64 do held[i] = coroutine.create(function() end) end");
                Keep(rig, pack, "players.unseated:connect(function() for i = 1, 5000 do end local ok = pcall(coroutine.create, function() end) " +
                    "for i = 1, 100 do end log.info('done', ok) end)");
                for (int i = 0; i < 4; i++)
                {
                    Raises(rig, 1);
                    rig.Idle();
                    rig.Host.Time += 11;
                }
                Running(rig, pack);
                Check.Equal(4, rig.Host.LogCount("[case] done false"), "runs; " + rig.LastErrors());
                // At 0 s and at 33 s: all 64 are in use, so the next one waits half a minute.
                Check.Equal(2, collections, "collections");
                return "";
            });

            Add(list, "XS-counted", () =>
            {
                // Finished ones that the script still holds don't count, and nothing is collected for them.
                int collections = 0;
                var rig = new Rig(options: new Options { Collect = () => { collections++; System.GC.Collect(); } });
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "held = {} for i = 1, 100 do held[i] = coroutine.create(function() end) coroutine.resume(held[i]) end log.info('held', #held)");
                Says(rig, "[case] held 100");
                Check.Equal(0, collections, "collections for finished ones");
                // Unfinished ones left behind, more than one collection's worth at once: still only one in 10 s.
                Keep(rig, pack, "for i = 1, 300 do pcall(function() for x in coroutine.wrap(function() coroutine.yield(1) end) do break end end) end log.info('looped')");
                Says(rig, "[case] looped");
                Check.Equal(1, collections, "collections in one frame");
                return "";
            });

            // on_stop ends the session while a mode ends itself: no note is left for the next one.
            Add(list, "XS-left", () =>
            {
                var rig = new Rig();
                rig.Module("t.end").Function("leave", c => rig.S.StopAll("left", false));
                var pack = Started12(rig, "case", "local e = use('t.end', 1) modes.register{ id = 'm', on_start = function() task.wait(0.1) return false, 'over' end, " +
                    "on_stop = function() log.info('bye') e.leave() end }", Uses(("t.end", 1)));
                SwitchTo(rig, "case:m");
                Play(rig, 1);
                Once(rig, "[case] bye");
                Check.Equal(PackState.Stopped, pack.Info.State, rig.LastErrors());
                Check.Equal("", rig.S.ModeNote("case:m"), "note");
                Check.Equal(0, rig.Host.Feeds.Count, "feed");
                return "";
            });

            // The joined players' share is full of one player's coroutines: another one isn't shut out for it.
            Add(list, "XS-share", () =>
            {
                var (rig, pack) = Commands12("kept = {} commands.register{ name = 'go', who = 'everyone', run = function() " +
                    "kept[#kept + 1] = coroutine.create(function() end) end } " +
                    "commands.register{ name = 'bad', who = 'everyone', run = function() while true do end end }", 2, 3);
                for (int i = 0; i < 32; i++)
                {
                    Cmd(rig, 2, "go", true);
                    rig.Idle();
                }
                for (int i = 0; i < 5; i++)
                {
                    Check.Equal("sent to case", Cmd(rig, 3, "go", true), "try " + i);
                    rig.Idle();
                }
                rig.Expect("joined players' commands have too many live coroutines (max 32)");
                for (int i = 0; i < 3; i++)
                {
                    Cmd(rig, 3, "bad", true);
                    rig.Idle();
                }
                Check.That(pack.ShutOut(3, rig.Host.RealTime), "their own endless commands count");
                return "";
            });
        }
    }
}
