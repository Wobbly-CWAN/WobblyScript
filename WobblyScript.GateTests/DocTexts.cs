using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ScriptCalls;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // DOC5, REA1, FOLD1, LIM1, TXT1 and PWM1: what the pages say, held to the code. Not named GateCases*, so that the
    // in-game self-test, which has no docs, doesn't compile it.
    internal static partial class GateCases
    {
        private const string LimitsOpening = "Limits:", UnmoddedOpening = "Vanilla players:", WhyOpening = "Why it can fail:";

        // The text of an entry before its example, one string per paragraph.
        private static List<string> Paragraphs(CallsEntry e) =>
            Regex.Split(Regex.Split(e.Text, "^#### ", RegexOptions.Multiline)[0], "\n\\s*\n")
                .Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

        private static string Paragraph(CallsEntry e, string opening) =>
            Paragraphs(e).FirstOrDefault(p => p.StartsWith(opening, StringComparison.Ordinal))?.Substring(opening.Length).Trim();

        private static IEnumerable<string> Ticked(string text) =>
            Regex.Matches(text, "`([^`]+)`").Cast<Match>().Select(m => m.Groups[1].Value);

        private static void PageTexts(List<GateCase> list)
        {
            // A car a player got into is no traffic any more: it doesn't drive on, and doesn't go once it's empty.
            Add(list, "CAR1", () =>
            {
                var said = Paragraphs(Page().Single(e => e.Key == "world.set_traffic"));
                Check.That(said.Any(p => p.Contains("A car that a player has got into stays, also after they get out")),
                    "the entry doesn't say that the car stays");
                Check.That(!said.Any(p => p.Contains("until they get out")), "the entry says it drives until they get out");
                return "";
            });

            Add(list, "DOC5", () =>
            {
                var openings = new[] { LimitsOpening, UnmoddedOpening, WhyOpening };
                var wrong = new List<string>();
                var entries = Page().Where(e => e.Kind != CallKind.Class).ToList();
                foreach (var e in entries)
                {
                    var found = Paragraphs(e).Select(p => Array.FindIndex(openings, o => p.StartsWith(o, StringComparison.Ordinal))).ToList();
                    var tail = found.SkipWhile(i => i < 0).ToList();
                    if (tail.Any(i => i < 0) || tail.Zip(tail.Skip(1), (a, b) => b - a).Any(step => step <= 0))
                        wrong.Add(e.Key + ": the last paragraphs are " + string.Join(", ", openings) + ", in this order");
                    if (tail.Contains(1) != (e.WorksFor != "host"))
                        wrong.Add(e.Key + ": works for " + e.WorksFor + (tail.Contains(1) ? ", with " : ", without ") + UnmoddedOpening);
                    bool answers = e.Returns.Count > 1 && e.Returns[e.Returns.Count - 1] == "string?";
                    if (tail.Contains(2) != answers)
                        wrong.Add(e.Key + (answers ? ": returns a reason, without " : ": returns no reason, with ") + WhyOpening);
                }
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return entries.Count + " entries";
            });

            Add(list, "REA1", () =>
            {
                var sources = string.Join("\n", typeof(Rig).Assembly.GetManifestResourceNames()
                    .Where(n => n.StartsWith("core/", StringComparison.Ordinal)).Select(Embedded));
                var literals = new HashSet<string>(Regex.Matches(sources, "\"((?:[^\"\\\\\n]|\\\\.)*)\"").Cast<Match>()
                    .Select(m => m.Groups[1].Value), StringComparer.Ordinal);
                var constants = typeof(Reasons).GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()).ToList();
                // The texts that carry a name: what the page says, and the part of it that stands in the code.
                var named = new[]
                {
                    ("no player called Sam", "no player called "),
                    ("2 players are called Sam", " players are called "),
                    ("unknown game mode race", "unknown game mode "),
                    ("hosttools isn't installed", " isn't installed"),
                    ("hosttools needs the permission … in permissions", " needs the permission "),
                    ("…: not allowed by the host", ": not allowed by the host"),
                };
                var wrong = named.Where(n => !literals.Contains(n.Item2)).Select(n => "no longer in the code: " + n.Item2).ToList();
                int count = 0;
                foreach (var e in Page())
                    foreach (var reason in Ticked(Paragraph(e, WhyOpening) ?? ""))
                    {
                        // The argument a reason can be given to, not a reason.
                        if (reason == "done") continue;
                        count++;
                        if (!constants.Contains(reason) && !literals.Contains(reason) && named.All(n => n.Item1 != reason))
                            wrong.Add(e.Key + ": the code never answers \"" + reason + "\"");
                    }
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return count + " reasons";
            });

            // What has no entry of its own is named in the entry it was folded into.
            Add(list, "FOLD1", () =>
            {
                var entries = Page();
                var wrong = new List<string>();
                int count = 0;
                foreach (var name in NameList().Select(n => n.Name).Where(n => n.StartsWith("fact ", StringComparison.Ordinal))
                    .Select(n => n.Substring(5)))
                {
                    var into = Folded(name);
                    if (into == null) continue;
                    count++;
                    var ticked = Ticked(entries.Single(e => e.Key == into).Text).ToList();
                    var member = Split(name).Member;
                    if (!ticked.Any(t => t == name || t == "." + member || t == member)) wrong.Add(into + " doesn't name " + name);
                }
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return count + " folded names";
            });

            Add(list, "LIM1", PageLimits);

            Add(list, "TXT1", () =>
            {
                var wrong = new List<string>();
                var never = new Regex(@"\b(simply|just|easy|easily|grant)\b|\b(log|timer|notify)\.[a-z]|:valid\(", RegexOptions.IgnoreCase);
                foreach (var file in new[] { "docs/script-calls.md", "docs/players-without-mods.md", "docs/things.md" })
                {
                    var lines = Embedded(file).Replace("\r", "").Split('\n');
                    bool code = false;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("```", StringComparison.Ordinal)) code = !code;
                        // A reason stands in backticks as the code says it.
                        var prose = Regex.Replace(lines[i], "`[^`]*`", m => never.IsMatch(m.Value) && m.Value.Contains(" ") ? "" : m.Value);
                        var found = never.Match(prose);
                        if (found.Success) wrong.Add(file + ":" + (i + 1) + ": " + found.Value);
                        // "color" is the code's word; a sentence has "colour".
                        var words = Regex.Replace(lines[i], @"`[^`]*`|\]\([^)]*\)", "");
                        if (!code && !lines[i].StartsWith("#", StringComparison.Ordinal) && Regex.IsMatch(words, @"\bcolor", RegexOptions.IgnoreCase))
                            wrong.Add(file + ":" + (i + 1) + ": color in a sentence");
                    }
                }
                // The README's only grants are the C# parameters.
                foreach (var line in Embedded("README.md").Replace("\r", "").Split('\n'))
                    if (Regex.IsMatch(Regex.Replace(line, "`[^`]*`", ""), @"\bgrant\b", RegexOptions.IgnoreCase) && !line.Contains("grantLabel:"))
                        wrong.Add("README.md: " + line);
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return "clean";
            });

            Add(list, "PWM1", () =>
            {
                var keys = new HashSet<string>(Page().Select(e => e.Key), StringComparer.Ordinal);
                var named = Embedded("docs/players-without-mods.md").Replace("\r", "").Split('\n')
                    .Where(l => l.StartsWith("|", StringComparison.Ordinal))
                    .SelectMany(l => Ticked(l.Split('|')[1])).ToList();
                var wrong = named.Where(n => !keys.Contains(n)).ToList();
                Check.That(named.Count > 0 && wrong.Count == 0, "no entry of the page: " + string.Join(", ", wrong));
                return named.Count + " names";
            });
        }

        // Each entry's "Limits:" paragraph is made of these phrases, with the numbers of Limits.cs, and has no other number.
        private static string PageLimits()
        {
            string N(double value) => value.ToString(value >= 1000 ? "#,0.###" : "0.###", CultureInfo.InvariantCulture);
            string Plural(int value) => value == 1 ? "once" : N(value) + " times";
            var commandId = (Regex)typeof(PackCommands).GetField("NameRule", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            int idChars = 1 + int.Parse(Regex.Match(commandId.ToString(), @"\{0,(\d+)\}").Groups[1].Value);

            var bannerLength = N(Limits.BannerChars) + " characters, not counting colour tags";
            var paused = new[] { N(Limits.MaxPaused) + " functions can be paused in one pack, and " + N(Limits.MaxPausedAll) + " in all" };
            var areas = N(Limits.MaxAreas) + " areas per pack";
            var phrases = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["print"] = new[] { "cut at " + N(Limits.LogLineChars) + " characters",
                    N(Limits.LogBurstLines) + " lines at once, then " + N(Limits.LogLinesPerSecond) + " a second" },
                ["warn"] = new string[0],
                ["require"] = new[] { N(Limits.MaxRequireDepth) + " deep" },
                ["modes.register"] = new[] { N(Limits.MaxModes) + " modes per pack" },
                ["modes.start"] = new[] { "at least " + N(Limits.ModeStartSeconds) + " seconds apart",
                    "`map` has 1 to " + N(Limits.MaxMapText) + " characters" },
                ["modes.stop"] = new[] { "cut at " + N(Limits.ReasonChars) + " characters" },
                ["players.banner"] = new[] { bannerLength, "over " + N(Limits.BannerChars) + " characters with its colour tags",
                    "Over " + N(Limits.BannerBytes) + " bytes", "every " + N(Limits.BannerGapSeconds) + " seconds",
                    N(Limits.BannerQueue) + " can wait", "within " + N(Limits.BannerDuplicateSeconds) + " seconds",
                    "1 to " + N(Limits.MaxReplaceKey) + " characters" },
                ["players.status"] = new[] { bannerLength, N(Limits.BannerBytes) + " bytes",
                    "`details` has " + N(Limits.StatusDetailsChars) + " characters", "more than " + N(Limits.StatusClockHours) + " hours away" },
                ["players.teleport"] = new[] { N(Limits.MaxPendingMoves) + " moves of your pack" },
                ["player:banner"] = new string[0],
                ["player:status"] = new[] { bannerLength, N(Limits.BannerBytes) + " bytes" },
                ["player:teleport"] = new[] { N(Limits.MaxMovesPerPlayer) + " moves can wait for one player, and " +
                    N(Limits.MaxPendingMoves) + " for your pack" },
                ["player:respawn"] = new[] { Limits.RespawnGapSeconds == 1 ? "once a second" : "every " + N(Limits.RespawnGapSeconds) + " seconds" },
                ["player:drive"] = new[] { N(Limits.MaxVehicles) + " vehicles and " + N(Limits.MaxObjects) + " things",
                    "toward " + N(Limits.MaxVehiclesAll) + " and " + N(Limits.MaxObjectsAll) },
                ["player:set_camera"] = new[] { "at least " + N(Limits.MinCameraLookMeters) + " metres",
                    N(Limits.CameraPlacesPerSecond) + " different places a second" },
                ["player:free_spots"] = new[] { N(Limits.MaxSpots) + " positions", "search " + Plural(Limits.SpotsBurst) +
                    " in a row, then " + Plural(Limits.SpotsPerSecond) + " a second" },
                ["player:shake"] = new[] { "between " + N(Math.Round(Limits.MinShakeSeconds, 3)) + " and " + N(Limits.MaxShakeSeconds),
                    "between 0 and " + N(Limits.MaxShakeStrength) },
                ["player:has_permission"] = new[] { N(Limits.MaxPermNames) + " different names" },
                ["player_data:set"] = new[] { "1 to " + N(Limits.StoredKeyChars) + " characters",
                    "About " + N(Limits.StoredPersonChars / 1000 * 1000) + " characters",
                    N(Limits.StoredPackChars >> 20) + " million", N(Limits.StoredDepth) + " deep",
                    N(Limits.StoredWarnShare * 100) + " percent" },
                ["areas.circle"] = new[] { N(Limits.MinAreaSize) + " to " + N(Limits.MaxAreaRadius) + " metres",
                    "`height` " + N(Limits.MinAreaSize) + " to " + N(Limits.MaxAreaSize), areas },
                ["areas.box"] = new[] { N(Limits.MinAreaSize) + " to " + N(Limits.MaxAreaSize) + " metres", areas },
                ["world.spawn"] = new[] { N(Limits.MaxObjects) + " things per pack, at most " + N(Limits.MaxVehicles) + " of them",
                    "it is " + N(Limits.MaxObjectsAll) + " and " + N(Limits.MaxVehiclesAll),
                    N(Limits.SpawnBurst) + " things at once, then " + N(Limits.SpawnsPerSecond) + " a second",
                    N(Limits.RemoteObjects) + " things of a pack" },
                ["world.pieces"] = new[] { N(Limits.MaxPieces) + " pieces for all packs together",
                    "among the " + N(Limits.RemoteObjects) + " things" },
                ["world.light_column"] = new string[0],
                ["light_column:ding"] = new[] { N(Limits.DingSeconds) + " seconds" },
                ["object.number"] = new[] { sbyte.MinValue + " to " + sbyte.MaxValue,
                    N(1 / Limits.BoardNumberSeconds) + " times a second" },
                ["object:teleport"] = new[] { N(Limits.MovesPerSecond) + " moves a second" },
                ["position.new"] = new[] { "from -" + N(Limits.MaxCoordinate) + " to " + N(Limits.MaxCoordinate) },
                ["task.spawn"] = paused,
                ["task.delay"] = new[] { N(Limits.MaxTimers) + " timers", N(Limits.PackFrameMs) + " milliseconds" },
                ["task.every"] = new string[0],
                ["task.wait"] = paused,
                ["storage.get"] = new[] { "1 to " + N(Limits.StoredKeyChars) + " characters" },
                ["storage.set"] = new[] { "1 to " + N(Limits.StoredKeyChars) + " characters",
                    "at most " + N(Limits.StoredValueChars >> 10) + " KB", "at most " + N(Limits.StoredPackChars >> 20) + " MB",
                    "at " + N(Limits.StoredWarnShare * 100) + " percent", N(Limits.StoredDepth) + " deep",
                    N(Limits.StoredSteps) + " entries" },
                ["commands.register"] = new[] { N(Limits.MaxCommands) + " commands", "1 to " + N(idChars) + " characters of a-z, 0-9",
                    "cut at " + N(Limits.MaxHelpChars) + " characters", Limits.AnswerChars == Limits.MaxHelpChars ? "and so is an answer" : N(Limits.AnswerChars),
                    N(Limits.MaxCommandWords) + " words of " + N(Limits.MaxWordChars) },
                ["event:connect"] = new[] { N(Limits.MaxConnections) + " connections" },
            };

            var with = Page().Where(e => Paragraph(e, LimitsOpening) != null).ToList();
            var wrong = new List<string>();
            wrong.AddRange(with.Where(e => !phrases.ContainsKey(e.Key)).Select(e => e.Key + " has limits and no row"));
            wrong.AddRange(phrases.Keys.Where(k => with.All(e => e.Key != k)).Select(k => k + " has a row and no limits"));
            foreach (var e in with.Where(e => phrases.ContainsKey(e.Key)))
            {
                var left = Paragraph(e, LimitsOpening);
                foreach (var phrase in phrases[e.Key])
                {
                    // Not as the tail or the head of a longer number.
                    var found = Regex.Match(left, @"(?<![\d.,-])" + Regex.Escape(phrase) + @"(?![\d]|[.,]\d)");
                    if (!found.Success) wrong.Add(e.Key + " doesn't say \"" + phrase + "\"");
                    else left = left.Remove(found.Index, found.Length);
                }
                var number = Regex.Match(left, @"\d+");
                if (number.Success) wrong.Add(e.Key + ": " + number.Value + " is no limit the case knows");
            }
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return phrases.Count + " entries, " + phrases.Values.Sum(p => p.Length) + " phrases";
        }
    }
}
