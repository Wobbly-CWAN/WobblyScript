using System;
using System.Collections.Generic;
using System.IO;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// What a pack can spawn: the embedded <c>spawnables.tsv</c>, read once. An id may have several rows (a prefab the game
    /// re-made); Core takes the first one this game version has.
    /// </summary>
    internal static class SpawnTable
    {
        private static IReadOnlyList<SpawnRow> all;

        public static IReadOnlyList<SpawnRow> All => all ?? (all = Read());

        private static IReadOnlyList<SpawnRow> Read()
        {
            var rows = new List<SpawnRow>();
            using (var reader = new StreamReader(typeof(SpawnTable).Assembly.GetManifestResourceStream("spawnables.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var columns = line.Split('\t');     // id, kind, group, prefab, label
                    if (columns.Length != 5) continue;
                    rows.Add(new SpawnRow { Id = columns[0], Kind = columns[1], Group = columns[2], Prefab = columns[3], Label = columns[4] });
                }
            }
            return rows;
        }
    }
}
