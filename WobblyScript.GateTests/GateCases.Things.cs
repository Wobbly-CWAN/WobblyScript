using System;
using System.Collections.Generic;
using System.Globalization;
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
            public string Label = "a", Size = "small", Hue = "map", Trap = "safe";
            /// <summary>Which object it is, for the log.</summary>
            public int Number;
        }

        private sealed class Gate
        {
            public bool Open;
        }

        private sealed class Switch
        {
            public bool On, Locked;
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

        /// <summary>
        /// Settable properties on every part; a cart has a switch only. <see cref="ThingWorld.Calls"/> has each getter, setter
        /// and reset call.
        /// </summary>
        private static ThingWorld Settable(ThingWorld w)
        {
            var m = w.Module;
            var calls = w.Calls;
            w.Thing = m.Thing<Item>("thing", i => i.Alive);
            w.Cart = m.Thing<Item>("cart", i => i.Alive);
            w.Light = m.Part<Lamp>("light");
            w.Switch = m.Part<Switch>("switch");
            w.Door = m.Part<Gate>("door");
            w.Thing.Print(i => "\"" + i.Label + "\"");
            w.Thing.Property("name", i => ScriptValue.Of(i.Label));

            w.Light.Property("color", l => { calls.Add("get color"); return ScriptValue.Of(l.Color); }, (l, set) =>
            {
                if (!set.Color(out var c)) return;
                l.Color = c;
                calls.Add("set color " + c);
            });
            w.Light.Property("brightness", l => ScriptValue.Of(l.Brightness), (l, set) =>
            {
                if (!set.Number(0, 2, out var n)) return;
                l.Brightness = n;
                calls.Add("set brightness " + n.ToString(CultureInfo.InvariantCulture));
            });
            w.Light.Property("label", l => { calls.Add("get label"); return ScriptValue.Of(l.Label); }, (l, set) =>
            {
                if (!set.Text(40, out var text)) return;
                l.Label = text;
                calls.Add("set label " + text);
            });
            w.Light.Property("size", l => ScriptValue.Of(l.Size), (l, set) =>
            {
                if (!set.OneOf(out var word, "small", "big")) return;
                l.Size = word;
                calls.Add("set size " + word);
            });
            w.Light.Property("hue", l => { calls.Add("get hue"); return ScriptValue.Of(l.Hue); }, (l, set) =>
            {
                if (!set.Text(40, out var text)) return;
                l.Hue = text;
                calls.Add("set hue " + text);
            }, l =>
            {
                l.Hue = "map";
                calls.Add("reset hue " + l.Number);
            });
            // Its setter throws when asked for what is there at the start.
            w.Light.Property("trap", l => ScriptValue.Of(l.Trap), (l, set) =>
            {
                if (!set.Text(40, out var text)) return;
                if (text == "safe") throw new InvalidOperationException("trapped");
                l.Trap = text;
                calls.Add("set trap " + text);
            });
            w.Light.Property("kind", l => ScriptValue.Of("lamp")).Hint("use thing.light:fade()");
            w.Light.Method("fade", (l, call) => calls.Add("fade")).Hint("use nothing");
            w.Switch.Property("is_on", s => ScriptValue.Of(s.On), (s, set) =>
            {
                if (!set.Flag(out var on)) return;
                if (s.Locked)
                {
                    set.Error("this one is locked");
                    return;
                }
                s.On = on;
                calls.Add("set is_on " + (on ? "true" : "false"));
            });
            w.Door.Property("is_open", d => ScriptValue.Of(d.Open), (d, set) =>
            {
                if (set.Flag(out var on)) d.Open = on;
            });
            w.Door.Method("open", (d, call) =>
            {
                bool was = d.Open;
                call.OnEnd(() => d.Open = was);
                d.Open = true;
            });

            w.Thing.Add(w.Light, i => i.Lamp);
            w.Thing.Add(w.Switch, i => i.Switch);
            w.Thing.Add(w.Door, i => i.Gate);
            w.Cart.Add(w.Switch, i => i.Switch);

            m.Function("get", c => c.Return(ScriptValue.Of(w.Thing, w.Items[c.Args.Text(0)])));
            m.Function("get_cart", c => c.Return(ScriptValue.Of(w.Cart, w.Items[c.Args.Text(0)])));
            m.Function("rgb", c => c.Return(ScriptValue.Of(new ScriptColor((byte)c.Args.Number(0), (byte)c.Args.Number(1),
                (byte)c.Args.Number(2)))));
            return w;
        }

        // A settable world with one item, held by a pack as a.
        private static (ThingWorld, PackRuntime, Item) OneSettable(params string[] grants)
        {
            var w = Settable(new ThingWorld());
            var item = w.Put("a", "Stage lamp");
            return (w, Holding(w, "a"), item);
        }

        private static int Made(ThingWorld w, string prefix) => w.Calls.Count(c => c.StartsWith(prefix, StringComparison.Ordinal));

        // Ends a scope and gives the calls that made.
        private static string Ended(ThingWorld w, PackRuntime pack, Scope scope)
        {
            int before = w.Calls.Count;
            pack.EndScope(scope, "end", false);
            return string.Join(",", w.Calls.Skip(before));
        }

        // Runs code in a scope that stays and gives the calls that made.
        private static string Ran(ThingWorld w, PackRuntime pack, Scope scope, string code)
        {
            int before = w.Calls.Count;
            In(w.Rig, pack, scope, code);
            return string.Join(",", w.Calls.Skip(before));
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
                w.Light.Property("level", l => ScriptValue.Of(1.0), (l, set) => Run("level"));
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
                    ("level", "light.level = 2", "light.level failed (see log)", "light.level"),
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
                Refuses(rig, pack, "light.level = 2", "light.level: the host took back the permission");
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

            Add(list, "TH13", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                w.Thing.Position(i => i.Label == "Broken" ? throw new InvalidOperationException("boom")
                    : new ScriptPosition(i.X, i.Y, i.Z, 90));
                w.Put("a", "A");
                var b = w.Put("b", "B");
                b.X = 4;
                b.Y = 6;
                w.Put("c", "Old cart");
                w.Put("bad", "Broken");
                var pack = Holding(w, "a", "b", "bad");
                Check.That(rig.Eval(pack, "c = lib.get_cart('c')") != null, rig.LastErrors());

                Says(rig, pack, "local at = a.position return at.x .. ' ' .. at.y .. ' ' .. at.z .. ' ' .. at.yaw", "1 2 3 90",
                    ".position");
                Says(rig, pack, "return a:distance_to(b) .. ' ' .. a:distance_to(b.position) .. ' ' .. b:distance_to(a) .. ' ' " +
                    ".. a:distance_to(a) .. ' ' .. a:distance_to(position.new(1, 2, 3))", "5 5 5 0 0", "from a thing");
                Says(rig, pack, "return position.new(1, 2, 3):distance_to(b) .. ' ' .. a.position:distance_to(b)", "5 5",
                    "to a thing");
                Says(rig, pack, "return tostring(a:distance_to(nil) == math.huge) .. tostring(a:distance_to() == math.huge)",
                    "truetrue", "to nothing");

                // Without a position there is neither.
                Refuses(rig, pack, "local _ = c.position", "cart has no member 'position'");
                Refuses(rig, pack, "local _ = c.distance_to", "cart has no member 'distance_to'");
                Refuses(rig, pack, "local _ = a:distance_to(c)", "a cart has no position");
                Refuses(rig, pack, "local _ = position.new(1, 2, 3):distance_to(c)", "a cart has no position");

                // A part has no place; its thing may.
                const string part = "bad argument #1 to 'distance_to' (a position, player, object or thing; use .thing or .thing.position)";
                Refuses(rig, pack, "local _ = a:distance_to(b.light)", part);
                Refuses(rig, pack, "local _ = position.new(1, 2, 3):distance_to(b.light)", part);
                Says(rig, pack, "return a:distance_to(b.light.thing)", "5", "the part's thing");
                Refuses(rig, pack, "local _ = a:distance_to(5)", "bad argument #1 to 'distance_to' (a position, player or object)");

                Refuses(rig, pack, "local _ = a.distance_to(b)", "call it with ':' like .thing:distance_to()");
                Refuses(rig, pack, "local _ = a:distance_to(b, b)", "thing.distance_to takes 1 argument, got 2");
                Refuses(rig, pack, "a.distance_to = 1", "thing.distance_to can't be set");
                Refuses(rig, pack, "local _ = a.distance_tu", "thing has no member 'distance_tu', did you mean 'distance_to'?");

                // The mod's Position is run as its other code is.
                Refuses(rig, pack, "local _ = a:distance_to(bad)", "thing.position failed (see log)");
                Refuses(rig, pack, "local _ = bad:distance_to(a)", "thing.position failed (see log)");

                b.Alive = false;
                Says(rig, pack, "return tostring(a:distance_to(b) == math.huge) .. tostring(b:distance_to(a) == math.huge) " +
                    ".. tostring(b.position)", "truetruenil", "gone");
                return "";
            });

            Add(list, "SE1", () =>
            {
                var (w, pack, item) = OneSettable();
                var rig = w.Rig;
                var lamp = item.Lamp;
                var who = new List<string>();
                ScriptSet kept = null;
                w.Light.Property("who", l => ScriptValue.Of("x"), (l, set) =>
                {
                    kept = set;
                    bool allowed = set.Require("kick");
                    who.Add(set.Script.PackId + " " + set.ForPlayer + " " + allowed + " " + set.Value.AsText);
                });

                // A good value reaches the mod once.
                foreach (var (code, call) in new[]
                {
                    ("a.light.color = lib.rgb(0, 0, 255)", "get color,set color #0000ff"),
                    ("a.light.brightness = 0", "set brightness 0"),
                    ("a.light.brightness = 2", "set brightness 2"),
                    ("a.light.label = string.rep('x', 40)", "get label,set label " + new string('x', 40)),
                    ("a.light.size = 'big'", "set size big"),
                    ("a.switch.is_on = true", "set is_on true"),
                })
                {
                    w.Calls.Clear();
                    var scope = Open(pack, "good" + rig.Frames);
                    Check.Equal(call, Ran(w, pack, scope, code), code);
                    pack.EndScope(scope, "end", false);
                }

                w.Calls.Clear();
                foreach (var (code, text) in new[]
                {
                    ("a.light.color = 'red'", "light.color: a color like color.red, not a string"),
                    ("a.light.color = 3", "light.color: a color like color.red, not a number"),
                    ("a.light.brightness = 5", "light.brightness: 0 to 2, got 5"),
                    ("a.light.brightness = -0.5", "light.brightness: 0 to 2, got -0.5"),
                    ("a.light.brightness = 0/0", "light.brightness: 0 to 2, got NaN"),
                    ("a.light.brightness = '1'", "light.brightness: 0 to 2, got a string"),
                    ("a.switch.is_on = 1", "switch.is_on: true or false, got a number"),
                    ("a.light.label = string.rep('x', 41)", "light.label: at most 40 characters"),
                    ("a.light.label = 1", "light.label: a string, got a number"),
                    ("a.light.size = 'huge'", "light.size: one of small, big"),
                    ("a.light.size = true", "light.size: one of small, big"),
                    ("a.light.label = coroutine.create(function() end)", "light.label: a thread can't be passed"),
                })
                {
                    Refuses(rig, pack, code, text);
                    Says(rig, pack, "local ok, e = pcall(function()\n" + code + "\nend) return tostring(e)", "eval:2: " + text, code);
                }
                Check.Equal(0, Made(w, "set "), "a bad value got through");

                Says(rig, pack, "a.light.who = 'own' return 'ok'", "ok", "for no player");
                Check.That(rig.Eval(pack, "function write() a.light.who = 'cmd' end") != null, rig.LastErrors());
                Act(rig, pack, "write", 1);
                rig.Expect("light.who: not allowed");
                rig.Host.Permissions.Add("1 kick");
                Act(rig, pack, "write", 1);
                // "x" is core putting back what was there: for no player, so Require says yes.
                Check.Equal("things False True own|things False True x|things True False cmd|things True True cmd", string.Join("|", who), "who");
                // The set is over once the setter has returned.
                int reports = rig.Reports.Count;
                Check.That(!kept.Flag(out _) && kept.Value.Type == ScriptValueType.Nil, "a kept set answers");
                Check.That(rig.Reports.Count > reports && rig.Reports.Last().What == "light.who used after it returned",
                    "not reported");
                return "";
            });

            Add(list, "SE2", () =>
            {
                var (w, pack, item) = OneSettable();
                var rig = w.Rig;
                foreach (var value in new[] { "'x'", "nil" })
                {
                    Refuses(rig, pack, "a.name = " + value, "thing.name can't be set");
                    Refuses(rig, pack, "a.light.kind = " + value, "light.kind can't be set, use thing.light:fade()");
                    Refuses(rig, pack, "a.light.fade = " + value, "light.fade can't be set");
                }
                Says(rig, pack, "return a.name .. ' ' .. a.light.kind", "Stage lamp lamp", "as before");
                Check.Equal(0, w.Calls.Count, "calls");
                return "";
            });

            Add(list, "SE3", () =>
            {
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var item = w.Put("a", "Stage lamp");
                var pack = rig.Load12("things", "lib = use('test.things', 1) modes.register{ id = 'm', name = 'M', on_start = function() " +
                    "local a = lib.get('a') for i = 1, 3000 do a.light.label = 'v' .. i end log.info('done') end }", UsesThings);
                rig.S.RequestMode("things:m");
                rig.Idle();
                Check.That(rig.Host.Logged("[things] done"), "didn't finish: " + rig.LastErrors());
                Check.Equal(1, Made(w, "get label"), "getter calls");
                Check.Equal(3000, Made(w, "set label"), "setter calls");
                Check.Equal("v3000", item.Lamp.Label, "while the mode runs");
                rig.S.RequestMode("none");
                rig.Idle();
                Check.Equal(1, Made(w, "get label"), "getter calls at the end");
                Check.Equal(3001, Made(w, "set label"), "setter calls at the end");
                Check.Equal("a", item.Lamp.Label, "after the mode");
                Check.Equal("set label a", w.Calls.Last(), "the last call");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "SE4", () =>
            {
                const string blue = "a.light.color = lib.rgb(0, 0, 255)", green = "a.light.color = lib.rgb(0, 255, 0)";
                foreach (var two in new[] { false, true })
                {
                    var (w, pack, item) = OneSettable();
                    var rig = w.Rig;
                    var other = pack;
                    if (two)
                    {
                        other = rig.Load12("other", "", UsesThings);
                        Check.That(rig.Eval(other, "lib = use('test.things', 1) a = lib.get('a')") != null, rig.LastErrors());
                    }
                    var how = two ? "two packs: " : "one pack: ";
                    var own = Open(pack, "own");
                    var mode = Open(other, "mode");

                    Ran(w, pack, own, blue);
                    Ran(w, other, mode, green);
                    Check.Equal("set color #0000ff", Ended(w, other, mode), how + "the newer ends");
                    Check.Equal("set color #ff0000", Ended(w, pack, own), how + "the older ends");

                    own = Open(pack, "own2");
                    mode = Open(other, "mode2");
                    Ran(w, other, mode, green);
                    Ran(w, pack, own, blue);
                    Check.Equal("", Ended(w, other, mode), how + "the older ends first");
                    Check.Equal("#0000ff", item.Lamp.Color.ToString(), how + "blue stays");
                    Check.Equal("set color #ff0000", Ended(w, pack, own), how + "the newer ends last");

                    // Written again, a value is the newest.
                    own = Open(pack, "own3");
                    mode = Open(other, "mode3");
                    Ran(w, pack, own, blue);
                    Ran(w, other, mode, green);
                    Ran(w, pack, own, blue);
                    Check.Equal("set color #00ff00", Ended(w, pack, own), how + "written again");
                    Check.Equal("set color #ff0000", Ended(w, other, mode), how + "the last one");
                }
                return "";
            });

            Add(list, "SE5", () =>
            {
                var (w, pack, item) = OneSettable();
                var rig = w.Rig;
                var own = Open(pack, "own");
                var mode = Open(pack, "mode");
                Ran(w, pack, own, "a.light.label = 'p'");
                Ran(w, pack, mode, "a.light.label = 'm'");
                Check.Equal("set label p", Ran(w, pack, mode, "a.light.label = nil"), "the mode takes its value back");
                Check.Equal("", Ran(w, pack, mode, "a.light.label = nil"), "without one");
                Check.Equal("", Ended(w, pack, mode), "the mode ends");
                Check.Equal("set label a", Ran(w, pack, own, "a.light.label = nil"), "the last value goes");
                item.Lamp.Label = "host";
                mode = Open(pack, "mode2");
                Check.Equal("get label,set label x", Ran(w, pack, mode, "a.light.label = 'x'"), "read anew");
                Check.Equal("set label host", Ended(w, pack, mode), "put back");
                Check.Equal("", Ended(w, pack, own), "once");

                mode = Open(pack, "mode3");
                Check.Equal("set hue s", Ran(w, pack, mode, "a.light.hue = 's'"), "with reset the getter isn't asked");
                Check.Equal("reset hue 0", Ended(w, pack, mode), "reset, not the setter");
                Check.Equal("map", item.Lamp.Hue, "hue");
                mode = Open(pack, "mode4");
                Ran(w, pack, mode, "a.light.hue = 't'");
                Check.Equal("reset hue 0", Ran(w, pack, mode, "a.light.hue = nil"), "nil with reset");
                Check.Equal("", Ran(w, pack, mode, "a.light.hue = nil"), "nil again");
                Check.Equal("", Ended(w, pack, mode), "nothing left");
                return "";
            });

            Add(list, "SE6", () =>
            {
                var (w, pack, item) = OneSettable();
                var rig = w.Rig;
                var first = item.Lamp;
                const string both = "a.light.label = 'm' a.light.hue = 'm'";

                // The thing isn't valid, or hasn't the part: only a reset runs, with the object last seen.
                foreach (var away in new[] { "thing", "part" })
                {
                    var mode = Open(pack, away);
                    Ran(w, pack, mode, both);
                    if (away == "thing") item.Alive = false;
                    else item.Lamp = null;
                    Check.Equal("reset hue 0", Ended(w, pack, mode), "without the " + away);
                    item.Alive = true;
                    item.Lamp = first;
                    Check.Equal("map m", first.Hue + " " + first.Label, "after, " + away);
                    first.Label = "a";

                    var own = Open(pack, away + "own");
                    mode = Open(pack, away + "mode");
                    Ran(w, pack, own, "a.light.label = 'p' a.light.hue = 'p'");
                    Ran(w, pack, mode, both);
                    if (away == "thing") item.Alive = false;
                    else item.Lamp = null;
                    Check.Equal("reset hue 0", Ended(w, pack, mode), "without the " + away + ", another scope holds one");
                    item.Alive = true;
                    item.Lamp = first;
                    Check.Equal("reset hue 0,set label a", Ended(w, pack, own), "back again, " + away);
                }

                // A part rebuilt as a new object.
                var scope = Open(pack, "rebuilt");
                Ran(w, pack, scope, "a.light.label = 'm'");
                var second = item.Lamp = new Lamp { Number = 2, Label = "new" };
                Check.Equal("set label a", Ended(w, pack, scope), "the new one");
                Check.Equal("a m", second.Label + " " + first.Label, "which one the setter got");

                // What core last saw is what a reset gets: at the write, or at a read after it.
                item.Lamp = first;
                scope = Open(pack, "written");
                Ran(w, pack, scope, "a.light.hue = 'm'");
                item.Lamp = second;
                item.Alive = false;
                Check.Equal("reset hue 0", Ended(w, pack, scope), "seen at the write");
                item.Alive = true;
                item.Lamp = first;
                scope = Open(pack, "read");
                Ran(w, pack, scope, "a.light.hue = 'm'");
                item.Lamp = second;
                Ran(w, pack, scope, "local x = a.light.hue");
                item.Alive = false;
                Check.Equal("reset hue 2", Ended(w, pack, scope), "seen at a read");
                item.Alive = true;
                item.Lamp = first;

                // Writes to a gone thing or a lost part don't run the setter.
                scope = Open(pack, "kept");
                Ran(w, pack, scope, "kept = a.light");
                w.Calls.Clear();
                item.Alive = false;
                Refuses(rig, pack, "kept.label = 'x'", "\"Stage lamp\" is gone");
                Refuses(rig, pack, "kept.label = nil", "\"Stage lamp\" is gone");
                item.Alive = true;
                item.Lamp = null;
                Refuses(rig, pack, "kept.label = 'x'", "\"Stage lamp\" has no light any more");
                item.Lamp = first;
                Check.Equal(0, w.Calls.Count, "calls for a gone thing");

                // A setter that fails at putting back is reported, and the next property still goes back.
                first.Label = "a";
                first.Brightness = 1;
                scope = Open(pack, "fails");
                Ran(w, pack, scope, "a.light.label = 'y' a.light.trap = 'x'");
                rig.Reports.Clear();
                Check.Equal("set label a", Ended(w, pack, scope), "after the trap");
                Check.Equal("light.trap put back: trapped", string.Join("|", rig.Reports.Select(r => r.What + ": " + r.Error.Message)),
                    "reports");
                // And one whose reader refuses what the getter gave.
                first.Brightness = 7;
                scope = Open(pack, "refused");
                Ran(w, pack, scope, "a.light.label = 'y' a.light.brightness = 1");
                rig.Reports.Clear();
                Check.Equal("set label a", Ended(w, pack, scope), "after the refused one");
                Check.Equal("light.brightness put back: light.brightness: 0 to 2, got 7",
                    string.Join("|", rig.Reports.Select(r => r.What + ": " + r.Error.Message)), "reports");

                // A write that was refused or failed holds nothing.
                first.Brightness = 1;
                scope = Open(pack, "nothing");
                int ends = scope.Ends.Count;
                w.Calls.Clear();
                Ran(w, pack, scope, "local ok = pcall(function() a.light.brightness = 5 end) assert(not ok) " +
                    "ok = pcall(function() a.light.trap = 'safe' end) assert(not ok) ok = pcall(function() a.light.hue = 1 end) assert(not ok)");
                Check.Equal(ends, scope.Ends.Count, "hooks");
                Check.Equal("", Ended(w, pack, scope), "put back after a refused write");
                return "";
            });

            Add(list, "SE7", () =>
            {
                var (w, pack, item) = OneSettable();
                foreach (var code in new[]
                {
                    "a.door:open() a.door.is_open = false",
                    "a.door.is_open = true a.door:open()",
                    "a.door.is_open = true a.door.is_open = nil a.door:open() a.door.is_open = false",
                    "a.light.label = 'x' a.door:open() a.door.is_open = false",
                })
                {
                    item.Gate.Open = false;
                    var mode = Open(pack, "mode" + w.Rig.Frames);
                    Ran(w, pack, mode, code);
                    Ended(w, pack, mode);
                    Check.That(!item.Gate.Open, "still open after: " + code);
                }
                return "";
            });

            Add(list, "SE8", () =>
            {
                var w = new ThingWorld().Declare();
                var rig = w.Rig;
                rig.Host.Place(1, 0, 0, 0);
                var item = w.Put("a", "A");
                var far = w.Put("f", "Far");
                far.X = 100;
                w.Put("c", "Old cart");
                var pack = rig.Load12("things", "area = areas.circle(position.new(0, 0, 0), 10)", UsesThings);
                Check.That(rig.Eval(pack, "lib = use('test.things', 1) a, f, c = lib.get('a'), lib.get('f'), lib.get_cart('c') " +
                    "p = players.all()[1]") != null, rig.LastErrors());
                const string holds = "return tostring(area:contains(@))";
                foreach (var (target, answer) in new[]
                {
                    ("a", "true"), ("f", "false"), ("position.new(1, 2, 3)", "true"), ("position.new(100, 0, 0)", "false"),
                    ("a.position", "true"), ("a.light.thing", "true"), ("p", "true"), ("nil", "false"), ("", "false"),
                })
                    Says(rig, pack, holds.Replace("@", target), answer, "contains(" + target + ")");
                Refuses(rig, pack, "area:contains(c)", "a cart has no position");
                Refuses(rig, pack, "area:contains(a.light)",
                    "bad argument #1 to 'area:contains' (a position, player, object or thing; use .thing or .thing.position)");
                foreach (var target in new[] { "5", "'a'", "area", "{}" })
                    Refuses(rig, pack, "area:contains(" + target + ")",
                        "bad argument #1 to 'area:contains' (a position, player, object or thing)");
                item.Alive = false;
                Says(rig, pack, holds.Replace("@", "a"), "false", "gone");
                item.Alive = true;
                Says(rig, pack, holds.Replace("@", "a"), "true", "back");
                Says(rig, pack, "area:remove() return tostring(area:contains(a)) .. tostring(area:contains(a.position))",
                    "falsefalse", "a removed area");
                return "";
            });

            Add(list, "SE9", () =>
            {
                var (w, pack, item) = OneSettable();
                var rig = w.Rig;
                var other = w.Put("c", "Old cart");
                other.Switch.Locked = true;
                Check.That(rig.Eval(pack, "c = lib.get_cart('c')") != null, rig.LastErrors());
                var mode = Open(pack, "mode");
                Check.Equal("set is_on true", Ran(w, pack, mode, "a.switch.is_on = true"), "before");
                int ends = mode.Ends.Count;
                Check.Equal("", Ran(w, pack, mode,
                    "local ok, e = pcall(function() c.switch.is_on = true end) assert(not ok and e == 'eval:1: this one is locked', e)"),
                    "the locked one");
                Check.Equal(ends, mode.Ends.Count, "hooks");
                Check.That(!other.Switch.On, "the locked one is on");
                Check.Equal("set is_on false", Ran(w, pack, mode, "a.switch.is_on = false"), "after");
                Check.Equal("set is_on false", Ended(w, pack, mode), "at the end");
                return "";
            });

            Add(list, "SE10", () =>
            {
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var items = Enumerable.Range(0, Limits.MaxHolds + 2).Select(i => w.Put("i" + i, "Item " + i)).ToArray();
                w.Module.Function("nth", c => c.Return(ScriptValue.Of(w.Thing, items[(int)c.Args.Number(0)])));
                var pack = Holding(w);
                const string over = "too many changed things (max 16384)";
                var mode = Open(pack, "mode");
                // In parts: one run may not take that long.
                for (int from = 0; from < Limits.MaxHolds; from += 4096)
                    In(rig, pack, mode, "for i = " + from + ", " + (from + 4095) + " do lib.nth(i).switch.is_on = true end");
                Refuses(rig, pack, "lib.nth(16384).switch.is_on = true", over);
                Check.That(!items[16384].Switch.On, "the setter ran");
                In(rig, pack, mode, "lib.nth(0).switch.is_on = false");      // held already

                // Another pack has its own.
                var other = rig.Load12("other", "", UsesThings);
                Check.That(rig.Eval(other, "lib = use('test.things', 1) lib.nth(16385).switch.is_on = true") != null, rig.LastErrors());

                // A thing that isn't valid makes room.
                items[0].Alive = false;
                int ends = mode.Ends.Count;
                In(rig, pack, mode, "lib.nth(16384).switch.is_on = true");
                Check.Equal(ends, mode.Ends.Count, "one hook gone, one new");
                Refuses(rig, pack, "lib.nth(16385).switch.is_on = true", over);
                pack.EndScope(mode, "end", false);
                Check.That(!items[1].Switch.On && !items[16384].Switch.On && items[0].Switch.On == false, "put back");
                mode = Open(pack, "mode2");
                In(rig, pack, mode, "for i = 1, 100 do lib.nth(i).switch.is_on = true end");
                return "";
            });

            Add(list, "SE11", () =>
            {
                // A pack that faults and a reload put back like any other end.
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var item = w.Put("a", "Stage lamp");
                const string main = "lib = use('test.things', 1) modes.register{ id = 'm', name = 'M', on_start = function() " +
                    "lib.get('a').light.label = 'set' end }";
                foreach (var how in new[] { "fault", "reload" })
                {
                    var pack = rig.Load12(how, main, UsesThings);
                    rig.S.RequestMode(how + ":m");
                    rig.Idle();
                    Check.Equal("set", item.Lamp.Label, "set, " + how);
                    w.Calls.Clear();
                    if (how == "fault") pack.Fault("test");
                    else rig.S.UnloadAll("reload");
                    Check.Equal("set label a", string.Join(",", w.Calls), "calls, " + how);
                    Check.Equal("a", item.Lamp.Label, "after, " + how);
                }
                return "";
            });

            Add(list, "UN1", () =>
            {
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var m = w.Module;
                var ran = new List<string>();
                int round = 0;
                ScriptUndo last = null;
                // Each undo says which call registered it: the first of a key counts.
                void Keyed(ScriptCall call, string where, string key)
                {
                    var mine = where + "#" + ++round;
                    last = call.OnEnd(key, () => ran.Add(mine));
                }
                m.Function("hold", c => Keyed(c, "fn", c.Args.Text(0)));
                var other = rig.Module("test.other");
                other.Function("hold", c => Keyed(c, "other", c.Args.Text(0)));
                w.Door.Method("hold", (d, c) => Keyed(c, "door", "k"));
                w.Switch.Method("hold", (s, c) => Keyed(c, "switch", "k"));
                w.Put("a", "Main gate");
                w.Put("b", "Back gate");
                var pack = rig.Load12("things", "", ", \"uses\": { \"test.things\": 1, \"test.other\": 1 }");
                Check.That(rig.Eval(pack, "lib = use('test.things', 1) other = use('test.other', 1) a = lib.get('a') b = lib.get('b')") != null,
                    rig.LastErrors());

                var own = Open(pack, "own");
                var mode = Open(pack, "mode");
                In(rig, pack, own, "for i = 1, 3000 do lib.hold('k') end");
                var first = last;
                In(rig, pack, mode, "for i = 1, 3000 do lib.hold('k') end");
                Check.Equal(1, mode.ModuleUndos, "undos of the mode");
                Check.That(first != last, "one scope's undo for another");
                pack.EndScope(mode, "end", false);
                Check.Equal("fn#3001", string.Join(",", ran), "the mode's, and its first");
                pack.EndScope(own, "end", false);
                Check.Equal("fn#3001,fn#1", string.Join(",", ran), "the pack's");

                // Two things, two parts of one thing, two keys, two modules.
                ran.Clear();
                round = 0;
                var scope = Open(pack, "two");
                In(rig, pack, scope, "for i = 1, 2 do a.door:hold() b.door:hold() a.switch:hold() lib.hold('k') lib.hold('j') " +
                    "other.hold('k') end");
                Check.Equal(6, scope.ModuleUndos, "undos");
                // The same thing through another handle.
                In(rig, pack, scope, "lib.get('a').door:hold()");
                Check.Equal(6, scope.ModuleUndos, "undos after another handle");
                pack.EndScope(scope, "end", false);
                Check.Equal("other#6,fn#5,fn#4,switch#3,door#2,door#1", string.Join(",", ran), "newest first");

                // Run and Cancel free the key.
                ran.Clear();
                round = 0;
                scope = Open(pack, "freed");
                In(rig, pack, scope, "lib.hold('k')");
                last.Run();
                In(rig, pack, scope, "lib.hold('k')");
                last.Cancel();
                In(rig, pack, scope, "lib.hold('k') lib.hold('k')");
                pack.EndScope(scope, "end", false);
                Check.Equal("fn#1,fn#3", string.Join(",", ran), "after Run and Cancel");

                // The limit counts keys, and a missing key is the mod's mistake.
                ran.Clear();
                rig.Reports.Clear();
                scope = Open(pack, "many");
                In(rig, pack, scope, "lib.hold('') lib.hold('') for i = 1, 1024 do lib.hold('k' .. i) lib.hold('k1') end");
                Check.Equal("test.things.hold OnEnd: no key was given", rig.Reports[0].What + ": " + rig.Reports[0].Error.Message, "report");
                Check.Equal(1024, scope.ModuleUndos, "undos");
                Refuses(rig, pack, "for i = 1, 1025 do lib.hold('k' .. i) end", "test.things.hold: too many things to undo (max 1024)");
                pack.EndScope(scope, "end", false);
                return "";
            });

            Add(list, "MP1", () =>
            {
                var w = new ThingWorld("test.things").Declare();
                var rig = w.Rig;
                rig.Approved.Add("things/test.things");
                var m = w.Module;
                int reads = 0;
                bool broken = false;
                m.Property("count", () =>
                {
                    if (broken) throw new InvalidOperationException("the mod's own");
                    return ScriptValue.Of((double)++reads);
                });
                foreach (var name in new[] { "light", "thing", "get", "count" }) m.Property(name, () => ScriptValue.Nil);
                Check.Equal("the module already has light, a part|the module already has thing, a thing|" +
                    "the module already has get, a function|the module already has count, a fact",
                    string.Join("|", rig.Reports.Select(r => r.Error.Message)), "clashes");
                var pack = rig.Load12("things", "", UsesThings + Asks("test.things"));
                Check.That(rig.Eval(pack, "lib = use('test.things', 1)") != null, rig.LastErrors());
                Check.Equal(0, reads, "read before a script asked");
                Says(rig, pack, "return lib.count .. ',' .. lib.count .. ',' .. lib.count", "1,2,3", "anew each time");
                Check.Equal(3, reads, "reads");
                Refuses(rig, pack, "lib.count = 5", "test.things can't be changed");
                Refuses(rig, pack, "local x = lib.cont", "test.things has no member 'cont', did you mean 'count'?");
                broken = true;
                rig.Reports.Clear();
                Refuses(rig, pack, "local x = lib.count", "test.things.count failed (see log)");
                Check.That(rig.Reports.Any(r => r.What == "test.things.count" && r.Error.Message == "the mod's own"), "not reported");
                broken = false;
                rig.Approved.Clear();
                Refuses(rig, pack, "local x = lib.count", "test.things.count: the host took back the permission");
                Check.Equal(3, reads, "reads without the permission");

                // A pack of 1.1 has no facts.
                rig.Approved.Add("old/test.things");
                var old = rig.Load("old", "", UsesThings + Asks("test.things"));
                Check.That(rig.Eval(old, "local lib = use('test.things', 1) return lib.count").IsNil(), "an old pack got it");
                Check.Equal(3, reads, "reads for an old pack");
                return "";
            });

            Add(list, "WA1", () =>
            {
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                ScriptCall kept = null;
                w.Module.Function("warn", c =>
                {
                    kept = c;
                    c.Warn(c.Args.Text(0));
                });
                w.Door.Method("knock", (d, call) => call.Warn("knocked"));
                w.Light.Property("tag", l => ScriptValue.Of("start"), (l, set) =>
                {
                    var text = set.Value.AsText;
                    set.Warn("careful " + text);
                    if (text == "no") set.Error("not that");
                });
                w.Put("a", "Stage lamp");
                var pack = Holding(w, "a");
                string Fed(string code)
                {
                    rig.Host.Time += Limits.WarnBurst * Limits.WarnGapSeconds;      // room for as many as at first
                    int feeds = rig.Host.Feeds.Count, logs = rig.Host.Logs.Count;
                    Check.That(rig.Eval(pack, code) != null, code + ": " + rig.LastErrors());
                    var fed = rig.Host.Feeds.Skip(feeds).ToList();
                    foreach (var line in fed)
                        Check.Equal(1, rig.Host.Logs.Skip(logs).Count(l => l.StartsWith("Warning") && l.EndsWith("[things] " + line)),
                            "log of " + line);
                    return string.Join("|", fed);
                }

                Check.Equal("eval:1: a|eval:2: a|eval:2: b", Fed("for i = 1, 2 do lib.warn('a') end\nlib.warn('a') lib.warn('b')"), "function");
                Check.Equal("", Fed("for i = 1, 2 do lib.warn('a') end\nlib.warn('a')"), "said already");
                Check.Equal("eval:3: knocked", Fed("\n\na.door:knock()"), "method");
                Check.Equal("eval:1: careful x|eval:2: careful x", Fed("for i = 1, 2 do a.light.tag = 'x' end\na.light.tag = 'x'")
                    .Replace("|light.tag put back: careful start", ""), "setter");
                Check.That(rig.Host.Feeds.Contains("light.tag put back: careful start"), "put back: " + string.Join("|", rig.Host.Feeds));
                Check.Equal("eval:2: careful y", Fed("local function f()\n a.light.tag = 'y' end coroutine.wrap(f)()"), "coroutine");
                Check.Equal("eval:3: careful no", Fed("local x\nlocal ok = pcall(function()\n a.light.tag = 'no' end)\nx = 1"),
                    "a refused write in pcall");
                rig.Host.Time += Limits.WarnGapSeconds;
                Refuses(rig, pack, "a.light.tag = 'no'", "not that");
                Check.That(rig.Host.Feeds.Contains("eval:1: careful no"), "a refused write: " + string.Join("|", rig.Host.Feeds));
                Check.Equal(1, Fed("lib.warn(string.rep('z', 400))").Split('|').Count(f => f.Length == Limits.ReasonChars), "cut");

                int reports = rig.Reports.Count, before = rig.Host.Feeds.Count;
                kept.Warn("late");
                Check.Equal(before, rig.Host.Feeds.Count, "said after the call");
                Check.Equal("test.things.warn used after it returned", rig.Reports.Skip(reports).Single().What, "report");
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
