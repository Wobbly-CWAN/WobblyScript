using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.GateTests
{
    // What the writers of the 1.2 guides ran into.
    internal static partial class GateCases
    {
        private static void Guides12(List<GateCase> list)
        {
            // A player's own events have nothing to say: the handler is called as f() is. (MoonSharp gives select('#', ...)
            // 1 for a function called with nothing, so the case compares with such a call.)
            Add(list, "GW1", () =>
            {
                var rig = With();
                var pack = Loaded12(rig, "case");
                var names = new[] { "died", "respawned", "seated", "unseated" };
                Keep(rig, pack, "local function seen(...) return #{...}, select('#', ...) end log.info('plain', seen()) " +
                    "local me = players.all()[1] " + string.Concat(names.Select(n =>
                    "me." + n + ":connect(function(...) log.info('" + n + "', seen(...)) end) ")));
                foreach (var name in names) Happens(rig, "player_" + name);
                rig.Idle();
                Check.Equal("plain 0 1 died 0 1 respawned 0 1 seated 0 1 unseated 0 1", Marks(rig), rig.LastErrors());
                return "";
            });

            // A banner that still waits when its mode ends goes out, once; the ended mode says nothing new.
            Add(list, "GW2", () =>
            {
                const string Win = "players.banner('Ann wins!') modes.stop()";
                var ways = new (string Name, string Handler, string OnStop)[]
                {
                    ("before modes.stop", Win, ""),
                    ("after a wait", "task.wait(0.5) " + Win, ""),
                    ("in on_stop", "modes.stop()", "players.banner('Ann wins!')"),
                };
                foreach (var way in ways)
                {
                    var rig = With();
                    var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() players.banner('go') " +
                        "players.died:connect(function() " + way.Handler + " end) " +
                        "task.delay(2, function() players.banner('late') end) end, " +
                        "on_stop = function() " + way.OnStop + " end }");
                    SwitchTo(rig, "case:m");
                    Happens(rig, "player_died");
                    Play(rig, 1);
                    Check.That(rig.S.ActiveMode == null, way.Name + ": the mode goes on; " + rig.LastErrors());
                    Check.Equal("go", string.Join("|", rig.Host.Banners.Select(b => b.Text)), way.Name + ": waiting");
                    Play(rig, 12);
                    Check.Equal("go|Ann wins!", string.Join("|", rig.Host.Banners.Select(b => b.Text)), way.Name + "; " + rig.LastErrors());
                }
                return "";
            });

            // A pack that stops takes the waiting banners of its mode along.
            Add(list, "GW3", () =>
            {
                var rig = With();
                var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() players.banner('go') " +
                    "players.banner('soon') end }");
                SwitchTo(rig, "case:m");
                pack.Stop("end", false);
                Play(rig, 12);
                Check.Equal("go", string.Join("|", rig.Host.Banners.Select(b => b.Text)), rig.LastErrors());
                return "";
            });
        }
    }
}
