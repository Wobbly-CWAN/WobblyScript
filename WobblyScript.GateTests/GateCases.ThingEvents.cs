using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Events of a mod's things: Raise, gone and the handlers scripts connect to them.
    internal static partial class GateCases
    {
        /// <summary>An item a mod makes anew at each look: equal by its label. It counts what core asks it.</summary>
        private sealed class Twinned : Item
        {
            public static int Asked;

            public override bool Equals(object obj)
            {
                Asked++;
                return obj is Twinned other && other.Label == Label;
            }

            public override int GetHashCode()
            {
                Asked++;
                return Label.GetHashCode();
            }
        }

        private static Twinned Twin(Item of) => new Twinned
        {
            Label = of.Label, Lamp = of.Lamp, Gate = of.Gate, Switch = of.Switch, Button = of.Button,
        };

        private static Twinned PutTwin(ThingWorld w, string key, string label)
        {
            var item = Twin(w.Put(key, label));
            w.Items[key] = item;
            return item;
        }

        // What a pack wrote with log.info('say', ...), in order.
        private static string Said(Rig rig, int from = 0, string pack = "things")
        {
            var mark = "[" + pack + "] say ";
            return string.Join(", ", rig.Host.Logs.Skip(from).Where(l => l.Contains(mark)).Select(l => l.Substring(l.IndexOf(mark) + mark.Length)));
        }

        // A second pack of the same world.
        private static PackRuntime Second(ThingWorld w, string id, string setup, string extra = UsesThings)
        {
            var pack = w.Rig.Load12(id, "", extra);
            Check.That(w.Rig.Eval(pack, setup) != null, "setup " + id + ": " + w.Rig.LastErrors());
            return pack;
        }

        // A button's press() raises pressed for its own thing; later(fn) calls fn back.
        private static ThingWorld PressWorld(out Item item)
        {
            var w = new ThingWorld().Declare();
            item = w.Put("a", "A");
            w.Button.Method("press", (b, call) => w.Thing.Raise(w.Items.Values.First(i => i.Button == b), "button.pressed", ScriptValue.Nil));
            w.Module.Function("later", c => c.Args.Function(0).Call());
            return w;
        }

        private static void ThingEvents(List<GateCase> list)
        {
            Add(list, "TE1", () =>
            {
                var w = new ThingWorld("test.things").Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var other = w.Put("b", "B");
                // A thing can reach a pack that doesn't list the module, through another one.
                var door = rig.Module("test.other");
                door.Function("thing", c => c.Return(ScriptValue.Of(w.Thing, item)));
                foreach (var id in new[] { "things", "two", "revoked" }) rig.Approved.Add(id + "/test.things");
                var uses = UsesThings + Asks("test.things");
                const string connect = "lib = use('test.things', 1) bell = lib.get('a') " +
                    "bell.button.pressed:connect(function(p, n) log.info('say own', p.name, n) end) " +
                    "lib.button.pressed:connect(function(t, p, n) log.info('say all', t == bell, p.name, n) end)";
                // The library's is connected first: the thing's own still run first.
                Second(w, "things", "lib = use('test.things', 1) bell = lib.get('a')", uses);
                var pack = rig.S.Packs.Single(p => p.Info.Id == "things");
                Keep(rig, pack, "lib.button.pressed:connect(function(t, p, n) log.info('say all', t == bell, p.name, n) end) " +
                    "bell.button.pressed:connect(function(p, n) log.info('say own', p.name, n) end)");
                var two = Second(w, "two", "", uses);
                Keep(rig, two, connect);
                var revoked = Second(w, "revoked", "", uses);
                Keep(rig, revoked, connect);
                var none = Second(w, "none", "", ", \"uses\": { \"test.other\": 1 }" + Asks("test.things"));
                rig.Approved.Add("none/test.things");
                Keep(rig, none, "use('test.other', 1).thing().button.pressed:connect(function() log.info('say none') end)");
                rig.Approved.Remove("revoked/test.things");
                int at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed", ScriptValue.PlayerWithId(1), ScriptValue.Of(5.0));
                rig.Idle();
                Check.Equal("own Alice 5, all true Alice 5", Said(rig, at), "first pack; " + rig.LastErrors());
                Check.Equal("own Alice 5, all true Alice 5", Said(rig, at, "two"), "second pack");
                Check.Equal("", Said(rig, at, "revoked"), "without the permission");
                Check.Equal("", Said(rig, at, "none"), "without the module in uses");
                at = rig.Host.Logs.Count;
                w.Thing.Raise(other, "button.pressed", ScriptValue.PlayerWithId(1), ScriptValue.Of(6.0));
                rig.Idle();
                Check.Equal("all false Alice 6", Said(rig, at), "another thing");
                return "";
            });

            Add(list, "TE2", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function() log.info('say own') end) " +
                    "lib.button.pressed:connect(function() log.info('say all') end)");
                var button = item.Button;
                int connections = pack.HandlerCount;
                string After()
                {
                    int at = rig.Host.Logs.Count;
                    w.Thing.Raise(item, "button.pressed");
                    rig.Idle();
                    Check.Equal(connections, pack.HandlerCount, "connections");
                    return Said(rig, at);
                }
                item.Alive = false;
                Check.Equal("", After(), "not valid");
                item.Alive = true;
                item.Button = null;
                Check.Equal("", After(), "without the part");
                item.Button = button;
                Check.Equal("own, all", After(), "back; " + rig.LastErrors());
                return "";
            });

            Add(list, "TE3", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var bell = PutTwin(w, "a", "A");
                int sets = 0, resets = 0, undone = 0;
                w.Light.Property("mode", l => ScriptValue.Of("was"), (l, set) => sets++, l => resets++);
                w.Switch.Method("arm", (sw, call) => call.OnEnd("k", () => undone++));
                var pack = Holding(w, "a");
                var two = Second(w, "two", "lib = use('test.things', 1) a = lib.get('a')");
                const string connect = "a.gone:connect(function(why) log.info('say gone', why) end) " +
                    "a.button.pressed:connect(function() end) a.door.opened:connect(function() end) " +
                    "a.switch.is_on = true a.light.mode = 'x' a.switch:arm()";
                Keep(rig, pack, connect + " lib.button.pressed:connect(function() end)");
                Keep(rig, two, connect);
                Check.Equal(2, sets, "setters; " + rig.LastErrors());
                var value = new HandleValue(w.Thing, bell);
                var member = w.Light.Def.Find("mode");
                Check.That(rig.S.Holds.Before(value, member, out _), "nothing held");
                int at = rig.Host.Logs.Count;
                // An equal item made anew, as a map's undo would.
                w.Thing.Gone(Twin(bell), "broken");
                rig.Idle();
                Check.Equal("gone broken", Said(rig, at), "first pack; " + rig.LastErrors());
                Check.Equal("gone broken", Said(rig, at, "two"), "second pack");
                Check.Equal("0 0 1 0", pack.Listeners.Targets + " " + two.Listeners.Targets + " " + pack.HandlerCount + " " +
                    two.HandlerCount, "targets and connections");
                Check.That(!rig.S.Holds.Before(value, member, out _), "still held");
                Check.Equal(0, pack.Scopes.Concat(two.Scopes).Sum(sc => sc.KeyedThings.Count + sc.Keyed.Count), "keyed undos");
                at = rig.Host.Logs.Count;
                w.Thing.Gone(Twin(bell), "broken");
                rig.Idle();
                Check.Equal("", Said(rig, at) + Said(rig, at, "two"), "a second time");
                Keep(rig, pack, "a.gone:connect(function(why) log.info('say gone', why) end)");
                w.Thing.Gone(bell, null);
                rig.Idle();
                Check.Equal("gone gone", Said(rig, at), "no reason");
                pack.Stop("end", false);
                two.Stop("end", false);
                Check.Equal("2 0 0", sets + " " + resets + " " + undone, "setters, resets and undos");
                return "";
            });

            Add(list, "TE3b", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function() end) a.gone:connect(function() log.info('say gone') end)");
                for (int i = 0; i < 300; i++) w.Thing.Raise(item, "button.pressed");
                Check.Equal(Limits.MaxQueue, pack.Queue.Capped, "waiting");
                int at = rig.Host.Logs.Count;
                w.Thing.Gone(item, "x");
                rig.Idle();
                Check.Equal("gone", Said(rig, at), rig.LastErrors());
                return "";
            });

            Add(list, "TE4", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var pack = Holding(w);
                var key = ((IThingKind)w.Thing).Thing.GoneKey;
                for (int from = 0; from < 3000; from += 500)
                {
                    var items = new List<Item>();
                    for (int i = from; i < from + 500; i++) items.Add(w.Put("x" + i, "X" + i));
                    Keep(rig, pack, "local f = function() end for i = " + from + ", " + (from + 499) + " do lib.get('x' .. i).gone:connect(f) end");
                    Check.Equal(500, pack.HandlerCount, "connected; " + rig.LastErrors());
                    foreach (var item in items) w.Thing.Gone(item, "x");
                    rig.Idle();
                    Check.Equal("0 0 0 False", pack.HandlerCount + " " + pack.Listeners.Keys + " " + pack.Listeners.Targets + " " +
                        pack.Listeners.Hears(key), "left over");
                }
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error") || l.StartsWith("Warning")), rig.LastErrors());
                return "";
            });

            Add(list, "TE6", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var a = w.Put("a", "A");
                var b = w.Put("b", "B");
                w.Switch.Event("flipped");
                w.Switch.Property("lit", sw => ScriptValue.Of(sw.On), (sw, set) =>
                {
                    if (!set.Flag(out var on) || sw.On == on) return;      // only a real change is raised
                    sw.On = on;
                    w.Thing.Raise(w.Items.Values.First(i => i.Switch == sw), "switch.flipped");
                });
                var pack = Holding(w, "a", "b");
                Keep(rig, pack, "a.switch.flipped:connect(function() b.switch.lit = a.switch.lit end) " +
                    "b.switch.flipped:connect(function() a.switch.lit = b.switch.lit end)");
                Keep(rig, pack, "a.switch.lit = true");
                Play(rig, 1);
                Check.Equal("True True 0", a.Switch.On + " " + b.Switch.On + " " + pack.Queue.Count, rig.LastErrors());
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error") || l.StartsWith("Warning")), rig.LastErrors());
                return "";
            });

            Add(list, "TE6b", () =>
            {
                foreach (var how in new[] { "at once", "through task.spawn", "through a mod's callback" })
                {
                    var w = PressWorld(out var item);
                    var rig = w.Rig;
                    var press = how == "at once" ? "bell.button:press()"
                        : how == "through task.spawn" ? "task.spawn(function() bell.button:press() end)"
                        : "lib.later(function() bell.button:press() end)";
                    var pack = rig.Load12("things", "lib = use('test.things', 1)\nbell = lib.get('a')\nruns = 0\n" +
                        "bell.button.pressed:connect(function() runs = runs + 1 " + press + " end)", UsesThings);
                    var other = rig.Load12("other", "task.every(0.1, function() log.info('say tick') end)");
                    const string warning = "things/server/main.lua:4: test.things.button.pressed: left out, 1000 events in a row set each other off. " +
                        "Does this handler change what it listens to? A task.wait in it lets it go on";
                    foreach (int round in new[] { 1, 2 })
                    {
                        Check.That(rig.Eval(pack, "bell.button:press()") != null, how + ": " + rig.LastErrors());
                        Play(rig, 1);
                        var runs = rig.Eval(pack, "return runs").Number;
                        Check.That(runs >= 999 * round && runs <= 1001 * round, how + ", round " + round + ": " + runs + " runs");
                        Check.Equal(0, pack.Queue.Count, how + ": queue");
                        Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("events in a row")), how + ": warnings; " + rig.LastErrors());
                        Check.Equal(warning, string.Join("|", rig.Host.Feeds.Where(f => f.Contains("events in a row"))), how);
                    }
                    int at = rig.Host.Logs.Count;
                    Play(rig, 1);
                    Check.That(Said(rig, at, "other").Contains("tick"), how + ": the other pack's timer stopped");
                }

                // Two packs that press each other's: counted across both, not for each.
                {
                    var w = PressWorld(out var item);
                    var rig = w.Rig;
                    w.Put("b", "B");
                    var packs = new[] { ("things", "a", "b"), ("two", "b", "a") }.Select(p => rig.Load12(p.Item1,
                        "lib = use('test.things', 1)\nmine, yours = lib.get('" + p.Item2 + "'), lib.get('" + p.Item3 + "')\nruns = 0\n" +
                        "mine.button.pressed:connect(function() runs = runs + 1 yours.button:press() end)", UsesThings)).ToList();
                    Check.That(rig.Eval(packs[1], "yours.button:press()") != null, rig.LastErrors());
                    // A step for each pack's turn: it takes many frames.
                    Play(rig, 20);
                    var runs = packs.Sum(p => rig.Eval(p, "return runs").Number);
                    Check.That(runs >= 999 && runs <= 1001, "two packs: " + runs + " runs");
                    Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("events in a row")), "two packs: warnings");
                }
                return "";
            });

            Add(list, "TE6c", () =>
            {
                var w = PressWorld(out var item);
                var rig = w.Rig;
                var pack = rig.Load12("things", "bell = use('test.things', 1).get('a') runs = 0 " +
                    "bell.button.pressed:connect(function() runs = runs + 1 task.wait(0.1) bell.button:press() end) " +
                    "bell.button:press()", UsesThings);
                Play(rig, 140);
                var runs = rig.Eval(pack, "return runs").Number;
                Check.That(runs > 1100, "stopped after " + runs + " rounds; " + rig.LastErrors());
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error") || l.StartsWith("Warning")), rig.LastErrors());
                return "";
            });

            Add(list, "TE7", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function() task.wait(1) " +
                    "local ok, e = pcall(function() return a.button end) log.info('say', ok, (tostring(e):gsub('.-: ', ''))) end)");
                int at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed");
                rig.Idle();
                item.Alive = false;
                w.Thing.Gone(item, "x");
                Play(rig, 2);
                Check.Equal("false \"A\" is gone", Said(rig, at), rig.LastErrors());
                return "";
            });

            Add(list, "TE12", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var a = w.Put("a", "A");
                w.Put("b", "B");
                int resets = 0, undone = 0, gone = 0;
                w.Light.Property("mode", l => ScriptValue.Of("was"), (l, set) => { }, l => resets++);
                w.Door.Property("mark", d => ScriptValue.Of("was"), (d, set) => { }, d => resets++);
                w.Switch.Method("arm", (sw, call) =>
                {
                    call.OnEnd("k", () => undone++);
                    call.OnEnd("l", () => undone++);
                    call.OnEnd(() => undone++);
                });
                w.Switch.Method("atend", (sw, call) => call.OnEnd(() =>
                {
                    gone++;
                    w.Thing.Gone(a, "end");
                }));
                var pack = Holding(w, "a", "b");
                var mode = Open(pack, "mode");
                In(rig, pack, mode, "b.light.mode = 'x' b.door.mark = 'x' b.switch:arm() " +
                    "a.light.mode = 'x' a.door.mark = 'x' a.switch:arm() a.switch:atend()");
                pack.EndScope(mode, "end", false);
                // b's two resets and three undos, and the plain undo a's arm added.
                Check.Equal("1 2 4", gone + " " + resets + " " + undone, "gone, resets and undos; " + rig.LastErrors());
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error")), rig.LastErrors());
                return "";
            });

            Add(list, "TE14", () =>
            {
                foreach (var how in new[] { "its own setter", "a deeper setter" })
                    foreach (bool before in new[] { false, true })
                    {
                        var w = new ThingWorld().Declare();
                        var rig = w.Rig;
                        var item = w.Put("a", "A");
                        var other = w.Put("b", "B");
                        bool go = false;
                        int sets = 0;
                        var deeper = w.Light.Def.Find("color");
                        w.Light.Property("mode", l => ScriptValue.Of("was"), (l, set) =>
                        {
                            sets++;
                            if (!go) return;
                            if (how == "its own setter") w.Thing.Gone(item, "x");
                            else rig.S.Holds.Running(new HandleValue(w.Thing, other), deeper, () => w.Thing.Gone(item, "x"));
                        });
                        var pack = Holding(w, "a");
                        var scope = Open(pack, "go");
                        if (before) In(rig, pack, scope, "a.light.mode = 'first'");
                        go = true;
                        In(rig, pack, scope, "a.light.mode = 'x'");
                        bool held = rig.S.Holds.Before(new HandleValue(w.Thing, item), w.Light.Def.Find("mode"), out _);
                        pack.EndScope(scope, "end", false);
                        Check.Equal("False " + (before ? 2 : 1), held + " " + sets, how + (before ? ", held before" : "") +
                            ": held, setter calls; " + rig.LastErrors());
                    }
                return "";
            });

            Add(list, "TE15", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                int keyed = 0, plain = 0;
                ScriptUndo given = null;
                w.Button.Method("remove", (b, call) =>
                {
                    w.Thing.Gone(item, "x");
                    given = call.OnEnd("k", () => keyed++);
                    call.OnEnd(() => plain++);
                });
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button:remove()");
                Check.That(ReferenceEquals(given, ScriptUndo.Nothing), "kept; " + rig.LastErrors());
                Check.Equal(0, rig.S.Methods.Count, "running calls");
                pack.Stop("end", false);
                Check.Equal("0 1", keyed + " " + plain, "undos");
                return "";
            });

            Add(list, "TE4-limit", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var pack = Holding(w);
                var items = new List<Item>();
                for (int i = 0; i < Limits.MaxConnections + 500; i++) items.Add(w.Put("x" + i, "X" + i));
                Keep(rig, pack, "f = function() end things = {} for i = 0, " + (items.Count - 1) + " do things[i] = lib.get('x' .. i) end " +
                    "for i = 0, " + (Limits.MaxConnections - 1) + " do things[i].gone:connect(f) end");
                Check.Equal(Limits.MaxConnections, pack.HandlerCount, "connected; " + rig.LastErrors());
                for (int i = 0; i < 500; i++) items[i].Alive = false;
                Keep(rig, pack, "things[" + Limits.MaxConnections + "].gone:connect(f)");
                Check.Equal(525, pack.HandlerCount, "after those that are gone; " + rig.LastErrors());
                Keep(rig, pack, "for i = " + (Limits.MaxConnections + 1) + ", " + (items.Count - 1) + " do things[i].gone:connect(f) end");
                Check.Equal(Limits.MaxConnections, pack.HandlerCount, "full again; " + rig.LastErrors());
                Play(rig, 1.1);
                int checks = w.ValidChecks;
                const string one = "lib.button.pressed:connect(f)";
                const string full = "test.things.button.pressed:connect: too many connections (max 1024)";
                Refuses(rig, pack, one, full);
                Refuses(rig, pack, one, full);
                Check.Equal(Limits.MaxConnections, w.ValidChecks - checks, "isValid calls for two failing connects");
                Play(rig, 1.1);
                Refuses(rig, pack, one, full);
                Check.Equal(2 * Limits.MaxConnections, w.ValidChecks - checks, "a second later");
                return "";
            });

            Add(list, "TE5", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "lib.button.pressed:connect(function() log.info('say all') end)");
                int at = rig.Host.Logs.Count;
                void Once(string what, Action call)
                {
                    int before = rig.Reports.Count;
                    call();
                    Check.Equal(what, string.Join(" | ", rig.Reports.Skip(before).Select(r => r.What + ": " + r.Error.Message)), "reports");
                }
                const string raise = "test.things.thing Raise: ";
                foreach (var path in new[] { "button.presed", "presed", "door.is_open" })
                    Once(raise + "thing has no event '" + path + "'", () => w.Thing.Raise(item, path));
                Once(raise + "thing has no event ''", () => w.Thing.Raise(item, null));
                // The path comes first, so that a test without an item finds it.
                Once(raise + "thing has no event 'presed'", () => w.Thing.Raise(null, "presed"));
                Once(raise + "no item was given", () => w.Thing.Raise(null, "button.pressed"));
                Once("script module test.things used from another thread: only the game's main thread may use it", () =>
                {
                    var thread = new Thread(() => w.Thing.Raise(item, "button.pressed"));
                    thread.Start();
                    thread.Join();
                });
                Once("test.things.thing Gone: no item was given", () => w.Thing.Gone(null, "x"));
                Once("script module test.things used from another thread: only the game's main thread may use it", () =>
                {
                    var thread = new Thread(() => w.Thing.Gone(item, "x"));
                    thread.Start();
                    thread.Join();
                });
                var bad = w.Module.Thing<Item>("Bad", i => true);
                Check.That(!bad.Registered, "registered");
                Once("", () => bad.Raise(item, "button.pressed"));
                Once("", () => bad.Gone(item, "x"));
                Check.Equal(1, pack.HandlerCount, "connections");
                rig.Idle();
                Check.Equal("", Said(rig, at), "something was raised");

                var offline = ScriptModules.Offline("test.things", 1, null);
                var thing = offline.Thing<Item>("thing", i => true);
                var part = offline.Part<Button>("button");
                part.Event("pressed");
                thing.Add(part, i => i.Button);
                thing.Raise(item, "button.pressed");
                Check.Equal(0, offline.Problems.Count, "offline, a right path: " + string.Join(" | ", offline.Problems));
                thing.Raise(item, "button.presed");
                thing.Raise(null, "button.pressed");
                Check.Equal(raise + "thing has no event 'button.presed' | " + raise + "no item was given",
                    string.Join(" | ", offline.Problems), "offline");
                return "";
            });

            Add(list, "TE8", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                w.Button.Event("released");
                w.Thing.Event("moved");
                w.Put("a", "A");
                w.Put("b", "B");
                var pack = Holding(w, "a", "b");
                const string only = "test.things.button has only events: pressed, released";
                Refuses(rig, pack, "local x = lib.button.presed", only);
                Refuses(rig, pack, "local x = lib.button.color", only);
                Refuses(rig, pack, "local x = lib.button[1]", only);
                Refuses(rig, pack, "local x = lib.light.x", "test.things.light has no events");
                Refuses(rig, pack, "lib.button.pressed = 1", "test.things.button.pressed can't be set");
                Refuses(rig, pack, "lib.button.presed = 1", only);
                Refuses(rig, pack, "lib.button = 1", "test.things can't be changed");
                Refuses(rig, pack, "a.button.pressed = 1", "button.pressed can't be set");
                Refuses(rig, pack, "a.button.pressed()", "button.pressed is an event, use button.pressed:connect(fn)");
                Refuses(rig, pack, "a.button.pressed:connect()",
                    "button.pressed:connect takes a function, got nil; pass the function itself, without ()");
                Refuses(rig, pack, "lib.button.pressed:connect(nil)",
                    "test.things.button.pressed:connect takes a function, got nil; pass the function itself, without ()");
                Refuses(rig, pack, "a.button.pressed.connect(print)", "call it with ':' like button.pressed:connect(fn)");
                Refuses(rig, pack, "lib.button.pressed.once(print)", "call it with ':' like test.things.button.pressed:once(fn)");
                Says(rig, pack, "tostring(a.button.pressed)", "event button.pressed");
                Says(rig, pack, "tostring(a.moved)", "event thing.moved");
                Says(rig, pack, "tostring(a.gone)", "event thing.gone");
                Says(rig, pack, "tostring(lib.button)", "test.things.button");
                Says(rig, pack, "tostring(lib.button.pressed)", "event test.things.button.pressed");
                Says(rig, pack, "lib.button == lib.button", "true");
                Says(rig, pack, "a.button.pressed == a.button.pressed", "true");
                Says(rig, pack, "a.gone == a.gone", "true");
                Says(rig, pack, "a.button.pressed == b.button.pressed", "false");
                Says(rig, pack, "a.gone == b.gone", "false");
                return "";
            });

            Add(list, "TE9", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                w.Button.Method("press", (b, call) => w.Thing.Raise(item, "button.pressed", ScriptValue.Nil));
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function() log.info('say handler') end)");
                int at = rig.Host.Logs.Count;
                Keep(rig, pack, "log.info('say before') a.button:press() log.info('say after')");
                Check.Equal("before, after, handler", Said(rig, at), rig.LastErrors());
                return "";
            });

            Add(list, "TE10", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                ScriptFunction kept = null;
                w.Module.Function("keep", c => kept = c.Args.Function(0));
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function(t) log.info('say', type(t) == 'function' and 'function' or t.n) " +
                    "if type(t) == 'table' then t.n = 'changed' end end) " +
                    "a.button.pressed:connect(function(t) log.info('say', type(t) == 'function' and 'function' or t.n) end) " +
                    "lib.keep(function() end)");
                var two = Second(w, "two", "lib = use('test.things', 1) a = lib.get('a')");
                Keep(rig, two, "a.button.pressed:connect(function() log.info('say heard') end)");
                var table = new ScriptTable();
                table["n"] = ScriptValue.Of("first");
                int at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed", ScriptValue.Of(table));
                rig.Idle();
                Check.Equal("first, first", Said(rig, at), "a copy each; " + rig.LastErrors());
                var big = new ScriptTable();
                for (int i = 1; i <= Limits.MaxTableKeys + 1; i++) big[i] = ScriptValue.Of(true);
                int reports = rig.Reports.Count;
                at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed", ScriptValue.Of(big));
                rig.Idle();
                Check.Equal("", Said(rig, at) + Said(rig, at, "two"), "a table that is too big");
                Check.Equal("test.things.button.pressed", string.Join(" ", rig.Reports.Skip(reports).Select(r => r.What)), "reported");
                at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed", ScriptValue.Of(kept));
                rig.Idle();
                Check.Equal("function, function", Said(rig, at), "the function's own pack");
                Check.Equal("", Said(rig, at, "two"), "another pack");
                return "";
            });

            Add(list, "TE11", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = PutTwin(w, "a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "for i = 1, 100 do a.door.opened:connect(function() end) lib.door.opened:connect(function() end) end");
                Check.Equal(200, pack.HandlerCount, "connections; " + rig.LastErrors());
                for (int i = 0; i < 100; i++) w.Thing.Raise(item, "button.pressed");
                int valid = w.ValidChecks, parts = w.ButtonAsks, asked = Twinned.Asked;
#if NET6_0_OR_GREATER
                long before = GC.GetAllocatedBytesForCurrentThread();
#endif
                for (int i = 0; i < 10_000; i++) w.Thing.Raise(item, "button.pressed");
#if NET6_0_OR_GREATER
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Check.Equal(0L, bytes, "bytes for 10,000 raises");
#endif
                Check.Equal("0 0 0", (w.ValidChecks - valid) + " " + (w.ButtonAsks - parts) + " " + (Twinned.Asked - asked),
                    "isValid, part function, Equals and GetHashCode");
                return "";
            });

            Add(list, "TE13", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                rig.Host.AddPlayer(2, "P2", false);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Run(1);
                var item = w.Put("a", "A");
                w.Button.Method("press", (b, call) => w.Thing.Raise(item, "button.pressed", ScriptValue.Nil));
                w.Button.Method("by", (b, call) => w.Thing.Raise(item, "button.pressed", ScriptValue.PlayerWithId(2)));
                var pack = rig.Load12("things", "lib = use('test.things', 1) a = lib.get('a') " +
                    "a.button.pressed:connect(function() task.wait(60) end) " +
                    "commands.register{ name = 'press', who = 'everyone', run = function() a.button:press() end } " +
                    "commands.register{ name = 'by', who = 'everyone', run = function() a.button:by() end }", UsesThings);
                var seen = new HashSet<WorkItem>();
                string New() => string.Join(" ", pack.Scopes.SelectMany(s => s.Sleepers).Where(s => seen.Add(s)).OrderBy(s => s.SleepSeq)
                    .Select(s => s.About.HasValue ? s.About.Value.ToString() : "nobody"));
                void Step(string wanted, Action change)
                {
                    change();
                    Play(rig, 0.3);
                    Check.Equal(wanted, New(), rig.LastErrors());
                }
                Step("2", () => w.Thing.Raise(item, "button.pressed", ScriptValue.Of(1), ScriptValue.PlayerWithId(2), ScriptValue.PlayerWithId(3)));
                Step("nobody", () => w.Thing.Raise(item, "button.pressed"));
                Step("3", () => Check.Equal("sent to things", Cmd(rig, 3, "press", true), "the command"));
                Step("2", () => Check.Equal("sent to things", Cmd(rig, 3, "by", true), "the command"));

                // Five errors in a row with one player stop the handler for that player only.
                var other = Second(w, "two", "lib = use('test.things', 1)");
                Keep(rig, other, "lib.button.pressed:connect(function(t, p) log.info('say', p.name) if p.name == 'P2' then error('x') end end)");
                int at = rig.Host.Logs.Count;
                for (int i = 0; i < 7; i++)
                {
                    w.Thing.Raise(item, "button.pressed", ScriptValue.PlayerWithId(2));
                    rig.Idle();
                }
                w.Thing.Raise(item, "button.pressed", ScriptValue.PlayerWithId(3));
                rig.Idle();
                Check.Equal("P2, P2, P2, P2, P2, P3", Said(rig, at, "two"), rig.LastErrors());
                return "";
            });

            Add(list, "TE16", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.button.pressed:connect(function() log.info('say pack') end)");
                var mode = Open(pack, "mode");
                In(rig, pack, mode, "a.button.pressed:once(function() log.info('say once') end) " +
                    "lib.button.pressed:connect(function() log.info('say mode') end)");
                int at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed");
                w.Thing.Raise(item, "button.pressed");
                rig.Idle();
                var said = Said(rig, at).Split(new[] { ", " }, StringSplitOptions.None);
                Check.Equal(1, said.Count(s => s == "once"), "once: " + Said(rig, at));
                Check.Equal(2, said.Count(s => s == "mode"), "mode: " + Said(rig, at));
                pack.EndScope(mode, "end", false);
                at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed");
                rig.Idle();
                Check.Equal("pack", Said(rig, at), "after the mode");

                // While the main chunk is still cut into slices.
                var sliced = rig.Start(Rig.Dir12("sliced", "use('test.things', 1).button.pressed:connect(function() log.info('say heard') end) " +
                    "local s = 0 for i = 1, 120000 do s = s + 1 end log.info('say chunk')", UsesThings));
                Check.That(sliced != null, "didn't start: " + rig.Last.Reason);
                rig.Frame();
                rig.Frame();
                Check.Equal(PackState.Loading, sliced.Info.State, "after two frames; " + rig.LastErrors());
                at = rig.Host.Logs.Count;
                w.Thing.Raise(item, "button.pressed");
                Play(rig, 2);
                Check.Equal("chunk, heard", Said(rig, at, "sliced"), rig.LastErrors());
                return "";
            });

            Add(list, "TE17", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                bool slow = false;
                w.Cart = w.Module.Thing<Item>("crate", i =>
                {
                    if (slow) rig.Clock.Advance(60);
                    return true;
                });
                w.Cart.Property("name", i => ScriptValue.Of(i.Label)).WhenGone();
                var item = w.Put("a", "A");
                w.Module.Function("get_crate", c => c.Return(ScriptValue.Of(w.Cart, item)));
                var pack = Holding(w);
                Check.That(rig.Eval(pack, "s = lib.get_crate()") != null, rig.LastErrors());
                slow = true;
                rig.Reports.Clear();
                Says(rig, pack, "s.is_valid and s.name", "A");
                slow = false;
                Check.Equal("slow crate.isValid", string.Join(" | ", rig.Reports.Select(r => r.What).Distinct()), "reported");
                Check.That(pack.Live && pack.PendingFault == null, "aborted: " + rig.LastErrors());
                return "";
            });
        }
    }
}
