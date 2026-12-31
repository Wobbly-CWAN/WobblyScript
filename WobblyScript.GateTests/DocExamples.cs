using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group DOC: every Lua example in the README loads and runs as written. Not named GateCases*, so that the in-game
    // self-test, which has no README, doesn't compile it.
    internal static partial class GateCases
    {
        private const int DocExamples = 6;

        private sealed class Example
        {
            /// <summary>The json block before it, or null.</summary>
            public string Manifest;
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        // A lua block names its file in its first line; shared/ files belong to the server/main.lua that follows.
        private static List<Example> Examples(string readme)
        {
            var found = new List<Example>();
            var next = new Example();
            foreach (Match block in Regex.Matches(readme.Replace("\r", ""), "^```(\\w+)\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline))
            {
                string language = block.Groups[1].Value, text = block.Groups[2].Value;
                if (language == "json" && text.Contains("\"wobblyscript\"")) next.Manifest = text;
                if (language != "lua") continue;
                var file = Regex.Match(text, "^-- ((server|shared)/\\S+\\.lua)\n");
                Check.That(file.Success, "a Lua example without its file in the first line: " + text.Split('\n')[0]);
                next.Files[file.Groups[1].Value] = text;
                if (file.Groups[1].Value != "server/main.lua") continue;
                found.Add(next);
                next = new Example();
            }
            Check.That(next.Files.Count == 0, "a shared/ example with no server/main.lua after it");
            return found;
        }

        private static void RunExample(Example example, int number)
        {
            var manifest = example.Manifest ?? Rig.Manifest("example" + number, runtime: "1.2");
            var id = Regex.Match(manifest, "\"id\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            var memory = example.Files.ToDictionary(f => f.Key, f => Encoding.UTF8.GetBytes(f.Value), StringComparer.Ordinal);
            memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(manifest);

            var rig = new Rig();
            var frozen = new List<uint>();
            var admin = rig.Module("mymod.admin", 1, "mymod.admin.manage", "Freeze players");
            admin.Function("freeze", c => frozen.Add(c.Args.PlayerId(0).Value));
            admin.Event("frozen");
            rig.Approved.Add(id + "/mymod.admin.manage");
            rig.Approved.Add(id + "/world.spawn");
            rig.Host.AddPlayer(2, "Bob", true);
            string at = "example " + number + " (" + id + "): ";

            var pack = rig.Start(new PackDir { Id = id, Folder = id, Where = "README.md", Memory = memory });
            Check.That(pack != null, at + "didn't start: " + rig.Last.Reason);
            rig.Run(300);       // long enough for the examples' waits and timers

            var modes = pack.Modes.Select(m => id + ":" + m.Id).ToList();
            foreach (var key in modes.DefaultIfEmpty("none"))
            {
                rig.S.RequestMode(key);
                rig.Run(300);
                Check.Equal(key, rig.S.ActiveMode?.Key ?? "none", at + "the mode");
                foreach (var command in pack.Commands)
                {
                    var answer = rig.S.Commands.Run(new[] { command.Name, "two words" }, 1, false, true, out bool error);
                    Check.That(!error, at + "cmd " + command.Name + ": " + answer);
                    rig.Idle();
                }
            }

            rig.Host.AddPlayer(3, "Cara", false);
            rig.Run(60);
            rig.Host.RemovePlayer(3);
            rig.Run(60);
            if (example.Manifest?.Contains("mymod.admin") == true)
            {
                Check.That(frozen.SequenceEqual(new uint[] { 2 }), at + "froze " + string.Join(",", frozen));
                admin.Raise("frozen", ScriptValue.PlayerWithId(2));
                rig.Idle();
                Check.That(rig.Host.Logged("Bob is frozen"), at + "didn't hear the event");
            }
            rig.S.RequestMode("none");
            rig.Run(10);
            Check.Equal(PackState.Running, pack.Info.State, at + "state");
            rig.S.StopAll("world unloading", true);

            var wrong = rig.Host.Logs.Where(l => !l.StartsWith("Info")).ToList();
            Check.That(wrong.Count == 0 && rig.Reports.Count == 0, at + string.Join(" | ", wrong.Take(3)));
        }

        static partial void CallsDocs(List<GateCase> list);
        static partial void CallExamples(List<GateCase> list);

        static partial void Docs(List<GateCase> list)
        {
            Add(list, "DOC1", () =>
            {
                string readme;
                using (var stream = typeof(Rig).Assembly.GetManifestResourceStream("README.md"))
                using (var reader = new System.IO.StreamReader(stream))
                    readme = reader.ReadToEnd();
                var examples = Examples(readme);
                Check.That(examples.Count >= DocExamples, "only " + examples.Count + " examples found");
                for (int i = 0; i < examples.Count; i++) RunExample(examples[i], i + 1);
                return examples.Count + " examples ran";
            });
            CallsDocs(list);
            CallExamples(list);
        }
    }
}
