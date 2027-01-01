using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The empty world's name (EW).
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
        }
    }
}
