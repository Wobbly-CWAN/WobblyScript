using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // A pack of 1.2 sees core's and the mods' libraries as strict userdata, not as tables.
    internal static partial class GateCases
    {
        // The code runs, fails, and says exactly this.
        private static void Refuses(Rig rig, PackRuntime pack, string code, string text)
        {
            var result = rig.Eval(pack,
                "local here = false local ok, e = pcall(function() here = true " + code + " end) " +
                "return tostring(here) .. '|' .. tostring(ok) .. '|' .. tostring(e)");
            Check.That(result != null, code + ": " + rig.LastErrors());
            var got = result.String;
            Check.That(got.StartsWith("true|false|", StringComparison.Ordinal) && (text == null || got.EndsWith(text, StringComparison.Ordinal)),
                code + ": wanted \"" + text + "\", got " + got);
        }

        private static (Rig, PackRuntime) Libraries()
        {
            var rig = new Rig();
            rig.Approved.Add("strict/world.spawn");
            return (rig, rig.Load12("strict", "", Permits("world.spawn")));
        }

        private static List<ModuleDef> CoreLibraries(Rig rig) => rig.S.Modules.All
            .Where(d => d.Owner == ModuleRegistry.CoreOwner && !d.Functions.ContainsKey(d.Name) && d.Fits(Side.Server, rig.Host.Session))
            .Concat(CoreApi.NewLibraries)
            .ToList();

        // The functions a 1.2 pack has of a library: in core a value takes the place of the function of its name.
        private static IEnumerable<KeyValuePair<string, ModuleFn>> In12(ModuleDef def) =>
            def.Functions.Where(f => !CoreApi.NewFacts.ContainsKey(def.Name + "." + f.Key));

        // Core's libraries that are still there for a 1.2 pack but have no functions any more.
        private static bool GoneIn12(string library) => library == "events" || library == "timer" || library == "addons";

        private static void LibraryCases(List<GateCase> list)
        {
            Add(list, "LB1", () =>
            {
                var (rig, pack) = Libraries();
                var libraries = CoreLibraries(rig);
                Check.That(libraries.Count >= 10, "only " + libraries.Count + " libraries");
                Refuses(rig, pack, "local _ = world.spwan", "world has no member 'spwan', did you mean 'spawn'?");
                foreach (var def in libraries.Where(d => d.Name != "settings"))     // its own words: SE1
                {
                    // A library that 1.2 emptied has nothing to suggest; ON1 has what its old names say.
                    if (!GoneIn12(def.Name))
                    {
                        var first = def.Functions.Keys.OrderBy(n => n, StringComparer.Ordinal).First();
                        var near = first + first[first.Length - 1];
                        Refuses(rig, pack, "local _ = " + def.Name + "." + near,
                            def.Name + " has no member '" + near + "', did you mean '" + first + "'?");
                    }
                    Refuses(rig, pack, "local _ = " + def.Name + ".zzzzzzzz", def.Name + " has no member 'zzzzzzzz'");
                    Refuses(rig, pack, "local _ = " + def.Name + "[1]", def.Name + " has no member '1'");
                }
                // A name that shares no letter is no suggestion.
                Refuses(rig, pack, "local _ = color.red.a", "color has no member 'a'");
                Refuses(rig, pack, "local _ = position.new(0, 0, 0).w", "position has no member 'w', did you mean 'yaw'?");
                return libraries.Count + " libraries";
            });

            Add(list, "LB2", () =>
            {
                var (rig, pack) = Libraries();
                Refuses(rig, pack, "world.x = 1", "world can't be changed");
                Refuses(rig, pack, "world.spawn = nil", "world can't be changed");
                Refuses(rig, pack, "rawset(world, 'x', 1)", null);
                Says(rig, pack, "return type(world) .. ' ' .. type(world.spawn) .. ' ' .. tostring(world.spawn == world.spawn) .. ' ' .. tostring(world)",
                    "userdata function true world", "after");
                Says(rig, pack, "return (world.spawn('flag', position.new(0, 0, 0))) ~= nil", "true", "spawn after");
                Check.Equal(1, rig.Host.Objects.Count, "spawned");
                return "";
            });

            Add(list, "LB3", () =>
            {
                var rig = new Rig();
                int ran = 0;
                rig.Module("test.lib").Function("go", c => ran++);
                rig.Approved.Add("strict/world.spawn");
                var pack = rig.Load12("strict", "", Uses(("test.lib", 1)) + Permits("world.spawn"));
                Refuses(rig, pack, "players:all()", "call it with '.' like players.all(...)");
                Refuses(rig, pack, "world:spawn('flag', 0, 0, 0)", "call it with '.' like world.spawn(...)");
                Check.Equal(0, rig.Host.Objects.Count, "spawned");
                Refuses(rig, pack, "local lib = use('test.lib') lib:go()", "call it with '.' like test.lib.go(...)");
                Check.Equal(0, ran, "runs with ':'");
                Says(rig, pack, "use('test.lib').go() return 'ran'", "ran", "with '.'");
                Check.Equal(1, ran, "runs with '.'");
                return "";
            });

            Add(list, "LB4", () =>
            {
                var rig = new Rig();
                rig.Module("test.lib").Function("go", c => { });
                var pack = rig.Load12("strict", "", Uses(("test.lib", 1)));
                // Core's libraries of 1.2 aren't in the registry, their names are core's all the same.
                foreach (var name in new[] { "position", "color" })
                    Check.Equal(name + " is a core name", rig.S.Modules.Register(new ModuleDef { Name = name, Major = 1, Owner = "testmod" }), name);
                Refuses(rig, pack, "local _ = use('test.lib').og", "test.lib has no member 'og', did you mean 'go'?");
                Refuses(rig, pack, "use('test.lib').x = 1", "test.lib can't be changed");
                foreach (var name in new[] { "world", "color", "position" })
                    Refuses(rig, pack, "use('test.lib').go(" + name + ")", "the library " + name + " can't be passed");
                Says(rig, pack, "local a, b = use('test.lib'), use('test.lib') " +
                    "return tostring(a == b) .. ' ' .. tostring(a)", "true test.lib", "twice");
                return "";
            });

            Add(list, "LB5", () =>
            {
                var (rig, pack) = Libraries();
                rig.OldNamesOnPurpose = true; // reads every library name, log.* too
                int functions = 0;
                foreach (var def in CoreLibraries(rig).Where(d => !GoneIn12(d.Name)))
                    foreach (var name in In12(def).Select(f => f.Key))
                    {
                        var f = rig.Eval(pack, "return " + def.Name + "." + name);
                        Check.That(f != null && pack.Charged.Contains(f.Callback), def.Name + "." + name + " isn't among the charged");
                        functions++;
                    }
                var world = rig.Eval(pack, "return world").UserData.Object;
                pack.Guard.Arm(1000, 10_000, long.MaxValue, long.MaxValue);
                for (int i = 0; i < 10; i++)
                    LibraryDescriptor.Instance.Index(pack.Script, world, DynValue.NewString("spawn"), false);
                long charged = pack.Guard.Used;
                pack.Guard.Disarm();
                Check.Equal(10L, charged, "charges for ten reads");

                rig.Host.Logs.Clear();
                Check.That(rig.Eval(pack, "print('here') while true do local _ = world.spawn end") == null, "the loop ended");
                Check.That(rig.Host.Logged("[strict] here"), "didn't get there: " + rig.LastErrors());
                rig.Expect("eval aborted");
                rig.NextCallWorks(pack);
                return functions + " functions";
            });

            Add(list, "LB6", () =>
            {
                var rig = new Rig();
                const string count = "local n = 0 for _ in pairs(world) do n = n + 1 end ";
                var old = rig.Start(Rig.Dir12("older", "", runtime: "1.1"));
                Check.That(old != null, "didn't start: " + rig.Last.Reason);
                var strict = rig.Load12("newer", "");
                Says(rig, old, count + "return type(world) .. ' ' .. tostring(n > 5)", "table true", "1.1");
                Refuses(rig, strict, count, null);
                Says(rig, strict, "return type(world)", "userdata", "1.2");
                return "";
            });
        }
    }
}
