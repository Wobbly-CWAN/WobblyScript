using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace WobblyScript.ApiCheck
{
    internal static class Program
    {
        private static readonly string Dll = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WobblyScript.dll");

        // None of these may be beside the program: API1 would prove nothing.
        private static readonly string[] Game =
            { "BepInEx", "Unity", "ModdingToolkit", "0Harmony", "Il2Cpp", "Assembly-CSharp", "HawkNetworking", "Utils" };

        private static int failed;

        private static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--write")
            {
                using (var dll = File.OpenRead(args[1])) File.WriteAllLines(args[2], Metadata.Public(dll));
                return 0;
            }
            var near = Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.dll").Select(Path.GetFileName)
                .Where(f => Game.Any(g => f.StartsWith(g, StringComparison.OrdinalIgnoreCase))).ToList();
            if (near.Count > 0)
            {
                Console.WriteLine("FAIL the output folder holds " + string.Join(", ", near));
                return 1;
            }
            Run("API1", Api1);
            Run("HT1", Ht1);
            Run("HT2", Ht2);
            Console.WriteLine("RESULT apicheck fail=" + failed);
            return failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Func<string> check)
        {
            try { Console.WriteLine("PASS " + name + " " + check()); }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine("FAIL " + name + " " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void Equal(string expected, string actual, string what)
        {
            if (expected != actual) throw new InvalidOperationException(what + ": expected " + expected + ", got " + actual);
        }

        private sealed class Lamp
        {
            public ScriptColor Color = new ScriptColor(255, 0, 0);
        }

        // A mod's test without the game: what it declares, listed.
        private static string Api1()
        {
            var module = ScriptModules.Offline("test.things", 1, "test.use");
            var thing = module.Thing<Lamp>("thing", l => true);
            thing.Position(l => new ScriptPosition(1, 2, 3));
            var light = module.Part<Lamp>("light");
            light.Property("color", l => ScriptValue.Of(l.Color), (l, set) =>
            {
                if (set.Color(out var c)) l.Color = c;
            });
            thing.Add(light, l => l);

            var d = module.Declared();
            var t = d.Things.Single();
            var p = d.Parts.Single();
            Equal("test.things 1 test.use", d.Name + " " + d.Major + " " + d.Grant, "the module");
            Equal("thing light True", t.Name + " " + string.Join(",", t.Parts) + " " + t.HasPosition, "the thing");
            Equal("light color True", p.Name + " " + string.Join(",", p.Members.Select(m => m.Name + " " + m.CanSet)), "the part");
            Equal("", string.Join(",", module.Problems), "problems");
            return "";
        }

        private static Stream Resource(string name) =>
            Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException("not embedded: " + name);

        private static SortedSet<string> Built()
        {
            using (var dll = File.OpenRead(Dll)) return Metadata.Public(dll);
        }

        // Host Tools 0.3.0 as released finds everything it uses.
        private static string Ht1()
        {
            var has = Built();
            SortedSet<string> uses;
#if NET6_0_OR_GREATER
            const string host = "HostTools.net6.0.dll";
#else
            const string host = "HostTools.net48.dll";
#endif
            using (var dll = Resource(host)) uses = Metadata.Uses(dll, "WobblyScript");
            foreach (var needed in new[] { "method WobblyScript.ScriptModules::Register", "method WobblyScript.ScriptModule::Function" })
                if (!uses.Any(u => u.Contains(needed + "(")))
                    throw new InvalidOperationException("didn't find " + needed + " among what Host Tools uses");
            var missing = uses.Where(u => !has.Contains(u)).ToList();
            if (missing.Count > 0) throw new InvalidOperationException("gone or changed: " + string.Join("; ", missing));
            return uses.Count + " references";
        }

        // Nothing public in 1.1.0 is lost or changed.
        private static string Ht2()
        {
            var has = Built();
            var old = new List<string>();
            using (var reader = new StreamReader(Resource("public-1.1.0.txt")))
                for (string line; (line = reader.ReadLine()) != null;) old.Add(line);
            var missing = old.Where(l => !has.Contains(l)).ToList();
            if (missing.Count > 0) throw new InvalidOperationException("lost or changed since 1.1.0: " + string.Join("; ", missing));
            var added = has.Except(old).ToList();
            foreach (var line in added) Console.WriteLine("  new: " + line);
            return old.Count + " of 1.1.0, " + added.Count + " new";
        }
    }
}
