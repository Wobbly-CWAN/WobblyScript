using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The things and parts a mod declares for scripts.
    internal static partial class GateCases
    {
        private sealed class Lamp
        {
            public ScriptColor Color = new ScriptColor(255, 0, 0);
            public double Brightness = 1;
        }

        private sealed class Gate
        {
            public bool Open;
        }

        private sealed class Switch
        {
            public bool On;
        }

        private sealed class Button { }

        private sealed class Touchy : Item
        {
            public override bool Equals(object obj) => throw new InvalidOperationException("no");
            public override int GetHashCode() => 7;
        }

        private class Item
        {
            public string Label;
            public bool Alive = true;
            public Lamp Lamp;
            public Gate Gate;
            public Switch Switch;
            public Button Button;
            public double X = 1, Y = 2, Z = 3;
        }

        /// <summary>A mod with a sort of thing that has every part, and a cart that has a light only.</summary>
        private sealed class ThingWorld
        {
            public readonly Rig Rig = new Rig();
            public readonly ScriptModule Module;
            public ScriptThing<Item> Thing, Cart;
            public ScriptPart<Lamp> Light;
            public ScriptPart<Gate> Door;
            public ScriptPart<Switch> Switch;
            public ScriptPart<Button> Button;
            /// <summary>What <c>get</c> hands out, by name.</summary>
            public readonly Dictionary<string, Item> Items = new Dictionary<string, Item>(StringComparer.Ordinal);
            /// <summary>Every call of a method.</summary>
            public readonly List<string> Calls = new List<string>();

            public ThingWorld(string grant = null)
            {
                Module = Rig.Module("test.things", grant: grant);
            }

            /// <summary>An item with every part, under <paramref name="key"/> for <c>get</c> and <c>cart</c>.</summary>
            public Item Put(string key, string label) => Items[key] = new Item
            {
                Label = label, Lamp = new Lamp(), Gate = new Gate(), Switch = new Switch(), Button = new Button(),
            };

            /// <summary>The usual declarations.</summary>
            public ThingWorld Declare()
            {
                Thing = Module.Thing<Item>("thing", i => i.Alive);
                Cart = Module.Thing<Item>("cart", i => i.Alive);
                Light = Module.Part<Lamp>("light");
                Switch = Module.Part<Switch>("switch");
                Door = Module.Part<Gate>("door");
                Button = Module.Part<Button>("button");

                Thing.Print(i => "\"" + i.Label + "\"");
                Thing.Position(i => new ScriptPosition(i.X, i.Y, i.Z, 90));
                Thing.Property("name", i => ScriptValue.Of(i.Label)).WhenGone();
                Thing.Property("size", i => ScriptValue.Of(2.0));

                Light.Property("color", l => ScriptValue.Of(l.Color), (l, set) => { });
                Light.Property("brightness", l => ScriptValue.Of(l.Brightness));
                Light.Method("fade", (l, call) =>
                {
                    Calls.Add("fade");
                    call.Return(ScriptValue.Of(true));
                });
                Switch.Property("is_on", s => ScriptValue.Of(s.On), (s, set) => { });
                Switch.Method("toggle", (s, call) => s.On = !s.On);
                Door.Property("is_open", d => ScriptValue.Of(d.Open)).Hint("use gate.door:open()");
                Door.Method("open", (d, call) =>
                {
                    Calls.Add("open");
                    d.Open = true;
                });
                Door.Event("opened");
                Button.Event("pressed");

                Thing.Add(Light, i => i.Lamp);
                Thing.Add(Door, i => i.Gate);
                Thing.Add(Switch, i => i.Switch);
                Thing.Add(Button, i => i.Button);
                Cart.Add(Light, i => i.Lamp);

                Module.Function("get", c => c.Return(ScriptValue.Of(Thing, Items[c.Args.Text(0)])));
                Module.Function("get_cart", c => c.Return(ScriptValue.Of(Cart, Items[c.Args.Text(0)])));
                return this;
            }
        }

        private const string UsesThings = ", \"uses\": { \"test.things\": 1 }";

        // A 1.2 pack of the declared world: lib is the module, and each name a global holding that item.
        private static PackRuntime Holding(ThingWorld w, params string[] items)
        {
            var pack = w.Rig.Load12("things", "", UsesThings);
            Check.That(w.Rig.Eval(pack, "lib = use('test.things', 1) " +
                string.Join(" ", items.Select(i => i + " = lib.get('" + i + "')"))) != null, "setup: " + w.Rig.LastErrors());
            return pack;
        }

        // A chair with a switch only, and an item with every part.
        private static (ThingWorld, PackRuntime, Item, Item) ChairAndLamp()
        {
            var w = new ThingWorld().Declare();
            var chair = w.Put("chair", "Chair 1");
            chair.Lamp = null;
            chair.Gate = null;
            chair.Button = null;
            var lamp = w.Put("lamp", "Stage lamp");
            return (w, Holding(w, "chair", "lamp"), chair, lamp);
        }

        private static string Value(Rig rig, PackRuntime pack, string code)
        {
            var result = rig.Eval(pack, code);
            Check.That(result != null, code + ": " + rig.LastErrors());
            return result.ToPrintString();
        }

        private static void ThingCases(List<GateCase> list)
        {
            Add(list, "MN1", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                const string text = "\"Chair 1\" has no light. It has: switch";
                int line = 1;
                foreach (var code in new[] { "local x = chair.light.color", "chair.light.color = 1", "chair.light:fade()" })
                {
                    Refuses(rig, pack, code, text);
                    Says(rig, pack, "local ok, e = pcall(function()\n\n" + code + "\nend) return tostring(e)", "eval:3: " + text, code);
                    rig.Host.Logs.Clear();
                    // A line of its own each: the same error twice is logged once.
                    line++;
                    Check.That(rig.Eval(pack, "log.info('here')" + new string('\n', line - 1) + code) == null, code + " ran on");
                    Check.That(rig.Host.Logged("[things] here"), "didn't get there: " + rig.LastErrors());
                    Check.That(rig.Host.Logs.Any(l => l.Contains("eval:" + line + ": " + text)),
                        "not logged: " + string.Join(" | ", rig.Host.Logs));
                }
                // Only the very nil that was handed out gets the sentence.
                Refuses(rig, pack, "local a = chair.light local t = {} local x = t.b.color", "attempt to index a nil value (reading 'color')" +
                    " The last part that wasn't there: light on \"Chair 1\".");
                Says(rig, pack, "if chair.light then return 'there' end return 'not there'", "not there", "if");
                Says(rig, pack, "return tostring(chair.light == nil) .. ' ' .. type(chair.light) .. ' ' .. tostring(chair.light or 5)",
                    "true nil 5", "a missing part");
                chair.Switch = null;
                Refuses(rig, pack, "local x = chair.light.color", "\"Chair 1\" has no light. It has no parts");
                Check.Equal(0, w.Calls.Count, "methods run");
                return "";
            });

            Add(list, "MN2", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                const string nil = "attempt to index a nil value";
                const string last = " The last part that wasn't there: light on \"Chair 1\".";
                Refuses(rig, pack, "local l = chair.light local x = l.color", nil + " (reading 'color')" + last);
                Refuses(rig, pack, "local l = chair.light l.color = 1", nil + " (setting 'color')" + last);
                Refuses(rig, pack, "local l = chair.light local x = l.nonsense", nil + " (reading 'nonsense')");
                Refuses(rig, pack, "local x = nosuch.x", nil + " (reading 'x')");
                Refuses(rig, pack, "local x = nosuch[1]", nil);
                Says(rig, pack, "return getmetatable(nil)", "false", "metatable");
                var other = w.Put("other", "Chair 2");
                other.Gate = null;
                Check.That(rig.Eval(pack, "other = lib.get('other') f = function() end f(chair.light, other.door)") != null, rig.LastErrors());
                Refuses(rig, pack, "f(chair.light, other.door) other.door:open()", "\"Chair 2\" has no door. It has: light, switch, button");
                Refuses(rig, pack, "f(chair.light, other.door) local l = chair.light local d = other.door local x = d.is_open",
                    nil + " (reading 'is_open') The last part that wasn't there: door on \"Chair 2\".");
                return "";
            });

            Add(list, "TH1", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "Main gate");
                item.Gate.Open = true;
                item.Switch.On = true;
                var pack = Holding(w, "a");
                Check.That(rig.Eval(pack, "c = lib.get_cart('a')") != null, rig.LastErrors());
                Says(rig, pack, "return a.name .. ' ' .. a.size", "Main gate 2", "the thing's own");
                Says(rig, pack, "return tostring(a.light.color) .. ' ' .. a.light.brightness .. ' ' .. tostring(a.switch.is_on) .. ' ' .. " +
                    "tostring(a.door.is_open)", "#ff0000 1 true true", "each part's own");
                Says(rig, pack, "return a.position.x .. ' ' .. a.position.y .. ' ' .. a.position.z .. ' ' .. a.position.yaw",
                    "1 2 3 90", "position");
                Refuses(rig, pack, "local x = a.door.is_on", "door has no is_on, switch has: .switch.is_on");
                Says(rig, pack, "return tostring(c.light.color) .. ' ' .. tostring(c.door) .. ' ' .. tostring(c.switch)",
                    "#ff0000 nil nil", "a cart");
                Refuses(rig, pack, "local x = c.dor", "cart has no member 'dor'");
                Says(rig, pack, "a.door:open() return a.light:fade()", "true", "methods");
                Check.Equal("open,fade", string.Join(",", w.Calls), "calls");
                Check.That(w.Thing.Has(item, "door") && !w.Cart.Has(item, "door") && !w.Thing.Has(item, "nope"), "Has");
                return "";
            });

            Add(list, "TH2", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var item = w.Put("a", "Main gate");
                var pack = Holding(w, "a");
                // Used once before it goes: a part that kept the object it had then would answer from it.
                Says(rig, pack, "door = a.door return tostring(door.is_open)", "false", "with the door");
                var gate = item.Gate;
                item.Gate = null;
                Says(rig, pack, "return tostring(a.door) .. ' ' .. tostring(door.is_valid) .. ' ' .. tostring(door.thing == a) .. ' ' .. " +
                    "tostring(a.is_valid)", "nil false true true", "without the door");
                Refuses(rig, pack, "local x = door.is_open", "\"Main gate\" has no door any more");
                Refuses(rig, pack, "door:open()", "\"Main gate\" has no door any more");
                Check.Equal(0, w.Calls.Count, "opened");
                item.Gate = new Gate { Open = true };
                Says(rig, pack, "return tostring(a.door ~= nil) .. ' ' .. tostring(door.is_valid) .. ' ' .. tostring(door.is_open)",
                    "true true true", "back, and another object");
                Check.That(!gate.Open, "the old object was touched");
                return "";
            });

            Add(list, "TH4", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                Refuses(rig, pack, "lamp:open()", "\"Stage lamp\" has no open(), its door has: .door:open()");
                Refuses(rig, pack, "local x = lamp.is_open", "\"Stage lamp\" has no is_open, its door has: .door.is_open");
                Refuses(rig, pack, "local x = lamp.opened", "\"Stage lamp\" has no opened, its door has: .door.opened");
                Refuses(rig, pack, "local x = chair.color", "\"Chair 1\" has no light. It has: switch");
                Refuses(rig, pack, "chair.color = 1", "\"Chair 1\" has no light. It has: switch");
                Refuses(rig, pack, "local x = lamp.light.is_on", "light has no is_on, switch has: .switch.is_on");
                Refuses(rig, pack, "lamp.light:toggle()", "light has no toggle(), switch has: .switch:toggle()");
                Refuses(rig, pack, "local x = lamp.light.position", "light has no position, its thing has: .thing.position");
                Refuses(rig, pack, "local x = lamp.light.name", "light has no name, its thing has: .thing.name");
                Refuses(rig, pack, "local x = lamp.door.isOpen", "door has no member 'isOpen', did you mean 'is_open'?");
                Refuses(rig, pack, "local x = lamp.nmae", "thing has no member 'nmae', did you mean 'name'?");
                Refuses(rig, pack, "local x = lamp.door.zzzzzzzz", "door has no member 'zzzzzzzz'");
                Refuses(rig, pack, "local x = lamp.zzzzzzzz", "thing has no member 'zzzzzzzz'");
                Refuses(rig, pack, "local x = lamp[1]", "thing has no member '1'");
                Refuses(rig, pack, "lamp.zzzzzzzz = 1", "thing has no member 'zzzzzzzz'");
                Refuses(rig, pack, "lamp.door.zzzzzzzz = 1", "door has no member 'zzzzzzzz'");
                Refuses(rig, pack, "lamp.light = 1", "light is a part and can't be set; set something on it");
                Refuses(rig, pack, "chair.light = nil", "light is a part and can't be set; set something on it");
                Refuses(rig, pack, "lamp.name = 'x'", "thing.name can't be set");
                Refuses(rig, pack, "lamp.door.is_open = true", "door.is_open can't be set, use gate.door:open()");
                Refuses(rig, pack, "lamp.door.open = 1", "door.open can't be set");
                Refuses(rig, pack, "lamp.light.color = 1", "light.color can't be set yet");
                Refuses(rig, pack, "local x = lamp.button.pressed", "button.pressed can't be used yet");
                Refuses(rig, pack, "local x = lamp.door.opened", "door.opened can't be used yet");
                Refuses(rig, pack, "local x = lamp.gone", "thing.gone can't be used yet");
                Check.Equal(0, w.Calls.Count, "methods run");
                return "";
            });

            Add(list, "TH5", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                Refuses(rig, pack, "lamp.door.open()", "call it with ':' like .door:open()");
                Refuses(rig, pack, "lamp.door.open(lamp)", "call it with ':' like .door:open()");
                Refuses(rig, pack, "lamp.door.open(chair.switch)", "call it with ':' like .door:open()");
                Check.Equal(0, w.Calls.Count, "ran without ':'");
                Says(rig, pack, "local open = lamp.door.open open(lamp.door) return 'ran'", "ran", "the part given by hand");
                Check.Equal(1, w.Calls.Count, "runs");
                return "";
            });

            Add(list, "TH6", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                var stage = w.Put("stage", "Stage 3");
                Check.That(rig.Eval(pack, "s = lib.get('stage') light = s.light fade = light.fade unread = lib.get('stage')") != null,
                    rig.LastErrors());
                stage.Alive = false;
                stage.Label = "Stage 3b";
                const string gone = "\"Stage 3\" is gone";
                Says(rig, pack, "return s.name .. ' ' .. tostring(s.is_valid) .. ' ' .. tostring(s.position) .. ' ' .. tostring(light.is_valid) " +
                    ".. ' ' .. tostring(light.thing == s)", "Stage 3b false nil false true", "what still answers");
                Refuses(rig, pack, "local x = s.size", gone);
                Refuses(rig, pack, "local x = s.light", gone);
                Refuses(rig, pack, "local x = s.nothing", gone);
                Refuses(rig, pack, "local x = light.color", gone);
                Refuses(rig, pack, "light:fade()", gone);
                Refuses(rig, pack, "fade(light)", gone);
                Refuses(rig, pack, "s.size = 1", gone);
                Refuses(rig, pack, "light.color = 1", gone);
                Says(rig, pack, "return tostring(light)", "light of \"Stage 3\"", "print of a part");
                Refuses(rig, pack, "local x = unread.size", "thing is gone");
                Check.Equal(0, w.Calls.Count, "methods run");
                return "";
            });

            Add(list, "TH7", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var a = w.Put("a", "Main gate");
                var b = w.Put("b", "Main gate");
                var odd = new Touchy { Label = "Odd", Lamp = new Lamp() };
                w.Items["odd"] = odd;
                var pack = Holding(w, "a", "b");
                const string two = "local x, y = lib.get('a'), lib.get('a') ";
                Says(rig, pack, two + "return tostring(x == y) .. ' ' .. tostring(x ~= y) .. ' ' .. tostring(x == b) .. ' ' .. tostring(x ~= b)",
                    "true false false true", "things");
                Says(rig, pack, two + "local t = {} t[x] = 'kept' return tostring(t[y]) .. ' ' .. tostring(t[b])", "kept nil", "thing keys");
                Says(rig, pack, "local p, q = a.light, a.light return tostring(p == q) .. ' ' .. tostring(a.light == b.light) .. ' ' .. " +
                    "tostring(a.light == a.door) .. ' ' .. tostring(a.light == a) .. ' ' .. tostring(a == a.light)",
                    "true false false false false", "parts");
                Says(rig, pack, "local t = {} t[a.light] = 1 t[a.door] = 2 return tostring(t[lib.get('a').light]) .. ' ' .. " +
                    "tostring(t[a.door]) .. ' ' .. tostring(t[b.light]) .. ' ' .. tostring(t[a])", "1 2 nil nil", "part keys");
                Says(rig, pack, "local p, q = lib.get('odd'), lib.get('odd') return tostring(p == p) .. ' ' .. tostring(p == q) .. ' ' .. " +
                    "tostring(p == a) .. ' ' .. tostring(p.light == p.light)", "true true false true", "an Equals that throws, one object");
                w.Items["odd2"] = new Touchy { Label = "Odd 2" };
                Says(rig, pack, "return tostring(lib.get('odd') == lib.get('odd2'))", "false", "an Equals that throws, two objects");
                Says(rig, pack, "return tostring(a) .. ' ' .. tostring(a.light)", "\"Main gate\" light of \"Main gate\"", "print");
                a.Label = new string('x', 300);
                Says(rig, pack, "return #tostring(a)", "100", "a long print");
                Check.That(rig.Eval(pack, "c = lib.get_cart('a')") != null, rig.LastErrors());
                var number = "cart#" + a.GetHashCode();
                Says(rig, pack, "return tostring(c) .. ' ' .. tostring(c.light)", number + " light of " + number, "print without Print");
                return "";
            });

            Add(list, "TH8", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var items = Enumerable.Range(0, 3000).Select(i => w.Put("i" + i, "Item " + i)).ToArray();
                w.Module.Function("nth", c => c.Return(ScriptValue.Of(w.Thing, items[(int)c.Args.Number(0)])));
                var plain = rig.Kind<Item>("vehicle", i => true);
                w.Module.Function("plain", c => c.Return(ScriptValue.Of(plain, items[(int)c.Args.Number(0)])));
                var pack = Holding(w);
                const string round = "for i = 0, 2999 do local _ = lib.nth(i).light.brightness end return 'done'";
                Says(rig, pack, round, "done", "first round");
                long before = GC.GetTotalMemory(true);
                for (int i = 0; i < 19; i++) Says(rig, pack, round, "done", "round " + i);
                long grown = GC.GetTotalMemory(true) - before;
                Check.That(grown < 4_000_000, "the heap grew by " + grown);
                Refuses(rig, pack, "local t = {} for i = 0, 1024 do t[i] = lib.plain(i) end", "too many handles (max 1024)");
                return "grew " + grown;
            });

            Add(list, "TH9", () =>
            {
                var w = new ThingWorld("test.things");
                var rig = w.Rig;
                rig.Approved.Add("things/test.things");
                var m = w.Module;
                string broken = null;
                bool slow = false;
                void Run(string what)
                {
                    if (broken != what) return;
                    if (!slow) throw new InvalidOperationException("the mod's own " + what);
                    rig.Clock.Advance(200);
                }
                w.Thing = m.Thing<Item>("thing", i => i.Alive);
                w.Light = m.Part<Lamp>("light");
                w.Thing.Print(i => { Run("print"); return "\"" + i.Label + "\""; });
                w.Thing.Position(i => { Run("position"); return new ScriptPosition(1, 2, 3); });
                w.Thing.Property("name", i => { Run("name"); return ScriptValue.Of(i.Label); });
                w.Thing.Add(w.Light, i => { Run("add"); return i.Lamp; });
                w.Light.Property("brightness", l => { Run("brightness"); return ScriptValue.Of(l.Brightness); });
                w.Light.Method("fade", (l, call) => { Run("fade"); call.Return(ScriptValue.Of(true)); });
                m.Function("get", c => c.Return(ScriptValue.Of(w.Thing, w.Items[c.Args.Text(0)])));
                w.Put("a", "Lamp");
                var pack = rig.Load12("things", "", UsesThings + Asks("test.things"));
                Check.That(rig.Eval(pack, "lib = use('test.things', 1) a = lib.get('a') light = a.light") != null, rig.LastErrors());

                // What the script runs, the text it fails with (null: it goes on), and the name the mod is told.
                var rows = new[]
                {
                    ("name", "return a.name", "thing.name failed (see log)", "thing.name"),
                    ("position", "return a.position", "thing.position failed (see log)", "thing.position"),
                    ("brightness", "return light.brightness", "light.brightness failed (see log)", "light.brightness"),
                    ("fade", "return light:fade()", "light.fade failed (see log)", "light.fade"),
                    ("add", "return tostring(a.light)", null, "thing.light"),
                    ("print", "return tostring(lib.get('a'))", null, "thing.print"),
                };
                foreach (var (what, code, text, told) in rows)
                {
                    broken = what;
                    slow = false;
                    rig.Reports.Clear();
                    if (text == null) Says(rig, pack, code, what == "add" ? "nil" : "thing", what + " throws");
                    else Refuses(rig, pack, code, text);
                    Check.That(rig.Reports.Any(r => r.What == told && r.Error.Message == "the mod's own " + what),
                        what + " not reported: " + string.Join(", ", rig.Reports.Select(r => r.What)));
                }
                slow = true;
                foreach (var (what, code, text, told) in rows)
                {
                    broken = what;
                    rig.Reports.Clear();
                    Check.That(rig.Eval(pack, code) != null, what + " slow: " + rig.LastErrors());
                    Check.That(rig.Reports.Any(r => r.What == "slow " + told),
                        what + " slow, not reported: " + string.Join(", ", rig.Reports.Select(r => r.What)));
                }
                broken = null;
                rig.NextCallWorks(pack);

                rig.Approved.Clear();
                Refuses(rig, pack, "local x = a.name", "thing.name: the host took back the permission");
                Refuses(rig, pack, "local x = a.light", "thing.light: the host took back the permission");
                Refuses(rig, pack, "local x = a.position", "thing.position: the host took back the permission");
                Refuses(rig, pack, "local x = light.brightness", "light.brightness: the host took back the permission");
                return "";
            });

            Add(list, "TH10", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                var rig = w.Rig;
                var thing = rig.Eval(pack, "local x = lamp.name return lamp").UserData.Object;
                pack.Guard.Arm(1000, 10_000, long.MaxValue, long.MaxValue);
                var part = ThingDescriptor.Instance.Index(pack.Script, thing, DynValue.NewString("light"), false);
                long first = pack.Guard.Used;
                PartDescriptor.Instance.Index(pack.Script, part.UserData.Object, DynValue.NewString("color"), false);
                long both = pack.Guard.Used;
                pack.Guard.Disarm();
                // The thing and the mod's function for the part; then the part, that function again and the getter.
                Check.Equal(2L, first, "charges for the part");
                Check.Equal(5L, both, "charges for one round");

                rig.Host.Logs.Clear();
                Check.That(rig.Eval(pack, "log.info('here') while true do local _ = lamp.light.color end") == null, "the loop ended");
                Check.That(rig.Host.Logged("[things] here"), "didn't get there: " + rig.LastErrors());
                rig.Expect("eval aborted");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "TH11", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                int finished = 0;
                w.Door.Method("echo", (d, call) => call.Return(ScriptValue.Of(call.Args.Number(0)), ScriptValue.Of(call.Args.Count)));
                w.Door.Method("move", (d, call) =>
                {
                    call.Args.Position(0);
                    finished++;
                });
                w.Door.Method("push", (d, call) =>
                {
                    try { call.Args.Position(0); }
                    catch (Exception) { }
                    call.Return(ScriptValue.Of(true));
                });
                w.Put("a", "Main gate");
                var pack = Holding(w, "a");
                Says(rig, pack, "local n, count = a.door:echo(7) return n .. ' ' .. count", "7 1", "the first value in the brackets");
                Refuses(rig, pack, "a.door:echo('x')", "bad argument #1 to 'echo' (number expected)");
                foreach (var method in new[] { "move", "push" })
                {
                    rig.Host.Logs.Clear();
                    Says(rig, pack, "local r = '' for i = 1, 2 do local ok, why = a.door:" + method + "(nil) r = r .. tostring(ok) .. ' ' .. " +
                        "why .. ';' end return r", "nil no position;nil no position;", method);
                    Check.Equal(1, rig.Host.LogCount("door." + method + ": no position"), "log lines of " + method);
                }
                Check.Equal(0, finished, "bodies finished");
                return "";
            });

            Add(list, "TH12", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                var chair = w.Put("chair", "Chair 1");
                chair.Lamp = null;
                w.Put("lamp", "Stage lamp");
                int taken = 0;
                w.Module.Function("find", c => c.Return(ScriptValue.Of(c.Args.OptPart(1, w.Thing) ?? "left out")));
                w.Module.Function("has", c => c.Return(ScriptValue.Of(w.Thing.Has(c.Args.Handle(w.Thing, 0), c.Args.Text(1)))));
                w.Module.Function("take", c =>
                {
                    c.Args.Handle(w.Thing, 0);
                    taken++;
                });
                w.Module.Function("echo", c => c.Return(c.Args[0]));
                var pack = Holding(w, "chair", "lamp");
                Says(rig, pack, "return lib.find(chair, 'light') .. ',' .. lib.find(chair) .. ',' .. lib.find(chair, nil)",
                    "light,left out,left out", "OptPart");
                Refuses(rig, pack, "lib.find(chair, 'ligt')", "bad argument #2 to 'find' (thing has no member 'ligt', did you mean 'light'?)");
                Refuses(rig, pack, "lib.find(chair, 1)", "bad argument #2 to 'find' (string expected)");
                Says(rig, pack, "return tostring(lib.has(chair, 'switch')) .. ' ' .. tostring(lib.has(chair, 'light'))", "true false", "Has");
                Refuses(rig, pack, "lib.take(lamp.light)", "bad argument #1 to 'take' (thing expected; use .thing)");
                Check.Equal(0, taken, "took a part");
                Says(rig, pack, "lib.take(lamp.light.thing) return 'ok'", "ok", ".thing");
                Check.Equal(1, taken, "took the thing");
                Says(rig, pack, "local l = lib.echo(lamp.light) return tostring(l == lamp.light) .. ' ' .. tostring(l.color)",
                    "true #ff0000", "a part through a module");
                return "";
            });

            Add(list, "OF1", () =>
            {
                // A mod keeps its declarations in one method, for the game and for its test.
                void Declare(ScriptModule m)
                {
                    var thing = m.Thing<Item>("thing", i => i.Alive);
                    var cart = m.Thing<Item>("cart", i => i.Alive);
                    var light = m.Part<Lamp>("light");
                    var door = m.Part<Gate>("door");
                    thing.Position(i => new ScriptPosition(i.X, i.Y, i.Z));
                    thing.Property("name", i => ScriptValue.Of(i.Label)).WhenGone();
                    thing.Method("rename", (i, c) => { });
                    thing.Event("moved");
                    light.Property("color", l => ScriptValue.Of(l.Color), (l, set) => { });
                    door.Property("is_open", d => ScriptValue.Of(d.Open)).Hint("use gate.door:open()");
                    door.Method("open", (d, c) => { });
                    door.Event("opened");
                    thing.Add(light, i => i.Lamp);
                    thing.Add(door, i => i.Gate);
                    cart.Add(light, i => i.Lamp);
                    m.Function("find", c => { });
                    m.Event("changed");
                    m.Property("count", () => ScriptValue.Of(1.0));
                }

                string Members(IEnumerable<ScriptDeclared.Member> members) => string.Join(" ", members.Select(x => x.Name +
                    (x.CanSet ? "+set" : "") + (x.WhenGone ? "+whengone" : "") + (x.IsMethod ? "()" : "") +
                    (x.Hint == null ? "" : "{" + x.Hint + "}")));
                string List(ScriptDeclared d) => d.Name + " " + d.Major + " " + d.Grant + "\n" +
                    "functions " + string.Join(" ", d.Functions) + "\nevents " + string.Join(" ", d.Events) + "\nfacts " + Members(d.Facts) +
                    string.Concat(d.Things.Select(t => "\nthing " + t.Name + ": " + Members(t.Members) + " | " + string.Join(" ", t.Events) +
                        " | " + string.Join(" ", t.Parts) + (t.HasPosition ? " | position" : ""))) +
                    string.Concat(d.Parts.Select(p => "\npart " + p.Name + ": " + Members(p.Members) + " | " + string.Join(" ", p.Events)));
                const string listed = "test.things 2 test.use\nfunctions find\nevents changed\nfacts count\n" +
                    "thing thing: name+whengone rename() | moved | light door | position\n" +
                    "thing cart:  |  | light\n" +
                    "part light: color+set | \n" +
                    "part door: is_open{use gate.door:open()} open() | opened";

                var offline = ScriptModules.Offline("test.things", 2, "test.use");
                Check.That(offline.Registered, "not registered: " + offline.Problem);
                Declare(offline);
                Check.Equal(0, offline.Problems.Count, "problems: " + string.Join("; ", offline.Problems));
                Check.Equal(listed, List(offline.Declared()), "offline");
                offline.Raise("changed");
                offline.Part<Lamp>("door");
                offline.Raise("nothing");
                Check.Equal("test.things.door: the module already has door, a part|test.things.nothing: the module has no such event",
                    string.Join("|", offline.Problems), "what was refused");

                var rig = new Rig();
                var attached = rig.Module("test.things", 2, "test.use");
                Declare(attached);
                Check.Equal(0, rig.Reports.Count, "reports");
                Check.Equal(listed, List(attached.Declared()), "attached");
                Check.Equal(0, attached.Problems.Count, "an attached module's list");

                var bad = ScriptModules.Offline("Bad", 1);
                Check.That(!bad.Registered && bad.Problem != null && bad.Problems.Count == 1, "a bad name: " + bad.Problem);
                Declare(bad);
                Check.Equal(0, bad.Declared().Things.Count, "declared on a refused one");
                var other = ScriptModules.Offline("test.things", 1, "other.use");
                Check.Equal("the permission's name must start with test. like the module's", other.Problem, "a foreign permission");
                return "";
            });

            Add(list, "TH3", () =>
            {
                var w = new ThingWorld();
                var m = w.Module;
                var thing = m.Thing<Item>("door", i => i.Alive);
                var light = m.Part<Lamp>("light");
                m.Function("find", c => { });
                m.Event("moved");
                m.Property("count", () => ScriptValue.Of(1.0));
                light.Property("color", l => ScriptValue.Of(l.Color));
                thing.Property("name", i => ScriptValue.Of(i.Label));
                thing.Add(light, i => i.Lamp);
                Check.Equal(0, w.Rig.Reports.Count, "reports so far");

                // What is declared, and what the mod is told under which name.
                void Refused(string what, string why, Action declare)
                {
                    int before = w.Rig.Reports.Count;
                    declare();
                    Check.Equal(before + 1, w.Rig.Reports.Count, "reports for " + what + " (" + why + ")");
                    var last = w.Rig.Reports[before];
                    Check.Equal(what, last.What, "what");
                    Check.Equal(why, last.Error.Message, what);
                }

                const string name = "the name must match [a-z][a-z0-9_]{0,31}";
                Refused("test.things.Door", name, () => m.Thing<Item>("Door", i => true));
                Refused("test.things.1x", name, () => m.Part<Lamp>("1x"));
                Refused("test.things.light.Color", name, () => light.Property("Color", l => ScriptValue.Nil));
                Refused("test.things.door.a b", name, () => thing.Method("a b", (i, c) => { }));

                // A name is used once, whichever comes first.
                Refused("test.things.door", "the module already has door, a thing", () => m.Part<Lamp>("door"));
                Refused("test.things.light", "the module already has light, a part", () => m.Thing<Item>("light", i => true));
                Refused("test.things.find", "the module already has find, a function", () => m.Thing<Item>("find", i => true));
                Refused("test.things.find", "the module already has find, a function", () => m.Part<Lamp>("find"));
                Refused("test.things.count", "the module already has count, a fact", () => m.Part<Lamp>("count"));
                Refused("test.things.count", "the module already has count, a fact", () => m.Thing<Item>("count", i => true));
                Refused("test.things.moved", "the module already has moved, an event", () => m.Part<Lamp>("moved"));
                Refused("test.things.door", "the module already has door, a thing", () => m.Function("door", c => { }));
                Refused("test.things.light", "the module already has light, a part", () => m.Function("light", c => { }));
                Refused("test.things.light", "the module already has light, a part", () => m.Event("light"));
                Refused("test.things.door", "the module already has door, a thing", () => m.Event("door"));
                Refused("test.things.light", "the module already has light, a part", () => m.Property("light", () => ScriptValue.Nil));
                Refused("test.things.find", "the module already has find, a function", () => m.Property("find", () => ScriptValue.Nil));
                Refused("test.things.count", "the module already has count, a fact", () => m.Function("count", c => { }));
                Refused("test.things.find", "the module already has that name", () => m.Event("find"));

                foreach (var word in new[] { "player", "player_data", "object", "area", "position", "color", "task", "string", "number",
                    "boolean", "table", "function", "any", "nil", "event", "connection", "part", "names" })
                {
                    Refused("test.things." + word, "a part can't be called " + word + ": scripts have that already",
                        () => m.Part<Lamp>(word));
                    Refused("test.things." + word, "a thing can't be called " + word + ": scripts have that already",
                        () => m.Thing<Item>(word, i => true));
                }

                foreach (var builtIn in new[] { "is_valid", "thing", "distance_to", "gone" })
                    Refused("test.things." + builtIn, builtIn + " is built in", () => m.Part<Lamp>(builtIn));
                foreach (var builtIn in new[] { "is_valid", "thing", "position", "distance_to", "gone" })
                {
                    Refused("test.things.light." + builtIn, builtIn + " is built in", () => light.Property(builtIn, l => ScriptValue.Nil));
                    Refused("test.things.door." + builtIn, builtIn + " is built in", () => thing.Event(builtIn));
                }

                Refused("test.things.light.color", "light already has color", () => light.Method("color", (l, c) => { }));
                Refused("test.things.door.name", "door already has name", () => thing.Event("name"));
                Refused("test.things.door.light", "door already has light", () => thing.Method("light", (i, c) => { }));
                thing.Property("lock", i => ScriptValue.Nil);
                Refused("test.things.lock", "door already has lock", () => m.Part<Gate>("lock"));
                Refused("test.things.door.light", "door already has light", () => thing.Add(light, i => i.Lamp));

                var other = w.Rig.Module("test.other").Part<Lamp>("lamp");
                Refused("test.things.door.lamp", "lamp isn't a part of this module", () => thing.Add(other, i => i.Lamp));
                var bad = m.Part<Lamp>("Bad");
                w.Rig.Reports.RemoveAt(w.Rig.Reports.Count - 1);
                Refused("test.things.door.Bad", "Bad isn't a part of this module", () => thing.Add(bad, i => i.Lamp));
                int silent = w.Rig.Reports.Count;
                bad.Property("x", l => ScriptValue.Nil);
                bad.Method("y", (l, c) => { });
                bad.Event("z");
                Check.Equal(silent, w.Rig.Reports.Count, "a refused part ignores what it is told");
                Check.That(!bad.Registered && bad.Problem == name, "problem: " + bad.Problem);

                Refused("test.things.light.hue", "hue has a reset but can't be set",
                    () => light.Property("hue", l => ScriptValue.Nil, reset: l => { }));
                Refused("test.things.light.color", "a part's members can't be read once the thing is gone",
                    () => new ScriptMember(m, m.Def.Things.Part("light").Find("color")).WhenGone());
                Refused("test.things.light.glow", "a part's members can't be read once the thing is gone",
                    () => light.Property("glow", l => ScriptValue.Nil).WhenGone());
                Refused("test.things.light.none", "no function was given", () => light.Property("none", null));
                Refused("test.things.lever", "no isValid function was given", () => m.Thing<Item>("lever", null));

                m.Thing<Item>("thing", i => true);      // a thing may be called thing
                for (int i = m.Def.Things.Parts.Count; i < Limits.MaxParts; i++) m.Part<Lamp>("p" + i);
                Refused("test.things.extra", "too many parts (max 64)", () => m.Part<Lamp>("extra"));
                var full = m.Def.Things.Part("p2");
                var p2 = new ScriptPart<Lamp>(m, "p2", full, null);
                for (int i = 0; i < Limits.MaxMembers; i++) p2.Event("e" + i);
                Refused("test.things.p2.extra", "too many members (max 256)", () => p2.Event("extra"));

                // The first declarations are all still there, once.
                var declared = m.Declared();
                Check.Equal("door,thing", string.Join(",", declared.Things.Select(t => t.Name)), "things");
                var door = declared.Things[0];
                Check.Equal("name,lock", string.Join(",", door.Members.Select(x => x.Name)), "door's members");
                Check.Equal("light", string.Join(",", door.Parts), "door's parts");
                Check.Equal("color,glow", string.Join(",", declared.Parts[0].Members.Select(x => x.Name)), "light's members");
                Check.Equal("find", string.Join(",", declared.Functions), "functions");
                Check.Equal("moved", string.Join(",", declared.Events), "events");
                Check.Equal("count", string.Join(",", declared.Facts.Select(x => x.Name)), "facts");
                return "";
            });
        }
    }
}
