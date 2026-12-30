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
                ? "players.died:connect(function() log.info('died') end) events.on('t.ev.hit', function() log.info('hit') end) " + slow + end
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

            Add(list, "EV7", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local function f() n = (n or 0) + 1 end for i = 1, 1024 do players.died:connect(f) end " +
                    "local ok, e = pcall(function() players.died:connect(f) end) log.info(e) " +
                    "ok, e = pcall(function() events.on('player_died', f) end) log.info(e)");
                Play(rig, 1);
                Check.Equal(1024, pack.Listeners.Count, "connections; " + rig.LastErrors());
                Says(rig, "players.died:connect: too many connections (max 1024)");
                Says(rig, "events.on: too many connections (max 1024)");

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
