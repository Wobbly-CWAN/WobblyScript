using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Linked changes, ScriptThing.SetByScript, and who is locked out after what a command did wrong.
    internal static partial class GateCases
    {
        /// <summary>A button, door, lamp or lever of <see cref="Links"/>: what it shows, what the map has, and what it moves.</summary>
        private sealed class Node
        {
            public string Id, Kind, Path;
            public bool On, Map;
            public readonly List<Node> Targets = new List<Node>();
            public int Sets, Resets;
        }

        /// <summary>
        /// A small map editor: a press changes each target of a button; doors have a reset, lamps none; the setter of anything
        /// with targets moves them too.
        /// </summary>
        private sealed class Links
        {
            public readonly Rig Rig = new Rig();
            public readonly ScriptModule Module;
            public ScriptThing<Node> Thing;
            private readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
            /// <summary>What a hand's changes save.</summary>
            public int Saved;
            /// <summary>What <c>SetByScript</c> answered, in order.</summary>
            public readonly List<bool> Answers = new List<bool>();
            /// <summary>A setter leaves out a target that already has the value.</summary>
            public bool OnlyChanges;
            /// <summary>Runs once, in a press, after the first target.</summary>
            public Action Between;
            /// <summary>Runs in a setter before it takes the value; true: that is all it does.</summary>
            public Func<Node, ScriptSet, bool> OnSet;

            public Links()
            {
                Module = Rig.Module("test.links");
                Thing = Module.Thing<Node>("thing", n => true);
                Thing.Print(n => "\"" + n.Id + "\"");
                var door = Module.Part<Node>("door");
                door.Property("is_open", n => ScriptValue.Of(n.On), Set, n =>
                {
                    n.Resets++;
                    n.On = n.Map;
                });
                var lamp = Module.Part<Node>("lamp");
                lamp.Property("is_on", n => ScriptValue.Of(n.On), Set);
                var lever = Module.Part<Node>("switch");
                lever.Property("is_on", n => ScriptValue.Of(n.On), Set);
                lever.Property("name", n => ScriptValue.Of(n.Id));
                var button = Module.Part<Node>("button");
                button.Method("press", (n, call) => Press(n));
                button.Method("fail", (n, call) =>
                {
                    Press(n);
                    throw new InvalidOperationException("broken");
                });
                Thing.Add(door, n => n.Kind == "door" ? n : null);
                Thing.Add(lamp, n => n.Kind == "lamp" ? n : null);
                Thing.Add(lever, n => n.Kind == "switch" ? n : null);
                Thing.Add(button, n => n.Kind == "button" ? n : null);
                Module.Function("get", c => c.Return(ScriptValue.Of(Thing, nodes[c.Args.Text(0)])));
                Module.Function("press", c => Press(nodes[c.Args.Text(0)]));
            }

            public Node Add(string id, string kind, params Node[] targets)
            {
                var path = kind == "door" ? "door.is_open" : kind == "lamp" ? "lamp.is_on" : "switch.is_on";
                var node = nodes[id] = new Node { Id = id, Kind = kind, Path = path };
                node.Targets.AddRange(targets);
                return node;
            }

            /// <summary>What a press does, by a script or by hand.</summary>
            public void Press(Node button)
            {
                foreach (var target in button.Targets)
                {
                    Move(target, !target.On);
                    var between = Between;
                    Between = null;
                    between?.Invoke();
                }
            }

            private void Move(Node node, bool on)
            {
                bool answered = Thing.SetByScript(node, node.Path, ScriptValue.Of(on));
                Answers.Add(answered);
                if (answered) return;
                node.On = node.Map = on;
                Saved++;
                Thing.Forget(node, node.Path);
            }

            private void Set(Node node, ScriptSet set)
            {
                node.Sets++;
                if (OnSet != null && OnSet(node, set) || !set.Flag(out var on)) return;
                node.On = on;
                foreach (var target in node.Targets)
                    if (!OnlyChanges || target.On != on) Move(target, on);
            }

            /// <summary>A 1.2 pack with a global for each name.</summary>
            public PackRuntime Pack(string id, params string[] names)
            {
                var pack = Rig.Load12(id, "", UsesLinks);
                Check.That(Rig.Eval(pack, "lib = use('test.links') " +
                    string.Join(" ", names.Select(n => n + " = lib.get('" + n + "')"))) != null, "setup " + id + ": " + Rig.LastErrors());
                return pack;
            }
        }

        private const string UsesLinks = ", \"uses\": { \"test.links\": 1 }";

        private static List<string> Warnings(Rig rig) => rig.Host.Logs.Where(l => l.StartsWith("Warning") && l.Contains("left out")
            || l.StartsWith("Warning") && l.Contains("locked")).ToList();

        // As In, for code that is warned: the warning names the line.
        private static void Warned(Rig rig, PackRuntime pack, Scope scope, string code)
        {
            rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, Fn = pack.Script.LoadString(code, null, "eval"), What = "eval" });
            rig.Idle();
            Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error")), "failed: " + code + " | " + rig.LastErrors());
        }

        private static void Linked12(List<GateCase> list)
        {
            Add(list, "LK1", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var lamp = m.Add("l", "lamp");
                lamp.On = lamp.Map = true;
                m.Add("b", "button", door, lamp);
                var pack = m.Pack("things", "b", "d", "l");
                var scope = Open(pack, "go");
                Keep(m.Rig, pack, "x = 0");
                In(m.Rig, pack, scope, "b.button:press() log.info('say', d.door.is_open, l.lamp.is_on)");
                Check.Equal("true false", Said(m.Rig), "read in the next line; " + m.Rig.LastErrors());
                Check.Equal("0 1 1", m.Saved + " " + door.Sets + " " + lamp.Sets, "saved and setters");
                pack.EndScope(scope, "end", false);
                Check.Equal("False True 1 0", door.On + " " + lamp.On + " " + door.Resets + " " + m.Saved, "after the end");
                return "";
            });

            Add(list, "LK2", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var button = m.Add("b", "button", door);
                m.Press(button);
                Check.Equal("False 0 1", m.Answers.Last() + " " + door.Sets + " " + m.Saved, "from C#");
                var pack = m.Pack("things", "b", "d");
                var scope = Open(pack, "go");
                foreach (var code in new[] { "b.button:press()", "assert(not pcall(function() b.button:fail() end))" })
                {
                    In(m.Rig, pack, scope, code);
                    int saved = m.Saved;
                    m.Press(button);
                    Check.Equal("False " + (saved + 1), m.Answers.Last() + " " + m.Saved, "after " + code);
                }
                return "";
            });

            Add(list, "LK3", () =>
            {
                foreach (bool bFirst in new[] { true, false })
                {
                    var m = new Links();
                    var door = m.Add("d", "door");
                    m.Add("b", "button", door);
                    var a = m.Pack("a", "b");
                    var b = m.Pack("b", "b");
                    var one = Open(a, "go");
                    var two = Open(b, "go");
                    In(m.Rig, a, one, "b.button:press()");
                    In(m.Rig, b, two, "b.button:press()");
                    Check.Equal(false, door.On, "b's is the newest");
                    if (bFirst) b.EndScope(two, "end", false);
                    else a.EndScope(one, "end", false);
                    Check.Equal(bFirst ? "True 0" : "False 0", door.On + " " + door.Resets, "after one, b first " + bFirst);
                    if (bFirst) a.EndScope(one, "end", false);
                    else b.EndScope(two, "end", false);
                    Check.Equal("False 1", door.On + " " + door.Resets, "after both, b first " + bFirst);
                }
                {
                    var m = new Links();
                    var door = m.Add("d", "door");
                    m.Add("b", "button", door);
                    var pack = m.Pack("things", "b");
                    var scope = Open(pack, "go");
                    var mode = Open(pack, "mode");
                    In(m.Rig, pack, scope, "b.button:press()");
                    In(m.Rig, pack, mode, "b.button:press()");
                    pack.EndScope(mode, "end", false);
                    Check.Equal(true, door.On, "the pack's once the mode ended");
                    In(m.Rig, pack, scope, "b.button:press()");
                    Check.Equal(false, door.On, "the same pack twice");
                    Check.That(m.Rig.S.Holds.Before(new HandleValue(m.Thing, door), ((IThingKind)m.Thing).Thing.Part("door").Part.Find("is_open"), out _),
                        "still held");
                    pack.EndScope(scope, "end", false);
                    Check.Equal("False 1 0", door.On + " " + door.Resets + " " + m.Saved, "after the pack");
                }
                return "";
            });

            Add(list, "LK4", () =>
            {
                foreach (bool again in new[] { false, true })
                {
                    var m = new Links();
                    var door = m.Add("d", "door");
                    var button = m.Add("b", "button", door);
                    var pack = m.Pack("things", "b");
                    var scope = Open(pack, "go");
                    In(m.Rig, pack, scope, "b.button:press()");
                    m.Press(button);
                    Check.Equal("False False 1", door.On + " " + door.Map + " " + m.Saved, "by hand");
                    if (again) In(m.Rig, pack, scope, "b.button:press()");
                    pack.EndScope(scope, "end", false);
                    Check.Equal("False " + (again ? 1 : 0), door.On + " " + door.Resets, "after the end, again " + again);
                }
                return "";
            });

            Add(list, "LK5", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var lever = m.Add("s", "switch", door);
                var pack = m.Pack("things", "s", "d");
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "s.switch.is_on = true assert(d.door.is_open)");
                pack.EndScope(scope, "end", false);
                Check.Equal("False False 2 1 1 0", lever.On + " " + door.On + " " + lever.Sets + " " + door.Sets + " " + door.Resets + " " +
                    m.Saved, "lever, door, their setters, the reset, saved; " + m.Rig.LastErrors());
                return "";
            });

            Add(list, "LK6", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var other = m.Add("o", "door");
                var button = m.Add("b", "button", door);
                m.Module.Function("on_end", c => c.OnEnd(() => m.Press(button)));
                var pack = m.Pack("things", "b", "d", "o");
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "lib.on_end()");
                pack.EndScope(scope, "end", false);
                Check.Equal("True 0 0 False", m.Answers.Last() + " " + m.Saved + " " + door.Sets + " " + door.On, "an undo that presses");

                // In on_stop it is a press like any other. What is no call has no caller, also when another pack's call ended the mode.
                PackRuntime mode = null;
                var asked = new List<bool>();
                m.Module.Property("seen", () =>
                {
                    asked.Add(m.Thing.SetByScript(other, "door.is_open", ScriptValue.Of(true)));
                    return ScriptValue.Of(1.0);
                });
                m.Module.Function("end_mode", c => mode.EndScope(m.Rig.S.ActiveMode.Scope, "end", true));
                mode = m.Rig.Load12("moded", "modes.register{ id = 'm', on_start = function() b = use('test.links').get('b') end, " +
                    "on_stop = function() b.button:press() log.info('say', use('test.links').seen) end }", UsesLinks);
                m.Rig.S.RequestMode("moded:m");
                m.Rig.Run(3);
                var caller = m.Pack("caller");
                In(m.Rig, caller, Open(caller, "go"), "lib.end_mode()");
                Check.Equal("1 1 False 0", door.Sets + " " + door.Resets + " " + door.On + " " + m.Saved, "on_stop; " + m.Rig.LastErrors());
                Check.Equal("False", string.Join(" ", asked), "a getter in on_stop");
                return "";
            });

            Add(list, "LK7", () =>
            {
                foreach (bool throws in new[] { false, true })
                {
                    var m = new Links();
                    var one = m.Add("1", "door");
                    var two = m.Add("2", "door");
                    var three = m.Add("3", "door");
                    m.Add("b", "button", one, two, three);
                    m.OnSet = (n, set) =>
                    {
                        if (n != two) return false;
                        if (throws) throw new InvalidOperationException("broken");
                        set.Error("locked");
                        return true;
                    };
                    var pack = m.Pack("things", "b");
                    var scope = Open(pack, "go");
                    Warned(m.Rig, pack, scope, "local x = 1\nb.button:press()\nx = 2\nlog.info('say', x)");
                    Check.Equal("2", Said(m.Rig), "press returns; " + m.Rig.LastErrors());
                    Check.Equal("True False True 0", one.On + " " + two.On + " " + three.On + " " + m.Saved, "the others");
                    var warnings = Warnings(m.Rig);
                    Check.Equal(throws ? "" : "Warning [things] eval:2: \"2\" locked", string.Join(" | ", warnings), "warnings");
                    Check.Equal(throws ? "door.is_open" : "", string.Join(" | ", m.Rig.Reports.Select(r => r.What)), "the mod's log");
                    pack.EndScope(scope, "end", false);
                    Check.Equal("False False False 1 0 1", one.On + " " + two.On + " " + three.On + " " + one.Resets + " " + two.Resets +
                        " " + three.Resets, "after the end");
                }
                return "";
            });

            Add(list, "LK8", () =>
            {
                var m = new Links();
                var one = m.Add("1", "door");
                var two = m.Add("2", "door");
                m.Add("b", "button", one, two);
                var pack = m.Pack("things", "b");
                m.Between = () => pack.Stop("the mod ended it", false);
                m.Rig.S.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = Open(pack, "go"), Fn = pack.Script.LoadString("b.button:press()", null, "eval"), What = "eval",
                });
                m.Rig.Idle();
                Check.Equal("False 1 1 False 0 0", one.On + " " + one.Sets + " " + one.Resets + " " + two.On + " " + two.Sets + " " + m.Saved,
                    "door 1 is back, door 2 never moved; " + m.Rig.LastErrors());
                Check.Equal("True True", string.Join(" ", m.Answers), "answers");
                Check.Equal(0, m.Rig.Reports.Count, "reports");
                return "";
            });

            Add(list, "LK9", () =>
            {
                PackRuntime Pressed(Links m)
                {
                    var pack = m.Pack("things", "b");
                    Warned(m.Rig, pack, Open(pack, "go"), "local x = 1\nb.button:press()\nx = 2");
                    Check.Equal(0, m.Rig.Reports.Count, "reports");
                    return pack;
                }

                var circle = new Links();
                var door = circle.Add("d", "door");
                var lamp = circle.Add("l", "lamp");
                var lever = circle.Add("s", "switch", door);
                door.Targets.Add(lamp);
                lamp.Targets.Add(lever);
                circle.Add("b", "button", door);
                Pressed(circle);
                Check.Equal("1 1 1", door.Sets + " " + lamp.Sets + " " + lever.Sets, "circle: setters");
                Check.Equal("Warning [things] eval:2: \"d\" door.is_open: left out, this change set itself off in a circle",
                    string.Join(" | ", Warnings(circle.Rig)), "circle");

                var chain = new Links();
                var nodes = Enumerable.Range(0, 40).Select(i => chain.Add("n" + i, "door")).ToList();
                for (int i = 0; i + 1 < nodes.Count; i++) nodes[i].Targets.Add(nodes[i + 1]);
                chain.Add("b", "button", nodes[0]);
                Pressed(chain);
                Check.Equal(32, nodes.Sum(n => n.Sets), "chain: setters");
                Check.Equal("Warning [things] eval:2: \"n32\" door.is_open: left out, more than 32 changes set each other off",
                    string.Join(" | ", Warnings(chain.Rig)), "chain");

                // Each moves the next one twice: 2^20 changes in all.
                var tree = new Links();
                nodes = Enumerable.Range(0, 20).Select(i => tree.Add("n" + i, "door")).ToList();
                for (int i = 0; i + 1 < nodes.Count; i++) nodes[i].Targets.AddRange(new[] { nodes[i + 1], nodes[i + 1] });
                tree.Add("b", "button", nodes[0]);
                Pressed(tree);
                Check.Equal(Limits.MaxLinkedSets, nodes.Sum(n => n.Sets), "tree: setters");
                Check.Equal("Warning [things] eval:2: door.is_open: left out, one call changed more than 4096 things",
                    string.Join(" | ", Warnings(tree.Rig)), "tree");
                // The next call counts anew.
                var pack = tree.Rig.S.Packs.Single(p => p.Info.Id == "things");
                Warned(tree.Rig, pack, Open(pack, "again"), "b.button:press()");
                Check.Equal(2 * Limits.MaxLinkedSets, nodes.Sum(n => n.Sets), "again: setters");
                return "";
            });

            Add(list, "LK10", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var first = m.Add("b", "button", door);
                var second = m.Add("c", "button", door);
                m.Module.Function("both", c =>
                {
                    m.Press(first);
                    m.Press(second);
                });
                var pack = m.Pack("things");
                In(m.Rig, pack, Open(pack, "go"), "lib.both()");
                Check.Equal("2 False", door.Sets + " " + door.On, "changed twice");
                Check.Equal(0, Warnings(m.Rig).Count, "warnings");
                return "";
            });

            Add(list, "LK11", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var on = ScriptValue.Of(true);
                string Reports()
                {
                    var all = string.Join(" | ", m.Rig.Reports.Select(r => r.What + ": " + r.Error.Message));
                    m.Rig.Reports.Clear();
                    return all;
                }
                Check.Equal(false, m.Thing.SetByScript(door, "door.wide", on), "unknown path");
                Check.Equal("test.links.thing SetByScript: thing has no property 'door.wide'", Reports(), "unknown path");
                Check.Equal(false, m.Thing.SetByScript(door, "switch.name", on), "read-only");
                Check.Equal("test.links.thing SetByScript: switch.name can't be set by scripts", Reports(), "read-only");
                Check.Equal(false, m.Thing.SetByScript(null, "door.is_open", on), "null item, no script");
                bool answer = true;
                var thread = new Thread(() => answer = m.Thing.SetByScript(door, "door.is_open", on));
                thread.Start();
                thread.Join();
                Check.Equal(false, answer, "another thread");
                Check.That(Reports().Contains("only the game's main thread may use it"), "another thread not reported");

                m.Module.Function("bad", c =>
                {
                    m.Answers.Add(m.Thing.SetByScript(door, "door.wide", on));
                    m.Answers.Add(m.Thing.SetByScript(null, "door.is_open", on));
                });
                var pack = m.Pack("things");
                In(m.Rig, pack, Open(pack, "go"), "lib.bad()");
                Check.Equal("True True", string.Join(" ", m.Answers), "during a call");
                Check.Equal("test.links.thing SetByScript: thing has no property 'door.wide' | " +
                    "test.links.thing SetByScript: no item was given", Reports(), "during a call");

                var offline = ScriptModules.Offline("test.things", 1, null);
                var thing = offline.Thing<Item>("thing", i => true);
                Check.Equal(false, thing.SetByScript(new Item(), "door.is_open", on), "offline");
                Check.Equal("test.things.thing SetByScript: thing has no property 'door.is_open'",
                    string.Join(" | ", offline.Problems), "offline");
                return "";
            });

            Add(list, "LK12", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                m.Module.Function("link", c => m.Thing.SetByScript(door, "door.is_open",
                    c.Args.Count == 0 ? ScriptValue.Nil : ScriptValue.Of(c.Args.Bool(0))));
                var a = m.Pack("a");
                var b = m.Pack("b");
                var one = Open(a, "go");
                var two = Open(b, "go");
                In(m.Rig, a, one, "lib.link(true)");
                In(m.Rig, b, two, "lib.link(false)");
                In(m.Rig, a, one, "lib.link()");
                Check.Equal("False 2 0", door.On + " " + door.Sets + " " + door.Resets, "b's stays; " + m.Rig.LastErrors());
                Check.Equal(0, Warnings(m.Rig).Count, "warnings");
                b.EndScope(two, "end", false);
                Check.Equal("False 1", door.On + " " + door.Resets, "nothing of a's left");
                return "";
            });

            Add(list, "LK13", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                m.Add("b", "button", door);
                m.OnSet = (n, set) =>
                {
                    m.Thing.Gone(n, "burnt");
                    return false;
                };
                var pack = m.Pack("things", "b");
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "b.button:press()");
                Check.That(!m.Rig.S.Holds.Before(new HandleValue(m.Thing, door), ((IThingKind)m.Thing).Thing.Part("door").Part.Find("is_open"), out _),
                    "held");
                pack.EndScope(scope, "end", false);
                Check.Equal("1 0", door.Sets + " " + door.Resets, "setters and resets");
                return "";
            });

            Add(list, "LK14", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                m.Add("b", "button", door);
                var forPlayer = new List<bool>();
                m.OnSet = (n, set) =>
                {
                    forPlayer.Add(set.ForPlayer);
                    return false;
                };
                m.Rig.Host.AddPlayer(2, "Bob", false);
                Started12(m.Rig, "things", "commands.register{ id = 'go', who = 'everyone', run = function() " +
                    "use('test.links').get('b').button:press() end }", UsesLinks);
                Check.Equal("sent to things", Cmd(m.Rig, 2, "go", true), "cmd");
                m.Rig.Host.RemovePlayer(2);
                m.Rig.Diff.Poll(m.Rig.S, m.Rig.Host);
                m.Rig.Idle();
                Check.Equal("True 0 True", string.Join(" ", forPlayer) + " " + door.Resets + " " + door.On, "for the player, still held; " +
                    m.Rig.LastErrors());
                return "";
            });

            Add(list, "LK15", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                m.Add("b", "button", door);
                var pack = m.Rig.Start(Rig.Dir12("things", "", UsesLinks, "1.1"));
                Check.That(pack != null && pack.Old, "an old pack: " + m.Rig.Last.Reason);
                m.Rig.Idle();
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "use('test.links', 1).press('b')");
                Check.Equal("True 0", door.On + " " + m.Saved, "held; " + m.Rig.LastErrors());
                pack.EndScope(scope, "end", false);
                Check.Equal("False 1", door.On + " " + door.Resets, "put back");
                return "";
            });

            Add(list, "LO1", () =>
            {
                (Rig, PackRuntime) Commands(string runtime, string body)
                {
                    var rig = new Rig();
                    rig.Host.AddPlayer(2, "Bob", false);
                    rig.Module("t.slow").Function("go", c => rig.Clock.Advance(60));
                    var pack = rig.Start(Rig.Dir12("case", Recurse + "commands.register{ " + (runtime == "1.2" ? "id" : "name") + " = 'x', who = 'everyone', run = function() " +
                        body + " end }", Uses(("t.slow", 1)), runtime));
                    Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                    rig.Idle();
                    return (rig, pack);
                }

                void Sends(string runtime, string body, int times, bool shutOut)
                {
                    var (rig, pack) = Commands(runtime, body);
                    for (int i = 0; i < times; i++)
                    {
                        Check.Equal("sent to case", Cmd(rig, 2, "x", true), body + " " + i + "; " + rig.LastErrors());
                        Play(rig, 1);
                    }
                    Check.Equal(shutOut, pack.ShutOut(2, rig.Host.RealTime), runtime + " " + body + ": shut out; " + rig.LastErrors());
                    Check.Equal(PackState.Running, pack.Info.State, body + ": " + rig.LastErrors());
                }

                Sends("1.2", "error('x')", 10, false);
                Sends("1.2", "while true do end", 3, true);
                Sends("1.2", "local t = {} for i = 1, 100 do t[i] = string.rep('x', 4000000) end", 3, true);
                Sends("1.2", "f(200000)", 3, true);
                Sends("1.2", "use('t.slow').go()", 10, true);
                Sends("1.1", "error('x')", 3, true);
                // What a command starts carries the joined player along; a repeating timer doesn't.
                Sends("1.2", "task.spawn(function() f(200000) end)", 3, true);
                Sends("1.2", "task.delay(0, function() f(200000) end)", 3, true);
                Sends("1.2", "task.delay(0, function() while true do end end)", 3, true);
                var (every, repeating) = Commands("1.2", "task.every(0, function() while true do end end)");
                Check.Equal("sent to case", Cmd(every, 2, "x", true), "every; " + every.LastErrors());
                Play(every, 5);
                Check.That(repeating.Info.State == PackState.Faulted && repeating.Info.Reason.StartsWith("3 aborts in 60 s"),
                    repeating.Info.State + ": " + repeating.Info.Reason);
                return "";
            });
        }
    }
}
