using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Values between packs and mods: OV a spawned thing in a mod's values, LI Listens, OI object.id, PP players.teleport.
    internal static partial class GateCases
    {
        /// <summary>
        /// Packs a and b of a mod's world, both allowed to spawn. Each has the mod as lib, the thing "A" as bell and say(...),
        /// and <see cref="Spawn"/> makes its mine.
        /// </summary>
        private sealed class Shared
        {
            public readonly ThingWorld W = new ThingWorld().Declare();
            public readonly Item Bell;
            public readonly ScriptValue Thing;
            public readonly PackRuntime A, B;
            /// <summary>What lib.give, lib.later and bell.held hand out; lib.keep sets it.</summary>
            public ScriptValue Give;

            public Rig Rig => W.Rig;

            public Shared()
            {
                Bell = W.Put("a", "A");
                Thing = ScriptValue.Of(W.Thing, Bell);
                W.Module.Event("seen");
                W.Module.Function("give", c => c.Return(Give));
                W.Module.Function("keep", c => Give = c.Args[0]);
                W.Module.Function("later", c => c.Args.Function(0).Call(Give));
                W.Module.Function("key", c => c.Return(ScriptValue.Of((double)c.Args.ObjectKey(0))));
                W.Thing.Property("held", i => Give);
                A = Pack("a");
                B = Pack("b");
            }

            public PackRuntime Pack(string id)
            {
                Rig.Approved.Add(id + "/world.spawn");
                return Second(W, id, "lib = use('test.things') bell = lib.get('a') " +
                    "function say(...) local t = {} for i = 1, select('#', ...) do t[i] = tostring((select(i, ...))) end " +
                    "log.info('say', table.concat(t, ' ')) end", UsesThings + Permits("world.spawn"));
            }

            /// <returns>The host's key of what the pack now has as <paramref name="name"/>.</returns>
            public long Spawn(PackRuntime pack, string name = "mine", string kind = "flag")
            {
                Keep(Rig, pack, name + " = world.spawn('" + kind + "', position.new(0, 0, 0))");
                return Rig.Host.Objects.Keys.Max();
            }

            /// <summary>Connects to the thing's event and to the module's; each handler says what it got.</summary>
            public void Listen(PackRuntime pack) => Keep(Rig, pack,
                "bell.button.pressed:connect(function(v, w) say(v ~= nil and v == mine, v, w) end) " +
                "lib.seen:connect(function(v, w) say(v ~= nil and v == mine, v, w) end)");

            /// <summary>What a and b said to what <paramref name="act"/> did.</summary>
            public void Heard(System.Action act, string a, string b, string what)
            {
                int at = Rig.Host.Logs.Count;
                act();
                Rig.Idle();
                Check.Equal(a, Said(Rig, at, "a"), what + ", pack a; " + Rig.LastErrors());
                Check.Equal(b, Said(Rig, at, "b"), what + ", pack b; " + Rig.LastErrors());
            }

            public void Pressed(params ScriptValue[] values) => W.Thing.Raise(Bell, "button.pressed", values);

            public void Seen(params ScriptValue[] values) => W.Module.Raise("seen", values);

            /// <summary>Runs the code in the pack and says what it said.</summary>
            public void Says(PackRuntime pack, string code, string wanted)
            {
                int at = Rig.Host.Logs.Count;
                Check.That(Rig.Eval(pack, code) != null, code + ": " + Rig.LastErrors());
                Rig.Idle();
                Check.Equal(wanted, Said(Rig, at, pack.Info.Id), pack.Info.Id + ": " + code);
            }
        }

        private static ScriptValue List(params ScriptValue[] values)
        {
            var table = new ScriptTable();
            for (int i = 0; i < values.Length; i++) table[i + 1] = values[i];
            return ScriptValue.Of(table);
        }

        private static void Shared12(List<GateCase> list)
        {
            Add(list, "OV1", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A);
                s.Listen(s.A);
                s.Listen(s.B);
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine, s.Thing)), "true object#1 nil", "false \"A\" nil", "a thing's event");
                s.Heard(() => s.Seen(ScriptValue.OfObject(mine, s.Thing)), "true object#1 nil", "false \"A\" nil", "a module's event");
                return "";
            });

            Add(list, "OV2", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A);
                s.Listen(s.A);
                s.Listen(s.B);
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine, ScriptValue.Nil)), "true object#1 nil", "false nil nil", "nil");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(0, s.Thing)), "false \"A\" nil", "false \"A\" nil", "key 0");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(99, s.Thing)), "false \"A\" nil", "false \"A\" nil", "unknown key");
                return "";
            });

            Add(list, "OV3", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A), theirs = s.Spawn(s.B);
                var other = ScriptValue.Of("other");
                foreach (var (give, a, b) in new[]
                {
                    (ScriptValue.OfObject(mine), "true object#1", "false nil"),
                    (ScriptValue.OfObject(mine, other), "true object#1", "false other"),
                    (ScriptValue.OfObject(theirs, ScriptValue.OfObject(mine)), "true object#1", "true object#1"),
                    (ScriptValue.OfObject(99, ScriptValue.OfObject(mine, other)), "true object#1", "false other"),
                })
                {
                    s.Give = give;
                    foreach (var (pack, wanted) in new[] { (s.A, a), (s.B, b) })
                    {
                        s.Says(pack, "local v = lib.give() say(v == mine, v)", wanted);
                        s.Says(pack, "say(bell.held == mine, bell.held)", wanted);
                        s.Says(pack, "lib.later(function(v) say(v == mine, v) end)", wanted);
                    }
                }
                return "";
            });

            Add(list, "OV4", () =>
            {
                var s = new Shared();
                s.Rig.Host.HoldSpawns = true;
                long mine = s.Spawn(s.A);
                Keep(s.Rig, s.A, "bell.button.pressed:connect(function(v) say(v == mine, v == nil or type(v) == 'string' or v.is_valid) end)");
                Keep(s.Rig, s.B, "bell.button.pressed:connect(function(v) say(v) end)");
                var other = ScriptValue.Of("other");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine, other)), "true false", "other", "on its way");
                s.Rig.Host.AnswerSpawns();
                s.Rig.Idle();
                Keep(s.Rig, s.A, "mine:remove()");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine, other)), "false true", "other", "removed, with a stand-in");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine)), "", "", "removed, without");
                s.Give = ScriptValue.OfObject(mine);
                s.Says(s.A, "say(lib.give())", "nil");
                return "";
            });

            Add(list, "OV5", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A);
                s.Says(s.A, "say(lib.key(mine))", mine.ToString());
                s.Says(s.A, "local ok, why = pcall(lib.key, 5) say(ok, why:find('(object expected)', 1, true) ~= nil)", "false true");
                s.Says(s.A, "mine:remove() local ok, why = pcall(lib.key, mine) say(ok, why:find('(object is gone)', 1, true) ~= nil)",
                    "false true");
                s.Rig.Host.HoldSpawns = true;
                s.Spawn(s.A);
                s.Says(s.A, "say(lib.key(mine))", "nil still busy, try again in a moment");
                Check.Equal(0, s.Rig.Reports.Count, "the mod's log");
                return "";
            });

            Add(list, "OV6", () =>
            {
                var s = new Shared();
                s.Spawn(s.A);
                Keep(s.Rig, s.A, "lib.keep(mine)");
                s.Says(s.A, "say(lib.give() == mine)", "true");
                s.Says(s.B, "say(lib.give())", "nil");
                return "";
            });

            Add(list, "OV7", () =>
            {
                var s = new Shared();
                long cart = s.Spawn(s.A, "mine", "golf_cart");
                s.Listen(s.A);
                Keep(s.Rig, s.A, "assert(mine:teleport(position.new(9, 0, 0)))");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(cart)), "true object#1 nil", "", "after a teleport");
                return "";
            });

            Add(list, "OV8", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A);
                var rig = s.Rig;
                foreach (var pack in new[] { s.A, s.B })
                {
                    s.Listen(pack);
                    Keep(rig, pack, "lib.button.pressed:connect(function(t, v) say('all', t == bell, v == mine) end)");
                }
                Keep(rig, s.B, "bell.button.pressed:once(function() say('once') end)");
                int connections = s.B.HandlerCount;
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine)), "true object#1 nil, all true true", "", "a thing's event");
                s.Heard(() => s.Seen(ScriptValue.OfObject(mine)), "true object#1 nil", "", "a module's event");
                s.Heard(() => s.Pressed(ScriptValue.OfObject(0)), "", "", "nobody's, a thing's event");
                s.Heard(() => s.Seen(ScriptValue.OfObject(0)), "", "", "nobody's, a module's event");
                Check.Equal(connections, s.B.HandlerCount, "connections of b");

                var loud = s.W.Put("loud", "L");
                Keep(rig, s.B, "lib.get('loud').button.pressed:connect(function() end)");
                for (int i = 0; i < 300; i++) s.W.Thing.Raise(loud, "button.pressed");
                Check.Equal(Limits.MaxQueue, s.B.Queue.Capped, "b's queue");
                int at = rig.Host.Logs.Count;
                s.Seen(ScriptValue.OfObject(mine));
                Check.Equal(0, rig.Host.Logs.Skip(at).Count(l => l.Contains("[b]")), "lines for b: " + rig.LastErrors());
                return "";
            });

            Add(list, "OV9", () =>
            {
                var s = new Shared();
                var c = s.Pack("c");
                long mine = s.Spawn(s.A), theirs = s.Spawn(s.B);
                s.Listen(s.A);
                s.Listen(s.B);
                Keep(s.Rig, c, "lib.seen:connect(function() say('c') end) bell.button.pressed:connect(function() say('c') end)");
                var table = new ScriptTable();
                table["ball"] = ScriptValue.OfObject(mine);
                foreach (var (raise, what) in new (System.Action<ScriptValue[]>, string)[] { (s.Pressed, "thing"), (s.Seen, "module") })
                {
                    s.Heard(() => raise(new[] { ScriptValue.OfObject(mine), ScriptValue.PlayerWithId(1) }),
                        "true object#1 player#1", "", what + ": a player");
                    s.Heard(() => raise(new[] { ScriptValue.OfObject(mine), ScriptValue.OfObject(theirs) }), "", "", what + ": both");
                    s.Heard(() => raise(new[] { ScriptValue.OfObject(mine), ScriptValue.OfObject(theirs, s.Thing) }),
                        "true object#1 \"A\"", "", what + ": one with a stand-in");
                    int at = s.Rig.Host.Logs.Count;
                    raise(new[] { ScriptValue.Of(table) });
                    s.Rig.Idle();
                    Check.That(Said(s.Rig, at, "a").StartsWith("false table") && Said(s.Rig, at, "b") + Said(s.Rig, at, "c") == "",
                        what + ": in a table: " + Said(s.Rig, at, "a") + " / " + Said(s.Rig, at, "b"));
                    at = s.Rig.Host.Logs.Count;
                    s.Heard(() => raise(new[] { ScriptValue.OfObject(mine, ScriptValue.OfObject(theirs)) }),
                        "true object#1 nil", "true object#1 nil", what + ": two owners");
                    Check.Equal("", Said(s.Rig, at, "c"), what + ": a third pack");
                }
                return "";
            });

            Add(list, "OV9b", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A);
                s.Listen(s.A);
                s.Listen(s.B);
                s.Heard(() => s.Pressed(ScriptValue.OfObject(mine), ScriptValue.Nil), "true object#1 nil", "", "a thing's event");
                s.Heard(() => s.Seen(ScriptValue.OfObject(mine), ScriptValue.Nil), "true object#1 nil", "", "a module's event");
                return "";
            });

            Add(list, "OV10", () =>
            {
                var s = new Shared();
                long mine = s.Spawn(s.A), theirs = s.Spawn(s.B), second = s.Spawn(s.A, "mine2");
                s.Give = List(ScriptValue.OfObject(mine), ScriptValue.OfObject(theirs), s.Thing, ScriptValue.OfObject(second));
                s.Says(s.A, "local l = lib.give() say(#l, l[1] == mine, l[2], l[3] == mine2)", "3 true \"A\" true");
                s.Says(s.B, "local l = lib.give() say(#l, l[1] == mine, l[2], l[3])", "2 true \"A\" nil");
                var keyed = new ScriptTable();
                keyed["x"] = ScriptValue.OfObject(mine);
                keyed["y"] = ScriptValue.OfObject(theirs);
                keyed["z"] = s.Thing;
                s.Give = ScriptValue.Of(keyed);
                const string count = "local l = lib.give() local n = 0 for k in pairs(l) do n = n + 1 end say(n, l.x == mine, l.y == mine, l.z)";
                s.Says(s.A, count, "2 true false \"A\"");
                s.Says(s.B, count, "2 false true \"A\"");
                return "";
            });

            Add(list, "LI1", () =>
            {
                var w = new ThingWorld().Declare();
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                var seen = new List<bool> { Listens(w, item) };
                var scope = Open(pack, "mode");
                In(w.Rig, pack, scope, "c = a.button.pressed:connect(function() log.info('say ran') end)");
                seen.Add(Listens(w, item));
                In(w.Rig, pack, scope, "c:disconnect()");
                seen.Add(Listens(w, item));
                In(w.Rig, pack, scope, "a.button.pressed:connect(function() log.info('say ran') end)");
                pack.EndScope(scope, "end", false);
                seen.Add(Listens(w, item));
                Check.Equal("False True False False", string.Join(" ", seen), "before, connected, disconnected, after the end");
                return "";
            });

            Add(list, "LI2", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var other = w.Put("b", "B");
                w.Thing.Event("moved");
                var pack = Holding(w, "a", "b");
                var scope = Open(pack, "one");
                In(rig, pack, scope, "b.button.pressed:connect(function() end) b.moved:connect(function() end)");
                Check.Equal("False True", Listens(w, item) + " " + Listens(w, other), "on another item");
                Check.Equal("False True", w.Thing.Listens(item, "moved") + " " + w.Thing.Listens(other, "moved"), "the thing's own event");
                In(rig, pack, scope, "lib.button.pressed:connect(function() end)");
                Check.That(Listens(w, item), "connected on everything");
                return "";
            });

            Add(list, "LI3", () =>
            {
                var w = new ThingWorld("test.things").Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var door = rig.Module("test.other");
                door.Function("thing", c => c.Return(ScriptValue.Of(w.Thing, item)));
                rig.Approved.Add("none/test.things");
                var none = Second(w, "none", "", ", \"uses\": { \"test.other\": 1 }" + Permits("test.things"));
                Keep(rig, none, "use('test.other').thing().button.pressed:connect(function() end)");
                Check.That(!Listens(w, item), "without the module in uses");
                rig.Approved.Add("things/test.things");
                var pack = Second(w, "things", "a = use('test.things').get('a')", UsesThings + Permits("test.things"));
                Keep(rig, pack, "a.button.pressed:connect(function() end)");
                Check.That(Listens(w, item), "connected; " + rig.LastErrors());
                rig.Approved.Remove("things/test.things");
                Check.That(!Listens(w, item), "without the permission");
                rig.Approved.Add("things/test.things");
                Check.That(Listens(w, item), "with it again");
                pack.Stop("end", false);
                Check.That(!Listens(w, item), "stopped");
                return "";
            });

            Add(list, "LI4", () =>
            {
                var w = new ThingWorld().Declare();
                var bell = PutTwin(w, "a", "A");
                var pack = Holding(w, "a");
                Keep(w.Rig, pack, "a.button.pressed:connect(function() end)");
                Check.That(w.Thing.Listens(Twin(bell), "button.pressed"), "an equal item made anew");
                bell.Alive = false;
                Check.That(w.Thing.Listens(bell, "button.pressed"), "an item that is away");
                return "";
            });

            Add(list, "LI5", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                Check.That(!w.Thing.Listens(item, "button.nothing"), "unknown path");
                Check.That(!w.Thing.Listens(item, "door.is_open"), "a property's path");
                Check.That(!w.Thing.Listens(null, "button.pressed"), "no item");
                Check.Equal("test.things.thing Listens: thing has no event 'button.nothing' | " +
                    "test.things.thing Listens: thing has no event 'door.is_open' | test.things.thing Listens: no item was given",
                    string.Join(" | ", rig.Reports.Select(r => r.What + ": " + r.Error.Message)), "complaints");
                var offline = ScriptModules.Offline("test.offline", 1);
                var thing = offline.Thing<Item>("thing", i => true);
                thing.Event("moved");
                Check.That(!thing.Listens(item, "moved"), "offline");
                Check.Equal(0, offline.Problems.Count, "offline problems");
                return "";
            });

            Add(list, "LI6", () =>
            {
                var w = new ThingWorld("test.things").Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var other = w.Put("b", "B");
                rig.Approved.Add("a/test.things");
                var a = Second(w, "a", "lib = use('test.things') a = lib.get('a') b = lib.get('b')", UsesThings + Permits("test.things"));
                var scope = Open(a, "one");
                // Listens has to say what a raise without objects does.
                void Same(bool wanted, string what)
                {
                    int at = rig.Host.Logs.Count;
                    w.Thing.Raise(item, "button.pressed");
                    rig.Idle();
                    Check.Equal(wanted, Said(rig, at, "a") != "", what + ": raised; " + rig.LastErrors());
                    Check.Equal(wanted, Listens(w, item), what + ": Listens");
                }
                const string say = ":connect(function() log.info('say ran') end)";
                Same(false, "nothing");
                In(rig, a, scope, "c = a.button.pressed" + say);
                Same(true, "connected");
                In(rig, a, scope, "c:disconnect() b.button.pressed" + say);
                Same(false, "another item");
                In(rig, a, scope, "lib.button.pressed" + say);
                Same(true, "everything");
                rig.Approved.Remove("a/test.things");
                Same(false, "no permission");
                rig.Approved.Add("a/test.things");
                a.EndScope(scope, "end", false);
                Same(false, "the mode ended");

                rig.Approved.Add("b/test.things");
                var second = Second(w, "b", "a = use('test.things').get('a')", UsesThings + Permits("test.things"));
                Keep(rig, second, "a.button.pressed:connect(function() log.info('say ran') end)");
                int before = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed", ScriptValue.OfObject(1));
                rig.Idle();
                Check.That(Listens(w, item) && Said(rig, before, "b") == "", "an object nobody has: " + Said(rig, before, "b"));
                return "";
            });

            Add(list, "OI1", () =>
            {
                var s = new Shared();
                var rig = s.Rig;
                Keep(rig, s.A, "o = world.spawn('flag', position.new(0, 0, 0))");
                Keep(rig, s.B, "o = world.spawn('flag', position.new(0, 0, 0))");
                s.Says(s.A, "say(o.id, type(o.id))", "1 string");
                s.Says(s.B, "say(o.id)", "2");
                rig.S.Objects.Clear();
                Keep(rig, s.A, "p = world.spawn('flag', position.new(0, 0, 0))");
                s.Says(s.A, "say(o.is_valid, o.id, p.id)", "false 1 3");
                s.Says(s.A, "local ok, why = pcall(function() o.id = 1 end) say(ok, why:find(\"object.id can't be set\", 1, true) ~= nil)",
                    "false true");
                return "";
            });

            Add(list, "PP1", () =>
            {
                var (rig, pack) = Field(3);
                Returns(rig, pack, "players.teleport({position.new(10, 0, 0, 90), position.new(20, 0, 0, 180), position.new(30, 0, 0, 270)})", "true");
                Check.Equal("1:10,0,0,90 2:20,0,0,180 3:30,0,0,270", Moved(rig), "each on its own");
                return "";
            });

            Add(list, "PP2", () =>
            {
                var (rig, pack) = Field(5);
                rig.Host.NearSpots.Add(new Vec3 { X = 7, Y = 1, Z = 7 });
                Returns(rig, pack, "players.teleport({position.new(10, 0, 0, 90), position.new(20, 0, 0, 180)})", "true");
                Check.Equal("1:10,0,0,90 2:20,0,0,180 3:7,1,7,90 4:7,1,7,180 5:10,0,0,90", Moved(rig), "who goes where");
                Check.Equal("10:2 20:1", string.Join(" ", rig.Host.NearAsked.Select(a => a.At.X + ":" + a.Count)), "asked once per place");
                return "";
            });

            Add(list, "PP3", () =>
            {
                var (rig, pack) = Field(3);
                var spot = "{position.new(1, 0, 0), position.new(2, 0, 0)}";
                Keep(rig, pack, "all = players.all()");
                Returns(rig, pack, "players.teleport(" + spot + ", {all[3], all[2], all[3]})", "true");
                Check.Equal("3:1,0,0, 2:2,0,0,", Moved(rig), "those two, once");
                rig.Host.RemovePlayer(3);
                Returns(rig, pack, "players.teleport(" + spot + ", {all[3], all[1]})", "true");
                Check.Equal("1:1,0,0,", Moved(rig), "the one who left is skipped");
                Returns(rig, pack, "players.teleport(" + spot + ", {all[3]})", "true");
                Returns(rig, pack, "players.teleport(" + spot + ", {})", "true");
                Check.Equal("", Moved(rig), "nobody");
                return "";
            });

            Add(list, "PP4", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                item.X = 5;
                var away = w.Put("b", "B");
                rig.Host.TeleportsNow = true;
                for (uint id = 2; id <= 3; id++) rig.Host.AddPlayer(id, "P" + id, false);
                rig.Approved.Add("things/world.spawn");
                var pack = Second(w, "things", "", UsesThings + Permits("world.spawn"));
                Keep(rig, pack, "lib = use('test.things') a = lib.get('a') b = lib.get('b') " +
                    "o = world.spawn('flag', position.new(6, 0, 0))");
                away.Alive = false;
                Returns(rig, pack, "players.teleport({a, b, o, position.new(7, 0, 0)})", "true");
                Check.Equal("1:5,2,3,90 2:6,0,0,0 3:7,0,0,", Moved(rig), "a thing, an object and a position");
                Returns(rig, pack, "players.teleport({b})", "false no position");
                Returns(rig, pack, "players.teleport({position.new(1e9, 0, 0)})", "false position out of range");
                Returns(rig, pack, "players.teleport({position.new(1e9, 0, 0), b})", "false no position");
                Check.Equal("", Moved(rig), "nobody moved");
                return "";
            });

            Add(list, "PP5", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "spot = position.new(0, 0, 0) player = players.all()[1]");
                foreach (var (args, error) in new[]
                {
                    ("spot", "places is a list, like {spot} or things.named(\"Start\")"),
                    ("{}", "places is an empty list"),
                    ("{player}", "places: item 1: a position, not a player: use player.position"),
                    ("{spot, a.button}", "places: item 2: use .thing"),
                    ("{1}", "places: item 1: a position or a thing, got a number"),
                    ("{spot}, player", "who is a list of players, like {player}"),
                    ("{spot}, {player, 1}", "who: item 2 isn't a player"),
                    ("{spot}, {player}, 1", "takes 2 arguments, got 3"),
                })
                {
                    var wanted = "eval:2: players.teleport" + (error.StartsWith("takes") ? " " : ": ") + error;
                    Check.That(rig.Eval(pack, "\nplayers.teleport(" + args + ")") == null, args + " didn't fail");
                    rig.Expect(wanted);
                }
                Check.Equal(0, rig.Host.Teleports.Count, "nobody moved");
                return "";
            });

            Add(list, "PP6", () =>
            {
                var (rig, pack) = Field(3);
                rig.Host.TeleportsNow = false;
                Keep(rig, pack, "players.all()[1]:teleport(position.new(0, 0, 0))");
                rig.Host.Teleports.Clear();
                Keep(rig, pack, "assert(players.teleport({position.new(1, 0, 0)}))");
                Check.Equal("2:1,0,0, 3:1,0,0,", Moved(rig), "the others are moved");
                rig.Host.Moves[0](null);
                rig.Frame();
                Check.Equal("1:1,0,0,", Moved(rig), "the one who was moving, after that");
                return "";
            });

            Add(list, "PP7", () =>
            {
                var (rig, pack) = Field(20);
                rig.Host.TeleportsNow = false;
                Returns(rig, pack, "players.teleport(places)", "true");
                Check.Equal(20, rig.Host.Teleports.Select(t => t.Id + " " + t.X).Distinct().Count(), "moves");
                return "";
            });

            Add(list, "PP8", () =>
            {
                var (rig, pack) = Field(3);
                rig.Host.SpotsThrow = true;
                Returns(rig, pack, "players.teleport({position.new(1, 0, 0)})", "true");
                Returns(rig, pack, "players.teleport({position.new(1, 0, 0)})", "true");
                Check.Equal("1:1,0,0, 2:1,0,0, 3:1,0,0, 1:1,0,0, 2:1,0,0, 3:1,0,0,", Moved(rig), "the place itself");
                Check.Equal(1, rig.Host.LogCount("players.teleport failed"), "log lines");
                rig.Host.IsAuthority = false;
                Returns(rig, pack, "players.teleport({position.new(1, 0, 0)})", "false not the host");
                Check.Equal("", Moved(rig), "nobody moved");
                return "";
            });
        }

        // A 1.2 pack and this many players; the game moves them at once. places has one place for each.
        private static (Rig, PackRuntime) Field(int count)
        {
            var rig = new Rig();
            rig.Host.TeleportsNow = true;
            for (uint id = 2; id <= count; id++) rig.Host.AddPlayer(id, "P" + id, false);
            var pack = rig.Load12("case", "");
            Keep(rig, pack, "places = {} for i = 1, " + count + " do places[i] = position.new(i, 0, 0) end");
            return (rig, pack);
        }

        private static void Returns(Rig rig, PackRuntime pack, string call, string wanted)
        {
            var result = rig.Eval(pack, "local ok, why = " + call + " return why and (tostring(ok) .. ' ' .. why) or tostring(ok)");
            Check.That(result != null, call + ": " + rig.LastErrors());
            Check.Equal(wanted, result.String, call);
        }

        // Who was moved where since the last look, as id:x,y,z,yaw.
        private static string Moved(Rig rig)
        {
            var moved = string.Join(" ", rig.Host.Teleports.Select(t => t.Id + ":" + t.X + "," + t.Y + "," + t.Z + "," + t.Yaw));
            rig.Host.Teleports.Clear();
            return moved;
        }

        private static bool Listens(ThingWorld w, Item item) => w.Thing.Listens(item, "button.pressed");
    }
}
