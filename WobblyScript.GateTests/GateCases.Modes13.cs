using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // A mode started on a map, and a mode that refuses after a wait.
    internal static partial class GateCases
    {
        private static string Manifest13Modes(params string[] ids) =>
            ", \"modes\": [" + string.Join(", ", ids.Select(i => "{ \"id\": \"" + i + "\", \"name\": \"" + i + "\" }")) + "]";

        // A mode that says what it was started with.
        private static string SaysMap(string id) => "modes.register{ id = '" + id + "', on_start = function(options) " +
            "print('start " + id + "', type(options), tostring(options.map)) end } ";

        private const string HearsMaps = "modes.ended:connect(function(m, how, why) print('ended', m.id, how, why, tostring(m.map)) end) ";

        private static (Rig Rig, PackRuntime Game, PackRuntime Manager) MapGames(string watch = HearsMaps)
        {
            var rig = new Rig();
            rig.Approved.Add("manager/modes.start");
            var game = Started12(rig, "game", SaysMap("a") + SaysMap("b"), Manifest13Modes("a", "b"));
            var manager = Started12(rig, "manager", watch, Permits("modes.start"));
            return (rig, game, manager);
        }

        private static string StartsOn(Rig rig, PackRuntime pack, string id, string map)
        {
            var result = Now(rig, pack, "local ok, why = modes.start('" + id + "', { map = '" + map + "' }) return ok and 'true' or why");
            return result.String;
        }

        private static string MapsListed(Rig rig, PackRuntime pack) => rig.Eval(pack,
            "local out = {} for _, m in ipairs(modes.all()) do out[#out + 1] = m.id .. ' ' .. tostring(m.map) end " +
            "return table.concat(out, '|')").String;

        // A mode "m" that waits, then runs <c>after</c>; on_stop says whether the thing was still there.
        private static (Rig, PackRuntime) Late13(string after, string runtime = "1.3", string stop = "", string before = "")
        {
            var rig = new Rig();
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Start(Rig.Dir("case", "modes.register{ id = 'm', on_start = function() " + Makes + before +
                " task.wait(0.5) " + after + " end, on_stop = function() print('stopped', thing ~= nil and thing.is_valid) " + stop + " end } " +
                HearsMaps, Permits("world.spawn"), runtime));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            SwitchTo(rig, "case:m");
            Check.That(rig.S.ActiveMode != null, "not running; " + rig.LastErrors());
            return (rig, pack);
        }

        private static int Lines(Rig rig, string part) => rig.Host.Logs.Count(l => l.Contains(part));

        private static void Modes13Cases(List<GateCase> list)
        {
            Add(list, "MS13", () =>
            {
                var (rig, _, manager) = MapGames();
                Check.Equal("true", StartsOn(rig, manager, "game:a", "world:Harbour"), "start");
                Play(rig, 0.2);
                Says(rig, "[game] start a table world:Harbour");
                Says(rig, "[manager] started game:a, map world:Harbour");
                Check.Equal("manager started a", string.Join("|", rig.Host.Feeds), "feed");
                Check.Equal("game:a world:Harbour|game:b nil", MapsListed(rig, manager), "modes.all");
                SwitchTo(rig, "game:b");
                Play(rig, 0.1);
                Says(rig, "[manager] ended game:a switched nil world:Harbour");
                // 80 characters: player-made maps are a prefix and a title.
                var longest = new string('x', 80);
                Play(rig, 2.5);
                Check.Equal("true", StartsOn(rig, manager, "game:a", longest), "80 characters");
                Play(rig, 0.2);
                Says(rig, "start a table " + longest);
                return "";
            });

            Add(list, "MS14", () =>
            {
                var (rig, _, manager) = MapGames();
                SwitchTo(rig, "game:a");
                Says(rig, "[game] start a table nil");
                Check.Equal("game:a nil|game:b nil", MapsListed(rig, manager), "modes.all");
                Check.That(rig.Eval(manager, "return modes.all()[1].map == nil and next({ map = modes.all()[1].map }) == nil").Boolean, "map");
                // The host picks the mode while a start with a map waits: the map is dropped.
                Check.Equal("true", StartsOn(rig, manager, "game:b", "first"), "start");
                Play(rig, 0.2);
                Check.Equal("true", StartsOn(rig, manager, "game:a", "dropped"), "a start that waits");
                SwitchTo(rig, "game:a");
                Play(rig, 3);
                Check.Equal("game:a", Running(rig), "the host's");
                Check.That(!rig.Host.Logged("dropped"), "the map went on");
                // Nor does a dropped one come back with a later start without options.
                Check.Equal("true", Starts(rig, manager, "game:b"), "a start without options");
                Play(rig, 3);
                Check.Equal("game:a nil|game:b nil", MapsListed(rig, manager), "after it");
                Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:a', {}))").String, "empty options");
                return "";
            });

            Add(list, "MS15", () =>
            {
                var calls = new[]
                {
                    ("{ mapp = 'x' }", "modes.start: unknown option mapp"),
                    ("{ 'x' }", "modes.start: unknown option 1"),
                    ("{ map = 1 }", "modes.start: map must be a string"),
                    ("{ map = '' }", "modes.start: map must be 1 to 80 characters, without line breaks or other control characters"),
                    ("{ map = string.rep('x', 81) }", "modes.start: map must be 1 to 80 characters"),
                    ("{ map = 'a\\nb' }", "modes.start: map must be 1 to 80 characters"),
                    ("'x'", "bad argument #2 to 'modes.start'"),
                };
                // Without the permission too: the arguments are looked at first.
                var rig = new Rig();
                var pack = Started12(rig, "case", "function go() end");
                foreach (var (options, error) in calls)
                {
                    var said = rig.Eval(pack, "local ok, why = pcall(function()\n\nreturn modes.start('a', " + options + ")\nend) " +
                        "return tostring(ok) .. ' ' .. tostring(why)").String;
                    Check.That(said.StartsWith("false ") && said.Contains(error), options + ": " + said);
                    Check.That(said.Contains("eval:3"), options + " doesn't name the caller's line: " + said);
                }
                return "";
            });

            Add(list, "MS16", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/modes.start");
                var pack = Started12(rig, "case", "modes.register{ id = 'm', on_start = function() print('plain') end }", Permits("modes.start"));
                Check.Equal("true", StartsOn(rig, pack, "m", "x"), "start");
                Play(rig, 0.2);
                Says(rig, "[case] plain");
                Check.Equal("case:m", Running(rig), "running");
                return "";
            });

            Add(list, "MS17", () =>
            {
                var (rig, _, manager) = MapGames();
                Check.Equal("true", StartsOn(rig, manager, "game:b", "zero"), "first");
                Play(rig, 0.2);
                Check.Equal("true", StartsOn(rig, manager, "game:a", "one"), "waits");
                Check.Equal("true", StartsOn(rig, manager, "game:a", "two"), "replaces it");
                Play(rig, 3);
                Says(rig, "[game] start a table two");
                Check.Equal(0, Lines(rig, "start a table one"), "the first map");
                Check.Equal("true", StartsOn(rig, manager, "game:b", "three"), "waits");
                Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:b'))").String, "replaced without a map");
                Play(rig, 3);
                Says(rig, "[game] start b table nil");
                // A pack that stops takes its noted start and the map with it.
                rig.Approved.Add("other/modes.start");
                var other = Started12(rig, "other", "function go() end", Permits("modes.start"));
                Check.Equal("true", StartsOn(rig, other, "game:a", "gone"), "noted");
                other.Stop("test", true);
                Play(rig, 3);
                Check.Equal("game:b", Running(rig), "still");
                return "";
            });

            Add(list, "MS18", () =>
            {
                var (rig, game, manager) = MapGames();
                Check.Equal("true", StartsOn(rig, manager, "game:a", "first"), "start");
                Play(rig, 0.2);
                SwitchTo(rig, "none");
                Check.Equal("true", StartsOn(rig, manager, "game:b", "north"), "noted");
                game.Stop("test", true);
                Play(rig, 3);
                Says(rig, "[manager] ended game:b refused the pack has no such mode north");
                // With what the manifest says, though nobody has the mode.
                Check.Equal("none", Running(rig), "nothing runs");
                return "";
            });

            Add(list, "MS19", () =>
            {
                var (rig, _, manager) = MapGames();
                Check.Equal("true", StartsOn(rig, manager, "game:a", "one"), "start");
                Play(rig, 0.2);
                Check.Equal("that game mode is running already", StartsOn(rig, manager, "game:a", "two"), "another map");
                Check.Equal("game:a one|game:b nil", MapsListed(rig, manager), "the map");
                // From a mode's own on_stop nothing can be started, with a map or without: as before.
                var from = new Rig();
                from.Approved.Add("case/modes.start");
                var pack = Started12(from, "case", "modes.register{ id = 'a', on_start = function() end, on_stop = function() " +
                    "print('asked', modes.start('b', { map = 'after' })) end } " + SaysMap("b"), Manifest13Modes("a", "b") + Permits("modes.start"));
                SwitchTo(from, "case:a");
                SwitchTo(from, "none");
                Play(from, 3);
                Says(from, "[case] asked false the mode or script has ended");
                Check.Equal("none", Running(from), "nothing started");
                Running(from, pack);
                return "";
            });

            Add(list, "RF1", () =>
            {
                var (rig, pack) = Late13("return false, 'the map did not load'");
                Check.Equal(1, rig.Host.AliveObjects, "things before");
                Play(rig, 1);
                Ended(rig, pack);
                Check.Equal(1, Stops12(rig), "on_stop");
                Says(rig, "[case] stopped true");
                Says(rig, "[case] ended case:m refused the map did not load nil");
                Check.Equal(1, Lines(rig, "] ended "), "ends");
                Check.Equal("m didn't start: the map did not load", string.Join("|", rig.Host.Feeds), "feed");
                Says(rig, "[case] m didn't start: the map did not load");
                Check.Equal(" (the map did not load)", rig.S.ModeNote("case:m"), "note");
                return "";
            });

            Add(list, "RF2", () =>
            {
                var (rig, _) = Late13("return false, 'race over'", "1.2");
                Play(rig, 1);
                Check.That(rig.S.ActiveMode != null, "a 1.2 pack's mode ended");
                rig.Expect("[case] on_start answered false after a wait, which does nothing: use modes.stop(\"why\")");
                Check.Equal(0, rig.Host.Feeds.Count, "feed");
                Check.Equal(0, Stops12(rig), "on_stop");
                return "";
            });

            Add(list, "RF3", () =>
            {
                // modes.stop in the same step as the refusal, and one with a wait between.
                foreach (var after in new[] { "modes.stop('done') return false, 'no'", "return modes.stop('done')" })
                {
                    var (rig, pack) = Late13(after);
                    Play(rig, 1);
                    Ended(rig, pack);
                    Says(rig, "[case] ended case:m finished done nil");
                    Check.Equal(1, Lines(rig, "] ended "), "ends");
                    Check.Equal(1, Stops12(rig), "on_stop");
                    Check.Equal("m ended: done", string.Join("|", rig.Host.Feeds), "feed");
                }
                // Asked from a timer while on_start waits: the mode is over by the time it would refuse.
                var (waited, _) = Late13("return false, 'no'", before: "task.delay(0.2, function() modes.stop('first') end)");
                Play(waited, 1);
                Says(waited, "[case] ended case:m finished first nil");
                Check.Equal(1, Lines(waited, "] ended "), "ends");
                // Switched off while it waits: nothing happens.
                var (off, _) = Late13("return false, 'no'");
                SwitchTo(off, "none");
                Play(off, 1);
                Check.Equal(0, off.Host.Feeds.Count, "feed");
                Check.Equal(1, Lines(off, "] ended "), "ends");
                return "";
            });

            Add(list, "RF4", () =>
            {
                foreach (var after in new[] { "return false", "return false, 5", "task.wait(0.1) return false" })
                {
                    var (rig, pack) = Late13(after);
                    Play(rig, 1);
                    Ended(rig, pack);
                    Check.Equal("m didn't start: the mode didn't start", string.Join("|", rig.Host.Feeds), after);
                }
                return "";
            });

            Add(list, "RF5", () =>
            {
                // An error in on_stop is logged, and the mode still ends as refused.
                var (rig, pack) = Late13("return false, 'why'", stop: "error('broken stop')");
                Play(rig, 1);
                Ended(rig, pack);
                rig.Expect("broken stop");
                Says(rig, "[case] ended case:m refused why nil");
                Check.Equal(1, Lines(rig, "] ended "), "ends");
                // One that stops the whole pack: "failed", once.
                var bad = new Rig();
                bad.Approved.Add("case/world.spawn");
                Started12(bad, "watch", HearsMaps);
                var faulted = bad.Start(Rig.Dir("case", "modes.register{ id = 'm', on_start = function() task.wait(0.5) return false, 'why' end, " +
                    "on_stop = function() while true do end end }", "", "1.3"));
                bad.Idle();
                SwitchTo(bad, "case:m");
                // It faults the pack at the last of a number of aborts: each round before ends as refused.
                int rounds = 0;
                while (faulted.Info.State == PackState.Running && rounds < 20)
                {
                    Play(bad, 1);
                    rounds++;
                    Check.Equal(rounds, Lines(bad, "] ended "), "ends after round " + rounds);
                    if (faulted.Info.State == PackState.Running) SwitchTo(bad, "case:m");
                }
                Check.Equal(PackState.Faulted, faulted.Info.State, "the pack: " + bad.LastErrors());
                Check.Equal(rounds - 1, Lines(bad, "] ended case:m refused"), "refused");
                Check.Equal(1, Lines(bad, "] ended case:m failed"), "failed");
                return "";
            });

            Add(list, "RF6", () =>
            {
                foreach (var after in new[] { "return true", "return nil, 'x'", "return 0", "return" })
                {
                    var (rig, _) = Late13(after);
                    Play(rig, 1);
                    Check.That(rig.S.ActiveMode != null, "'" + after + "' ended the mode");
                    Check.Equal(0, rig.Host.Feeds.Count, "feed for '" + after + "'");
                }
                return "";
            });

            Add(list, "RF7", () =>
            {
                // A manager that starts the next mode from "refused".
                var rig = new Rig();
                rig.Approved.Add("manager/modes.start");
                var game = rig.Start(Rig.Dir("game", string.Concat(new[] { "a", "b" }.Select(id =>
                    "modes.register{ id = '" + id + "', on_start = function() print('start " + id + "') task.wait(0.5) " +
                    "return false, 'no map' end } ")), Manifest13Modes("a", "b"), "1.3"));
                Check.That(game != null, "didn't start: " + rig.Last.Reason);
                rig.Idle();
                var manager = Started12(rig, "manager", "modes.ended:connect(function(m, how) if how ~= 'refused' then return end " +
                    "print('after', m.id, tostring(m.map)) " +
                    "modes.start(m.id == 'game:a' and 'game:b' or 'game:a', { map = m.map }) end)", Permits("modes.start"));
                Check.Equal("true", StartsOn(rig, manager, "game:a", "north"), "first");
                Play(rig, 9);
                var started = string.Join("", rig.Host.Logs.Where(l => l.Contains("[game] start "))
                    .Select(l => l.Substring(l.Length - 1)));
                Check.That(started.Length >= 3, "started " + started);
                Check.That(!started.Contains("aa") && !started.Contains("bb"), "the same twice in a row: " + started);
                Check.Equal(0, Lines(rig, "after game:a nil") + Lines(rig, "after game:b nil"), "the map of a refused start");
                Running(rig, manager);
                return "";
            });
        }
    }
}
