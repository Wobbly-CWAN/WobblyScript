using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // A mode of a 1.2 pack that refuses to start, or ends itself with modes.stop.
    internal static partial class GateCases
    {
        // A mode "m" with this on_start; its on_stop says whether the thing was still there.
        private static (Rig, PackRuntime) Mode12(string onStart, string runtime = "1.2")
        {
            var rig = new Rig();
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Start(Rig.Dir12("case", "modes.register{ id = 'm', on_start = function() " + onStart + " end, " +
                "on_stop = function() " + (runtime == "1.2" ? "print" : "log.info") + "('stopped', thing ~= nil and thing.is_valid) end }", Permits("world.spawn"), runtime));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            SwitchTo(rig, "case:m");
            return (rig, pack);
        }

        private static void SwitchTo(Rig rig, string key)
        {
            rig.S.RequestMode(key);
            Play(rig, 0.1);
        }

        private static int Stops12(Rig rig) => rig.Host.Logs.Count(l => l.Contains("[case] stopped "));

        private const string Makes = "thing = world.spawn('flag', position.new(0, 0, 0)) task.every(1, function() end) ";

        private static void Ended(Rig rig, PackRuntime pack)
        {
            Check.That(rig.S.ActiveMode == null, "the mode goes on; " + rig.LastErrors());
            Check.Equal("none", rig.Host.ModeKeys.Last(), "the setting");
            Check.Equal(0, rig.Host.AliveObjects, "things");
            Check.Equal(0, pack.TimerCount, "timers");
            Running(rig, pack);
        }

        private static void Modes12(List<GateCase> list)
        {
            Add(list, "MO1", () =>
            {
                var (rig, pack) = Mode12("starts = (starts or 0) + 1 " + Makes +
                    "if starts ~= 2 then return false, 'Type: cmd sethill' end");
                Ended(rig, pack);
                Check.Equal(0, Stops12(rig), "on_stop");
                Check.Equal("m didn't start: Type: cmd sethill", string.Join("|", rig.Host.Feeds), "feed");
                Says(rig, "[case] m didn't start: Type: cmd sethill");
                Check.Equal(" (Type: cmd sethill)", rig.S.ModeNote("case:m"), "note");
                SwitchTo(rig, "case:m");
                Check.Equal("", rig.S.ModeNote("case:m"), "note of a mode that started again");
                SwitchTo(rig, "none");
                SwitchTo(rig, "case:m");
                Check.Equal(" (Type: cmd sethill)", rig.S.ModeNote("case:m"), "note of the third start");
                rig.S.StopAll("test", true);
                Check.Equal("", rig.S.ModeNote("case:m"), "note after the session");
                return "";
            });

            Add(list, "MO2", () =>
            {
                var (late, _) = Mode12(Makes + "task.wait(0.5) return false, 'race over'");
                Play(late, 1);
                Check.That(late.S.ActiveMode != null, "false after a wait ended the mode");
                late.Expect("[case] on_start answered false after a wait, which does nothing: use modes.stop(\"why\")");
                Check.Equal(0, late.Host.Feeds.Count, "feed");
                var (rig, pack) = Mode12(Makes + "task.wait(0.5) modes.stop('race over')");
                Check.That(rig.S.ActiveMode != null, "ended at once");
                Play(rig, 1);
                Ended(rig, pack);
                Check.Equal(1, Stops12(rig), "on_stop");
                Says(rig, "[case] stopped true");      // before the undo
                Check.Equal("m ended: race over", string.Join("|", rig.Host.Feeds), "feed");
                Check.Equal(" (race over)", rig.S.ModeNote("case:m"), "note");
                return "";
            });

            Add(list, "MO3", () =>
            {
                foreach (var goesOn in new[] { "", "return true", "return nil, 'x'", "return 0", "return" })
                {
                    var (rig, _) = Mode12(goesOn);
                    Check.That(rig.S.ActiveMode != null, "'" + goesOn + "' ended the mode");
                    Check.Equal(0, rig.Host.Feeds.Count, "feed for '" + goesOn + "'");
                }
                foreach (var refuses in new[] { "return false", "return false, 5" })
                {
                    var (rig, pack) = Mode12(refuses);
                    Ended(rig, pack);
                    Check.Equal("m didn't start: the mode didn't start", string.Join("|", rig.Host.Feeds), refuses);
                }
                return "";
            });

            Add(list, "MO4", () =>
            {
                var (rig, pack) = Mode12(Makes + "task.wait(2) print('went on') modes.stop('x')");
                SwitchTo(rig, "none");
                Play(rig, 3);
                Check.Equal(1, Stops12(rig), "on_stop");
                Check.That(!rig.Host.Logged("went on"), "on_start went on");
                Check.Equal(0, rig.Host.Feeds.Count, "feed");
                Check.Equal("", rig.S.ModeNote("case:m"), "note");
                // The twin that isn't switched off goes on.
                SwitchTo(rig, "case:m");
                Play(rig, 3);
                Says(rig, "[case] went on");
                return "";
            });

            Add(list, "MO5", () =>
            {
                var (rig, pack) = Mode12(Makes + "error('nope')");
                Ended(rig, pack);
                Check.Equal(0, Stops12(rig), "on_stop of a mode that never ran");
                Check.That(rig.Host.Feeds.Count == 1 && rig.Host.Feeds[0].StartsWith("m stopped: ") && rig.Host.Feeds[0].EndsWith("nope"),
                    string.Join("|", rig.Host.Feeds));
                var (late, other) = Mode12(Makes + "task.wait(0.5) error('late')");
                Play(late, 1);
                Ended(late, other);
                Check.Equal(1, Stops12(late), "on_stop");
                Says(late, "[case] stopped true");
                Check.That(late.Host.Feeds.Count == 1 && late.Host.Feeds[0].StartsWith("m stopped: ") && late.Host.Feeds[0].EndsWith("late"),
                    string.Join("|", late.Host.Feeds));
                return "";
            });

            Add(list, "MO6", () =>
            {
                var (rig, _) = Mode12("return false, 'x'", "1.1");
                Check.That(rig.S.ActiveMode != null, "a 1.1 mode was ended; " + rig.LastErrors());
                Check.Equal(0, rig.Host.Feeds.Count, "feed");
                return "";
            });
        }
    }
}
