using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a mod's C# has beside the declarations: a value changed by hand, refusals, lists.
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

            Add(list, "RL1", () =>
            {
                // Dev mode logs a mod's refusal once per line of script and reason; without it nothing is logged.
                foreach (bool dev in new[] { true, false })
                {
                    var rig = new Rig(options: new Options { DevMode = () => dev });
                    var m = rig.Module("test.things");
                    int n = 0;
                    m.Function("none", c => c.Return(ScriptValue.Nil, ScriptValue.Of("no thing called x")));
                    m.Function("no", c => c.Return(ScriptValue.Of(false), ScriptValue.Of("too soon")));
                    m.Function("count", c => c.Return(ScriptValue.Nil, ScriptValue.Of("wait " + ++n)));
                    m.Function("yes", c => c.Return(ScriptValue.Of(true), ScriptValue.Of("fine")));
                    m.Function("zero", c => c.Return(ScriptValue.Of(0), ScriptValue.Of("text")));
                    m.Function("alone", c => c.Return(ScriptValue.Nil));
                    m.Function("code", c => c.Return(ScriptValue.Of(false), ScriptValue.Of(3)));
                    var pack = rig.Load("things", "local t = use('test.things')\nfor i = 1, 3 do t.none() t.no() end\nt.none()\n" +
                        "for i = 1, 50 do t.count() end\nt.yes() t.zero() t.alone() t.code()\nr = tostring(t.no())", UsesThings);
                    var lines = rig.Host.Logs.Where(l => l.Contains("test.things.")).ToList();
                    if (!dev)
                    {
                        Check.Equal("", string.Join("|", lines), "without dev mode");
                        continue;
                    }
                    int Count(string part) => lines.Count(l => l.Contains(part));
                    Check.Equal("2 2 10 14", Count("none: no thing called x ") + " " + Count("no: too soon ") + " " + Count("count: wait ") + " " + lines.Count,
                        string.Join("|", lines));
                    Check.That(lines[0].StartsWith("Info [things] test.things.none: no thing called x ") && lines[0].Contains("main.lua:2"), lines[0]);
                }
                return "";
            });

            Add(list, "DC1", () =>
            {
                var w = Settable(new ThingWorld());
                Check.Equal("hue", string.Join(",", w.Module.Declared().Parts.SelectMany(p => p.Members).Where(x => x.HasReset).Select(x => x.Name)), "with a reset");
                return "";
            });

            Add(list, "MW1", () =>
            {
                var (w, pack, chair, lamp) = ChairAndLamp();
                Check.Equal("\"Chair 1\" has no light. It has: switch", w.Thing.Missing(chair, "light"), "a part it lacks");
                Refuses(w.Rig, pack, "local x = chair.light.color", w.Thing.Missing(chair, "light"));
                Check.Equal(null, w.Thing.Missing(lamp, "light"), "a part it has");
                Check.Equal(null, w.Thing.Missing(chair, null), "no part asked for");
                chair.Switch = null;
                Check.Equal("\"Chair 1\" has no light. It has no parts", w.Thing.Missing(chair, "light"), "no parts");
                chair.Alive = false;
                Check.Equal("thing is gone", w.Thing.Missing(chair, "light"), "a gone one");
                return "";
            });

            Add(list, "VA20", () =>
            {
                // A map's things in one list; what a script passes, and what an event carries, stay at the old limits.
                var w = new ThingWorld().Declare();
                w.Put("a", "Lamp");
                int size = 0;
                Func<ScriptValue> made = () =>
                {
                    var t = new ScriptTable();
                    for (int i = 1; i <= size; i++) t[i] = ScriptValue.Of(w.Thing, w.Items["a"]);
                    return ScriptValue.Of(t);
                };
                w.Module.Function("all", c => c.Return(made()));
                w.Module.Function("take", c => { });
                w.Module.Property("list", made);
                w.Module.Event("many");
                var pack = Holding(w);
                size = 5000;
                Says(w.Rig, pack, "return #lib.all() + #lib.list", "10000", "5,000 things");
                size = Limits.MaxGivenValues;
                Refuses(w.Rig, pack, "lib.all()", "test.things.all failed (see log)");
                Check.That(Reported(w.Rig).Contains("too many values (max " + Limits.MaxGivenValues + ")"), Reported(w.Rig));
                Refuses(w.Rig, pack, "local t = {} for i = 1, 513 do t[i] = 1 end lib.take(t)", "too many keys in a table (max 512)");
                size = 513;
                Refuses(w.Rig, pack, "lib.take(lib.all())", "too many keys in a table (max 512)");
                return "";
            });

            Add(list, "VA21", () =>
            {
                // An event is no answer to a waiting script: its tables keep the old limit.
                var w = new ThingWorld();
                w.Module.Event("many");
                var pack = Holding(w);
                In(w.Rig, pack, Open(pack, "s"), "lib.many:connect(function(t) print('heard', #t) end)");
                foreach (int size in new[] { Limits.MaxTableKeys, Limits.MaxTableKeys + 1 })
                {
                    var t = new ScriptTable();
                    for (int i = 1; i <= size; i++) t[i] = ScriptValue.Of(true);
                    w.Module.Raise("many", ScriptValue.Of(t));
                    w.Rig.Idle();
                }
                Check.Equal(1, w.Rig.Host.LogCount("] heard "), "handler runs; " + w.Rig.LastErrors());
                Check.That(w.Rig.Host.Logged("] heard 512"), "512 keys: " + w.Rig.LastErrors());
                Check.That(Reported(w.Rig).Contains("too many keys in a table (max 512)"), Reported(w.Rig));
                return "";
            });

            Add(list, "NR1", () =>
            {
                var rig = new Rig();
                foreach (var name in new[]
                    { "hosttools", "a", new string('a', 32), "my_mod2", "t.other", "mine.world", "a." + new string('b', 62) })
                {
                    var m = rig.Module(name);
                    Check.That(m.Registered, name + ": " + m.Problem);
                    if (name == "hosttools") m.Function("hello", c => c.Return(ScriptValue.Of("hi")));
                }
                var pack = rig.Load("p", "", Uses(("hosttools", 1)));
                Says(rig, pack, "use('hosttools').hello()", "hi");
                return "";
            });

            Add(list, "NR2", () =>
            {
                var rig = new Rig();
                foreach (var name in new[]
                    { "Host", "2fast", "_x", "my-mod", "x.", "", null, new string('a', 33), "a." + new string('b', 63) })
                {
                    var m = rig.Module(name);
                    Check.That(!m.Registered, name + " was registered");
                    Check.Equal("a module name is one word like mymod (at most 32 characters), or lowercase words with dots " +
                        "like mymod.admin (at most 64)", m.Problem, name ?? "null");
                }
                return "";
            });

            Add(list, "NR3", () =>
            {
                var rig = new Rig();
                var globals = rig.Load("case", "").Script.Globals.Keys.Select(k => k.String)
                    .Where(k => Regex.IsMatch(k, "^[a-z][a-z0-9_]{0,31}\\z"));
                var names = ModuleRegistry.Reserved.Concat(ModuleRegistry.LuaNames).Concat(globals)
                    .Where(n => Regex.IsMatch(n, "^[a-z]")).Distinct().ToList();
                foreach (var name in names)
                {
                    var expected = name + (ModuleRegistry.Reserved.Contains(name) ? " is a core name" : " is one of Lua's own names");
                    foreach (var major in new[] { 1, 7 })
                    {
                        Check.Equal(expected, rig.Module(name, major).Problem, name);
                        Check.Equal(expected, ScriptModules.Offline(name, major).Problem, name + " offline");
                    }
                }
                foreach (var word in ModuleRegistry.Reserved)
                {
                    var expected = "names starting with " + word + ". are WobblyScript's own";
                    Check.Equal(expected, rig.Module(word + ".x").Problem, word + ".x");
                    Check.Equal(expected, ScriptModules.Offline(word + ".x", 1).Problem, word + ".x offline");
                }
                return names.Count + " names";
            });

            Add(list, "NR4", () =>
            {
                const string wrong = "the permission's name must start with hosttools. like the module's";
                var rig = new Rig();
                var tools = rig.Module("hosttools", grant: "hosttools.kick");
                Check.That(tools.Registered, tools.Problem);
                int major = 2;
                foreach (var grant in new[] { "kick", "other.kick", "hosttoolsx.kick", "world.spawn" })
                {
                    Check.Equal(wrong, rig.Module("hosttools", major++, grant).Problem, grant);
                    int reports = rig.Reports.Count;
                    tools.Permission(grant, "x");
                    Check.Equal(reports + 1, rig.Reports.Count, grant + " reports");
                    Check.Equal(wrong, rig.Reports[reports].Error.Message, grant);
                }
                int before = rig.Reports.Count;
                tools.Permission("hosttools.ban", "x");
                Check.Equal(before, rig.Reports.Count, "a permission of its own");
                return "";
            });

            Add(list, "NR5", () =>
            {
                var rig = new Rig();
                string As(string owner, string name, int major = 1) => rig.Module(name, major, owner: owner).Problem;
                string Belongs(string word) =>
                    word + " and the names that start with " + word + ". belong to A: use your own mod's name";
                Check.Equal(null, As("A", "tools"), "A tools");
                Check.Equal("tools 1 is already registered by A", As("B", "tools"), "B tools 1");
                Check.Equal(Belongs("tools"), As("B", "tools", 2), "B tools 2");
                Check.Equal(Belongs("tools"), As("B", "tools.x"), "B tools.x");
                Check.Equal(null, As("A", "tools", 2), "A tools 2");
                Check.Equal(null, As("A", "tools.x"), "A tools.x");
                Check.Equal(null, As("A", "kit.x"), "A kit.x");
                Check.Equal(Belongs("kit"), As("B", "kit"), "B kit");
                Check.Equal(null, As("B", "kit.y"), "B kit.y");
                return "";
            });

            Add(list, "NR6", () =>
            {
                var rig = new Rig();
                rig.Module("kick").Function("kick", c => { });
                var pack = rig.Load("p", "", Uses(("kick", 1)));
                Refuses(rig, pack, "use('kick'):kick()", "call it with '.' like kick.kick(...)");
                return "";
            });

            Add(list, "HT3", () =>
            {
                var rig = new Rig();
                foreach (var name in new[] { "hosttools.info", "hosttools.emotes", "hosttools.kick", "hosttools.ban" })
                {
                    var m = rig.Module(name, owner: "Host Tools");
                    Check.That(!m.Registered, name + " registered");
                    Check.Equal("Host Tools' script calls are for WobblyScript 1.1: update Host Tools to 0.4.0 or newer", m.Problem, name);
                    m.Function("go", c => { });
                    m.Event("done");
                    m.Permission(null, "everything");
                    m.Raise("done");
                }
                Check.Equal(0, rig.S.Modules.Named("hosttools.kick").Count(), "kept");
                Check.That(rig.Module("t.other").Registered, "another mod's module");
                return "";
            });

            Add(list, "HT4", () =>
            {
                var rig = new Rig();
                string Reason(string module)
                {
                    Check.That(rig.Start(Rig.Dir("case", "", Uses((module, 1)))) == null, "started with " + module);
                    return rig.Last.Reason;
                }
                string Note()
                {
                    var dir = Rig.Dir("case", "", Uses(("hosttools", 1)));
                    dir.Bundled = true;
                    return UsesCheck.HiddenNote(Rig.Info(dir), rig.S.Modules);
                }
                Check.Equal("needs Host Tools, which isn't installed", Reason("hosttools"), "nothing there");
                Check.Equal("case needs Host Tools.", Note(), "not listed");
                Check.That(rig.Module("hosttools.info").Registered, "another mod's module by an old name");
                Check.Equal("needs Host Tools, which isn't installed", Reason("hosttools"), "another mod's old name");
                rig.Module("hosttools.kick", owner: "Host Tools");
                Check.Equal("needs Host Tools 0.4.0 or newer, an older one is installed", Reason("hosttools"), "an old one there");
                Check.Equal(null, Note(), "listed");
                foreach (var name in new[] { "hosttools.info", "hosttools.emotes", "hosttools.kick", "hosttools.ban" })
                {
                    Check.Equal(name + " is part of hosttools since 1.2: write \"uses\": { \"hosttools\": 1 }", Reason(name), name);
                    Check.That(rig.Start(Rig.Dir("case", "", ", \"optional\": { \"" + name + "\": 1 }")) == null, "started with optional " + name);
                    Check.Equal(name + " is part of hosttools since 1.2: write \"optional\": { \"hosttools\": 1 }", rig.Last.Reason, "optional " + name);
                }
                Check.Equal("needs t.none 1, which isn't installed", Reason("t.none"), "another mod's");
                return "";
            });

            Add(list, "HT5", () =>
            {
                var rig = new Rig();
                foreach (var name in ModuleRegistry.OldHostTools) Check.That(!rig.Module(name, owner: "Host Tools").Registered, name + " registered");
                var tools = rig.Module("hosttools", grant: "hosttools.kick", owner: "Host Tools");
                Check.That(tools.Registered, tools.Problem);
                tools.Function("hello", c => c.Return(ScriptValue.Of("hi")));
                rig.Approved.Add("p/hosttools.kick");
                var pack = rig.Load("p", "", Uses(("hosttools", 1)) + ", \"permissions\": [\"hosttools.kick\"]");
                Says(rig, pack, "use('hosttools').hello()", "hi");
                return "";
            });
        }
    }
}
