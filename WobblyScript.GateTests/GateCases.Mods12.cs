using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a mod's C# has beside the declarations: a value changed by hand, put-back, a reset.
    internal static partial class GateCases
    {
        private static void ModCases12(List<GateCase> list)
        {
            Add(list, "FG1", () =>
            {
                // Two packs and a mode hold it, a player changes it: nobody's end changes it back.
                foreach (var end in new[] { "mode a b", "a b mode", "b mode a" })
                {
                    var w = Settable(new ThingWorld());
                    var item = w.Put("a", "Lamp");
                    var pack = Holding(w, "a");
                    var scopes = new[] { "a", "b", "mode" }.ToDictionary(n => n, n => Open(pack, n));
                    foreach (var s in scopes) Ran(w, pack, s.Value, "a.light.hue = '" + s.Key + "' a.light.label = '" + s.Key + "' a.light.size = 'big'");
                    item.Lamp.Hue = item.Lamp.Label = "hand";
                    w.Calls.Clear();
                    w.Thing.Forget(item, "light.hue");
                    w.Thing.Forget(item, "light.label");
                    Check.Equal("", string.Join(",", w.Calls), "called by Forget");
                    foreach (var s in scopes.Values) Check.Equal(1, s.Ends.Count, s.Id + "'s undos, the size's");
                    var calls = string.Join(",", end.Split(' ').Select(n => Ended(w, pack, scopes[n])).Where(c => c != ""));
                    Check.That(!calls.Contains("hue") && !calls.Contains("label"), end + ": " + calls);
                    Check.Equal("hand hand small", item.Lamp.Hue + " " + item.Lamp.Label + " " + item.Lamp.Size, end);
                }
                return "";
            });

            Add(list, "FG2", () =>
            {
                // Set again after it: goes back to what the player left, or to the reset; the older pack's value stays void.
                var w = Settable(new ThingWorld());
                var item = w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                Scope old = Open(pack, "old"), mode = Open(pack, "mode");
                Ran(w, pack, old, "a.light.hue = 'old' a.light.label = 'old'");
                item.Lamp.Hue = item.Lamp.Label = "hand";
                w.Thing.Forget(item, "light.hue");
                w.Thing.Forget(item, "light.label");
                Check.Equal("", Ran(w, pack, old, "a.light.hue = nil a.light.label = nil"), "nil after it");
                Ran(w, pack, mode, "a.light.hue = 'new' a.light.label = 'new'");
                Check.Equal("set label hand,reset hue 0", Ended(w, pack, mode), "the mode's end");
                Check.Equal("", Ended(w, pack, old), "the old one's end");
                return "";
            });

            Add(list, "FG3", () =>
            {
                // A setter and a reset that share their code with the player's way: Forget does nothing in them.
                var w = Settable(new ThingWorld());
                var item = w.Put("a", "Lamp");
                var shown = "map";
                void Change(string to)
                {
                    shown = to;
                    w.Thing.Forget(item, "light.mood");
                }
                w.Light.Property("mood", l => ScriptValue.Of(shown), (l, set) =>
                {
                    if (set.Text(40, out var t)) Change(t);
                }, l => Change("map"));
                var pack = Holding(w, "a");
                Scope a = Open(pack, "a"), b = Open(pack, "b"), c = Open(pack, "c");
                foreach (var s in new[] { a, b, c }) Ran(w, pack, s, "a.light.mood = '" + s.Id + "'");
                var seen = "";
                foreach (var s in new[] { c, b, a })
                {
                    Ended(w, pack, s);
                    seen += shown + " ";
                }
                Check.Equal("addon:b addon:a map ", seen, "after c, b and a");
                // Away: the reset runs while an older value is still held.
                Scope e = Open(pack, "e"), f = Open(pack, "f");
                foreach (var s in new[] { e, f }) Ran(w, pack, s, "a.light.mood = '" + s.Id + "'");
                Scope g = Open(pack, "g");
                Ran(w, pack, g, "a.light.mood = 'g'");
                item.Alive = false;
                Ended(w, pack, g);
                Check.Equal("map", shown, "away");
                item.Alive = true;
                Ended(w, pack, f);
                Check.Equal("addon:e", shown, "back again");
                Ended(w, pack, e);
                Ran(w, pack, Open(pack, "d"), "a.light.mood = 'd'");
                Change("hand");
                pack.Stop("end", false);
                Check.Equal("hand", shown, "by hand, after setters have run");
                return "";
            });

            Add(list, "FG4", () =>
            {
                // By an equal object; and what isn't a property is reported, also offline.
                var w = Settable(new ThingWorld());
                w.Thing.Property("title", i => ScriptValue.Of(i.Label), (i, set) => { if (set.Text(40, out var t)) i.Label = t; });
                var old = w.Items["a"] = new ById { Id = 1, Label = "Lamp", Lamp = new Lamp() };
                var pack = Holding(w, "a");
                var mode = Open(pack, "mode");
                Ran(w, pack, mode, "a.light.label = 'm' a.title = 'm'");
                old.Alive = false;
                var again = new ById { Id = 1, Label = "hand", Lamp = new Lamp() };
                w.Thing.Forget(again, "light.label");
                w.Thing.Forget(again, "title");
                Check.Equal("", Ended(w, pack, mode), "at the end");
                Check.Equal("", Reported(w.Rig), "reports");
                w.Thing.Forget(null, "title");
                var offline = ScriptModules.Offline("test.things", 1);
                var thing = offline.Thing<Item>("thing", i => true);
                var light = offline.Part<Lamp>("light");
                light.Property("hue", l => ScriptValue.Nil, (l, set) => { }, l => { });
                light.Property("kind", l => ScriptValue.Nil);
                light.Method("fade", (l, call) => { });
                light.Event("lit");
                offline.Part<Lamp>("other").Property("x", l => ScriptValue.Nil, (l, set) => { });
                thing.Add(light, i => i.Lamp);
                foreach (var name in new[] { "light.hue", "hue", "light.kind", "light.fade", "light.lit", "other.x", "light", "light.", null })
                    thing.Forget(again, name);
                Check.Equal(string.Join("|", new[] { "thing has no property 'hue'", "light.kind can't be set by scripts", "light.fade can't be set by scripts",
                    "light.lit can't be set by scripts", "thing has no property 'other.x'", "thing has no property 'light'", "thing has no property 'light.'",
                    "thing has no property ''" }.Select(t => "test.things.thing Forget: " + t)), string.Join("|", offline.Problems), "problems");
                return "";
            });

            Add(list, "FG5", () =>
            {
                // A thing that goes while its setter runs is gone: the guard is only for changes by hand.
                var w = Settable(new ThingWorld());
                var item = w.Put("a", "Lamp");
                var shown = "map";
                bool going = false;
                w.Light.Property("mood", l => ScriptValue.Of(shown), (l, set) =>
                {
                    if (set.Text(40, out var t)) shown = t;
                    if (going) w.Rig.S.Forget(new HandleValue(w.Thing, item));
                });
                var pack = Holding(w, "a");
                Scope a = Open(pack, "a"), b = Open(pack, "b");
                Ran(w, pack, a, "a.light.mood = 'a'");
                Ran(w, pack, b, "a.light.label = 'b'");
                going = true;
                Ran(w, pack, b, "a.light.mood = 'b'");
                Check.Equal("0 0", a.Ends.Count + " " + Ended(w, pack, a).Length, "a's undos and calls");
                return "";
            });

            Add(list, "PB1", () =>
            {
                // A setter that refuses a script and takes what core puts back.
                var w = Settable(new ThingWorld());
                w.Put("a", "Lamp");
                var pace = "map";
                bool tooSoon = false;
                var seen = "";
                w.Light.Property("pace", l => ScriptValue.Of(pace), (l, set) =>
                {
                    seen += set.PuttingBack ? "back " : "script ";
                    if (tooSoon && !set.PuttingBack) set.Error("light.pace: too soon");
                    else if (set.Text(40, out var t)) pace = t;
                });
                var pack = Holding(w, "a");
                Scope a = Open(pack, "a"), b = Open(pack, "b");
                Ran(w, pack, a, "a.light.pace = 'a'");
                Ran(w, pack, b, "a.light.pace = 'b'");
                tooSoon = true;
                Refuses(w.Rig, pack, "a.light.pace = 'c'", "light.pace: too soon");
                Ended(w, pack, b);
                Check.Equal("a", pace, "after b");
                Ended(w, pack, a);
                Check.Equal("map script script script back back ", pace + " " + seen, "after a");
                Check.Equal("", Reported(w.Rig), "reports");
                return "";
            });

            Add(list, "DC1", () =>
            {
                var w = Settable(new ThingWorld());
                Check.Equal("hue", string.Join(",", w.Module.Declared().Parts.SelectMany(p => p.Members).Where(x => x.HasReset).Select(x => x.Name)), "with a reset");
                return "";
            });
        }
    }
}
