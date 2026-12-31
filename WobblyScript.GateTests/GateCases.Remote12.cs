using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Joined players' commands that wait, in a pack of 1.2.
    internal static partial class GateCases
    {
        private const string SlowCommand = "commands.register{ id = 'slow', who = 'everyone', run = function() task.wait(30) log.info('slow done') end } ";

        private static (Rig, PackRuntime) Commands12(string main, params uint[] players)
        {
            var rig = new Rig();
            foreach (var id in players) rig.Host.AddPlayer(id, "P" + id, false);
            return (rig, Started12(rig, "case", main));
        }

        private static void Remote12(List<GateCase> list)
        {
            Add(list, "RE1", () =>
            {
                var (rig, pack) = Commands12(SlowCommand + "task.every(1, function() task.wait(0.5) beats = (beats or 0) + 1 end)", 2);
                var answers = Enumerable.Range(0, 100).Select(_ => Cmd(rig, 2, "slow", true)).ToList();
                Check.Equal(1, answers.Count(a => a == "sent to case"), "sent; " + answers[0]);
                Check.Equal(99, answers.Count(a => a == "error: case is still running your last command"), "answered; " + answers[1]);
                Play(rig, 31);
                Check.Equal(1, rig.Host.LogCount("[case] slow done"), "runs");
                Check.That(LuaNumber(pack, "beats") >= 25, "the pack's own: " + LuaNumber(pack, "beats"));
                Check.Equal("sent to case", Cmd(rig, 2, "slow", true), "after it ended");
                return "";
            });

            Add(list, "RE2", () =>
            {
                var players = Enumerable.Range(100, 40).Select(i => (uint)i).ToArray();
                var (rig, pack) = Commands12("commands.register{ id = 'many', who = 'everyone', run = function() " +
                    "turn = (turn or 0) + 1 local function f() task.wait(60) end " +
                    "for i = 1, 10 do local k = turn % 3 " +
                    "if k == 0 then task.spawn(f) elseif k == 1 then task.delay(0, f) else task.every(0.1, f) end end end } " +
                    "commands.register{ id = 'fine', who = 'everyone', run = function() log.info('fine') end }", players);
                foreach (var id in players) Check.Equal("sent to case", Cmd(rig, id, "many", true), "player " + id);
                Play(rig, 1);
                Check.Equal(128, pack.PausedRemote, "of joined players; " + rig.LastErrors());
                Check.Equal(128, pack.Paused, "paused");
                rig.Expect("task.wait: joined players' commands have 128 functions waiting already");
                Sleep(rig, pack, 128, 60);
                Check.Equal(256, pack.Paused, "with the pack's own; " + rig.LastErrors());
                Running(rig, pack);
                foreach (var id in players) Check.That(!pack.ShutOut(id, rig.Host.RealTime), "shut out: " + id);
                Check.Equal("sent to case", Cmd(rig, 139, "fine", true), "the last player");
                return "";
            });

            Add(list, "RE3", () =>
            {
                var (rig, _) = Commands12(SlowCommand, 2);
                Cmd(rig, 2, "slow", true);
                rig.Host.RemovePlayer(2);
                rig.Host.AddPlayer(3, "P2", false);
                Play(rig, 1);
                Check.Equal("sent to case", Cmd(rig, 3, "slow", true), "under the new number");
                Check.That(Cmd(rig, 3, "slow", true).Contains("still running"), "twice under the new number");
                Play(rig, 31);
                Check.Equal(2, rig.Host.LogCount("[case] slow done"), "runs; " + rig.LastErrors());
                return "";
            });

            Add(list, "RE4", () =>
            {
                var (rig, _) = Commands12(SlowCommand, 1);
                for (int i = 0; i < 2; i++) Check.Equal("sent to case", Cmd(rig, 1, "slow", false, true), "the host's " + i);
                Play(rig, 31);
                Check.Equal(2, rig.Host.LogCount("[case] slow done"), "runs; " + rig.LastErrors());
                return "";
            });

            Add(list, "RE5", () =>
            {
                var (rig, pack) = Commands12("commands.register{ id = 'bad', who = 'everyone', run = function() task.wait(0.1) error('x') end } " +
                    "commands.register{ id = 'spin', who = 'everyone', run = function() task.wait(0.1) while true do end end }", 2, 3);
                for (int i = 0; i < 3; i++)
                {
                    Check.Equal("sent to case", Cmd(rig, 2, "bad", true), "bad " + i);
                    Play(rig, 0.5);
                }
                // Ordinary errors shut nobody out.
                Check.Equal("sent to case", Cmd(rig, 2, "bad", true), "after three errors; " + rig.LastErrors());
                Play(rig, 0.5);
                double shut = 0;
                for (int i = 0; i < 3; i++)
                {
                    Check.Equal("sent to case", Cmd(rig, 2, "spin", true), "spin " + i);
                    if (i == 2) shut = rig.Host.Time;
                    Play(rig, 2);
                }
                Check.That(Cmd(rig, 2, "bad", true).Contains("refuses your commands"), "not shut out; " + rig.LastErrors());
                Check.Equal("sent to case", Cmd(rig, 3, "bad", true), "the other player");
                // The shut-out ends after 60 s.
                rig.Host.Time = shut + 57;
                Check.That(Cmd(rig, 2, "bad", true).Contains("refuses your commands"), "let in too early; " + rig.LastErrors());
                rig.Host.Time = shut + 61;
                Check.Equal("sent to case", Cmd(rig, 2, "bad", true), "still shut out; " + rig.LastErrors());
                Running(rig, pack);
                return "";
            });
        }
    }
}
