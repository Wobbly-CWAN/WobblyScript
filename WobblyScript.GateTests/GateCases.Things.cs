using System;
using System.Collections.Generic;
using System.Linq;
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

            public ThingWorld()
            {
                Module = Rig.Module("test.things");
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
                Module.Function("cart", c => c.Return(ScriptValue.Of(Cart, Items[c.Args.Text(0)])));
                return this;
            }
        }

        private static void ThingCases(List<GateCase> list)
        {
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
