using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The events of a pack of 1.2: event:connect, connection:disconnect, players.*.
    internal static partial class GateCases
    {
        // One of core's events about a player, as PlayerDiff raises it: dropped when a pack has too much waiting.
        private static void Happens(Rig rig, string name, uint id = 1) =>
            rig.S.RaiseCore(name, (object)id, id, null, p => new DynValue[0], p => new[] { p.Handles.Get(id, rig.Host.PlayerById(id)) }, true);

        private static string Marks(Rig rig, int from = 0) =>
            string.Join(" ", rig.Host.Logs.Skip(from).Where(l => l.Contains("[case] ") && !l.Contains("[case] compiled ") && !l.Contains("manifest's modes")).Select(l => l.Substring(l.IndexOf("[case] ") + 7)));

        // A pack whose main chunk connects, then computes over several frames; the events are raised meanwhile.
        private static (Rig, PackRuntime, ScriptModule, PackDir) Sliced(string end, string runtime = "1.2")
        {
            var rig = new Rig();
            var events = rig.Module("t.ev");
            events.Event("hit");
            // A 1.1 pack can only connect once it has loaded.
            const string slow = "local s = 0 for i = 1, 120000 do s = s + 1 end log.info('chunk') ";
            var main = runtime == "1.2"
                ? "players.died:connect(function() log.info('died') end) use('t.ev', 1).hit:connect(function() log.info('hit') end) " + slow + end
                : Rig.AddOn("events.on('player_died', function() log.info('died') end) events.on('t.ev.hit', function() log.info('hit') end)") + slow;
            var dir = Rig.Dir12("case", main, Uses(("t.ev", 1)), runtime);
            var pack = rig.Start(dir);
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Frame();
            rig.Frame();
            Check.Equal(PackState.Loading, pack.Info.State, "after two frames; " + rig.LastErrors());
            Happens(rig, "player_died");
            events.Raise("hit");
            return (rig, pack, events, dir);
        }

        // Host (number 1, Alice), and these after it.
        private static Rig With(params uint[] others)
        {
            var rig = new Rig();
            foreach (var id in others) rig.Host.AddPlayer(id, "P" + id, false);
            rig.Run(1);
            return rig;
        }

        private const string JoinedSays = "players.joined:connect(function(p) log.info('joined', p.name) end) ";

        private static void Events12(List<GateCase> list)
        {
            Add(list, "JO1", () =>
            {
                var rig = With(0, 3);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.joined:connect(function(p) log.info('a', p.name) end) " +
                    "players.joined:connect(function(p) log.info('b', p.name) end)");
                Play(rig, 1);
                Check.Equal("a Alice a P0 a P3 b Alice b P0 b P3", Marks(rig), "each once, the host first; " + rig.LastErrors());
                return "";
            });

            Add(list, "JO2", () =>
            {
                foreach (var when in new[] { "before the connect", "after the connect" })
                {
                    var rig = new Rig { PollEvery = 1000 };
                    var pack = Loaded12(rig, "case");
                    if (when == "before the connect") rig.Host.AddPlayer(2, "Bob", false);
                    Keep(rig, pack, JoinedSays);
                    if (when == "after the connect") rig.Host.AddPlayer(2, "Bob", false);
                    rig.PollEvery = 1;
                    Play(rig, 1);
                    Check.Equal("joined Alice joined Bob", Marks(rig), when + "; " + rig.LastErrors());
                }

                var first = With(2);
                first.PollEvery = 1000;
                first.Diff.Reset();
                var mine = Loaded12(first, "case");
                Keep(first, mine, JoinedSays);
                Check.Equal("", Marks(first), "before the first look");
                first.PollEvery = 1;
                Play(first, 1);
                Check.Equal("joined Alice joined P2", Marks(first), "at the first look; " + first.LastErrors());

                var switching = new Rig { PollEvery = 1000 };
                switching.S.BeforeModeSwitch = () => switching.Diff.Poll(switching.S, switching.Host);
                switching.Load12("case", "modes.register{ id = 'm', on_start = function() " + JoinedSays + "end }");
                switching.Host.AddPlayer(2, "Bob", false);
                SwitchTo(switching, "case:m");
                switching.PollEvery = 1;
                Play(switching, 1);
                Check.Equal("joined Alice joined Bob", Marks(switching), "a mode switch; " + switching.LastErrors());
                return "";
            });

            Add(list, "JO3", () =>
            {
                var rig = With(2);
                rig.Load12("case", "modes.register{ id = 'm', on_start = function() " + JoinedSays + "end }");
                SwitchTo(rig, "case:m");
                SwitchTo(rig, "none");
                SwitchTo(rig, "case:m");
                Play(rig, 1);
                Check.Equal("joined Alice joined P2 joined Alice joined P2", Marks(rig), rig.LastErrors());
                return "";
            });

            Add(list, "JO4", () =>
            {
                foreach (var others in new[] { 0, 1, 3 })
                {
                    var rig = new Rig();
                    if (others == 0) rig.Host.RemovePlayer(1);
                    if (others == 3)
                    {
                        rig.Host.AddPlayer(2, "Bob", false);
                        rig.Host.AddPlayer(3, "Cat", false);
                    }
                    rig.Run(1);
                    var pack = Loaded12(rig, "case");
                    Keep(rig, pack, "players.joined:once(function(p) log.info('joined', p.name) end)");
                    Play(rig, 1);
                    Check.Equal(others == 0 ? "" : "joined Alice", Marks(rig), others + " others; " + rig.LastErrors());
                    rig.Host.AddPlayer(8, "Dan", false);
                    rig.Host.AddPlayer(9, "Eve", false);
                    Play(rig, 1);
                    Check.Equal(others == 0 ? "joined Dan" : "joined Alice", Marks(rig), others + " others, then more");
                    Check.Equal(0, pack.Listeners.Count, "connections");
                }
                return "";
            });

            Add(list, "JO5", () =>
            {
                var rig = With(2);
                var pack = Loaded12(rig, "case");
                rig.PollEvery = 1000;
                rig.Host.RemovePlayer(2);
                Keep(rig, pack, "players.joined:connect(function(p) log.info('joined', p.name, tostring(p.is_valid)) end) " +
                    "players.left:connect(function(p) log.info('left', p.name) end)");
                rig.PollEvery = 1;
                Play(rig, 1);
                Check.Equal("joined Alice true joined P2 false left P2", Marks(rig), rig.LastErrors());
                return "";
            });

            Add(list, "JO6", () =>
            {
                var rig = With(2);
                rig.PollEvery = 1000;
                rig.Diff.Reset();
                var pack = rig.Start(Rig.Dir12("case", Rig.AddOn("events.on('player_joined', function(p) log.info('joined') end)"), runtime: "1.1"));
                rig.Idle();
                Check.Equal(1, pack.HandlerCount, "connected; " + rig.LastErrors());
                rig.PollEvery = 1;
                Play(rig, 1);
                Check.That(rig.Diff.Known != null, "no look");
                Check.Equal("", Marks(rig), "a 1.1 pack");
                return "";
            });

            Add(list, "JO7", () =>
            {
                var rig = With(2, 3, 4, 5);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.joined:connect(function(p) task.wait(1) log.info(p.name) end)");
                Play(rig, 2);
                Check.Equal("Alice P2 P3 P4 P5", Marks(rig), rig.LastErrors());
                return "";
            });

            Add(list, "PL1-count", () =>
            {
                var rig = With(2, 3);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "n = {} players.died:connect(function(p) n[p.id] = (n[p.id] or 0) + 1 if p.id == '2' then error('x') end end)");
                for (int i = 0; i < 8; i++)
                    foreach (uint id in new uint[] { 2, 3, 1 })
                    {
                        Happens(rig, "player_died", id);
                        rig.Idle();
                    }
                var n = pack.Script.Globals.Get("n").Table;
                Check.Equal("5 8 8", string.Join(" ", new[] { "2", "3", "1" }.Select(id => n.Get(id).CastToNumber())), "runs; " + rig.LastErrors());
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.That(rig.Host.Feeds[0].Contains("stopped after 5 errors in a row, only for P2: "), rig.Host.Feeds[0]);
                return "";
            });

            Add(list, "PL2-count", () =>
            {
                var rig = With(3);
                var pack = rig.Load12("case", "players.died:connect(function(p) " +
                    "if p.name == 'P3' then good = (good or 0) + 1 else bad = (bad or 0) + 1 error('x') end end) " +
                    "commands.register{ name = 'bad', who = 'everyone', run = function() error('y') end } " +
                    "commands.register{ name = 'greedy', who = 'everyone', run = function() " +
                    "local t = {} for i = 1, 100 do t[i] = string.rep('x', 4000000) end end }");
                uint number = 2;
                for (int round = 0; round < 10; round++, number = number == 2 ? 4 : number + 1)
                {
                    rig.Host.AddPlayer(number, "Bob", false);
                    rig.Run(1);
                    Check.Equal("sent to case", Cmd(rig, number, "bad", true), "bad " + round);
                    Check.Equal(0, pack.RemoteEntries, "kept after an ordinary error");
                    Play(rig, 1);
                    Check.Equal("sent to case", Cmd(rig, number, "greedy", true), "greedy " + round);
                    for (int i = 0; i < 7; i++)
                    {
                        Happens(rig, "player_died", number);
                        Happens(rig, "player_died", 3);
                        rig.Idle();
                    }
                    Check.Equal(1, pack.RemoteEntries, "kept after running out of memory; " + rig.LastErrors());
                    rig.Host.RemovePlayer(number);
                    rig.Run(1);
                }
                Check.Equal(50.0, LuaNumber(pack, "bad"), "runs that failed; " + rig.LastErrors());
                Check.Equal(70.0, LuaNumber(pack, "good"), "the other player's runs");
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.Equal(0, pack.Scopes.SelectMany(x => x.Handlers).Sum(h => h.Fails?.Count ?? 0), "counts kept");
                Check.Equal(0, pack.RemoteEntries, "joined players' lists");
                return "";
            });

            Add(list, "PL3-count", () =>
            {
                const string raises = "local e = use('t.ev', 1) ";
                var shapes = new (string Name, string Run, string Extra)[]
                {
                    ("direct", "e.raise()", ""),
                    ("task.spawn", "task.spawn(function() e.raise() end)", ""),
                    ("task.delay", "task.delay(0.1, function() e.raise() end)", ""),
                    ("task.every", "local t t = task.every(0.1, function() t:cancel() e.raise() end)", ""),
                    ("a handler", "e.poke()", "use('t.ev', 1).poked:connect(function() e.raise() end) "),
                    ("another pack", "e.raise()", ""),
                };
                foreach (var (name, run, extra) in shapes)
                {
                    var rig = With(2);
                    var module = rig.Module("t.ev");
                    module.Event("hit");
                    module.Event("poked");
                    module.Function("raise", c => module.Raise("hit"));
                    module.Function("poke", c => module.Raise("poked"));
                    bool other = name == "another pack";
                    const string listens = "use('t.ev', 1).hit:connect(function() n = (n or 0) + 1 error('x') end) ";
                    var pack = rig.Load12("case", raises + (other ? "" : listens) + extra +
                        "commands.register{ name = 'go', who = 'everyone', run = function() " + run + " end }", Uses(("t.ev", 1)));
                    var hears = other ? rig.Load12("b", listens, Uses(("t.ev", 1))) : pack;
                    for (int i = 0; i < 7; i++)
                    {
                        var sent = Cmd(rig, 2, "go", true);
                        Check.That(sent == "sent to case", name + ": " + sent + "; " + i + " " + rig.LastErrors());
                        Play(rig, 0.3);
                    }
                    Check.Equal(5.0, LuaNumber(hears, "n"), name + ", the joined player's; " + rig.LastErrors());
                    Cmd(rig, 1, "go", isHost: true);
                    Play(rig, 0.3);
                    Check.Equal(6.0, LuaNumber(hears, "n"), name + ", then the host's; " + rig.LastErrors());
                }
                return "";
            });

            Add(list, "PL4-count", () =>
            {
                var rig = new Rig();
                rig.Host.RemovePlayer(1);
                rig.Host.AddPlayer(0, "Alice", true, primary: true);
                rig.Run(1);
                var module = rig.Module("t.ev");
                module.Event("hit");
                var pack = Started12(rig, "case", "", Uses(("t.ev", 1)));
                Keep(rig, pack, "use('t.ev', 1).hit:connect(function() n = (n or 0) + 1 error('x') end)");
                for (int i = 0; i < 7; i++)
                {
                    module.Raise("hit");
                    rig.Idle();
                }
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(0, pack.Listeners.Count, "connections");
                // The line stands once: the message starts with it too.
                Check.Equal(1, rig.Host.Logs.Count(l => l.EndsWith("[case] keep:1: stopped after 5 errors in a row: x")),
                    "today's text; " + rig.LastErrors());
                return "";
            });

            Add(list, "PL5-count", () =>
            {
                foreach (var leaves in new[] { true, false })
                {
                    var rig = With(2);
                    var pack = Loaded12(rig, "case");
                    Keep(rig, pack, "local waits = { 1, 1.1, 1.2, 1.3, 1.4, 2 } players.died:connect(function() seq = (seq or 0) + 1 " +
                        "local n = seq task.wait(waits[n] or 0) ended = (ended or 0) + 1 if n <= 5 then error('x') end end)");
                    for (int i = 0; i < 6; i++) Happens(rig, "player_died", 2);
                    rig.Idle();
                    if (leaves) rig.Host.RemovePlayer(2);
                    Play(rig, 3);
                    Check.Equal(6.0, LuaNumber(pack, "ended"), "ended; " + rig.LastErrors());
                    var counts = pack.Scopes.SelectMany(x => x.Handlers).Sum(h => h.Fails?.Count ?? 0);
                    Check.Equal(leaves ? 0 : 1, counts, "counts, left: " + leaves);
                    Check.Equal(leaves ? 0 : 1, Stops(rig), "stopped, left: " + leaves);
                    if (leaves) continue;
                    Happens(rig, "player_died", 2);
                    rig.Idle();
                    Check.Equal(6.0, LuaNumber(pack, "seq"), "runs after it was stopped");
                }
                return "";
            });

            Add(list, "PL6-count", () =>
            {
                var rig = With(Enumerable.Range(2, 40).Select(i => (uint)i).ToArray());
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.died:connect(function(p) error('no ' .. p.name) end)");
                for (uint id = 2; id <= 41; id++)
                    for (int i = 0; i < 5; i++)
                    {
                        Happens(rig, "player_died", id);
                        rig.Idle();
                    }
                int lines = rig.Host.Logs.Count(l => l.StartsWith("Error"));
                Check.That(lines < 20, lines + " error lines; " + rig.LastErrors());
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                return "";
            });

            Add(list, "PL7-count", () =>
            {
                // Who each run is about, raised the way the game's looks raise it: by PlayerDiff and the areas, not by Happens.
                var rig = With(2);
                Watch(rig, 2);
                rig.Approved.Add("case/spawn");
                rig.Approved.Add("case/players.control");
                ScriptFunction later = null;
                var module = rig.Module("t.cb");
                module.Function("later", c => later = c.Args.Function(0));
                module.Event("pair");
                var pack = rig.Load12("case", "local function f() task.wait(60) end p = players.find('2') a = " + Near + " " +
                    "for _, e in ipairs{'joined', 'left', 'died', 'respawned', 'seated', 'unseated'} do players[e]:connect(f) end " +
                    "p.died:connect(f) a.entered:connect(f) a.left:connect(f) use('t.cb', 1).pair:connect(f) " +
                    "commands.register{ name = 'go', who = 'everyone', run = function() " +
                    "p:teleport(position.new(1, 2, 3), { done = f }) players.find('1'):respawn({ done = f }) " +
                    "world.spawn('flag', position.new(0, 0, 0), { done = f }) use('t.cb', 1).later(f) end }",
                    Uses(("t.cb", 1)) + ", \"grants\": [\"spawn\", \"players.control\"]");
                // What is asleep since the last call, and whom it is about.
                var seen = new HashSet<WorkItem>();
                string New() => string.Join(" ", pack.Scopes.SelectMany(s => s.Sleepers).Where(w => seen.Add(w)).OrderBy(w => w.SleepSeq)
                    .Select(w => w.What.Split(' ')[0] + "=" + w.About));
                void Step(string wanted, System.Action change)
                {
                    change();
                    Play(rig, 0.5);
                    Check.Equal(wanted, New(), rig.LastErrors());
                }
                Step("players.joined=1 players.joined=2", () => { });
                Step("player.died=2 players.died=2", () => rig.Host.States[(2, PlayerState.Dead)] = true);
                rig.Host.States[(2, PlayerState.Dead)] = false;
                Step("players.respawned=2", () => rig.Host.BodyIds[2] = 2);
                Step("players.seated=2", () => rig.Host.States[(2, PlayerState.Seated)] = true);
                Step("players.unseated=2", () => rig.Host.States[(2, PlayerState.Seated)] = false);
                Step("area.entered=2", () => rig.Host.Place(2, 100, 2, 3));
                Step("area.left=2", () => rig.Host.Place(2, 2, 2, 3));
                Check.Equal("sent to case", Cmd(rig, 2, "go", true), "the command");
                foreach (var answer in rig.Host.Moves.ToList()) answer(null);
                Play(rig, 0.5);
                var done = New().Split(' ').OrderBy(x => x, System.StringComparer.Ordinal);
                Check.Equal("player.respawn=2 player.teleport=2 world.spawn=2", string.Join(" ", done), "done functions; " + rig.LastErrors());
                Step("t.cb.later=2", () => later.Call());
                Step("t.cb.pair=2", () => module.Raise("pair", ScriptValue.PlayerWithId(2), ScriptValue.PlayerWithId(1)));
                Step("players.joined=3", () => rig.Host.AddPlayer(3, "Cat", false));
                Step("players.left=3", () => rig.Host.RemovePlayer(3));
                return "";
            });

            Add(list, "JO9", () =>
            {
                // Away already, but the packs weren't told yet: a connection made now still hears left.
                var rig = With(2);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "p = players.find('2')");
                rig.PollEvery = 1000;
                rig.Host.RemovePlayer(2);
                Keep(rig, pack, "p.left:connect(function() log.info('left') end)");
                Check.Equal(1, pack.Listeners.Count, "connected; " + rig.LastErrors());
                rig.PollEvery = 1;
                Play(rig, 1);
                Check.Equal("left", Marks(rig), rig.LastErrors());
                return "";
            });

            // TK1, TK11 and ER5 with a connection.
            Add(list, "TK1-event", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.died:connect(function() task.wait(0.1) log.info('went on') end)");
                Happens(rig, "player_died");
                Play(rig, 1);
                Once(rig, "[case] went on");
                return "";
            });

            Add(list, "TK11-event", () =>
            {
                var rig = new Rig();
                rig.Module("test.lib").Function("raise", c => Happens(rig, "player_died"));
                var pack = rig.Load12("case", "", Uses(("test.lib", 1)));
                Keep(rig, pack, "players.died:connect(function() log.info('heard') end) " +
                    "players.seated:connect(function() task.wait(5) if not raised then raised = true use('test.lib', 1).raise() end " +
                    "woke = (woke or 0) + 1 end)");
                // Never dropped, so that all of them get to sleep.
                for (int i = 0; i < 256; i++)
                    rig.S.RaiseCore("player_seated", null, null, null, null, p => new DynValue[0], false);
                rig.Run(10);
                Check.Equal(256, pack.Paused, "asleep; " + rig.LastErrors());
                Play(rig, 6);
                Check.Equal(256.0, LuaNumber(pack, "woke"), "woke; " + rig.LastErrors());
                Once(rig, "[case] heard");
                return "";
            });

            Add(list, "ER5-event", () =>
            {
                // The good run starts fifth and ends first: five errors follow it. The seventh is asleep when that happens.
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local waits = { 2, 2.1, 2.2, 2.3, 1, 2.4, 3 } players.died:connect(function() seq = (seq or 0) + 1 " +
                    "local n = seq task.wait(waits[n]) ended = (ended or 0) + 1 if n ~= 5 and n <= 6 then error('x') end log.info('went on') end)");
                for (int i = 0; i < 7; i++) Happens(rig, "player_died");
                rig.Idle();
                Play(rig, 4);
                Check.Equal(7.0, LuaNumber(pack, "ended"), "ended; " + rig.LastErrors());
                Check.Equal(1, Stops(rig), "stopped; " + rig.LastErrors());
                Check.Equal(2, rig.Host.LogCount("[case] went on"), "the good run and the one that was asleep");
                Happens(rig, "player_died");
                rig.Idle();
                Check.Equal(7.0, LuaNumber(pack, "seq"), "runs after it was stopped");
                return "";
            });

            Add(list, "EV1", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local function say(k) return function() log.info(k) end end " +
                    "players.died:connect(say('a')) players.died:once(say('once')) players.died:connect(say('b')) " +
                    "before = players.died:connect(say('before')) before:disconnect() before:disconnect()");
                Happens(rig, "player_died");
                Happens(rig, "player_died");
                rig.Idle();
                Check.Equal("a once b a b", Marks(rig), "order, and two raises in one frame");
                Check.Equal(2, pack.Listeners.Count, "connections");

                rig = new Rig();
                pack = Loaded12(rig, "case");
                Keep(rig, pack, "local q, o " +
                    "players.died:connect(function() q:disconnect() o:disconnect() end) " +
                    "q = players.died:connect(function() log.info('queued') end) " +
                    "o = players.died:once(function() log.info('queued once') end) " +
                    "local self self = players.died:connect(function() self:disconnect() self:disconnect() log.info('self') end) " +
                    "p = players.seated:connect(function() log.info('paused') task.wait(1) log.info('went on') end) " +
                    "players.unseated:connect(function() p:disconnect() log.info('cut') end)");
                Happens(rig, "player_died");
                rig.Idle();
                Happens(rig, "player_died");
                rig.Idle();
                Check.Equal("self", Marks(rig), "disconnected while queued, and inside itself");
                Happens(rig, "player_seated");
                Happens(rig, "player_seated");
                rig.Run(2);
                Happens(rig, "player_unseated");
                Play(rig, 2);
                Happens(rig, "player_seated");
                rig.Idle();
                Check.Equal("self paused paused cut went on went on", Marks(rig), "disconnected while paused");
                return "";
            });

            Add(list, "EV2", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack,
                    "local t = {} t[players.died] = 1 " +
                    "log.info(tostring(players.died == players.died), tostring(players.died == players.joined), tostring(t[players.died]), " +
                    "tostring(t[players.joined]), tostring(players.died), tostring(players.joined)) " +
                    "local c = players.died:connect(function() end) local d = players.died:connect(function() end) " +
                    "log.info(tostring(c == c), tostring(c == d), tostring(c)) " +
                    "local function bad(f) local ok, e = pcall(f) log.info(ok and 'no error' or e) end " +
                    "bad(function() players.joined:connect(nil) end) bad(function() players.joined:once(5) end) " +
                    "bad(function() players.joined.connect(print) end) bad(function() players.joined() end) " +
                    "bad(function() players.joined = 1 end) bad(function() players.all = 1 end) " +
                    "bad(function() return players.joined.x end) bad(function() players.joined.connect = 1 end) " +
                    "bad(function() c.disconnect() end) bad(function() return c.x end) bad(function() c.disconnect = 1 end)");
                Says(rig, "[case] true false 1 nil event players.died event players.joined");
                Says(rig, "[case] true false connection");
                foreach (var text in new[]
                {
                    "players.joined:connect takes a function, got nil; pass the function itself, without ()",
                    "players.joined:once takes a function, got number; pass the function itself, without ()",
                    "call it with ':' like players.joined:connect(fn)",
                    "players.joined is an event, use players.joined:connect(fn)",
                    "players.joined can't be set", "players can't be changed", "event has no member 'x'", "event.connect can't be set",
                    "call it with ':' like connection:disconnect()", "connection has no member 'x'", "connection.disconnect can't be set",
                })
                    Says(rig, text);
                Check.Equal(0, rig.Host.LogCount("no error"), "a call that went through");
                return "";
            });

            Add(list, "EV3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "players.died:connect(function() log.info('pack') end) " +
                    "modes.register{ id = 'm', on_start = function() players.died:connect(function() log.info('mode') end) end }");
                SwitchTo(rig, "case:m");
                Check.Equal(2, pack.Listeners.Count, "with the mode on; " + rig.LastErrors());
                SwitchTo(rig, "none");
                Check.Equal(1, pack.Listeners.Count, "after it");
                Check.Equal(1, pack.HandlerCount, "handlers");
                Happens(rig, "player_died");
                rig.Idle();
                Check.That(rig.Host.Logged("[case] pack") && !rig.Host.Logged("[case] mode"), Marks(rig));
                return "";
            });

            Add(list, "EV4", () =>
            {
                const string dropped = "[case] too much waiting: event player_died dropped";
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.died:connect(function() died = (died or 0) + 1 end) " +
                    "players.respawned:once(function() once = (once or 0) + 1 end) " +
                    "players.joined:connect(function() joined = (joined or 0) + 1 end) " +
                    "players.left:connect(function() gone = (gone or 0) + 1 end)");
                for (int i = 0; i < 300; i++) Happens(rig, "player_died");
                Happens(rig, "player_respawned");
                for (uint i = 0; i < 5; i++)
                {
                    rig.S.RaisePlayer("player_joined", 1000 + i, new PlayerInfo { Name = "P" });
                    rig.S.RaisePlayer("player_left", 1000 + i, new PlayerInfo { Name = "P" });
                }
                rig.Idle();
                Check.Equal(256.0, LuaNumber(pack, "died"), "runs; " + rig.LastErrors());
                Check.Equal(6.0, LuaNumber(pack, "joined"), "joined, with who was there at the connect");
                Check.Equal(5.0, LuaNumber(pack, "gone"), "left");
                Check.Equal(0.0, LuaNumber(pack, "once"), "once, its event dropped");
                Once(rig, dropped);
                Happens(rig, "player_respawned");
                Happens(rig, "player_respawned");
                rig.Idle();
                Check.Equal(1.0, LuaNumber(pack, "once"), "once");
                rig.Host.Time += 60;
                rig.Frame();
                for (int i = 0; i < 300; i++) Happens(rig, "player_died");
                rig.Idle();
                rig.Host.Time += 11;
                rig.Frame();
                Check.That(rig.Host.Logged("same error 44 more times: case queue: player_died"),
                    string.Join(" | ", rig.Host.Logs.Where(l => l.Contains("same error"))));
                return "";
            });

            Add(list, "EV5", () =>
            {
                foreach (var end in new[] { "", "task.wait(5) log.info('after')" })
                {
                    var (rig, pack, _, _) = Sliced(end);
                    Play(rig, 1);
                    Check.Equal("chunk died hit", Marks(rig), "1.2 '" + end + "'; " + rig.LastErrors());
                }
                var (old, oldPack, _, _) = Sliced("", "1.1");
                Play(old, 1);
                Check.Equal("chunk", Marks(old), "1.1; " + old.LastErrors());
                return "";
            });

            Add(list, "EV6", () =>
            {
                var (rig, pack, events, dir) = Sliced("error('broken')");
                Play(rig, 1);
                Check.Equal("chunk", Marks(rig).Split(' ')[0], "the chunk");
                Check.That(!rig.Host.Logged("[case] died") && !rig.Host.Logged("[case] hit"), "a failed load: " + Marks(rig));
                Check.Equal(0, pack.Listeners.Count, "connections after a failed load");

                foreach (var reload in new[] { false, true })
                {
                    (rig, pack, events, dir) = Sliced("");
                    if (reload) rig.S.UnloadAll("reload");
                    else pack.Stop("stop", false);
                    Play(rig, 1);
                    Check.That(!rig.Host.Logged("[case] died") && !rig.Host.Logged("[case] hit"), "stopped: " + Marks(rig));
                    Check.Equal(0, pack.Listeners.Count, "connections after the stop");
                    if (!reload) continue;
                    int at = rig.Host.Logs.Count;
                    pack = rig.Start(dir);
                    Play(rig, 1);
                    Happens(rig, "player_died");
                    events.Raise("hit");
                    Play(rig, 1);
                    Check.Equal("chunk died hit", Marks(rig, at), "after the reload; " + rig.LastErrors());
                }

                // A mode that ends takes along what is queued for its connections.
                rig = new Rig();
                pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() players.died:connect(function() log.info('mode') end) end }");
                SwitchTo(rig, "case:m");
                Happens(rig, "player_died");
                Check.Equal(1, pack.Queue.Count, "queued");
                SwitchTo(rig, "none");
                Play(rig, 1);
                Check.That(!rig.Host.Logged("[case] mode"), "queued when the mode ended: it ran");
                return "";
            });

            Add(list, "JO8", () =>
            {
                // A "once" is out of the table as soon as its run is queued: the queue still counts it.
                var rig = With(2);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "n = 0 for i = 1, 1100 do local ok, e = pcall(function() players.joined:once(function() n = n + 1 end) end) " +
                    "if not ok then log.info(i, e) break end end");
                Play(rig, 1);
                Says(rig, "[case] 1025 ");
                Says(rig, "players.joined:once: too many connections (max 1024)");
                Check.Equal("1024 0", LuaNumber(pack, "n") + " " + pack.Queue.Onces, "ran, and still counted; " + rig.LastErrors());
                Keep(rig, pack, "players.died:once(function() log.info('room') end)");
                Happens(rig, "player_died");
                rig.Idle();
                Check.That(rig.Host.Logged("[case] room"), "room again; " + rig.LastErrors());
                return "";
            });

            Add(list, "EV8", () =>
            {
                // Disconnected inside itself, then more work than one slice: it goes on in the next frames.
                foreach (var how in new[] { "connect", "once" })
                {
                    var rig = new Rig();
                    var pack = Loaded12(rig, "case");
                    Keep(rig, pack, "local c c = players.died:" + how + "(function() c:disconnect() " +
                        "for i = 1, 200000 do end log.info('end') end)");
                    Happens(rig, "player_died");
                    Play(rig, 1);
                    Check.Equal("end", Marks(rig), how + "; " + rig.LastErrors());
                    Check.Equal("0 0 0", pack.Listeners.Count + " " + pack.Queue.Count + " " + pack.Queue.Onces, how + ": what is left");
                }
                return "";
            });

            Add(list, "EV7", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local function f() n = (n or 0) + 1 end for i = 1, 1024 do players.died:connect(f) end " +
                    "local ok, e = pcall(function() players.died:connect(f) end) log.info(e)");
                Play(rig, 1);
                Check.Equal(1024, pack.Listeners.Count, "connections; " + rig.LastErrors());
                Says(rig, "players.died:connect: too many connections (max 1024)");

                rig = new Rig();
                pack = rig.Start(Rig.Dir12("case", "", runtime: "1.1"));
                rig.Idle();
                Keep(rig, pack, "local function f() end for i = 1, 64 do events.on('player_died', f) end " +
                    "local ok, e = pcall(function() events.on('player_died', f) end) log.info(e)");
                Check.Equal(64, pack.Listeners.Count, "a 1.1 pack's; " + rig.LastErrors());
                Says(rig, "events.on: too many handlers (max 64)");
                return "";
            });
        }
    }
}
