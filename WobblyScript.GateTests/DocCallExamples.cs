using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ScriptCalls;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // DOC2: every example in docs/script-calls.md runs as written against the fake host. DOC3: what needs a permission
    // says so. Not named GateCases*, so that the in-game self-test, which has no docs, doesn't compile it.
    internal static partial class GateCases
    {
        private static List<string> LuaBlocks(string text) =>
            Regex.Matches(text, "^```lua\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)
                .Cast<Match>().Select(m => m.Groups[1].Value).ToList();

        // Whether the code calls (or, for an event or a field, names) this entry. A method or field is matched by its
        // member name alone: the code's variable can be anything.
        private static bool Uses(string code, CallsEntry e)
        {
            if (e.Kind == CallKind.Event) return code.Contains("events.on(\"" + e.Key.Substring("event ".Length) + "\"");
            int at = e.Key.IndexOfAny(new[] { ':', '.' });
            if (e.Kind == CallKind.Field) return Regex.IsMatch(code, @"\." + e.Key.Substring(at + 1) + @"\b");
            if (at >= 0 && e.Key[at] == ':') return Regex.IsMatch(code, ":" + e.Key.Substring(at + 1) + @"\(");
            return Regex.IsMatch(code, @"(?<![.:\w])" + Regex.Escape(e.Key) + (e.Key.EndsWith(".register", StringComparison.Ordinal) ? @"\{" : @"\("));
        }

        // Names the code writes that no entry has.
        private static IEnumerable<string> Unknown(string code, List<CallsEntry> entries)
        {
            var keys = new HashSet<string>(entries.Select(e => e.Key), StringComparer.Ordinal);
            var globals = new HashSet<string>(keys.Where(k => k.Contains(".") && !k.Contains(":")).Select(k => k.Split('.')[0]));
            globals.ExceptWith(new[] { "player", "area", "object" });
            foreach (Match m in Regex.Matches(code, @"(?<![.:\w])([a-z_]+)\.([a-z_]+)[({]"))
                if (globals.Contains(m.Groups[1].Value) && !keys.Contains(m.Groups[1].Value + "." + m.Groups[2].Value))
                    yield return m.Groups[1].Value + "." + m.Groups[2].Value;
            foreach (Match m in Regex.Matches(code, @":([a-z_]+)\("))
                if (!entries.Any(e => e.Key.EndsWith(":" + m.Groups[1].Value, StringComparison.Ordinal)) &&
                    !Allowlist.Names.Contains("string." + m.Groups[1].Value))
                    yield return ":" + m.Groups[1].Value;
            foreach (Match m in Regex.Matches(code, "events\\.on\\(\"([a-z_]+)\""))
                if (!keys.Contains("event " + m.Groups[1].Value)) yield return "event " + m.Groups[1].Value;
        }

        private static void RunCallExample(CallsEntry entry, string code, List<CallsEntry> entries, string at)
        {
            var needs = entries.Where(e => e.Needs != null && Uses(code, e)).Select(e => e.Needs).Distinct().ToList();
            bool load = Regex.IsMatch(code, @"\b(addons|modes|commands)\.register\{|\b(use|require)\(");
            var extra = "";
            if (needs.Count > 0) extra += ", \"grants\": [" + string.Join(",", needs.Select(n => "\"" + n + "\"")) + "]";
            if (code.Contains("modes.register{")) extra += ", \"modes\": [ { \"id\": \"round\", \"name\": \"Round\" } ]";
            if (code.Contains("settings.get(")) extra += ", \"settings\": [ { \"id\": \"gather\", \"name\": \"Gather\", \"type\": \"toggle\", \"default\": true } ]";
            if (code.Contains("use(\"hosttools.kick\"")) extra += ", \"optional\": { \"hosttools.kick\": 1 }";
            var manifest = Rig.Manifest("example", extra).Replace("\"wobblyscript\": \"0.1\"", "\"wobblyscript\": \"1.1\"");
            var memory = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [PackManifest.FileName] = Encoding.UTF8.GetBytes(manifest),
                ["server/main.lua"] = Encoding.UTF8.GetBytes(load ? code : Rig.AddOn(code)),
                ["shared/util.lua"] = Encoding.UTF8.GetBytes("return { greet = function(name) return \"Hi \" .. name end }"),
            };

            var rig = new Rig();
            foreach (var need in needs) rig.Approved.Add("example/" + Renamed(need));
            var host = rig.Host;
            host.AddPlayer(2, "Sam", true);
            host.AddPlayer(3, "Rio", false);
            foreach (uint id in new uint[] { 1, 2, 3 })
            {
                host.BodyIds[id] = (int)id;
                host.NewBody(id);
                host.Dress(id);
            }
            host.TeleportsNow = true;
            for (int i = 0; i < 4; i++) host.RespawnAnswers.Enqueue(null);
            host.FreeSpots.Add(new Vec3 { X = 1, Y = 2, Z = 3 });
            rig.Run(2);

            var pack = rig.Start(new PackDir { Id = "example", Folder = "example", Where = "docs/script-calls.md", Memory = memory });
            Check.That(pack != null, at + "didn't start: " + rig.Last.Reason);
            rig.Run(60);
            if (code.Contains("modes.register{"))
            {
                rig.S.RequestMode("example:round");
                rig.Run(60);
                rig.S.RequestMode("none");
                rig.Run(10);
            }
            foreach (var command in pack.Commands)
            {
                var answer = rig.S.Commands.Run(new[] { command.Name }, 1, false, true, out bool error);
                Check.That(!error, at + "cmd " + command.Name + ": " + answer);
                rig.Idle();
            }

            host.AddPlayer(4, "Kim", false);
            rig.Run(30);
            host.States[(2, PlayerState.Dead)] = true;
            rig.Run(30);
            host.States[(2, PlayerState.Dead)] = false;
            host.BodyIds[2] = 20;
            rig.Run(30);
            host.States[(3, PlayerState.Seated)] = true;
            rig.Run(30);
            host.States[(3, PlayerState.Seated)] = false;
            rig.Run(30);
            foreach (uint id in new uint[] { 1, 2, 3 }) host.Place(id, 500, 2, 500);
            rig.Run(30);
            host.RemovePlayer(4);
            rig.Run(2400);      // past the longest wait in an example
            Check.Equal(PackState.Running, pack.Info.State, at + "state");
            rig.S.StopAll("world unloading", true);

            var wrong = host.Logs.Where(l => !l.StartsWith("Info")).ToList();
            Check.That(wrong.Count == 0 && rig.Reports.Count == 0, at + string.Join(" | ", wrong.Take(3)));
            if (entry.Kind == CallKind.Event)
                Check.That(host.Banners.Count > 0 || host.Logged("[example]"), at + "the handler never showed anything");
        }

        static partial void CallExamples(List<GateCase> list)
        {
            Add(list, "DOC2", () =>
            {
                var entries = Calls("docs/script-calls.md").Sections.SelectMany(s => s.Entries).ToList();
                var every = new StringBuilder();
                int ran = 0;
                var wrong = new List<string>();
                foreach (var entry in entries)
                {
                    var blocks = LuaBlocks(entry.Text + "\n");
                    if (blocks.Count == 0 && entry.Kind != CallKind.Field) wrong.Add(entry.Key + " has no example");
                    foreach (var code in blocks)
                    {
                        every.Append(code);
                        var at = entry.Key + ": ";
                        int length = code.Split('\n').Count(l => l.Length > 0);
                        if (length < 2 || length > 10) wrong.Add(at + length + " lines");
                        if (!Uses(code, entry)) wrong.Add(at + "the example doesn't use it");
                        wrong.AddRange(Unknown(code, entries).Select(n => at + n + " is no call"));
                        foreach (Match m in Regex.Matches(code, "world\\.spawn\\(\"([a-z0-9_]+)\""))
                            if (!new Rig().Things.Any(t => t.Id == m.Groups[1].Value)) wrong.Add(at + "the fake host has no " + m.Groups[1].Value);
                        try
                        {
                            RunCallExample(entry, code, entries, at);
                            ran++;
                        }
                        catch (GateFailure e) { wrong.Add(e.Message); }
                    }
                }
                wrong.AddRange(entries.Where(e => e.Kind == CallKind.Field && !Uses(every.ToString(), e)).Select(e => e.Key + " is in no example"));
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return ran + " examples ran, " + entries.Count + " entries";
            });

            // Each gated call, in a pack that lists no grant, against the entry's "needs" line.
            Add(list, "DOC3", () =>
            {
                var calls = new (string Key, string Code)[]
                {
                    ("world.spawn", "select(2, world.spawn('flag', 0, 0, 0))"),
                    ("world.set_hour", "select(2, world.set_hour(9))"),
                    ("world.set_weather", "select(2, world.set_weather('rain'))"),
                    ("player:respawn", "select(2, players.all()[1]:respawn())"),
                    ("player:shake", "select(2, players.all()[1]:shake(1, 0.2))"),
                    ("object:move", "select(2, thing:move(1, 1, 1))"),
                    ("object:fix", "select(2, thing:fix())"),
                    ("object:loosen", "select(2, thing:loosen())"),
                };
                var entries = Calls("docs/script-calls.md").Sections.SelectMany(s => s.Entries).ToList();
                Check.Equal(string.Join(" ", calls.Select(c => c.Key).OrderBy(k => k, StringComparer.Ordinal)),
                    string.Join(" ", entries.Where(e => e.Needs != null).Select(e => e.Key).OrderBy(k => k, StringComparer.Ordinal)),
                    "the entries with a needs line");
                foreach (var call in calls)
                {
                    var needs = entries.First(e => e.Key == call.Key).Needs;
                    var rig = new Rig();
                    rig.Approved.Add("case/world.spawn");
                    var pack = rig.Load("case", "", ", \"grants\": [\"spawn\"]");
                    var scope = Open(pack, "yard");
                    In(rig, pack, scope, "thing = world.spawn('flag', 0, 0, 0)");
                    if (needs == "spawn") rig.Approved.Remove("case/world.spawn");
                    Says(rig, pack, call.Code, "not allowed");
                    rig.Expect("needs \"" + Renamed(needs) + "\"");
                }
                return calls.Length + " gated calls";
            });
        }
    }
}
