using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ScriptCalls;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // DOC2: every example in docs/script-calls.md names only what there is, and its own entry. DOC3: each runs. NEED1:
    // what needs a permission says so. Not named GateCases*, so that the in-game self-test, which has no docs, doesn't
    // compile it.
    internal static partial class GateCases
    {
        private static List<string> LuaBlocks(string text) =>
            Regex.Matches(text, "^```lua\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)
                .Cast<Match>().Select(m => m.Groups[1].Value).ToList();

        private static string NoComments(string code) => Regex.Replace(code, "--[^\n]*", "");

        // Whether the code calls (or, for an event or a field, names) this entry. A member of a class is matched by its
        // own name alone: the code's variable can be anything.
        private static bool Uses(string code, CallsEntry e)
        {
            code = NoComments(code);
            const string Start = @"(?<![.:\w])";
            var key = e.Kind == CallKind.Event ? e.Key.Substring("event ".Length) : e.Key;
            var member = key.Substring(key.LastIndexOfAny(new[] { '.', ':' }) + 1);
            switch (e.Kind)
            {
                case CallKind.Event:
                    return Regex.IsMatch(code, (e.Class == null ? Start + Regex.Escape(key) : @"(?<!\b(players|modes))\." + member) +
                        @":(connect|once)\(");
                case CallKind.Field:
                    // settings.your_id stands for whatever id the manifest has.
                    if (key == "settings.your_id") return Regex.IsMatch(code, Start + @"settings\.[a-z_]");
                    return Regex.IsMatch(code, (e.Class == null ? Start + Regex.Escape(key) : @"\." + member) + @"\b");
                case CallKind.Call:
                    return Regex.IsMatch(code, (key.Contains(":") ? ":" + member : Start + Regex.Escape(key)) + @"[({]");
                default:
                    return false;
            }
        }

        // Names the code writes that a 1.2 pack doesn't have.
        private static IEnumerable<string> Unknown(string code)
        {
            code = Regex.Replace(NoComments(code), "\"[^\"\n]*\"", "\"\"");
            var names = NameList().Select(n => n.Name.Split(' ')).ToList();
            var libraries = LibraryNames();
            var full = new HashSet<string>(names.Where(n => n[0] != "library").Select(n => n[1]), StringComparer.Ordinal);
            HashSet<string> Members(string kind) =>
                new HashSet<string>(names.Where(n => n[0] == kind).Select(n => Split(n[1]).Member), StringComparer.Ordinal);
            var methods = Members("method");
            var events = Members("event");

            foreach (Match m in Regex.Matches(code, @"(?<![.:\w])([a-z_]+)\.([a-z_]+)"))
                if (libraries.Contains(m.Groups[1].Value) && m.Groups[1].Value != "settings" && !full.Contains(m.Value))
                    yield return m.Value;
            // 1.1's names, also those of libraries that are gone.
            foreach (var row in OldNames.Rows.Where(r => r.Kind == OldNames.Kind.Gone))
            {
                var old = row.Where.Length == 0 ? row.Old : row.Where + "." + row.Old;
                if (!full.Contains(old) && Regex.IsMatch(code, @"(?<![.:\w])" + Regex.Escape(old) + @"[({]")) yield return old;
            }
            foreach (Match m in Regex.Matches(code, @":([a-z_]+)[({]"))
                if (!methods.Contains(m.Groups[1].Value) && !Allowlist.Names.Contains("string." + m.Groups[1].Value))
                    yield return ":" + m.Groups[1].Value;
            foreach (Match m in Regex.Matches(code, @"\.([a-z_]+):(connect|once)\("))
                if (!events.Contains(m.Groups[1].Value)) yield return "event " + m.Groups[1].Value;
        }

        private static List<SpawnRow> RealThings() =>
            SpawnTsv("spawnables.tsv").Rows.Select(r => Rig.Thing(r[0], r[1], r[2], r[4], r[3])).ToList();

        // The one area a pack made, so that a thing can be put into it.
        private static AreaRef FirstArea(Rig rig) => ((List<AreaRef>)typeof(AreaTable)
            .GetField("areas", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rig.S.Areas)).FirstOrDefault();

        private static void RunCallExample(CallsEntry entry, string code, List<CallsEntry> entries, string at)
        {
            var used = entries.Where(e => e.Kind != CallKind.Class && Uses(code, e)).ToList();
            var needs = used.SelectMany(e => e.Needs).Distinct().ToList();
            var extra = Permits(needs.ToArray());
            if (code.Contains("modes.register{")) extra += ", \"modes\": [ { \"id\": \"round\", \"name\": \"Round\" } ]";
            var settings = Regex.Matches(NoComments(code), @"(?<![.:\w])settings\.([a-z_]+)").Cast<Match>()
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            if (settings.Count > 0)
                extra += ", \"settings\": [" + string.Join(",", settings.Select(s => "{ \"id\": \"" + s + "\", \"name\": \"" + s +
                    "\", \"type\": \"number\", \"min\": 1, \"max\": 20, \"default\": 1 }")) + "]";
            if (code.Contains("use(\"hosttools\"")) extra += ", \"optional\": { \"hosttools\": 1 }";
            var memory = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [PackManifest.FileName] = Encoding.UTF8.GetBytes(Rig.Manifest("example", extra)),
                ["server/main.lua"] = Encoding.UTF8.GetBytes(code),
                ["shared/util.lua"] = Encoding.UTF8.GetBytes("return { greet = function(name) return \"Hi \" .. name end }"),
            };

            var rig = new Rig();
            rig.Things.Clear();
            rig.Things.AddRange(RealThings());
            foreach (var need in needs) rig.Approved.Add("example/" + need);
            var host = rig.Host;
            host.CheatsOn = used.Any(e => e.Cheats);
            host.AddPlayer(2, "Sam", true);
            host.AddPlayer(3, "Rio", false);
            foreach (uint id in new uint[] { 1, 2, 3 })
            {
                host.BodyIds[id] = (int)id;
                host.NewBody(id);
                host.Dress(id);
            }
            host.TeleportsNow = true;
            host.GroundRule = (x, y, z) => (null, y);
            for (int i = 0; i < 4; i++) host.RespawnAnswers.Enqueue(null);
            host.FreeSpots.Add(new Vec3 { X = 1, Y = 2, Z = 3 });

            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) rig.Frame();
            }

            Run(2);
            var pack = rig.Start(new PackDir { Id = "example", Folder = "example", Where = "docs/script-calls.md", Memory = memory });
            Check.That(pack != null, at + "didn't start: " + rig.Last.Reason);
            Run(60);
            if (code.Contains("modes.register{"))
            {
                rig.S.RequestMode("example:round");
                // modes.stop comes after a minute in one example.
                Run(code.Contains("modes.stop(") ? 4500 : 60);
                rig.S.RequestMode("none");
                Run(10);
            }
            foreach (var command in pack.Commands)
            {
                var answer = rig.S.Commands.Run(new[] { command.Name }, 1, false, true, out bool error);
                Check.That(!error, at + "cmd " + command.Name + ": " + answer);
                Run(30);
            }
            var area = FirstArea(rig);
            var thing = host.Objects.Values.FirstOrDefault(o => o.Alive);
            if (area != null && thing != null && used.Any(e => e.Key.StartsWith("event area.object_", StringComparison.Ordinal)))
            {
                thing.X = (float)area.X;
                thing.Z = (float)area.Z;
                if (area.Box) thing.Y = (float)area.Y;
                Run(30);
                thing.X += 1000;
                Run(30);
            }

            host.AddPlayer(4, "Kim", false);
            Run(30);
            foreach (uint id in new uint[] { 1, 2 })
            {
                host.States[(id, PlayerState.Dead)] = true;
                Run(30);
                host.States[(id, PlayerState.Dead)] = false;
                host.BodyIds[id] = (int)id * 10;
                Run(30);
                host.States[(id, PlayerState.Seated)] = true;
                Run(30);
                host.States[(id, PlayerState.Seated)] = false;
                Run(30);
            }
            foreach (uint id in new uint[] { 1, 2, 3 }) host.Place(id, 500, 2, 500);
            Run(30);
            host.RemovePlayer(3);
            host.RemovePlayer(4);
            Run(2400);      // past the longest wait in an example
            Check.Equal(PackState.Running, pack.Info.State, at + "state");
            rig.S.StopAll("world unloading", true);

            var wrong = host.Logs.Where(l => !l.StartsWith("Info")).ToList();
            Check.That(wrong.Count == 0 && rig.Reports.Count == 0, at + string.Join(" | ", wrong.Take(3)));
            if (entry.Kind == CallKind.Event)
                Check.That(host.Banners.Count > 0 || host.Logged("[example]"), at + "the handler never showed anything");
        }

        // Each entry's examples, and what is wrong with them.
        private static int EachExample(List<CallsEntry> entries, Action<CallsEntry, string> check)
        {
            var wrong = new List<string>();
            int count = 0;
            foreach (var entry in entries.Where(e => e.Kind != CallKind.Class))
                foreach (var code in LuaBlocks(entry.Text + "\n"))
                {
                    count++;
                    try { check(entry, code); }
                    catch (GateFailure e) { wrong.Add(e.Message); }
                }
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return count;
        }

        static partial void CallExamples(List<GateCase> list)
        {
            Add(list, "DOC2", () =>
            {
                var entries = Page();
                var things = new HashSet<string>(RealThings().Select(t => t.Id), StringComparer.Ordinal);
                var without = entries.Where(e => e.Kind != CallKind.Class && LuaBlocks(e.Text + "\n").Count == 0).Select(e => e.Key).ToList();
                Check.That(without.Count == 0, "no example: " + string.Join(", ", without));
                int count = EachExample(entries, (entry, code) =>
                {
                    var wrong = new List<string>();
                    int length = code.Split('\n').Count(l => l.Length > 0);
                    if (length < 2 || length > 10) wrong.Add(length + " lines");
                    if (!Uses(code, entry)) wrong.Add("the example doesn't use it");
                    wrong.AddRange(Unknown(code).Select(n => n + " is no name"));
                    wrong.AddRange(Regex.Matches(code, "(world\\.spawn\\(|:drive\\()\"([a-z0-9_]+)\"").Cast<Match>()
                        .Where(m => !things.Contains(m.Groups[2].Value)).Select(m => "no kind " + m.Groups[2].Value));
                    Check.That(wrong.Count == 0, entry.Key + ": " + string.Join(", ", wrong));
                });
                return count + " examples, " + entries.Count + " entries";
            });

            // world.spawn's own retry, where somebody has only just arrived: the game's other answer comes first.
            Add(list, "PUT1", () =>
            {
                var code = LuaBlocks(Page().Single(e => e.Key == "world.spawn").Text).Single(b => b.Contains("put_flag"));
                var (rig, pack, scope) = Yard();
                rig.Host.SpawnAnswers.Enqueue("failed");
                rig.Host.SpawnAnswers.Enqueue("loading");
                In(rig, pack, scope, code);
                Play(rig, 7);
                // The host keeps every thing it made: the two that failed and the one that is there.
                Check.Equal("3|0", rig.Host.Objects.Count + "|" + rig.Host.SpawnAnswers.Count, "tries, answers left; " + rig.LastErrors());
                Says(rig, pack, "#world.objects()", "1");
                return "";
            });

            Add(list, "DOC3", () =>
            {
                var entries = Page();
                return EachExample(entries, (entry, code) => RunCallExample(entry, code, entries, entry.Key + ": ")) + " examples ran";
            });

            Add(list, "NEED1", Permissions);
        }

        // Every call that says it needs a permission, or answers true or why, in a pack that hasn't been allowed it.
        private static string Permissions()
        {
            const string Here = "position.new(0, 0, 0)", Player = "players.all()[1]";
            var calls = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["modes.start"] = "modes.start('round')",
                ["modes.stop"] = "modes.stop()",
                ["players.banner"] = "players.banner('x')",
                ["players.status"] = "players.status('x')",
                ["players.teleport"] = "players.teleport({" + Here + "})",
                ["player:banner"] = Player + ":banner('x')",
                ["player:status"] = Player + ":status('x')",
                ["player:teleport"] = Player + ":teleport(" + Here + ")",
                ["player:respawn"] = Player + ":respawn()",
                ["player:anchor"] = Player + ":anchor()",
                ["player:release"] = Player + ":release()",
                ["player:drive"] = Player + ":drive('golf_cart')",
                ["player:set_camera"] = Player + ":set_camera('player')",
                ["player:tint"] = Player + ":tint(color.red)",
                ["player:hide_outfit"] = Player + ":hide_outfit()",
                ["player:show_outfit"] = Player + ":show_outfit()",
                ["player:hide_icon"] = Player + ":hide_icon()",
                ["player:show_icon"] = Player + ":show_icon()",
                ["player:shake"] = Player + ":shake(1, 0.2)",
                ["player_data:set"] = Player + ".data:set('x', 1)",
                ["world.spawn"] = "world.spawn('flag', " + Here + ")",
                ["world.pieces"] = "world.pieces('flag', { " + Here + " })",
                ["world.light_column"] = "world.light_column(" + Here + ")",
                ["light_column:set_look"] = "column:set_look('red')",
                ["light_column:ding"] = "column:ding(" + Player + ")",
                ["world.set_hour"] = "world.set_hour(9)",
                ["world.set_weather"] = "world.set_weather(nil)",
                ["world.set_traffic"] = "world.set_traffic(false)",
                ["object:teleport"] = "thing:teleport(" + Here + ")",
                ["object:anchor"] = "thing:anchor()",
                ["object:release"] = "thing:release()",
                ["storage.set"] = "storage.set('x', 1)",
            };
            var entries = Page().Where(e => e.Kind == CallKind.Call &&
                (e.Needs.Count > 0 || e.Returns.SequenceEqual(new[] { "boolean", "string?" }))).ToList();
            var keys = entries.Select(e => e.Key).ToList();
            Check.That(keys.Count == calls.Count && !keys.Except(calls.Keys).Any(),
                "without a row: " + string.Join(", ", keys.Except(calls.Keys)) + "; a row for nothing: " +
                string.Join(", ", calls.Keys.Except(keys)));

            var all = CorePermissions.All.Select(p => p.Name).ToArray();
            var wrong = new List<string>();
            int asked = 0;
            foreach (var entry in entries)
            {
                // Refused with nothing and with any one of its line left out; not with exactly its line.
                var tries = new List<(string[] Allowed, bool Refused)> { (new string[0], entry.Needs.Count > 0) };
                tries.AddRange(entry.Needs.Select(left => (entry.Needs.Where(n => n != left).ToArray(), true)));
                tries.Add((entry.Needs.ToArray(), false));
                foreach (var (allowed, refused) in tries)
                {
                    var rig = new Rig();
                    rig.Host.CheatsOn = true;
                    rig.Approved.Add("case/world.spawn");
                    var pack = rig.Load("case", "", Permits(all) + ", \"modes\": [ { \"id\": \"round\", \"name\": \"Round\" } ]");
                    var scope = Open(pack, "yard");
                    In(rig, pack, scope, "thing = world.spawn('flag', " + Here + ") column = world.light_column(" + Here + ")");
                    rig.Approved.Clear();
                    foreach (var permission in allowed) rig.Approved.Add("case/" + permission);
                    int from = rig.Host.Logs.Count;
                    In(rig, pack, scope, "local _, why = " + calls[entry.Key] + " print('answer', why)");
                    var line = rig.Host.Logs.Skip(from).FirstOrDefault(l => l.Contains("] answer")) ?? "none";
                    asked++;
                    if (line.EndsWith("] answer " + Reasons.NotAllowed, StringComparison.Ordinal) != refused || line == "none")
                        wrong.Add(entry.Key + " with " + (allowed.Length == 0 ? "nothing" : string.Join(", ", allowed)) + ": " + line);
                }
            }
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return calls.Count + " calls, " + asked + " answers";
        }
    }
}
