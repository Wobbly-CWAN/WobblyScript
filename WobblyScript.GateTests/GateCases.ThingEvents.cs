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
                var bad = w.Module.Thing<Item>("Bad", i => true);
                Check.That(!bad.Registered, "registered");
                Once("", () => bad.Raise(item, "button.pressed"));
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
        }
    }
}
