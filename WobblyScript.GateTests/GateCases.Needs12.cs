using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Permissions for single calls of a mod: ScriptModule.Permission and ScriptMember.Needs.
    internal static partial class GateCases
    {
        private const string UseGates = "t.gate.use";

        private sealed class NeedsGate
        {
            public bool Open = false, Gone = false;
        }

        // A function, a method and a settable property that need the permission, and a method that needs none.
        private sealed class GateMod
        {
            public readonly NeedsGate Gate = new NeedsGate();
            /// <summary>What the mod's code did, in order.</summary>
            public readonly List<string> Ran = new List<string>();

            public void Declare(ScriptModule m, bool needs = true)
            {
                if (needs) m.Permission(UseGates, "use the gates");
                var thing = m.Thing<NeedsGate>("gate", g => !g.Gone);
                var button = m.Part<NeedsGate>("button");
                var door = m.Part<NeedsGate>("door");
                var press = button.Method("press", (g, call) => Done("press", call));
                var open = door.Property("is_open", g => ScriptValue.Of(g.Open), (g, set) =>
                {
                    if (!set.Flag(out var on)) return;
                    g.Open = on;
                    Ran.Add(on ? "open" : "shut");
                });
                thing.Method("ring", (g, call) =>
                {
                    thing.SetByScript(g, "door.is_open", ScriptValue.Of(true));
                    Done("ring", call);
                });
                thing.Add(button, g => g);
                thing.Add(door, g => g);
                m.Function("find", c => c.Return(ScriptValue.Of(thing, Gate)));
                m.Function("kick", c => Done("kick", c));
                if (!needs) return;
                m.Function("kick").Needs(UseGates);
                press.Needs(UseGates);
                open.Needs(UseGates);
            }

            private void Done(string what, ScriptCall call)
            {
                Ran.Add(what);
                call.Return(ScriptValue.Of(true));
            }
        }

        private static string GateUses() => Uses(("t.gate", 1)) + Permits(UseGates);

        // A rig with the module, and a 1.2 pack that holds it as m and the gate as g.
        private static (Rig, GateMod, PackRuntime) Gates(string main = "", string id = "case", string extra = null)
        {
            var rig = new Rig();
            var mod = new GateMod();
            mod.Declare(rig.Module("t.gate"));
            var pack = rig.Load12(id, "m = use('t.gate') g = m.find() " + main, extra ?? GateUses());
            return (rig, mod, pack);
        }

        private static string Text(Rig rig, PackRuntime pack, string code)
        {
            var result = rig.Eval(pack, code);
            Check.That(result != null, "didn't run: " + code + "; " + rig.LastErrors());
            return result.String;
        }

        // Each of the three calls in turn, and what it answered or raised.
        private const string AllThree = "local out = {} " +
            "local function add(...) out[#out + 1] = table.concat({ ... }, ' ') end " +
            "local a, b = m.kick() add(tostring(a), tostring(b)) " +
            "local c, d = g.button:press() add(tostring(c), tostring(d)) " +
            "local ok, e = pcall(function() g.door.is_open = true end) add(tostring(ok), tostring(e)) " +
            "return table.concat(out, ' | ')";

        private const string NotAllowedAll = "false not allowed | false not allowed | false eval:1: door.is_open: not allowed";
        private const string AllowedAll = "true nil | true nil | true nil";

        private static void Needs12(List<GateCase> list)
        {
            Add(list, "NE1", () =>
            {
                // Approved, but the manifest doesn't list it.
                var (bare, unused, other) = Gates(extra: Uses(("t.gate", 1)));
                bare.Approved.Add("case/" + UseGates);
                Check.Equal(NotAllowedAll, Text(bare, other, AllThree), "not in the manifest");
                Check.Equal("", string.Join(",", unused.Ran), "ran");
                Running(bare, other);

                var (rig, mod, pack) = Gates();
                Check.Equal(NotAllowedAll, Text(rig, pack, AllThree), "no tick");
                Check.Equal("", string.Join(",", mod.Ran), "ran without a tick");
                rig.Approved.Add("case/" + UseGates);
                Check.Equal(AllowedAll, Text(rig, pack, AllThree), "ticked");
                // The end of the eval puts the door back.
                Check.Equal("kick,press,open,shut", string.Join(",", mod.Ran), "ran with the tick");
                rig.Approved.Clear();
                mod.Ran.Clear();
                Check.Equal(NotAllowedAll, Text(rig, pack, AllThree), "taken back");
                Check.Equal("", string.Join(",", mod.Ran), "ran after the tick was taken back");
                Running(rig, pack);
                return "";
            });

            Add(list, "NE2", () =>
            {
                var (rig, _, pack) = Gates();
                Check.Equal("2 false not allowed", Text(rig, pack,
                    "return select('#', m.kick()) .. ' ' .. tostring((m.kick())) .. ' ' .. select(2, m.kick())"), "a function");
                Text(rig, pack, AllThree);
                Text(rig, pack, AllThree);
                Check.Equal(1, rig.Host.LogCount("needs \"" + UseGates + "\""), "lines; " + Lines(rig));
                Says(rig, "[case] t.gate.kick needs \"" + UseGates + "\": the host hasn't allowed \"" + UseGates + "\"");

                var (bare, _, other) = Gates(extra: Uses(("t.gate", 1)));
                Text(bare, other, AllThree);
                Text(bare, other, AllThree);
                Check.Equal(1, bare.Host.LogCount("needs \"" + UseGates + "\""), "lines; " + Lines(bare));
                Says(bare, "[case] t.gate.kick needs \"" + UseGates + "\" in the manifest's \"permissions\"");
                return "";
            });

            Add(list, "NE3", () =>
            {
                var (rig, mod, pack) = Gates("modes.register{ id = 'm', on_start = function() g.door.is_open = true end } " +
                    "modes.register{ id = 'n', on_start = function() g.door.is_open = true task.wait(1) g.door.is_open = nil end }");
                Check.Equal("false true", Text(rig, pack,
                    "local read = g.door.is_open g.door.is_open = nil return tostring(read) .. ' ' .. tostring(g.door.is_open == false)"),
                    "without the tick");

                rig.Approved.Add("case/" + UseGates);
                SwitchTo(rig, "case:m");
                rig.Approved.Clear();
                Check.Equal("true", Text(rig, pack, "return tostring(g.door.is_open)"), "read");
                Check.That(mod.Gate.Open, "the door was put back when the tick was taken back");
                SwitchTo(rig, "none");
                Check.That(!mod.Gate.Open, "not put back after the mode");

                rig.Approved.Add("case/" + UseGates);
                SwitchTo(rig, "case:m");
                rig.Approved.Clear();
                Text(rig, pack, "g.door.is_open = nil return ''");
                Check.That(mod.Gate.Open, "nil from another scope took the mode's value back");
                SwitchTo(rig, "none");

                // The mode takes its own value back without the tick.
                rig.Approved.Add("case/" + UseGates);
                SwitchTo(rig, "case:n");
                rig.Approved.Clear();
                Check.That(mod.Gate.Open, "not open");
                Play(rig, 1.5);
                Check.That(!mod.Gate.Open, "nil didn't take the value back; " + Lines(rig));
                return "";
            });

            Add(list, "NE5", () =>
            {
                const string wrong = "local out = {} " +
                    "local function add(f) local ok, e = pcall(f) out[#out + 1] = tostring(ok) .. ' ' .. tostring(e) end " +
                    "add(function() return m:kick() end) add(function() return g.button.press() end) " +
                    "return table.concat(out, ' | ')";
                const string gone = "local out = {} " +
                    "local function add(f) local ok, e = pcall(f) out[#out + 1] = tostring(ok) .. ' ' .. tostring(e) end " +
                    "add(function() return button:press() end) add(function() door.is_open = true end) " +
                    "return table.concat(out, ' | ')";
                var (rig, mod, pack) = Gates("button, door = g.button, g.door");
                var refusedWrong = Text(rig, pack, wrong);
                rig.Approved.Add("case/" + UseGates);
                Check.Equal(Text(rig, pack, wrong), refusedWrong, "'.' and ':'");
                Check.That(refusedWrong.Contains("call it with '.' like t.gate.kick") && refusedWrong.Contains("call it with ':'")
                    && !refusedWrong.Contains("not allowed"), refusedWrong);
                // A pack before 1.2 gets that error from the module's side of the call.
                var old = rig.Load("old", "", Uses(("t.gate", 1)));
                var dotted = Text(rig, old, "local ok, e = pcall(function() return use('t.gate', 1):kick() end) return tostring(e)");
                Check.That(dotted.Contains("t.gate.kick: call it with '.', not ':'"), dotted);

                mod.Gate.Gone = true;
                var allowedGone = Text(rig, pack, gone);
                rig.Approved.Clear();
                var refusedGone = Text(rig, pack, gone);
                Check.Equal(allowedGone, refusedGone, "on a gone thing");
                Check.That(!refusedGone.Contains("not allowed") && !refusedGone.Contains("true "), refusedGone);
                Check.Equal("", string.Join(",", mod.Ran), "ran");
                return "";
            });

            Add(list, "NE6", () =>
            {
                var (rig, mod, pack) = Gates("modes.register{ id = 'm', on_start = function() g:ring() end }",
                    extra: Uses(("t.gate", 1)));
                SwitchTo(rig, "case:m");
                Check.That(mod.Gate.Open, "the door didn't open; " + Lines(rig));
                Check.Equal("open,ring", string.Join(",", mod.Ran), "ran");
                SwitchTo(rig, "none");
                Check.That(!mod.Gate.Open, "not held");
                Running(rig, pack);
                return "";
            });

            Add(list, "NE7", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.gate", grant: "t.gate.all");
                m.Permission(null, "x");
                m.Permission("Bad", "x");
                m.Permission("other.use", "x");
                m.Permission("t.gate.all", "x");
                m.Permission(UseGates, null);
                m.Permission(UseGates, "again");
                rig.Module("world.mine").Permission("world.spawn", "x");

                m.Function("nope").Needs(UseGates).WhenGone().Hint("x");
                m.Function(null).Needs(UseGates);
                var thing = m.Thing<NeedsGate>("gate", g => true);
                thing.Event("moved").Needs(UseGates);
                thing.Property("size", g => ScriptValue.Of(1.0)).Needs(UseGates);
                m.Property("count", () => ScriptValue.Of(1.0)).Needs(UseGates);
                var ran = 0;
                m.Function("kick", c => { ran++; c.Return(ScriptValue.Of(true)); });
                m.Function("kick").Needs("t.gate.tpyo");
                var ban = thing.Method("ban", (g, c) => { });
                ban.Needs(UseGates).Needs(UseGates);

                const string only = ": only a function, a method or a property that can be set can need something";
                Check.Equal(string.Join("\n", new[]
                {
                    "t.gate permission : no name was given",
                    "t.gate permission Bad: a permission name is 1 to 64 characters of a-z, 0-9, '_', '.' and '-'",
                    "t.gate permission other.use: the permission's name must start with t. like the module's",
                    "t.gate permission t.gate.all: every call of the module needs it already",
                    "t.gate permission t.gate.use: it's declared already",
                    "world.mine permission world.spawn: the permission world.spawn is WobblyScript's own",
                    "t.gate.nope: the module has no such function",
                    "t.gate.: the module has no such function",
                    "t.gate.gate.moved" + only,
                    "t.gate.gate.size" + only,
                    "t.gate.count" + only,
                    "t.gate.kick: t.gate.tpyo isn't declared: call Permission first",
                    "t.gate.gate.ban: it needs t.gate.use already",
                }), string.Join("\n", rig.Reports.Select(r => r.What + ": " + r.Error.Message)), "complaints");
                Check.Equal(UseGates + "=" + UseGates,
                    string.Join(",", m.Declared().Permissions.Select(p => p.Name + "=" + p.Label)), "declared");

                // The tick is for the name that was meant.
                rig.Approved.Add("case/t.gate.all");
                rig.Approved.Add("case/" + UseGates);
                var pack = rig.Load12("case", "", Uses(("t.gate", 1)) + Permits("t.gate.all", UseGates));
                Check.Equal("false not allowed", Text(rig, pack,
                    "local a, b = use('t.gate').kick() return tostring(a) .. ' ' .. b"), "the mistyped one");
                Check.Equal(0, ran, "ran");
                return "";
            });

            Add(list, "NE8", () =>
            {
                var rig = new Rig();
                var gates = rig.Module("t.gate", grant: "t.gate.all", label: "everything about gates");
                gates.Permission(UseGates, "use the gates");
                rig.Module("t.door").Permission(UseGates, "use the doors");
                PackManifest Manifest(string extra) => Rig.Info(Rig.Dir12("case", "", extra)).Manifest;
                var both = Manifest(Uses(("t.gate", 1), ("t.door", 1)) + Permits("t.gate.all", UseGates, "t.none.x", "world.spawn"));

                var reg = rig.S.Modules;
                Check.Equal("t.gate.all=everything about gates|t.gate.use=use the doors, use the gates|world.spawn=" +
                    CorePermissions.Label("world.spawn"),
                    string.Join("|", Grants.Asked(both, reg).Select(a => a.Grant + "=" + a.Label)), "asked");
                Check.Equal("t.gate.use=use the gates", string.Join("|", Grants.Asked(Manifest(Uses(("t.gate", 1)) + Permits(UseGates)), reg)
                    .Select(a => a.Grant + "=" + a.Label)), "asked for one of the two");
                Check.Equal("t.none.x", string.Join("|", Grants.Unnamed(both, reg)), "unnamed");
                Check.Equal("False True True", Grants.CallsOnly("t.gate.all", reg) + " " + Grants.CallsOnly(UseGates, reg) + " " +
                    Grants.CallsOnly("world.spawn", reg), "calls only");
                var optional = Manifest(", \"optional\": { \"t.gate\": 1 }" + Permits("t.gate.all", UseGates));
                Check.Equal("True False", Grants.OptionalOnly(optional, "t.gate.all", reg) + " " +
                    Grants.OptionalOnly(optional, UseGates, reg), "optional only");
                return "";
            });

            Add(list, "NE9", () =>
            {
                const string said = "case/server/main.lua:3: this map has no thing called \"Match ball\"";
                const string need = "use('t.gate').need()";
                Rig Needing()
                {
                    var made = new Rig();
                    made.Module("t.gate").Function("need", c => c.Error("this map has no thing called \"Match ball\""));
                    return made;
                }

                var rig = Needing();
                var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function()\n\n" + need + "\nend }",
                    Uses(("t.gate", 1)));
                SwitchTo(rig, "case:m");
                Check.That(rig.S.ActiveMode == null, "the mode goes on; " + rig.LastErrors());
                Check.Equal("m stopped: " + said, string.Join("|", rig.Host.Feeds), "feed");
                Check.Equal(0, rig.Reports.Count, "the mod's log");
                Running(rig, pack);

                var top = Needing();
                top.Start(Rig.Dir12("case", "\n\n" + need, Uses(("t.gate", 1))));
                top.Idle();
                Check.That(top.Last.State != PackState.Running, "it started");
                Check.Equal("failed to load: " + said, top.Last.Reason, "state");
                Check.Equal(0, top.Reports.Count, "the mod's log");
                return "";
            });

            Add(list, "NE10", () =>
            {
                string Listed(ScriptDeclared d) => string.Join(",", d.Needs.Select(n => n.Path + "=" + n.Permission)) + " / " +
                    string.Join(",", d.Permissions.Select(p => p.Name + "=" + p.Label));
                var with = ScriptModules.Offline("t.gate", 1);
                new GateMod().Declare(with);
                Check.Equal("", string.Join("|", with.Problems), "problems");
                Check.Equal("kick=t.gate.use,button.press=t.gate.use,door.is_open=t.gate.use / t.gate.use=use the gates",
                    Listed(with.Declared()), "declared");
                var without = ScriptModules.Offline("t.gate", 1);
                new GateMod().Declare(without, needs: false);
                Check.Equal(" / ", Listed(without.Declared()), "without");
                Check.Equal(" / ", Listed(ScriptModules.Offline("Bad", 1).Declared()), "a refused module");
                return "";
            });
        }
    }
}
