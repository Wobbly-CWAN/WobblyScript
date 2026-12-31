using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a pack of 1.2 is told about a name from before.
    internal static partial class GateCases
    {
        private static void OldNameCases(List<GateCase> list)
        {
            Add(list, "ON1", () =>
            {
                var (rig, pack) = Kept12();
                // What a row's Where is in the script; a row for anything else has no trigger yet and fails here.
                var holders = new Dictionary<string, string>
                {
                    { "player", "p" }, { "area", "a" }, { "object", "o" }, { "color", "color" }, { "events", "events" },
                    { "timer", "timer" }, { "addons", "addons" },
                };
                // These still work until the old API goes.
                var there = new[] { "log.info", "log.warn", "log.error", "time.real", "time.game", "notify.banner", "settings.get",
                    "world.spawnables" };
                Check.That(OldNames.Rows.Length >= 7, "only " + OldNames.Rows.Length + " rows");
                foreach (var row in OldNames.Rows)
                {
                    // A row of nowhere is a global function.
                    if (row.Where.Length == 0)
                    {
                        Refuses(rig, pack, row.Old + "(1)", row.Text);
                        continue;
                    }
                    // Lua has its own words for calling a number; only a look at the file can name these.
                    if (row.Kind == OldNames.Kind.Form || there.Contains(row.Where + "." + row.Old)) continue;
                    if (row.Where == "events.on")
                    {
                        Refuses(rig, pack, "events.on('" + row.Old + "', function() end)", row.Text);
                        continue;
                    }
                    // events.on is a function: it speaks when it is called.
                    if (row.Where == "events" && row.Old == "on")
                    {
                        Refuses(rig, pack, "events.on('mine', function() end)", row.Text);
                        continue;
                    }
                    Check.That(holders.TryGetValue(row.Where, out var holder), "no trigger for " + row.Where + "." + row.Old);
                    Refuses(rig, pack, "local _ = " + holder + "." + row.Old, row.Text);
                }
                Refuses(rig, pack, "p:valid()", "player has no valid() since 1.2, use player.is_valid");
                Refuses(rig, pack, "p:position()", "player.position is a field since 1.2, no brackets");
                Refuses(rig, pack, "o:position()", "object.position is a field since 1.2, no brackets");
                Refuses(rig, pack, "position.new(1, 2, 3)()", "a position can't be called");
                Refuses(rig, pack, "p.position:offset(0, 0, 0)()", "a position can't be called");
                return OldNames.Rows.Length + " rows";
            });
        }
    }
}
