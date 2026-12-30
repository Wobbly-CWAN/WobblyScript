using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Positions in core's calls, as a pack of 1.2 uses them.
    internal static partial class GateCases
    {
        private static void Positions(List<GateCase> list)
        {
            Add(list, "PO1", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.Place(1, 10, 20, 30);
                rig.Host.FeetAt[1] = new ScriptPosition(11, 19, 31, 45);
                const string read = "local at = p.position return at.x .. ' ' .. at.y .. ' ' .. at.z .. ' ' .. at.yaw";
                Says(rig, pack, read, "11 19 31 45", "the feet");
                rig.Host.FeetAt[1] = null;      // the body's middle still answers
                Says(rig, pack, "return type(p.position)", "nil", "without a body");
                return "";
            });

            Add(list, "PO12", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.FeetThrows = true;
                Says(rig, pack, "local a, b = p.position, p.position return type(a) .. type(b)", "nilnil", "throwing");
                Check.Equal(1, rig.Host.LogCount("reading where a player stands failed: InvalidOperationException: no feet here"), "log lines");
                Check.That(pack.Info.State == PackState.Running, "the pack: " + pack.Info.State);
                rig.NextCallWorks(pack);
                return "";
            });
        }
    }
}
