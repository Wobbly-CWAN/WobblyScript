using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // modes.all, modes.start and modes.ended, and the event other mods hear about a teleported object.
    internal static partial class GateCases
    {
        // Says every end it hears, as "[id] ended <mode> <how> <why>".
        private const string HearsEnds = "modes.ended:connect(function(m, how, why) print('ended', m.id, how, why) end) ";

        // "game", with the modes a to e, each ending in its own way, and "watch", which only listens.
        private static (Rig Rig, PackRuntime Game, PackRuntime Watch) ModeGames()
        {
            var rig = new Rig();
            rig.Approved.Add("game/modes.start");
            var game = Started12(rig, "game",
                "modes.register{ id = 'a', on_start = function() print('start a') end, on_stop = function() print('stop a') end } " +
                "modes.register{ id = 'b', on_start = function() print('start b') end } " +
                "modes.register{ id = 'c', on_start = function() return false, 'nobody here' end } " +
                "modes.register{ id = 'd', on_start = function() error('broken') end } " +
                "modes.register{ id = 'e', on_start = function() task.wait(0.2) error('broke later') end }", Permits("modes.start"));
            var watch = Started12(rig, "watch", HearsEnds);
            return (rig, game, watch);
        }

        private static List<string> Ends(Rig rig, string pack = "watch")
        {
            var start = "[" + pack + "] ended ";
            return rig.Host.Logs.Where(l => l.Contains(start)).Select(l => l.Substring(l.IndexOf(start, StringComparison.Ordinal) + start.Length)).ToList();
        }

        private static void HeardEnds(Rig rig, params string[] ends) =>
            Check.Equal(string.Join("|", ends), string.Join("|", Ends(rig)), "the ends heard; " + rig.LastErrors());

        // Runs code in one Tick: what it noted hasn't been switched on yet.
        private static DynValue Now(Rig rig, PackRuntime pack, string code)
        {
            DynValue result = null;
            rig.S.Enqueue(new WorkItem
            {
                Pack = pack, Scope = pack.LoadScope, Fn = pack.Script.LoadString(code, null, "now"), What = "now", Done = r => result = r,
            });
            rig.Frame();
            Check.That(result != null, "didn't run: " + rig.LastErrors());
            return result;
        }

        // What modes.start answers, "true" or why not.
        private static string Starts(Rig rig, PackRuntime pack, string id)
        {
            var result = Now(rig, pack, "local ok, why = modes.start('" + id + "') return ok and 'true' or why");
            return result.String;
        }

        private static string Running(Rig rig) => rig.S.ActiveMode?.Key ?? "none";

        private static void ModeCalls(List<GateCase> list)
        {
            Add(list, "MC1", () =>
            {
                var rig = new Rig();
                var bee = Started12(rig, "bee", "modes.register{ id = 'r', on_start = function() end }",
                    ", \"modes\": [{ \"id\": \"r\", \"name\": \"Race\" }]");
                Started12(rig, "ant", "modes.register{ id = 'x', on_start = function() end }",
                    ", \"modes\": [{ \"id\": \"x\", \"name\": \"Tag\" }]");
                var broken = Started12(rig, "broken", "modes.register{ id = 'y', on_start = function() end } error('no')");
                Check.Equal(PackState.Faulted, broken.Info.State, "the broken pack");
                Rig.Info(Rig.Dir("off", "modes.register{ id = 'z', on_start = function() end }"));
                var lists = "local out = {} for _, m in ipairs(modes.all()) do " +
                    "out[#out + 1] = m.id .. ' ' .. m.name .. ' ' .. m.pack .. ' ' .. tostring(m.is_running) end " +
                    "return table.concat(out, '|')";
                Check.Equal("bee:r Race bee false|ant:x Tag ant false", rig.Eval(bee, lists).String, "without a mode");
                SwitchTo(rig, "ant:x");
                Check.Equal("bee:r Race bee false|ant:x Tag ant true", rig.Eval(bee, lists).String, "with one");
                Check.That(rig.Eval(bee, "local a, b = modes.all(), modes.all() return a ~= b and a[1] ~= b[1]").Boolean, "the same table");
                int n = 0;
                foreach (var call in new[] { "modes.all()", "modes.start('ant:x')" })
                {
                    var early = Started12(rig, "early" + n++, call);
                    Check.Equal(PackState.Faulted, early.Info.State, call + " while loading");
                    rig.Expect(call.Substring(0, call.IndexOf('(')) +
                        ": not while the script loads; call it in a function that runs later");
                }
                return "";
            });

            Add(list, "MC2", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("game/modes.start");
                rig.Approved.Add("game/world.spawn");
                var game = Started12(rig, "game",
                    "modes.register{ id = 'a', on_start = function() thing = world.spawn('flag', position.new(0, 0, 0)) " +
                    "task.delay(0.5, function() print('asked', modes.start('b')) end) end, " +
                    "on_stop = function() print('stop a') end } " +
                    "modes.register{ id = 'b', on_start = function() print('start b') end }", Permits("world.spawn", "modes.start"));
                var other = Started12(rig, "other",
                    "modes.register{ id = 'b', on_start = function() end } modes.register{ id = 'only', on_start = function() end }");
                SwitchTo(rig, "game:a");
                Play(rig, 1);
                Says(rig, "[game] asked true");
                Says(rig, "[game] start b");
                Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("[game] stop a")), "on_stop");
                Check.Equal(0, rig.Host.AliveObjects, "things");
                Check.Equal("game:b", Running(rig), "the mode");
                Check.Equal("game:b", rig.Host.ModeKeys.Last(), "the setting");
                Check.Equal("game started b", rig.Host.Feeds.Last(), "the feed");
                Check.Equal("that game mode is running already", Starts(rig, game, "b"), "the running mode");
                Check.Equal("unknown game mode none", Starts(rig, game, "none"), "none");
                Check.Equal("unknown game mode gone", Starts(rig, game, "gone"), "an unknown mode");
                Play(rig, 2);
                Check.Equal("true", Starts(rig, game, "only"), "another pack's, by its short id");
                Play(rig, 0.1);
                Check.Equal("other:only", Running(rig), "the mode");
                Play(rig, 2);
                Check.Equal("true", Starts(rig, game, "b"), "its own first");
                Play(rig, 0.1);
                Check.Equal("game:b", Running(rig), "the mode");
                Play(rig, 2);
                Check.Equal("true", Starts(rig, game, "other:b"), "a full id");
                Play(rig, 0.1);
                Check.Equal("other:b", Running(rig), "the mode");
                Play(rig, 2);
                var third = Started12(rig, "third", "", Permits("modes.start"));
                rig.Approved.Add("third/modes.start");
                Check.Equal("more than one pack has b: game:b, other:b", Starts(rig, third, "b"), "an id two packs have");
                return "";
            });

            Add(list, "MC3", () =>
            {
                var rig = new Rig();
                Started12(rig, "game",
                    "modes.register{ id = 'told', on_start = function() modes.stop('Red wins') end } " +
                    "modes.register{ id = 'quiet', on_start = function() modes.stop() end }");
                Started12(rig, "watch", "modes.ended:connect(function(m, how, why) " +
                    "print('ended', m.id, how, type(why), why, m.name, m.pack, m.is_running) end)");
                SwitchTo(rig, "game:told");
                SwitchTo(rig, "game:quiet");
                HeardEnds(rig, "game:told finished string Red wins told game false",
                    "game:quiet finished nil nil quiet game false");
                return "";
            });

            Add(list, "MC4", () =>
            {
                var (rig, game, _) = ModeGames();
                SwitchTo(rig, "game:c");
                HeardEnds(rig, "game:c refused nobody here");
                SwitchTo(rig, "game:d");
                SwitchTo(rig, "game:e");
                Play(rig, 0.5);
                var ends = Ends(rig);
                Check.Equal(3, ends.Count, "one end each: " + string.Join("|", ends));
                Check.That(ends[1].StartsWith("game:d failed ", StringComparison.Ordinal) && ends[1].Contains("broken"), ends[1]);
                Check.That(ends[2].StartsWith("game:e failed ", StringComparison.Ordinal) && ends[2].Contains("broke later"), ends[2]);
                SwitchTo(rig, "game:a");
                game.Fault("too slow");
                Play(rig, 0.1);
                Check.Equal("game:a failed too slow", Ends(rig).Last(), "a fault");
                Check.Equal(4, Ends(rig).Count, "ends");

                // A fault that on_stop itself brings is the only end told, whichever way the mode was ending.
                foreach (var ending in new[] { "switched", "finished", "failed" })
                {
                    var other = new Rig();
                    var module = new ModuleDef { Name = "t.fault", Major = 1, Owner = "test" };
                    module.Functions["now"] = new ModuleFn(c =>
                    {
                        c.Pack.PendingFault = "stopped by on_stop";
                        return DynValue.Nil;
                    }, max: 0);
                    other.S.Modules.Register(module);
                    var start = ending == "switched" ? "" : ending == "finished" ? "modes.stop('won')" : "task.wait(0.1) error('no')";
                    Started12(other, "game", "local fault = use('t.fault') modes.register{ id = 'a', on_start = function() " + start +
                        " end, on_stop = function() fault.now() end }", ", \"uses\": { \"t.fault\": 1 }");
                    Started12(other, "watch", HearsEnds);
                    SwitchTo(other, "game:a");
                    if (ending == "switched") SwitchTo(other, "none");
                    Play(other, 0.5);
                    HeardEnds(other, "game:a failed stopped by on_stop");
                }
                return "";
            });

            Add(list, "MC5", () =>
            {
                var (rig, game, _) = ModeGames();
                SwitchTo(rig, "game:a");
                SwitchTo(rig, "game:b");
                SwitchTo(rig, "none");
                HeardEnds(rig, "game:a switched nil", "game:b stopped nil");
                SwitchTo(rig, "game:a");
                Check.Equal("true", Starts(rig, game, "c"), "a mode that refuses");
                Play(rig, 0.5);
                HeardEnds(rig, "game:a switched nil", "game:b stopped nil", "game:a switched nil", "game:c refused nobody here");
                return "";
            });

            Add(list, "MC6", () =>
            {
                var (rig, _, _) = ModeGames();
                rig.Approved.Add("again/modes.start");
                var again = Started12(rig, "again", "local n = 1 modes.ended:connect(function() print('at', time.now()) " +
                    "if n < 20 then n = n + 1 print('answer', modes.start('game:c')) end end)", Permits("modes.start"));
                Check.Equal("true", Starts(rig, again, "game:c"), "the first start");
                Play(rig, 45);
                var at = rig.Host.Logs.Where(l => l.Contains("[again] at ")).Select(l => double.Parse(
                    l.Substring(l.LastIndexOf(' ') + 1), CultureInfo.InvariantCulture)).ToList();
                Check.Equal(20, at.Count, "starts");
                Check.Equal(19, rig.Host.Logs.Count(l => l.Contains("[again] answer true")), "answers");
                var gaps = at.Skip(1).Zip(at, (next, before) => next - before).ToList();
                Check.That(gaps.All(g => g > 1.9 && g < 2.2), "seconds between: " + gaps.Min() + " to " + gaps.Max());
                return "";
            });

            Add(list, "MC7", () =>
            {
                var rig = new Rig();
                var own = Started12(rig, "case",
                    "modes.register{ id = 'a', on_start = function() end, on_stop = function() print('from on_stop', modes.start('b')) end } " +
                    "modes.register{ id = 'b', on_start = function() end }", Permits("modes.start"));
                var unlisted = Started12(rig, "unlisted", "");
                rig.Approved.Add("unlisted/modes.start");
                Check.Equal("not allowed", Starts(rig, unlisted, "case:a"), "not in the manifest");
                Check.Equal("not allowed", Starts(rig, own, "a"), "its own mode, not ticked");
                rig.Approved.Add("case/modes.start");
                Check.Equal("true", Starts(rig, own, "a"), "ticked");
                Play(rig, 3);
                rig.Approved.Remove("case/modes.start");
                Check.Equal("not allowed", Starts(rig, own, "b"), "taken back");
                rig.Approved.Add("case/modes.start");
                rig.Host.IsAuthority = false;
                Check.Equal("not the host", Starts(rig, own, "b"), "not the host");
                rig.Host.IsAuthority = true;
                SwitchTo(rig, "none");
                Says(rig, "[case] from on_stop false the mode or script has ended");
                Check.Equal("none", Running(rig), "the mode");
                return "";
            });

            Add(list, "MC8", () =>
            {
                var (rig, game, _) = ModeGames();
                Check.Equal("true", Starts(rig, game, "b"), "the script's");
                SwitchTo(rig, "game:a");
                Play(rig, 3);
                Check.Equal("game:a", Running(rig), "the host's pick in the same moment");
                Check.Equal("true", Starts(rig, game, "b"), "the script's");
                Play(rig, 0.1);
                Check.Equal("true", Starts(rig, game, "a"), "one that has to wait");
                SwitchTo(rig, "none");
                Play(rig, 3);
                Check.Equal("none", Running(rig), "the host's pick while it waited");
                return "";
            });

            Add(list, "MC9", () =>
            {
                var (rig, game, _) = ModeGames();
                rig.Approved.Add("two/modes.start");
                var two = Started12(rig, "two", "", Permits("modes.start"));
                DynValue first = null, second = null;
                foreach (var (pack, id, take) in new (PackRuntime, string, Action<DynValue>)[]
                    { (game, "a", r => first = r), (two, "game:b", r => second = r) })
                    rig.S.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = pack.LoadScope, What = "same tick", Done = take,
                        Fn = pack.Script.LoadString("local ok, why = modes.start('" + id + "') return ok and 'true' or why", null, "now"),
                    });
                rig.Frame();
                Check.Equal("true", first?.String, "the first");
                Check.Equal("still busy, try again in a moment", second?.String, "the second");
                Play(rig, 0.1);
                Check.Equal("game:a", Running(rig), "the mode");

                // The wish has to wait now, and its pack may change its mind.
                Check.Equal("true", Starts(rig, game, "b"), "b");
                Check.Equal("true", Starts(rig, game, "c"), "c instead");
                Check.Equal("still busy, try again in a moment", Starts(rig, two, "game:b"), "another pack");
                Play(rig, 3);
                Check.Equal("game:c refused nobody here", Ends(rig).Last(), "what ran");
                Check.That(!rig.Host.Logged("[game] start b"), "b ran");

                Play(rig, 3);
                Check.Equal("true", Starts(rig, two, "game:a"), "a start");
                Play(rig, 0.1);
                Check.Equal("true", Starts(rig, two, "game:b"), "one that waits");
                two.Stop("test", true);
                Play(rig, 3);
                Check.Equal("game:a", Running(rig), "a stopped pack's wish");

                var three = Started12(rig, "three", "modes.register{ id = 'x', on_start = function() end }");
                SwitchTo(rig, "none");
                Check.Equal("true", Starts(rig, game, "b"), "a start");
                Play(rig, 0.1);
                SwitchTo(rig, "none");
                Check.Equal("true", Starts(rig, game, "three:x"), "one that waits");
                three.Stop("test", true);
                Play(rig, 3);
                Check.That(Ends(rig).Last().StartsWith("three:x refused ", StringComparison.Ordinal), "a target that went: " + Ends(rig).Last());
                return "";
            });

            Add(list, "MC10", () =>
            {
                var rig = new Rig();
                Started12(rig, "watch", HearsEnds + "modes.register{ id = 'a', on_start = function() " +
                    "modes.ended:connect(function() print('inside') end) modes.stop() end }");
                SwitchTo(rig, "watch:a");
                Play(rig, 0.5);
                HeardEnds(rig, "watch:a finished nil");
                Check.That(!rig.Host.Logged("[watch] inside"), "the ended mode heard its own end");
                return "";
            });

            Add(list, "MC11", () =>
            {
                var (rig, game, _) = ModeGames();
                SwitchTo(rig, "game:a");
                SwitchTo(rig, "game:gone");
                HeardEnds(rig);
                Check.Equal("game:a", Running(rig), "the mode goes on");
                SwitchTo(rig, "none");
                Started12(rig, "named", "modes.ended:connect(function(m) print('named', m.id, m.name, m.pack) end)");
                SwitchTo(rig, "game:gone");
                Check.Equal("game:gone refused the pack has no such mode", Ends(rig).Last(), "nothing ran");
                Says(rig, "[named] named game:gone game:gone game");
                var race = Started12(rig, "race", "modes.register{ id = 'r', on_start = function() end }",
                    ", \"modes\": [{ \"id\": \"r\", \"name\": \"Race\" }]");
                race.Fault("test");
                SwitchTo(rig, "race:r");
                Says(rig, "[named] named race:r Race race");
                return "";
            });

            Add(list, "MC12", () =>
            {
                foreach (var ending in new Action<Rig, PackRuntime>[]
                    { (r, game) => game.Stop("test", true), (r, game) => r.S.StopAll("test", true), (r, game) => r.S.UnloadAll("reload") })
                {
                    var (rig, game, _) = ModeGames();
                    SwitchTo(rig, "game:a");
                    ending(rig, game);
                    Play(rig, 0.5);
                    HeardEnds(rig);
                }
                return "";
            });

            Add(list, "OT1", () =>
            {
                var heard = new List<uint>();
                var failed = new List<string>();
                Action<uint> listeners = heard.Add;
                listeners += id => throw new InvalidOperationException("a mod's fault");
                listeners += id => heard.Add(id + 1);
                ModListeners.Each(listeners, 7u, e => failed.Add(e.Message));
                Check.Equal("7 8", string.Join(" ", heard), "heard");
                Check.Equal("a mod's fault", string.Join(" ", failed), "failed");
                ModListeners.Each(null, 7u, e => failed.Add(e.Message));
                return "";
            });
        }
    }
}
