using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The names that 1.2 adds to what a pack sees.
    internal static partial class GateCases
    {
        private static void Names12(List<GateCase> list)
        {
            Add(list, "AP1", () =>
            {
                var w = new ThingWorld();
                var rig = w.Rig;
                var thing = w.Module.Thing<Item>("thing", i => i.Alive);
                var area = w.Module.Part<Lamp>("area");
                area.Event("entered");
                thing.Add(area, i => i.Lamp);
                w.Module.Function("get", c => c.Return(ScriptValue.Of(thing, w.Items[c.Args.Text(0)])));
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.area.entered:connect(function() log.info('say own') end) " +
                    "lib.area.entered:connect(function(t) log.info('say all', t == a, t.is_valid) end)");
                thing.Raise(item, "area.entered");
                rig.Idle();
                Check.Equal("own, all true true", Said(rig), "heard; " + rig.LastErrors());
                Says(rig, pack, "local c = areas.circle(position.new(0, 0, 0), 5) return tostring(c) .. ' ' .. tostring(c.is_valid)",
                    "area#1 true", "core's area");
                return "";
            });
        }
    }
}
