using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    internal static partial class GateCases
    {
        private static void Break12(List<GateCase> list)
        {
            Add(list, "BR1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("newer", "");
                Check.That(rig.Eval(pack, "local p = players.all()[1] print('type ' .. type(p.position)) " +
                    "local ok, v = pcall(function() return p.nope end) print('nope ' .. tostring(ok) .. ' ' .. tostring(v))") != null, rig.LastErrors());
                Check.That(rig.Host.Logged("[newer] type userdata"), "position isn't a value");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[newer] nope false") && l.Contains("player has no member 'nope'")),
                    "an unknown name isn't an error: " + rig.Host.Logs.LastOrDefault());
                return "";
            });

            Add(list, "BR2", () =>
            {
                var rig = new Rig();
                Check.That(rig.Start(Rig.Dir12("late", "", runtime: "1.3")) == null, "a pack stating 1.3 started");
                Check.Equal(PackState.Refused, rig.Last.State, "state");
                Check.Equal("needs WobblyScript 1.3 or newer", rig.Last.Reason, "reason");
                var newer = rig.Load12("newer", "print('here')");
                rig.Idle();
                Check.Equal(1, rig.Host.Logs.FindAll(l => l.Contains("] here")).Count, "packs that ran");
                return "1.3 refused; 1.2 loads";
            });
        }
    }
}
