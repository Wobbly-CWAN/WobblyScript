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
                var older = rig.Start(Rig.Dir12("older", "", runtime: "1.1"));
                var newer = rig.Load12("newer", "");
                Check.That(older != null && older.Info.State == PackState.Running && newer.Info.State == PackState.Running, "not both running");
                const string code = "local p = players.all()[1] log.info('type ' .. type(p.position)) " +
                    "local ok, v = pcall(function() return p.nope end) log.info('nope ' .. tostring(ok) .. ' ' .. tostring(v))";
                // The 1.1 half goes in 3c.
                Check.That(rig.Eval(older, code) != null, rig.LastErrors());
                Check.That(rig.Eval(newer, code.Replace("log.info(", "print(")) != null, rig.LastErrors());
                Check.That(rig.Host.Logged("[older] type function"), "1.1: position isn't a function");
                Check.That(rig.Host.Logged("[newer] type userdata"), "1.2: position isn't a value");
                Check.That(rig.Host.Logged("[older] nope true nil"), "1.1: an unknown name isn't nil");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[newer] nope false") && l.Contains("player has no member 'nope'")),
                    "1.2: an unknown name isn't an error: " + rig.Host.Logs.LastOrDefault());
                return "";
            });

            Add(list, "BR2", () =>
            {
                var rig = new Rig();
                Check.That(rig.Start(Rig.Dir12("late", "", runtime: "1.3")) == null, "a pack stating 1.3 started");
                Check.Equal(PackState.Refused, rig.Last.State, "state");
                Check.Equal("needs WobblyScript 1.3 or newer", rig.Last.Reason, "reason");
                var newer = rig.Load12("newer", "log.info('here')");
                var older = rig.Start(Rig.Dir12("older", "log.info('here')", runtime: "1.1"));
                Check.That(older != null, "1.1 didn't load: " + rig.Last.Reason);
                rig.Idle();
                Check.That(!newer.Old && older.Old, "which API: 1.2 old=" + newer.Old + ", 1.1 old=" + older.Old);
                Check.Equal(2, rig.Host.Logs.FindAll(l => l.Contains("] here")).Count, "packs that ran");
                return "1.3 refused; 1.2 and 1.1 load";
            });
        }
    }
}
