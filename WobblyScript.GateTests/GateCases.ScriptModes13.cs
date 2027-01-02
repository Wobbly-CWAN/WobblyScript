using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // ScriptModes: another mod starts and stops game modes, and hears how each one ended.
    internal static partial class GateCases
    {
        private const string Overlay = "Map Overlay";

        private sealed class Modded
        {
            public Rig Rig = new Rig();
            public PackRegistry Registry;
            public SessionFlow Flow;

            public Modded(params PackDir[] dirs)
            {
                Registry = new PackRegistry(Rig.Host, new MemorySource("scripts", dirs));
                Registry.Scan();
                Flow = InWorld();
                Flow.Update(Solo, true);
            }

            public Scheduler S => Rig.S;

            public PackRuntime On(string id)
            {
                var info = Registry.Get(id);
                info.Enabled = true;
                return S.StartPack(info, Side.Server, Rig.Host.Session);
            }

            public Modded Loaded(params string[] ids)
            {
                foreach (var id in ids) On(id);
                Rig.Idle();
                News();
                return this;
            }

            public string Go(string id, string map = null, string by = Overlay) =>
                ModeStarts.Start(Registry, S, Flow, by, id, map) ?? "true";

            public bool Stop(string why = null, string by = Overlay) => ModeStarts.Stop(S, by, why);

            /// <summary>Each end since the last look, as "id how why map".</summary>
            public string News()
            {
                S.News.Take(out var ends);
                return string.Join("|", ends.Select(e => e.Id + " " + e.How + " " + (e.Why ?? "-") + " " + (e.Map ?? "-")));
            }

            public string Mode => S.ActiveMode?.Key ?? "none";

            public void Ends(string expected, string what) => Check.Equal(expected, News(), what + "; " + Rig.LastErrors());
        }

        // A folder whose packs come and go.
        private sealed class Folder : IPackSource
        {
            private readonly List<PackDir> dirs;
            public Folder(List<PackDir> dirs) => this.dirs = dirs;
            public string Describe => "scripts";

            public IEnumerable<PackDir> List()
            {
                foreach (var d in dirs) d.Where = Describe + "/" + d.Id;
                return dirs;
            }
        }

        private static PackDir Pack13(string id, string main, string extra = "", string runtime = "1.3") =>
            Rig.Dir(id, main, extra, runtime);

        // "game" with the modes a and b, which say what they were started with.
        private static Modded Games(params PackDir[] more) =>
            new Modded(new[] { Pack13("game", SaysMap("a") + SaysMap("b"), Manifest13Modes("a", "b")) }.Concat(more).ToArray())
                .Loaded("game");

        private static string Body(string id, string start, string stop = "") =>
            "modes.register{ id = '" + id + "', on_start = function(options) " + start + " end, on_stop = function() " + stop + " end } ";

        private static void ScriptModes13(List<GateCase> list)
        {
            Add(list, "SM1", () =>
            {
                var m = Games();
                Check.Equal("true", m.Go("game:a", "world:Harbour"), "start");
                Check.Equal("none", m.Mode, "switched in the call");
                Check.Equal(0, Lines(m.Rig, "start a"), "on_start ran in the call");
                m.Rig.Frame();
                Check.Equal("game:a", m.Mode, "at the next tick");
                m.Rig.Idle();
                Says(m.Rig, "[game] start a table world:Harbour");
                Says(m.Rig, "[Map Overlay] started game:a, map world:Harbour");
                Check.Equal("Map Overlay started a", string.Join("|", m.Rig.Host.Feeds), "feed");
                m.Ends("", "no end yet");
                return "";
            });

            Add(list, "SM2", () =>
            {
                var m = new Modded(
                    Pack13("game", SaysMap("a"), Manifest13Modes("a", "unmade")),
                    Pack13("off", SaysMap("o"), Manifest13Modes("o")),
                    Pack13("slow", SaysMap("s"), Manifest13Modes("s")),
                    Pack13("bad", "error('no')", Manifest13Modes("x")),
                    Pack13("broken", "this is not lua", Manifest13Modes("y")),
                    Pack13("needs", "", Manifest13Modes("n") + ", \"uses\": { \"no.module\": 1 }"));
                m.Flow = new SessionFlow();
                Check.Equal("the script packs haven't started yet, try again in a moment", m.Go("game:a"), "before the packs");
                m.Flow.WorldLoaded(false);
                m.Flow.Update(Hosting, true);
                Check.Equal("script packs don't run in this game: it was started with the game's own Host button", m.Go("game:a"), "vanilla");
                m.Flow = InWorld();
                m.Flow.Update(Solo, true);
                m.Flow.Update(new NetState(), true);
                Check.Equal("no script packs run in this world", m.Go("game:a"), "the session ended");
                m.Flow = InWorld();
                m.Flow.Update(Solo, true);
                foreach (var id in new[] { "game", "slow", "bad", "broken", "needs" }) m.On(id);
                Check.Equal("slow is still loading, try again in a moment", m.Go("slow:s"), "loading");
                m.Rig.Run(5);
                Check.Equal("off is off in this world", m.Go("off:o"), "off");
                Check.That(m.Go("bad:x").StartsWith("bad can't run: ", StringComparison.Ordinal), "faulted: " + m.Go("bad:x"));
                Check.That(m.Go("broken:y").StartsWith("broken can't run: ", StringComparison.Ordinal), "refused: " + m.Go("broken:y"));
                m.Registry.Scan();
                Check.That(m.Go("broken:y").StartsWith("broken can't run: ", StringComparison.Ordinal), "after a scan: " + m.Go("broken:y"));
                Check.That(m.Go("needs:n").StartsWith("needs can't run: ", StringComparison.Ordinal), "not loaded: " + m.Go("needs:n"));
                Check.Equal("the pack has no such mode", m.Go("game:unmade"), "not registered");
                Check.Equal("unknown game mode game:rase", m.Go("game:rase"), "no such mode");
                Check.Equal("unknown game mode a", m.Go("a"), "a short id");
                Check.Equal("unknown game mode ", m.Go(null), "no id");
                var bad = "map must be 1 to 80 characters, without line breaks or other control characters";
                Check.Equal(bad, m.Go("game:a", ""), "an empty map");
                Check.Equal(bad, m.Go("game:a", new string('x', 81)), "a long map");
                Check.Equal(bad, m.Go("game:a", "a\nb"), "two lines");
                string elsewhere = null;
                var thread = new Thread(() => elsewhere = m.Go("game:a"));
                thread.Start();
                thread.Join();
                Check.Equal("only from the game's main thread", elsewhere, "off the thread");
                m.Rig.Host.IsAuthority = false;
                Check.Equal("not the host", m.Go("game:a"), "a client");
                Check.That(!m.Stop(), "a client stops");
                Check.Equal(4, ModeStarts.All(m.Registry, m.S).Count(i => !i.IsOn && i.Pack != "game"), "All works on a client");
                m.Rig.Host.IsAuthority = true;
                Check.Equal("none", m.Mode, "nothing started");
                m.News();
                m.S.SessionFaults["off"] = "too slow";
                m.On("off");
                Check.Equal("off can't run: stopped earlier in this session: too slow", m.Go("off:o"), "faulted earlier");
                return "";
            });

            Add(list, "SM3", () =>
            {
                var seen = -1;
                Rig rig = null;
                Modded One(string start, string stop = "")
                {
                    var m = new Modded(Pack13("case", "local t = use('t.end') " + Body("m", "t.mark() " + start, stop),
                        Manifest13Modes("m") + ", \"uses\": { \"t.end\": 1 }"));
                    rig = m.Rig;
                    m.Rig.Module("t.end").Function("mark", c => c.OnEnd(() => seen = rig.S.News.Waiting));
                    seen = -1;
                    return m.Loaded("case");
                }
                void Case(string start, string end, string what)
                {
                    var m = One(start);
                    Check.Equal("true", m.Go("case:m", "map"), what);
                    Play(m.Rig, 1);
                    m.Ends(end, what);
                    Check.Equal(0, seen, what + ": the record was made before the scope's undo");
                    Check.Equal("none", m.Mode, what);
                }
                Case("return false, 'nobody'", "case:m refused nobody map", "refused at once");
                Case("return false", "case:m refused the mode didn't start map", "refused without a text");
                Case("task.wait(0.2) return false, 'late'", "case:m refused late map", "refused after a wait");
                Case("modes.stop('x')", "case:m finished x map", "finished");
                Case("modes.stop()", "case:m finished - map", "finished without a text");
                foreach (var start in new[] { "error('broke')", "task.wait(0.2) error('broke')" })
                {
                    var m = One(start);
                    m.Go("case:m", "map");
                    Play(m.Rig, 1);
                    var end = m.News();
                    Check.That(end.StartsWith("case:m failed ", StringComparison.Ordinal) && end.Contains("broke") && end.EndsWith(" map", StringComparison.Ordinal), start + ": " + end);
                    Check.That(!end.Contains("|"), "one end: " + end);
                    Check.Equal(0, seen, start + ": before the undo");
                }
                var faulted = One("");
                faulted.Go("case:m", "map");
                faulted.Rig.Idle();
                faulted.S.Get("case").Fault("too much");
                faulted.Ends("case:m failed too much map", "a fault");
                Check.Equal(0, seen, "fault: before the undo");
                return "";
            });

            Add(list, "SM4", () =>
            {
                var m = new Modded(Pack13("case", Body("m", "task.wait(0.2) return false, 'late'"), Manifest13Modes("m"), "1.2")).Loaded("case");
                m.Go("case:m");
                Play(m.Rig, 1);
                m.Ends("", "a 1.2 pack");
                Check.Equal("case:m", m.Mode, "still running");
                return "";
            });

            Add(list, "SM5", () =>
            {
                var m = Games(Pack13("no", Body("m", "return false, 'nobody'"), Manifest13Modes("m"))).Loaded("no");
                m.Go("game:a");
                m.Rig.Idle();
                m.News();
                m.Go("no:m", "w");
                m.Rig.Idle();
                m.Ends("game:a switched - -|no:m refused nobody w", "both");
                return "";
            });

            Add(list, "SM6", () =>
            {
                foreach (var running in new[] { false, true })
                {
                    var m = Games(Pack13("gone", SaysMap("m"), Manifest13Modes("m"))).Loaded("gone");
                    m.Rig.Approved.Add("watch/modes.start");
                    Started12(m.Rig, "watch", HearsMaps);
                    if (running) m.Go("game:a");
                    m.Rig.Idle();
                    m.News();
                    Check.Equal("true", m.Go("gone:m", "w"), "accepted");
                    m.S.Get("gone").Stop("went away", false);
                    m.Rig.Idle();
                    var end = m.News();
                    Check.That(end.StartsWith("gone:m refused ", StringComparison.Ordinal) && !end.Contains("|"), "one end: " + end);
                    Check.Equal(running ? 0 : 1, Lines(m.Rig, "[watch] ended gone:m refused"), "what scripts hear, running " + running);
                }
                return "";
            });

            Add(list, "SM7", () =>
            {
                void Case(Action<Modded> then, string why, string what)
                {
                    var m = Games();
                    Check.Equal("true", m.Go("game:a", "w"), what);
                    then(m);
                    Check.Equal("game:a refused " + why + " w", m.News(), what);
                    m.Rig.Idle();
                    Check.Equal(0, Lines(m.Rig, "start a"), what + ": it still started");
                }
                Case(m => m.S.RequestMode("none"), "another game mode was chosen", "the console");
                Case(m => m.Go("game:b", null, "Other"), "another game mode was chosen", "another mod");
                Case(m => Check.That(m.Stop("enough"), "Stop"), "enough", "Stop");
                Case(m => Check.That(m.Stop(), "Stop"), "-", "Stop without a text");
                Case(m => m.S.StopAll("world unloading", true), "world unloading", "StopAll");
                Case(m => m.S.UnloadAll("reload"), "reload", "a reload");
                var none = Games();
                Check.That(!none.Stop("x"), "nothing to stop");
                none.Go("game:a");
                none.Rig.Idle();
                Check.That(none.Stop("over"), "stops the running one");
                none.Rig.Idle();
                none.Ends("game:a stopped over -", "Stop's text");
                Says(none.Rig, "[Map Overlay] ended game:a: over");
                none.Go("game:a");
                none.Rig.Idle();
                none.Stop("mine");
                none.S.RequestMode("none");
                none.Rig.Idle();
                none.Ends("game:a stopped - -", "the console clears the text");
                return "";
            });

            Add(list, "SM8", () =>
            {
                var m = Games();
                m.Go("game:a", "one");
                m.Rig.Idle();
                Check.Equal("that game mode is running already", m.Go("game:a", "two"), "the same mode");
                Check.That(m.Stop(), "Stop");
                Check.Equal("true", m.Go("game:a", "two"), "after Stop, the same frame");
                m.Rig.Idle();
                Says(m.Rig, "[game] start a table two");
                m.Ends("game:a stopped - one", "the first");
                Check.Equal("game:a", m.Mode, "runs again");
                return "";
            });

            Add(list, "SM9", () =>
            {
                var m = Games();
                m.Rig.Approved.Add("manager/modes.start");
                var manager = Started12(m.Rig, "manager", HearsMaps, Permits("modes.start"));
                Check.Equal("true", Starts(m.Rig, manager, "game:a"), "a script's start");
                m.Rig.Frame();
                Check.Equal("game:a", m.Mode, "the script's runs");
                Play(m.Rig, 0.2);
                // The second within 2 s waits; the host's takes its place.
                Check.Equal("true", Starts(m.Rig, manager, "game:b"), "a waiting start");
                Check.Equal("true", m.Go("game:b"), "the host's");
                m.Rig.Idle();
                Check.Equal("game:b", m.Mode, "at once");
                Check.Equal(0, Lines(m.Rig, "manager started b"), "the script's was dropped");
                m.Ends("game:a switched - -", "no end for the script's wish");
                m.Go("game:a");
                Check.Equal("still busy, try again in a moment", m.S.RequestStart(manager, "game:b", null), "a script while the host's waits");
                m.Rig.Frame();
                Check.Equal("game:a", m.Mode, "the host's");
                return "";
            });

            Add(list, "SM10", () =>
            {
                var m = Games(Pack13("slow", SaysMap("s"), Manifest13Modes("s")));
                m.On("slow");
                // Still loading: no frame yet.
                m.S.StartingMode = "slow:s";
                Check.Equal("true", m.Go("game:a"), "another mode");
                Play(m.Rig, 2);
                Check.That(m.S.ModeKeys().Contains("slow:s"), "the slow pack; " + m.Rig.LastErrors());
                Check.Equal("game:a", m.Mode, "the picked one came after all");
                Check.Equal(0, Lines(m.Rig, "start s"), "it started");
                return "";
            });

            Add(list, "SM11", () =>
            {
                Modded m = null;
                var at = new List<int>();
                m = new Modded(Pack13("case", "local t = use('t.go') " + Body("a", "t.go() print('start a')", "t.go()") +
                    Body("b", "print('start b', game)") + "function later() task.delay(0.1, function() t.go() end) end",
                    Manifest13Modes("a", "b") + ", \"uses\": { \"t.go\": 1 }"));
                string next = null;
                m.Rig.Module("t.go").Function("go", c =>
                {
                    if (next == null) return;
                    var id = next;
                    next = null;
                    Check.Equal("true", m.Go(id), "from inside a script");
                    at.Add(m.Rig.Frames);
                });
                m.Loaded("case");
                void Arrives(string key, string what)
                {
                    for (int i = 0; i < 100 && at.Count == 0; i++) m.Rig.Frame();
                    Check.Equal(1, at.Count, what + ": not called");
                    Check.That(m.Mode != key, what + ": switched in the same tick");
                    m.Rig.Frame();
                    Check.Equal(key, m.Mode, what + ": not in the next tick");
                    at.Clear();
                }
                next = "case:b";
                m.Go("case:a");
                Arrives("case:b", "in on_start");
                m.Stop();
                m.Rig.Idle();
                m.Go("case:a");
                m.Rig.Idle();
                next = "case:b";
                m.Stop();
                Arrives("case:b", "in on_stop");
                m.Stop();
                m.Rig.Idle();
                next = "case:b";
                Now(m.Rig, m.S.Get("case"), "later() return true");
                Play(m.Rig, 0.5);
                Check.Equal("case:b", m.Mode, "from a timer");
                return "";
            });

            Add(list, "SM12", () =>
            {
                var m = Games();
                m.Go("game:a", "w");
                m.Rig.Idle();
                m.S.StopAll("world unloading", true);
                m.Ends("game:a stopped world unloading w", "the world is left");
                var faulted = Games();
                faulted.Go("game:a");
                faulted.Rig.Idle();
                faulted.S.Get("game").Fault("too much");
                faulted.Ends("game:a failed too much -", "only the fault");
                // A fault out of on_stop while the packs stop.
                var late = new Modded(Pack13("case", "local t = use('t.fault') " + Body("m", "", "t.now()"),
                    Manifest13Modes("m") + ", \"uses\": { \"t.fault\": 1 }"));
                late.Rig.Module("t.fault").Function("now", c => late.S.Get("case").Fault("too much"));
                late.Loaded("case");
                late.Go("case:m");
                late.Rig.Idle();
                late.S.StopAll("world unloading", true);
                late.Ends("case:m failed too much -", "a fault in on_stop");
                return "";
            });

            Add(list, "SM13", () =>
            {
                var m = new Modded(Pack13("case", Body("a", "print('asked', modes.start('b'))") + Body("b", ""), Manifest13Modes("a", "b"))).Loaded("case");
                Check.Equal("true", m.Go("case:a"), "a mod needs no permission");
                Play(m.Rig, 0.5);
                Says(m.Rig, "[case] asked false not allowed");
                Check.Equal("case:a", m.Mode, "the pack's own call");
                return "";
            });

            Add(list, "SM14", () =>
            {
                var full = "\"id\": \"full\", \"name\": \"Alpha\", \"short_name\": \"Al\", \"players\": { \"from\": 2, \"to\": 4 }, " +
                    "\"without_map\": true, \"maps\": [], \"needs\": [ { \"tag\": \"start\", \"part\": \"area\", \"least\": 2, \"kind\": \"box\", " +
                    "\"most\": 5, \"numbered\": true, \"inside\": \"field\", \"about\": \"The start\", \"values\": [ { \"name\": \"s\", \"type\": \"text\", \"default\": \"x\", \"about\": \"S\" }, " +
                    "{ \"name\": \"n\", \"type\": \"number\", \"default\": 2 }, { \"name\": \"b\", \"type\": \"toggle\", \"default\": true } ] } ]";
                var m = new Modded(
                    Pack13("case", "", ", \"modes\": [ { " + full + " }, { \"id\": \"bare\", \"name\": \"Zulu\" }, " +
                        "{ \"id\": \"empty\", \"name\": \"Mike\", \"needs\": [], \"maps\": [ { \"id\": \"a\", \"name\": \"A\" } ] } ]"),
                    Pack13("off", "", Manifest13Modes("o")),
                    Pack13("unread", "", ", \"nonsense\": "),
                    Pack13("slow", "task.wait(1)", Manifest13Modes("s")));
                Check.Equal("-", m.Registry.Get("case").Reason ?? "-", "the manifest");
                var second = new PackRegistry(m.Rig.Host, new MemorySource("scripts", Pack13("off", "", Manifest13Modes("o"))),
                    new MemorySource("more", Pack13("off", "", Manifest13Modes("o"))));
                second.Scan();
                Check.Equal("off:o", string.Join("|", ModeStarts.All(second, m.S).Select(i => i.Id)), "a second copy");
                Check.Equal("-", m.Registry.Get("case").Reason ?? "-", "the manifest");
                m.On("case");
                m.On("slow");
                m.Rig.Run(5);
                var all = ModeStarts.All(m.Registry, m.S);
                Check.Equal("Alpha case:full|Mike case:empty|Zulu case:bare|o off:o|s slow:s",
                    string.Join("|", all.Select(i => i.Name + " " + i.Id)), "by name, then id");
                var a = all[0];
                Check.Equal("Al case 2 4 True False False", string.Join(" ", a.ShortName, a.Pack, a.PlayersFrom, a.PlayersTo, a.WithoutMap, a.HasMaps, a.IsOn),
                    "the facts; a registered mode is on, and this pack registers none");
                Check.That(all[2].Needs == null && all[2].PlayersFrom == null && all[2].ShortName == null, "a bare mode");
                Check.That(all[1].Needs != null && all[1].Needs.Count == 0 && all[1].HasMaps, "empty needs, one map");
                var need = a.Needs.Single();
                Check.Equal("start - area box The start 2", string.Join(" ", need.Tag, need.Name ?? "-", need.Part, need.Kind, need.About, need.Least), "the need");
                Check.Equal("5 True field", string.Join(" ", need.Most, need.Numbered, need.Inside), "the need's most, numbered and inside");
                Check.Equal("String x|Double 2|Boolean True", string.Join("|", need.Values.Select(v => v.Default.GetType().Name + " " + v.Default)), "defaults");
                Check.That(ModeStarts.Running(m.S) == null, "none runs");
                Check.That(a.Needs is System.Collections.ObjectModel.ReadOnlyCollection<ScriptModeNeed> &&
                    need.Values is System.Collections.ObjectModel.ReadOnlyCollection<ScriptModeValue>, "lists that can be changed");
                a.Name = "changed";
                Check.Equal("Alpha", ModeStarts.All(m.Registry, m.S)[0].Name, "a new copy each time");
                var games = Games();
                Check.That(ModeStarts.All(games.Registry, games.S).All(i => i.IsOn), "on");
                games.Go("game:a");
                games.Rig.Idle();
                var running = ModeStarts.Running(games.S);
                Check.Equal("game:a a game True", string.Join(" ", running.Id, running.Name, running.Pack, running.IsOn), "running");
                return "";
            });

            Add(list, "SM15", () =>
            {
                // Like Game Manager: its mode runs a round, a game takes its place, and the game's end brings the next round.
                var manager = "local rounds = 0 " +
                    "modes.register{ id = 'next', on_start = function() rounds = rounds + 1 print('round', rounds) " +
                    "task.wait(0.5) modes.start(rounds == 1 and 'game:over' or 'game:no') end } " +
                    "modes.ended:connect(function(m, how) if m.pack == 'game' and (how == 'finished' or how == 'refused') then " +
                    "task.delay(2.5, function() modes.start('manager:next') end) end end)";
                var m = new Modded(
                    Pack13("game", Body("over", "task.wait(0.5) modes.stop('done')") + Body("no", "return false, 'nobody'"), Manifest13Modes("over", "no")),
                    Pack13("manager", manager, Manifest13Modes("next") + ", " + Permits("modes.start").TrimStart(',', ' ')));
                m.Rig.Approved.Add("manager/modes.start");
                m.Loaded("game", "manager");
                var info = ModeStarts.All(m.Registry, m.S).Single(i => i.Id == "manager:next");
                Check.That(info.Needs == null && !info.HasMaps && !info.WithoutMap, "a mode that asks for no map");
                Check.Equal("true", m.Go("manager:next"), "without a map");
                Play(m.Rig, 12);
                Check.That(Lines(m.Rig, "[manager] round 3") == 1, "the next rounds; " + m.Rig.LastErrors());
                m.News();
                for (int i = 0; i < 600 && m.Mode != "manager:next"; i++) m.Rig.Frame();
                var rounds = Lines(m.Rig, "[manager] round ");
                Check.That(m.Stop("stop"), "Stop");
                Play(m.Rig, 8);
                Check.Equal("none", m.Mode, "after Stop");
                Check.Equal(rounds, Lines(m.Rig, "[manager] round "), "a round after Stop");
                return "";
            });

            Add(list, "SM16", () =>
            {
                var m = new Modded(Pack13("game", SaysMap("a") + Body("no", "return false, 'nobody'"), Manifest13Modes("a", "no")))
                    .Loaded("game");
                m.Go("game:a");
                m.Rig.Idle();
                m.News();
                var heard = new List<string>();
                var failures = 0;
                var again = true;
                Action<ScriptModeEnd> bad = e => throw new InvalidOperationException("listener");
                Action<ScriptModeEnd> ended = e =>
                {
                    heard.Add(e.Id + " " + e.How);
                    if (!again) return;
                    again = false;
                    // An end right here: a start that is taken back at once.
                    Check.Equal("true", m.Go("game:a"), "a start inside Ended");
                    Check.That(m.Stop(), "and its stop");
                };
                Action badChange = () => throw new InvalidOperationException("listener");
                Action changed = () => heard.Add("changed");
                void Tell() => ScriptModes.Tell(m.S.News, e => failures++);
                ScriptModes.Ended += bad;
                ScriptModes.Ended += ended;
                ScriptModes.Changed += badChange;
                ScriptModes.Changed += changed;
                try
                {
                    m.Go("game:no");
                    m.Rig.Idle();
                    Check.Equal("", string.Join("|", heard), "nobody is called from inside a switch");
                    Tell();
                    Check.Equal("game:a switched|game:no refused|changed", string.Join("|", heard), "in order, Changed once and last");
                    Check.Equal(3, failures, "each failure told");
                    heard.Clear();
                    Tell();
                    Check.That(string.Join("|", heard).EndsWith("changed", StringComparison.Ordinal) && heard.Contains("game:a refused"),
                        "what a listener caused comes at the next one: " + string.Join("|", heard));
                    heard.Clear();
                    Tell();
                    Check.Equal("", string.Join("|", heard), "nothing told twice");
                }
                finally
                {
                    ScriptModes.Ended -= bad;
                    ScriptModes.Ended -= ended;
                    ScriptModes.Changed -= badChange;
                    ScriptModes.Changed -= changed;
                }
                return "";
            });

            Add(list, "SM17", () =>
            {
                var m = Games();
                var dirs = new List<PackDir> { Pack13("game", SaysMap("a"), Manifest13Modes("a")) };
                var registry = new PackRegistry(m.Rig.Host, new Folder(dirs));
                var news = new ModeNews();
                bool Moved(bool newWorld = false)
                {
                    ModeStarts.Scan(registry, news, newWorld);
                    return news.Take(out _);
                }
                Check.That(Moved(), "the first scan");
                Check.That(!Moved() && !Moved(), "nothing changed on disk");
                Check.That(Moved(newWorld: true), "a new world");
                dirs.Add(Pack13("more", SaysMap("b"), Manifest13Modes("b")));
                Check.That(Moved(), "a pack more");
                dirs.RemoveAt(1);
                Check.That(Moved(), "a pack less");
                Check.That(!Moved(), "and then quiet again");
                return "";
            });
        }
    }
}
