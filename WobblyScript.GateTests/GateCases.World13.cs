using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The empty world's name (EW) and the spawn reason for a part of the map on its way (SA).
    internal static partial class GateCases
    {
        private static void World13Cases(List<GateCase> list)
        {
            Add(list, "EW1", () =>
            {
                var rig = new Rig();
                rig.Host.Map = MapKind.Empty;
                var pack = rig.Load("case", "warn('at load ' .. world.map)");
                Logged(rig, "at load empty");
                Says(rig, pack, "world.map", "empty");
                return "";
            });

            Add(list, "SA1", () =>
            {
                var (rig, pack, scope) = Yard();
                rig.Host.SpawnAnswers.Enqueue("loading");
                In(rig, pack, scope, "world.spawn('flag', position.new(0, 0, 0), {done = function(o, ok, why) print('done', ok, why) end})");
                Play(rig, 0.5);
                Logged(rig, "done false the area isn't there yet");
                return "";
            });

            Add(list, "SA2", () =>
            {
                var r = new Respawner();
                int asked = 0;
                r.H.SpawnRule = (row, x, y, z) => ++asked <= 2 ? "loading" : null;
                r.Run("o = world.spawn('flag', at(1), { respawn = true, done = function(x, ok, why) print('done', ok, why) end })");
                r.For(5);
                r.Says("tostring(o.is_valid)", "true");
                Check.Equal("1|3", r.Lines("done true nil") + "|" + r.H.Objects.Count, "done, tries");
                Check.Equal(1, r.H.Logs.Count(l => l.Contains("] done ")), "done calls");
                return "";
            });

            Add(list, "SA3", () =>
            {
                var (rig, pack, scope) = Yard();
                rig.Host.SpawnAnswers.Enqueue("failed");
                In(rig, pack, scope, "world.spawn('flag', position.new(0, 0, 0), {done = function(o, ok, why) print('done', ok, why) end})");
                Play(rig, 0.5);
                Logged(rig, "done false the game didn't do it");
                return "";
            });
        }
    }
}
