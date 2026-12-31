using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The events of a player, an area, an object and another mod's module, and letting go of a mod's thing.
    internal static partial class GateCases
    {
        private const string Near = "areas.circle(position.new(100, 2, 3), 1)";

        // The player's dead, seated and body as read at a first look, so that a change is an event.
        private static void Watch(Rig rig, uint id)
        {
            rig.Host.States[(id, PlayerState.Dead)] = false;
            rig.Host.States[(id, PlayerState.Seated)] = false;
            rig.Host.BodyIds[id] = 1;
            rig.Run(2);
        }

        private static void Events12b(List<GateCase> list)
        {
            Add(list, "EC1", () =>
            {
                var rig = With(2);
                Watch(rig, 2);
                rig.Approved.Add("case/world.spawn");
                var pack = Loaded12(rig, "case", Permits("world.spawn"));
                // The library's first, so that the order of connecting isn't the order of running.
                Keep(rig, pack, "local function say(t) return function(a) log.info(t, a and a.name or '-') end end " +
                    "b = players.find('2') for _, e in ipairs{'died', 'respawned', 'seated', 'unseated', 'left'} do " +
                    "players[e]:connect(say('all.' .. e)) " +
                    "b[e]:connect(function(...) log.info('one.' .. e, tostring((...))) end) end " +
                    "a = " + Near + " " +
                    "a.entered:connect(function(...) log.info('area.entered', select('#', ...), (...).name) end) " +
                    "a.left:connect(function(...) log.info('area.left', select('#', ...), (...).name) end) " +
                    "o = world.spawn('flag', position.new(0, 0, 0)) " +
                    "o.gone:connect(function(...) log.info('object.gone', select('#', ...), (...)) end)");
                int from = rig.Host.Logs.Count;
                void Step(string what, Action change, string said)
                {
                    change();
                    Play(rig, 1);
                    Check.Equal(said, Marks(rig, from), what + "; " + rig.LastErrors());
                    from = rig.Host.Logs.Count;
                }
                Step("died", () => rig.Host.States[(2, PlayerState.Dead)] = true, "one.died nil all.died P2");
                rig.Host.States[(2, PlayerState.Dead)] = false;
                Step("respawned", () => rig.Host.BodyIds[2] = 2, "one.respawned nil all.respawned P2");
                Step("seated", () => rig.Host.States[(2, PlayerState.Seated)] = true, "one.seated nil all.seated P2");
                Step("unseated", () => rig.Host.States[(2, PlayerState.Seated)] = false, "one.unseated nil all.unseated P2");
                Step("entered", () => rig.Host.Place(2, 100, 2, 3), "area.entered 1 P2");
                Step("area left", () => rig.Host.Place(2, 2, 2, 3), "area.left 1 P2");
                Step("left", () => rig.Host.RemovePlayer(2), "one.left nil all.left P2");
                Keep(rig, pack, "o:remove()");
                Check.Equal("object.gone 1 removed", Marks(rig, from), "gone; " + rig.LastErrors());
                Says(rig, pack, "return tostring(o.gone) .. ' ' .. tostring(a.entered) .. ' ' .. tostring(a.left)",
                    "event object.gone event area.entered event area.left", "as text");
                Says(rig, pack, "return tostring(a.left == a.left) .. tostring(a.left == a.entered) .. tostring(b.died == b.died) " +
                    ".. tostring(b.died == players.died) .. tostring(b.died == players.find('1').died)",
                    "truefalsetruefalsefalse", "equal");
                return "";
            });

            Add(list, "EC2", () =>
            {
                var rig = With(2, 3);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.find('2').died:connect(function() log.info('ann') end)");
                Happens(rig, "player_died", 3);
                rig.Idle();
                Check.Equal("", Marks(rig), "Ben's death");
                Happens(rig, "player_died", 2);
                rig.Idle();
                Check.Equal("ann", Marks(rig), "her own; " + rig.LastErrors());
                return "";
            });

            Add(list, "EC3", () =>
            {
                var rig = With(2);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "b = players.find('2') a = " + Near + " " +
                    "players.left:connect(function() log.info('players.left') end) " +
                    "b.left:connect(function() log.info('player.left') end) " +
                    "a.left:connect(function() log.info('area.left') end)");
                rig.Host.Place(2, 100, 2, 3);
                Play(rig, 1);
                rig.Host.RemovePlayer(2);
                Play(rig, 1);
                Check.Equal("area.left player.left players.left", Marks(rig), rig.LastErrors());
                return "";
            });

            Add(list, "EC4", () =>
            {
                var rig = new Rig();
                rig.Host.RemovePlayer(1);
                rig.Run(1);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "heard = 0 players.joined:connect(function(p) p.died:connect(function() end) " +
                    "p.left:connect(function() heard = heard + 1 end) end)");
                for (uint id = 100; id < 2100; id++)
                {
                    rig.Host.AddPlayer(id, "P" + id, false);
                    rig.Idle();
                    rig.Host.RemovePlayer(id);
                    rig.Idle();
                }
                Check.Equal(2000.0, LuaNumber(pack, "heard"), "player.left; " + rig.LastErrors());
                Check.That(!rig.Host.Logged("too many"), rig.LastErrors());
                Check.Equal("1 1 0", pack.Listeners.Count + " " + pack.Listeners.Keys + " " + pack.Listeners.Targets,
                    "connections, events and targets left");
                return "";
            });

            Add(list, "EC5", () =>
            {
                var rig = new Rig(options: new Options { DevMode = () => true });
                rig.Host.AddPlayer(2, "Bob", false);
                rig.Run(1);
                rig.Approved.Add("case/world.spawn");
                var pack = Loaded12(rig, "case", Permits("world.spawn"));
                Keep(rig, pack, "local b = players.find('2') local function f() log.info('heard') end " +
                    "task.delay(0, function() task.wait(1) " +
                    "for i = 1, 2 do c = b.died:connect(f) b.left:once(f) end c:disconnect() done = 1 end) " +
                    "local a = " + Near + " a:remove() for i = 1, 2 do a.entered:connect(f) a.left:connect(f) end " +
                    "local o = world.spawn('flag', position.new(0, 0, 0)) o:remove() for i = 1, 2 do o.gone:connect(f) end");
                Check.Equal(0, pack.Listeners.Count, "a removed area and a gone object");
                rig.Host.RemovePlayer(2);
                Play(rig, 2);
                Check.Equal(1.0, LuaNumber(pack, "done"), "ran; " + rig.LastErrors());
                Check.Equal(0, pack.Listeners.Count, "a player who left");
                Check.That(!rig.Host.Logged("[case] heard"), "heard");
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error", StringComparison.Ordinal)), rig.LastErrors());
                foreach (var line in new[]
                {
                    "player.died: this player has left", "player.left: this player has left", "area.entered: this area is gone",
                    "area.left: this area is gone", "object.gone: this object is gone",
                })
                    Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("[case] " + line + ", so nothing will be heard")), line);
                return "";
            });

            Add(list, "EC6", () =>
            {
                foreach (var after in new[] { "the area is removed", "the player leaves", "the mode ends" })
                {
                    var rig = With(2);
                    var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() a = " + Near + " " +
                        "a.entered:connect(function(p) task.wait(2) log.info('on', p.name) end) end }");
                    SwitchTo(rig, "case:m");
                    rig.Host.Place(2, 100, 2, 3);
                    Play(rig, 0.5);
                    Check.Equal(1, Sleepers(pack), after + ": waiting; " + rig.LastErrors());
                    if (after == "the area is removed") Keep(rig, pack, "a:remove()");
                    else if (after == "the player leaves") rig.Host.RemovePlayer(2);
                    else SwitchTo(rig, "none");
                    Play(rig, 3);
                    Check.Equal(after == "the mode ends" ? "" : "on P2", Marks(rig), after + "; " + rig.LastErrors());
                    // A removed area takes its connections along, as a mode that ends does.
                    Check.Equal(after == "the player leaves" ? 1 : 0, pack.Listeners.Count, after + ": connections");
                }
                return "";
            });

            Add(list, "EC7", () =>
            {
                var rig = With(2);
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "starts = 0 local busy players.died:connect(function() starts = starts + 1 " +
                    "if busy then return end busy = true log.info('body') task.wait(5) busy = false end)");
                Happens(rig, "player_died", 2);
                Play(rig, 0.1);
                Happens(rig, "player_died", 2);
                Play(rig, 0.1);
                Check.Equal(2.0, LuaNumber(pack, "starts"), "started; " + rig.LastErrors());
                Check.Equal("body", Marks(rig), "the body");
                return "";
            });

            Add(list, "EC8", () =>
            {
                foreach (var about in new uint?[] { 2, null })
                {
                    var rig = With(2);
                    var pack = Loaded12(rig, "case");
                    Keep(rig, pack, "n = 0 players.died:connect(function() error('x') end) " +
                        "players.died:connect(function() n = n + 1 end)");
                    for (int i = 0; i < 7; i++)
                    {
                        rig.S.RaiseCore("player_died", null, about, null, null, p => new DynValue[0], true);
                        rig.Idle();
                    }
                    Check.Equal(7.0, LuaNumber(pack, "n"), "the other one; " + rig.LastErrors());
                    Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("stopped after 5 errors in a row")), "stopped");
                    // For one player the failing one stays connected; for nobody it goes.
                    Check.Equal(about.HasValue ? 2 : 1, pack.Listeners.Count, "connections");
                }
                return "";
            });

            Add(list, "EC9", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Start(Rig.Dir12("case",
                    "task.every(0.1, function() if o and not watched then watched = true " +
                    "a.entered:connect(function() end) " +
                    "o.gone:connect(function(why) log.info('pack', why) end) end end) " +
                    "modes.register{ id = 'm', on_start = function() a = " + Near + " o = world.spawn('flag', position.new(0, 0, 0)) " +
                    "o.gone:connect(function(why) log.info('mode', why) end) end }", Permits("world.spawn")));
                rig.Idle();
                SwitchTo(rig, "case:m");
                Play(rig, 1);
                SwitchTo(rig, "none");
                Play(rig, 1);
                Check.Equal("pack stopped", Marks(rig), rig.LastErrors());
                Check.Equal(0, pack.Listeners.Count, "connections");
                return "";
            });

            Add(list, "EC10", () =>
            {
                var rig = With(2);
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Start(Rig.Dir12("case", "commands.register{ id = 'rm', who = 'everyone', run = function() first:remove() end } " +
                    "task.delay(1, function() second:remove() end)", Permits("world.spawn")));
                rig.Idle();
                Keep(rig, pack, "first = world.spawn('flag', position.new(0, 0, 0)) second = world.spawn('flag', position.new(1, 0, 0)) " +
                    "first.gone:connect(function() task.wait(10) end) second.gone:connect(function() task.wait(10) end)");
                List<uint?> Abouts() => pack.Scopes.SelectMany(s => s.Sleepers).Concat(pack.Queue)
                    .Where(w => w.Handler != null).Select(w => w.About).ToList();
                Check.Equal("sent to case", Cmd(rig, 2, "rm", true), "the command");
                Check.Equal("2", string.Join(",", Abouts().Select(a => a.ToString())), "after the command; " + rig.LastErrors());
                Play(rig, 2);
                Check.Equal(",2", string.Join(",", Abouts().Select(a => a.ToString()).OrderBy(a => a)), "after the timer; " + rig.LastErrors());
                return "";
            });

            Add(list, "EC12", () =>
            {
                // A spawn that fails raises no gone, and its connections go.
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = Loaded12(rig, "case", Permits("world.spawn"));
                rig.Host.HoldSpawns = true;
                rig.Host.SpawnAnswers.Enqueue("blocked");
                Keep(rig, pack, "local o = world.spawn('flag', position.new(0, 0, 0), { done = function(o, ok, why) log.info('done', ok, why) end }) " +
                    "o.gone:connect(function() log.info('gone') end)");
                Check.Equal(1, pack.Listeners.Count, "while it is on its way; " + rig.LastErrors());
                rig.Host.AnswerSpawns();
                Play(rig, 1);
                Check.Equal("done false blocked", Marks(rig), rig.LastErrors());
                Check.Equal("0 0 0", pack.Listeners.Count + " " + pack.Listeners.Keys + " " + pack.Listeners.Targets, "connections, events and targets");
                return "";
            });

            Add(list, "EC11", () =>
            {
                var rig = new Rig();
                var module = rig.Module("t.ev");
                module.Event("hit");
                module.Function("go", c => { });
                module.Def.Events.Add("go");     // the facade refuses a function and an event of one name
                var pack = rig.Load12("case", "local m = use('t.ev') m.hit:connect(function(n) log.info('hit', n) end) " +
                    "log.info(tostring(m.hit), type(m.go), tostring(m.hit == m.hit))", Uses(("t.ev", 1)));
                var other = rig.Load12("other", "local ok, why = pcall(use, 't.ev') log.info(tostring(ok), why) " +
                    "log.info('core', (pcall(function() return events.player_died end)))");
                rig.Host.Logs.RemoveAll(l => l.Contains("compiled"));
                module.Raise("hit", ScriptValue.Of(3));
                rig.Idle();
                Check.Equal(1, rig.Host.LogCount("[case] hit 3"), "heard; " + rig.LastErrors());
                Check.Equal(1, rig.Host.LogCount("[case] event t.ev.hit function true"), "as text; " + rig.LastErrors());
                Check.Equal(1, rig.Host.LogCount("t.ev isn't in this pack's \"uses\""), "the other pack; " + rig.LastErrors());
                Check.Equal(1, rig.Host.LogCount("[other] core false"), "core's own events");
                Check.Equal(0, rig.Host.LogCount("[other] hit"), "not listed");
                return "";
            });
        }

        // A connection to a mod's thing; scripts can't make one until a thing's events are there.
        private static void Listen(PackRuntime pack, HandleValue target) => pack.Listeners.Add(new ScriptHandler
        {
            Token = pack.Scheduler.NextToken(), Scope = pack.LoadScope, Key = new EventKey("test.things/gone", target),
            Fn = pack.Script.LoadString("", null, "listen"), What = "listen", Where = "",
        });

        // Things that are equal by their number, lib.nth(n), and a method and a function that keep an undo by key.
        private sealed class Marked
        {
            public readonly ThingWorld W = new ThingWorld().Declare();
            public readonly ById[] Items;
            public int Undone, Plain;

            public Marked(int count)
            {
                Items = Enumerable.Range(0, count).Select(Make).ToArray();
                W.Light.Method("mark", (l, call) => call.OnEnd("k", () => Undone++));
                W.Module.Function("nth", c => c.Return(ScriptValue.Of(W.Thing, Items[(int)c.Args.Number(0)])));
                W.Module.Function("keep", c => c.OnEnd("k", () => Plain++));
                W.Module.Function("drop", c => W.Rig.S.Forget(Handle((int)c.Args.Number(0))));
            }

            public static ById Make(int n) => new ById { Id = n, Label = "Item " + n, Lamp = new Lamp() };

            public HandleValue Handle(int n) => new HandleValue(W.Thing, Items[n]);
        }

        private static void LettingGo(List<GateCase> list)
        {
            Add(list, "GO1", () =>
            {
                var w = new Marked(3000);
                var pack = Holding(w.W);
                var scope = Open(pack, "go");
                In(w.W.Rig, pack, scope, "for i = 0, 2999 do lib.nth(i).light:mark() lib.drop(i) end");
                Check.Equal("0 0 0 0", w.Undone + " " + scope.Keyed.Count + " " + scope.KeyedThings.Count + " " + scope.ModuleUndos,
                    "undos run, kept by key, kept by thing and held; " + w.W.Rig.LastErrors());
                pack.EndScope(scope, "end", false);
                Check.Equal(0, w.Undone, "when it ends");

                scope = Open(pack, "full");
                In(w.W.Rig, pack, scope, "for i = 0, 1023 do lib.nth(i).light:mark() end " +
                    "local ok, e = pcall(function() lib.nth(1024).light:mark() end) " +
                    "log.info('full', ok, string.find(e, 'too many things to undo (max 1024)', 1, true) ~= nil)");
                Check.That(w.W.Rig.Host.Logged("full false true"), "without Forget: " + w.W.Rig.LastErrors());
                return "";
            });

            Add(list, "GO2", () =>
            {
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var a = w.Put("a", "Lamp a");
                var b = w.Put("b", "Lamp b");
                var one = Holding(w, "a", "b");
                var two = rig.Load12("two", "", UsesThings);
                const string set = "local lib = use('test.things') for _, k in ipairs{'a', 'b'} do " +
                    "local l = lib.get(k).light l.color = lib.rgb(1, 2, 3) l.hue = 'mine' end";
                var mine = rig.Load12("modes", "modes.register{ id = 'm', on_start = function() " + set + " end }", UsesThings);
                var first = Open(one, "set");
                var second = Open(two, "set");
                var was = b.Lamp.Color;
                In(rig, one, first, set);
                In(rig, two, second, set);
                SwitchTo(rig, "modes:m");
                Play(rig, 1);
                HandleValue Of(Item item) => new HandleValue(w.Thing, item);
                foreach (var pack in new[] { one, two, mine })
                {
                    Listen(pack, Of(a));
                    Listen(pack, Of(b));
                }
                int before = w.Calls.Count;
                rig.S.Forget(Of(a));
                Check.Equal(before, w.Calls.Count, "calls by Forget: " + string.Join(",", w.Calls.Skip(before)));
                Check.Equal("1 1 1", one.Listeners.Count + " " + two.Listeners.Count + " " + mine.Listeners.Count, "connections");
                Check.That(!rig.S.Holds.Before(Of(a), w.Light.Def.Find("color"), out _), "a is still held");
                SwitchTo(rig, "none");
                one.EndScope(first, "end", false);
                two.EndScope(second, "end", false);
                var after = w.Calls.Skip(before).ToList();
                Check.Equal(1, after.Count(c => c.StartsWith("set color", StringComparison.Ordinal) && c.EndsWith(was.ToString(), StringComparison.Ordinal)),
                    "b back: " + string.Join(",", after));
                Check.Equal(1, after.Count(c => c.StartsWith("reset hue", StringComparison.Ordinal)), "resets: " + string.Join(",", after));
                Check.Equal("map " + was, b.Lamp.Hue + " " + b.Lamp.Color, "b");
                Check.Equal("mine", a.Lamp.Hue, "a stays");
                return "";
            });

            Add(list, "GO3", () =>
            {
                var w = new Marked(1);
                var pack = Holding(w.W);
                var scope = Open(pack, "go");
                In(w.W.Rig, pack, scope, "local a = lib.nth(0) a.light:mark() a.light.color = color.red lib.keep()");
                Listen(pack, w.Handle(0));
                var color = w.W.Light.Def.Find("color");
                Check.That(w.W.Rig.S.Holds.Before(w.Handle(0), color, out _), "not held; " + w.W.Rig.LastErrors());
                // The mod makes it anew: an equal object, not the same.
                w.Items[0] = Marked.Make(0);
                w.W.Rig.S.Forget(w.Handle(0));
                Check.That(!w.W.Rig.S.Holds.Before(w.Handle(0), color, out _), "still held");
                Check.Equal("0 1", pack.Listeners.Count + " " + scope.Keyed.Count, "connections, and undos kept by key");
                pack.EndScope(scope, "end", false);
                Check.Equal("0 1", w.Undone + " " + w.Plain, "the thing's undo and the module's");
                return "";
            });

            Add(list, "GO4", () =>
            {
                var w = new Marked(1);
                var pack = Holding(w.W);
                var scope = Open(pack, "go");
                In(w.W.Rig, pack, scope, "lib.nth(0).light:mark() lib.drop(0)");
                w.Items[0] = Marked.Make(0);
                In(w.W.Rig, pack, scope, "lib.nth(0).light:mark()");
                pack.EndScope(scope, "end", false);
                Check.Equal(1, w.Undone, "the new one's; " + w.W.Rig.LastErrors());
                return "";
            });

            Add(list, "GO5", () =>
            {
                // At the limit, the connections to things that aren't valid any more make room.
                var w = new Marked(1);
                var pack = Holding(w.W);
                for (int i = 0; i < Limits.MaxConnections; i++) Listen(pack, w.Handle(0));
                const string connect = "players.died:connect(function() end)";
                Refuses(w.W.Rig, pack, connect, "players.died:connect: too many connections (max 1024)");
                Check.Equal(Limits.MaxConnections, pack.Listeners.Count, "while it is valid");
                w.Items[0].Alive = false;
                Play(w.W.Rig, 1.1);      // they are looked for at most once a second
                Keep(w.W.Rig, pack, connect);
                Check.Equal("1 1 0", pack.Listeners.Count + " " + pack.Listeners.Keys + " " + pack.Listeners.Targets,
                    "connections, events and targets; " + w.W.Rig.LastErrors());
                return "";
            });
        }
    }
}
