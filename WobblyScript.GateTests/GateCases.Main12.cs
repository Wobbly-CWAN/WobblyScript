using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The main chunk of a 1.2 pack: the pack's code, which may call everything and may wait.
    internal static partial class GateCases
    {
        private static PackRuntime Started12(Rig rig, string id, string main, string extra = "")
        {
            var pack = rig.Start(Rig.Dir12(id, main, extra));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            return pack;
        }

        private static void Running(Rig rig, PackRuntime pack) =>
            Check.Equal(PackState.Running, pack.Info.State, pack.Info.Id + ": " + rig.LastErrors());

        private static void Says(Rig rig, string line) =>
            Check.That(rig.Host.Logged(line), "no \"" + line + "\"; " + rig.LastErrors());

        private static void Main12(List<GateCase> list)
        {
            Add(list, "MA1", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                rig.Approved.Add("case/players.control");
                rig.Host.AddPlayer(2, "Bob", false);
                rig.Host.TeleportsNow = true;
                var pack = Started12(rig, "case",
                    "local m = use('test.spawn') " +
                    "local thing = world.spawn('flag', position.new(0, 0, 0)) " +
                    "local area = areas.circle(position.new(0, 0, 0), 5) " +
                    "task.every(1, function() ticks = (ticks or 0) + 1 end) " +
                    "notify.banner(nil, 'hello') " +
                    "m.spawn() " +
                    "players.find('2'):teleport(position.new(1, 2, 3)) " +
                    "log.info('made', thing.is_valid, area.is_valid)", Permits("world.spawn", "players.control"));
                Running(rig, pack);
                Says(rig, "[case] made true true");
                Play(rig, 3);
                Check.That(LuaNumber(pack, "ticks") >= 2, "the timer: " + LuaNumber(pack, "ticks"));
                Check.Equal(1, rig.Host.Banners.Count, "banners");
                Check.Equal(1, rig.Host.Teleports.Count, "teleports");
                Check.Equal(1, rig.Modules.Spawned.Count, "the module's thing");
                Check.Equal(1, rig.Host.AliveObjects, "things");
                Check.Equal(1, pack.TimerCount, "timers");
                rig.S.StopAll("test", true);
                Play(rig, 1);
                Check.Equal(0, rig.Modules.Spawned.Count, "the module's thing after");
                Check.Equal(0, rig.Host.AliveObjects, "things after");
                return "";
            });

            Add(list, "MA2", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = Started12(rig, "case",
                    "world.spawn('flag', position.new(0, 0, 0)) local area = areas.circle(position.new(0, 0, 0), 5) " +
                    "commands.register{ id = 'go', who = 'host', run = function() end } " +
                    "log.info('made', area.is_valid) error('bad')", Permits("world.spawn"));
                Says(rig, "[case] made true");
                Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                Check.That(pack.Info.Reason.StartsWith("failed to load: ") && pack.Info.Reason.EndsWith("bad"), pack.Info.Reason);
                Play(rig, 1);
                Check.Equal(0, rig.Host.AliveObjects, "things");
                Check.That(Cmd(rig, 1, "go", false, true).Contains("unknown command"), "the command is there");
                return "";
            });

            Add(list, "MA3", () =>
            {
                var rig = new Rig();
                var pack = Started12(rig, "case",
                    "commands.register{ id = 'go', who = 'host', run = function() log.info('command ran') end } " +
                    "task.every(1, function() ticks = (ticks or 0) + 1 end) task.wait(0.5) log.info('after') error('late')");
                Running(rig, pack);
                Play(rig, 3);
                Says(rig, "[case] after");
                rig.Expect("case/server/main.lua:1: late");
                Running(rig, pack);
                Check.Equal(0, rig.S.SessionFaults.Count, "faulted packs");
                Check.That(LuaNumber(pack, "ticks") >= 2, "the timer: " + LuaNumber(pack, "ticks"));
                Cmd(rig, 1, "go", false, true);
                Says(rig, "[case] command ran");
                return "";
            });

            Add(list, "MA4", () =>
            {
                var rig = new Rig();
                rig.S.StartingMode = "case:m";
                var pack = Started12(rig, "case",
                    "modes.register{ id = 'm', on_start = function() log.info('mode on') end } " +
                    "while true do task.wait(1) beats = (beats or 0) + 1 end");
                Running(rig, pack);
                Play(rig, 3);
                Says(rig, "[case] mode on");
                Check.That(LuaNumber(pack, "beats") >= 2, "the loop: " + LuaNumber(pack, "beats"));
                return "";
            });

            Add(list, "MA5", () =>
            {
                const string late = ": register modes and commands at the top of main.lua, before the first task.wait";
                var rig = new Rig();
                var pack = Started12(rig, "case",
                    "local function mode(id) modes.register{ id = id, on_start = function() end } end " +
                    "task.spawn(function() mode('spawned') end) " +
                    "task.delay(0.1, function() commands.register{ id = 'timed', run = function() end } end) " +
                    "task.wait(0.5) mode('waited')");
                Play(rig, 1);
                Running(rig, pack);
                Check.Equal(2, rig.Host.Logs.Count(l => l.Contains("modes.register" + late)), "modes; " + rig.LastErrors());
                Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("commands.register" + late)), "commands; " + rig.LastErrors());
                Check.Equal(0, pack.Modes.Count, "modes registered");
                Check.Equal(0, pack.Commands.Count, "commands registered");
                return "";
            });

            Add(list, "MA6", () =>
            {
                var rig = new Rig();
                var pack = Started12(rig, "case",
                    "commands.register{ id = 'go', mode = 'nope', run = function() end } task.wait(0.1) log.info('went on')");
                Play(rig, 1);
                Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                Check.Equal("failed to load: command go: no mode nope", pack.Info.Reason, "reason");
                Check.That(!rig.Host.Logged("went on"), "it went on");
                // The twin without the command goes on.
                Started12(rig, "twin", "task.wait(0.1) log.info('twin went on')");
                Play(rig, 1);
                Says(rig, "[twin] twin went on");
                return "";
            });

            Add(list, "MA7", () =>
            {
                var rig = new Rig();
                var ran = new List<string>();
                var hook = rig.Module("t.hook");
                hook.OnScriptStart(c => ran.Add("start " + c.PackId + (rig.Host.Logged("[" + c.PackId + "] line") ? " late" : "")));
                hook.OnScriptStop(c => ran.Add("stop " + c.PackId));
                hook.Function("mark", c => ran.Add("line"));
                string uses = Uses(("t.hook", 1));
                Started12(rig, "good", "local m = use('t.hook') m.mark()", uses);
                Check.Equal("start good, line", string.Join(", ", ran), "a 1.2 pack; " + rig.LastErrors());
                ran.Clear();
                Started12(rig, "bad", "local m = use('t.hook') m.mark() error('x')", uses);
                Check.Equal("start bad, line, stop bad", string.Join(", ", ran), "a pack that fails to load");
                ran.Clear();
                var old = rig.Start(Rig.Dir12("old", "log.info('line')", uses, "1.1"));
                rig.Idle();
                Running(rig, old);
                Check.Equal("start old late", string.Join(", ", ran), "a 1.1 pack");
                return "";
            });

            Add(list, "MA8", () =>
            {
                // Of two teleports of 200 ms the longer one is the game's own time (Guard.Excuse), so each pair is 200 ms of the script's:
                // fine while starting, too much after the first wait.
                const string two = "players.find('1'):teleport(position.new(1, 2, 3)) players.find('2'):teleport(position.new(1, 2, 3)) ";
                const string body = two + "log.info('first') task.wait(0.1) " + two + "log.info('second')";
                foreach (var code in new[] { body, "modes.register{ id = 'm', on_start = function() " + body + " end }" })
                {
                    var rig = new Rig();
                    rig.Approved.Add("case/players.control");
                    rig.Host.AddPlayer(2, "Bob", false);
                    rig.Host.TeleportsNow = true;
                    rig.Host.SlowMs = 200;
                    if (code != body) rig.S.StartingMode = "case:m";
                    var pack = Started12(rig, "case", code, Permits("players.control"));
                    Play(rig, 1);
                    Says(rig, "[case] first");
                    rig.Expect("aborted: deadline");
                    Check.That(!rig.Host.Logged("[case] second"), "it went on");
                    Running(rig, pack);
                }
                return "";
            });

            Add(list, "MA9", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = Started12(rig, "case",
                    "local count = 0 " +
                    "local function make() task.every(1, function() end) world.spawn('flag', position.new(0, 0, 0)) end " +
                    "modes.register{ id = 'm', on_start = function() count = count + 1 log.info('start', count) make() end }",
                    Permits("world.spawn"));
                for (int i = 1; i <= 2; i++)
                {
                    rig.S.RequestMode("case:m");
                    Play(rig, 1);
                    Says(rig, "[case] start " + i);
                    Check.Equal(1, pack.TimerCount, "timers in the mode");
                    Check.Equal(1, rig.Host.AliveObjects, "things in the mode");
                    rig.S.RequestMode("none");
                    Play(rig, 1);
                    Check.Equal(0, pack.TimerCount, "timers after it");
                    Check.Equal(0, rig.Host.AliveObjects, "things after it");
                }
                return "";
            });

            Add(list, "MA10", () =>
            {
                var rig = new Rig();
                rig.Host.Place(1, 0, 0, 0);
                var pack = Started12(rig, "case",
                    "local a = areas.circle(position.new(0, 0, 0), 5) log.info('here') " +
                    "log.info('holds', a:contains(position.new(1, 0, 1)), #a:players()) a:remove() log.info('left', a.is_valid)");
                Play(rig, 1);
                Says(rig, "[case] here");
                Says(rig, "[case] holds true 1");
                Says(rig, "[case] left false");
                Running(rig, pack);
                return "";
            });

            Add(list, "MA11", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = Started12(rig, "case",
                    "local o = world.spawn('flag', position.new(0, 0, 0)) log.info('here') " +
                    "log.info('moved', o:teleport(position.new(1, 2, 3)), o:distance_to(position.new(1, 2, 3)))", Permits("world.spawn"));
                Play(rig, 1);
                Says(rig, "[case] here");
                Says(rig, "[case] moved true 0");
                Check.Equal(1, rig.Host.ObjectMoves.Count, "moves");
                Running(rig, pack);
                return "";
            });
        }
    }
}
