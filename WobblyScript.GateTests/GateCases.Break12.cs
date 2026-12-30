using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    internal static partial class GateCases
    {
        private static void Break12(List<GateCase> list)
        {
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
