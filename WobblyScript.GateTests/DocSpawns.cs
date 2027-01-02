using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group ST: the spawn table as committed, against the catalog it was made from, the docs page and the last copy kept.
    // Not named GateCases*, as DocCalls: the in-game self-test has none of these files.
    internal static partial class GateCases
    {
        // Scripts that give money or an unlock, or write a save: a thing with one of them, on the root or a child, is left out of the table.
        private static readonly string[] RewardScripts =
        {
            "MoneyBag", "RocketCar", "IceCreamScoop", "UnlockWhenEnterActionEnterExitInteract", "UnlockClothesActionInteract",
            "ActionInteractLocalReward", "ActionInteractMissionDialogReward", "MissionCommonComponentReward", "Present",
            "CrabIslandCrab", "GardenGnomeReal", "LabGlobe", "SwordStonePlatform", "PuzzleTempleGoldenBanana", "QuizMasterPrize",
            "RespawnRewardTrigger", "Chicken",
            // These write players' saves.
            "FishingRod", "Wardrobe",
        };

        // Rows that the Sandbox catalogue lacks and that aren't number boards. ST1 passes over their scripts; they were read
        // from the game's files by hand.
        private static readonly string[] OutsideCatalog = { "building_fence_with_sign", "game_2", "hard_hat_fence" };

        /// <summary>The table's rows as id, kind, group, prefab, label, and its "left out" lines as id, prefab, why.</summary>
        private static (List<string[]> Rows, List<string[]> Left) SpawnTsv(string resource)
        {
            var lines = Embedded(resource).Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToList();
            var rows = lines.Where(l => !l.StartsWith("#", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToList();
            Check.That(rows.All(r => r.Length == 5), resource + ": a row without five columns");
            var left = lines.Where(l => l.StartsWith("# left out: ", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToList();
            return (rows, left);
        }

        static partial void SpawnDocs(List<GateCase> list)
        {
            Add(list, "ST1", () =>
            {
                var (rows, left) = SpawnTsv("spawnables.tsv");
                Check.Equal(216, rows.Count, "rows");
                Check.Equal(131, rows.Count(r => r[1] == SpawnRow.PropKind), "props");
                Check.Equal(81, rows.Count(r => r[1] == SpawnRow.VehicleKind), "vehicles");
                Check.Equal(4, rows.Count(r => r[1] == SpawnRow.BoardKind), "number boards");
                Check.Equal(90, left.Count, "left out");
                var bad = rows.Where(r => !Regex.IsMatch(r[0], "^[a-z][a-z0-9_]{0,39}$") || !Regex.IsMatch(r[3], "^[0-9a-f]{32}$")).ToList();
                Check.That(bad.Count == 0, "a bad id or prefab: " + string.Join(", ", bad.Select(r => r[0])));
                Check.Equal(rows.Count, rows.Select(r => r[3]).Distinct().Count(), "prefabs, none twice");
                Check.That(rows.Any(r => r[0] == "beach_ball") && rows.Any(r => r[0] == "flag"), "beach_ball or flag is missing");
                var both = rows.Where(r => left.Any(l => l[1] == r[3])).Select(r => r[0]).ToList();
                Check.That(both.Count == 0, "left out and listed: " + string.Join(", ", both));

                var page = Regex.Matches(Embedded("docs/spawn-ids.md").Replace("\r", ""), "^\\| `([^`]+)` \\|", RegexOptions.Multiline)
                    .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToList();
                Check.Equal(string.Join(" ", rows.Select(r => r[0]).OrderBy(i => i, StringComparer.Ordinal)),
                    string.Join(" ", page.OrderBy(i => i, StringComparer.Ordinal)), "docs/spawn-ids.md lists the ids");

                var catalog = ((List<object>)MiniJson.Parse(Embedded("catalog-steam-1.2.json"))).Cast<Dictionary<string, object>>()
                    .ToDictionary(r => (string)r["guid"] + " " + (string)r["asset"]);
                var unread = new List<string>();
                var rewards = new List<string>();
                // The number boards are no Sandbox things, so the catalog lacks them.
                var needless = OutsideCatalog.Where(i => rows.All(r => r[0] != i || r[1] == SpawnRow.BoardKind ||
                    catalog.Values.Any(c => (string)c["guid"] == r[3]))).ToList();
                Check.That(needless.Count == 0, "listed as outside the catalog, and not: " + string.Join(", ", needless));
                foreach (var row in rows.Where(r => r[1] != SpawnRow.BoardKind && !OutsideCatalog.Contains(r[0])))
                {
                    var found = catalog.Values.Where(r => (string)r["guid"] == row[3]).ToList();
                    Check.That(found.Count > 0, row[0] + " isn't in the catalog");
                    foreach (var thing in found)
                        if (!thing.TryGetValue("all_scripts", out var scripts)) unread.Add(row[0]);
                        else rewards.AddRange(((List<object>)scripts).Cast<string>().Where(s => RewardScripts.Contains(s)).Select(s => row[0] + " " + s));
                }
                Check.That(rewards.Count == 0, "gives money or an unlock: " + string.Join(", ", rewards));
                // A thing whose scripts couldn't be listed (the bundle index lacks it) can't be judged: no row may be one.
                Check.Equal("", string.Join(" ", unread.OrderBy(i => i, StringComparer.Ordinal)), "rows with no script list");
                return rows.Count + " rows, " + left.Count + " left out, as docs/spawn-ids.md lists them";
            });

            Add(list, "ST2", () =>
            {
                var rows = SpawnTsv("spawnables.tsv").Rows;
                var before = SpawnTsv("baseline/spawnables.tsv").Rows;
                var gone = before.Where(b => !rows.Any(r => r[0] == b[0] && r[1] == b[1])).Select(b => b[0] + " (" + b[1] + ")").ToList();
                Check.That(gone.Count == 0, "no longer there with its kind: " + string.Join(", ", gone));
                var moved = before.Where(b => !rows.Any(r => r[3] == b[3] && r[0] == b[0])).Select(b => b[0]).ToList();
                Check.That(moved.Count == 0, "the prefab no longer has its id: " + string.Join(", ", moved));
                return before.Count + " ids of the baseline, all as they were";
            });

            // Map Overlay has the two fences and the cassette under the same ids and prefabs.
            Add(list, "ST4", () =>
            {
                var rows = SpawnTsv("spawnables.tsv").Rows;
                foreach (var want in new[]
                {
                    "hard_hat_fence|prop|construction|9b7c58e99dd111a4d8e6eccbfee11934|Hard Hat Fence",
                    "building_fence_with_sign|prop|construction|556a6030a6d609d4fa8b40d7b38642c9|Building Fence with Sign",
                    "game_2|prop|toys|29f1573c479c8cc479e91fb41aa0cdb4|Game 2",
                })
                    Check.Equal(want, string.Join("|", rows.Single(r => r[0] == want.Substring(0, want.IndexOf('|')))), "the row");
                return "both fences and the cassette";
            });
        }
    }
}
