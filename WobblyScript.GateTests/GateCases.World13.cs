using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // world.set_traffic (TF), the empty world's name (EW) and the spawn reason for a part of the map on its way (SA).
    internal static partial class GateCases
    {
        private const string TrafficOff = "print('traffic', world.set_traffic(false))";

        private static int Looks(TestHost h) => h.TrafficCalls.Count;
        private static string Puts(TestHost h) => string.Join(" ", h.TrafficCalls);

        // A game with the one mode "case:m" that turns the traffic off, then does the rest.
        private static (Rig, PackRuntime) RaceOff(string then = "", string stop = null, TestHost host = null)
        {
            var rig = new Rig();
            var pack = rig.Start(Rig.Dir("case", "modes.register{ id = 'm', on_start = function() " + TrafficOff + " " + then + " end" +
                (stop == null ? "" : ", on_stop = function() " + stop + " end") + " }", Declares("m")));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            return (rig, pack);
        }

        private static void Back(Rig rig, string what)
        {
            var h = rig.Host;
            Check.That(h.TrafficOn, what + ": still off; " + rig.LastErrors());
            int calls = Looks(h);
            Play(rig, 2.5);
            Check.Equal(calls, Looks(h), what + ": still looked at");
        }

        // The highest of these heights from a height down, over so many metres, as the look into the game answers.
        private static Func<float, float, float?> Looks(float[] ground) => (from, depth) =>
            ground.Where(g => g <= from && g >= from - depth).Select(g => (float?)g).Max();

        private static void World13Cases(List<GateCase> list)
        {
            Add(list, "GD1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var looked = new List<string>();
                rig.Host.GroundRule = (x, y, z) => { looked.Add(x + " " + y + " " + z); return (null, 7.5f); };
                Says(rig, pack, "(function() local p = world.ground(position.new(1, 30, 3, 90)) return p.x, p.y, p.z, p.yaw end)()",
                    "1 7.5 3 90");
                Says(rig, pack, "(function() local p = world.ground(position.new(4, -2, 6)) return p.y, tostring(p.yaw) end)()", "7.5 nil");
                Says(rig, pack, "select('#', world.ground(position.new(1, 30, 3)))", "1");
                Check.Equal("1 30 3", looked.First(), "the place looked at");
                return "";
            });

            Add(list, "GD2", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "print('none', world.ground(nil))");
                rig.Idle();
                var h = rig.Host;
                const string At = "world.ground(position.new(1, 2, 3))";
                var words = new[] { ("no ground", "no ground"), ("water", "water"), ("loading", "the area isn't there yet"),
                    ("unavailable", "not available right now") };
                foreach (var (game, told) in words)
                {
                    h.GroundRule = (x, y, z) => (game, 0f);
                    Says(rig, pack, At, "nil " + told);
                }
                h.GroundRule = (x, y, z) => (null, 1f);
                Logged(rig, "none nil no position");
                Says(rig, pack, "world.ground(position.new(1e9, 0, 0))", "nil position out of range");
                Errors(rig, pack, "world.ground(5)", "a position like player.position");
                h.IsAuthority = false;
                Says(rig, pack, At, "nil not the host");
                return "";
            });

            Add(list, "EG1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var h = rig.Host;
                h.GroundRule = (x, y, z) => ("loading", 0f);
                const string At = "world.ground(position.new(1600, 2, 0))";
                foreach (var map in new[] { MapKind.Island, MapKind.Space })
                {
                    h.Map = map;
                    Says(rig, pack, At, "nil the area isn't there yet");
                }
                h.Map = MapKind.Empty;
                Says(rig, pack, At, "nil no ground");
                return "";
            });

            Add(list, "GD3", () =>
            {
                var cases = new (float[] Ground, float At, string Answer)[]
                {
                    (new[] { 0f, 3.2f }, 0, "0"),       // in a house
                    (new[] { 0f, 3.2f }, 3.2f, "3.2"),  // upstairs
                    (new[] { 0f, 2f }, 2, "2"),         // a built floor over grass
                    (new[] { 6f }, 10, "6"),            // above a roof
                    (new[] { -10f, 3f }, 0, "3"),       // in a slope over a sewer
                    (new[] { -10f }, 0, "-10"),
                    (new[] { 12f }, 0, "12"),
                    (new float[0], 0, "no ground"),
                };
                foreach (var c in cases)
                {
                    var why = GroundSearch.Find(c.At, Looks(c.Ground), (from, ground) => false, out float height);
                    Check.Equal(c.Answer, why ?? height.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        "ground " + string.Join(" and ", c.Ground) + ", place " + c.At);
                }
                return "";
            });

            Add(list, "GD4", () =>
            {
                Check.That(GroundSearch.Counts(false, false, false, false, false), "no body");
                Check.That(GroundSearch.Counts(false, false, false, true, true), "held");
                Check.That(!GroundSearch.Counts(false, false, false, true, false), "loose");
                foreach (var held in new[] { false, true })
                {
                    Check.That(!GroundSearch.Counts(true, false, false, held, held), "a player");
                    Check.That(!GroundSearch.Counts(false, true, false, held, held), "a vehicle");
                    Check.That(!GroundSearch.Counts(false, false, true, held, held), "a spawned thing");
                }
                return "";
            });

            Add(list, "GD5", () =>
            {
                var asked = new List<(float From, float Ground)>();
                string Find(float at, params float[] ground)
                {
                    asked.Clear();
                    return GroundSearch.Find(at, Looks(ground), (from, to) => { asked.Add((from, to)); return true; }, out _);
                }
                Check.Equal("water", Find(0, 0f), "with ground");
                Check.Equal((1.5f, 0f), asked.Single(), "the floor's step");
                Check.Equal("water", Find(0), "without ground");
                Check.Equal((1.5f, -30f), asked.Single(), "nothing found");
                Find(0, -10f, 3f);
                Check.Equal((4f, 3f), asked.Single(), "the slope's step");
                Find(0, 12f);
                Check.Equal((20f, 12f), asked.Single(), "the step from high up");
                return "";
            });

            Add(list, "HR1", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                foreach (var byNil in new[] { false, true })
                {
                    h.HourNow = 1;
                    h.DayNow = 3;
                    var mode = Show(pack, byNil ? "nil" : "end");
                    In(rig, pack, mode, "world.set_hour(10)");
                    if (byNil) In(rig, pack, mode, "print('back', world.set_hour(nil))");
                    else End(pack, mode);
                    var how = byNil ? "set_hour(nil)" : "the mode's end";
                    Check.Equal(1.0, h.HourNow.Value, how + ": the hour");
                    Check.Equal(3, h.DayNow, how + ": days");
                }
                Logged(rig, "back true");
                return "";
            });

            Add(list, "HR2", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                h.HourNow = 23;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(1)");
                Check.Equal(1.0, h.HourNow.Value, "the hour");
                Check.Equal(1, h.DayNow, "days");
                return "";
            });

            Add(list, "HR3", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                foreach (var byNil in new[] { false, true })
                {
                    h.HourFails = false;
                    h.HourNow = 1;
                    var mode = Show(pack, byNil ? "nil" : "end");
                    In(rig, pack, mode, "world.set_hour(10)");
                    h.HourFails = true;
                    if (byNil) In(rig, pack, mode, "print('back', world.set_hour(nil))");
                    else End(pack, mode);
                    Check.Equal(10.0, h.HourNow.Value, "the clock stays");
                }
                Logged(rig, "back false not available right now");
                Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error")), "an error: " + rig.LastErrors());
                return "";
            });

            Add(list, "TF1", () =>
            {
                var endings = new (string What, string Then, Action<Rig, PackRuntime> End)[]
                {
                    ("the pack stops", "", (r, p) => p.Stop("test", true)),
                    ("none", "", (r, p) => SwitchTo(r, "none")),
                    ("another mode", "", (r, p) => SwitchTo(r, "other:o")),
                    ("refused at once", "return false", (r, p) => { }),
                    ("stopped by itself later", "task.wait(0.5) modes.stop('race over')", (r, p) => Play(r, 1)),
                    ("refused after a wait", "task.wait(0.5) return false", (r, p) => Play(r, 1)),
                    ("an error", "error('broken')", (r, p) => { }),
                    ("a fault", "", (r, p) => p.Fault("test")),
                };
                foreach (var e in endings)
                {
                    var rig = new Rig();
                    rig.Start(Rig.Dir("other", "modes.register{ id = 'o', on_start = function() end }", Declares("o")));
                    var pack = rig.Start(Rig.Dir("case", "modes.register{ id = 'm', on_start = function() " + TrafficOff + " " + e.Then +
                        " end }", Declares("m"), "1.3"));
                    rig.Idle();
                    var car = rig.Host.NewCar();
                    SwitchTo(rig, "case:m");
                    Check.Equal(1, Count(rig, "[case] traffic true"), e.What + ": the call; " + rig.LastErrors());
                    Check.That(!rig.Host.Cars.Contains(car), e.What + ": the car is there");
                    e.End(rig, pack);
                    Check.That(rig.S.ActiveMode?.Pack != pack, e.What + ": the mode goes on");
                    Check.Equal("off", rig.Host.TrafficCalls.First(), e.What + ": off");
                    Back(rig, e.What);
                    Check.That(rig.Host.NewCar() != null, e.What + ": no new cars");
                }
                return "";
            });

            Add(list, "TF2", () =>
            {
                var rig = new Rig();
                var a = rig.Load("a", "");
                var b = rig.Load("b", "");
                var one = Open(a, "one");
                var two = Open(b, "two");
                In(rig, a, one, "world.set_traffic(false)");
                In(rig, b, two, "world.set_traffic(false)");
                a.EndScope(one, "test", false);
                Check.That(!rig.Host.TrafficOn, "on with one pack holding it");
                Check.That(!rig.Host.TrafficCalls.Contains("on"), "put back early: " + Puts(rig.Host));
                b.EndScope(two, "test", false);
                Back(rig, "both ended");
                return "";
            });

            Add(list, "TF3", () =>
            {
                var rig = new Rig();
                var a = rig.Load("a", "");
                var b = rig.Load("b", "");
                var one = Open(a, "one");
                var two = Open(b, "two");
                In(rig, b, two, "print('none', world.set_traffic(true))");
                Check.Equal(1, rig.Host.LogCount("[b] none true"), "none; " + rig.LastErrors());
                Check.Equal(0, Looks(rig.Host), "nothing to take back");
                In(rig, a, one, "world.set_traffic(false)");
                In(rig, b, two, "print('others', world.set_traffic(true))");
                Check.Equal(1, rig.Host.LogCount("[b] others true"), "others; " + rig.LastErrors());
                Check.Equal("off", Puts(rig.Host), "another's wish taken back");
                In(rig, b, two, "world.set_traffic(false) print('own', world.set_traffic(true))");
                Check.Equal(1, rig.Host.LogCount("[b] own true"), "own; " + rig.LastErrors());
                Check.That(!rig.Host.TrafficOn, "on while a holds it");
                In(rig, a, one, "world.set_traffic(true)");
                Back(rig, "the last one");
                return "";
            });

            Add(list, "TF4", () =>
            {
                var rig = new Rig();
                var dir = Rig.Dir("case", TrafficOff);
                var pack = rig.Start(dir);
                rig.Idle();
                Play(rig, 3);
                Check.That(!rig.Host.TrafficOn, "on while the pack runs");
                pack.Stop("test", true);
                Back(rig, "the pack stopped");
                rig.S.Packs.Clear();
                rig.Start(dir);
                rig.Idle();
                Check.That(!rig.Host.TrafficOn, "not off again");
                rig.S.UnloadAll("reload");
                Back(rig, "reload");
                return "";
            });

            Add(list, "TF5", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                rig.Host.HasTraffic = false;
                var scope = Open(pack, "one");
                In(rig, pack, scope, TrafficOff);
                Logged(rig, "traffic false not available right now");
                Play(rig, 3);
                pack.EndScope(scope, "test", false);
                Check.Equal("off", Puts(rig.Host), "held or looked at");
                return "";
            });

            Add(list, "TF6", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var ridden = rig.Host.NewCar(player: 1);
                var empty = rig.Host.NewCar();
                In(rig, pack, Open(pack, "one"), TrafficOff);
                Check.That(!rig.Host.Cars.Contains(empty), "the empty car stays");
                Play(rig, 3);
                Check.That(rig.Host.Cars.Contains(ridden), "gone with somebody in it");
                ridden.Player = null;
                Play(rig, Limits.TrafficLookSeconds + 0.05);
                Check.That(!rig.Host.Cars.Contains(ridden), "still there after they're out");
                return "";
            });

            Add(list, "TF7", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                In(rig, pack, Open(pack, "one"), TrafficOff);
                Check.That(rig.Host.NewCar() == null, "a new car while off");
                for (int i = 0; i < 2; i++)
                {
                    Play(rig, 0.3);
                    rig.Host.Cars.Add(new TestHost.TestCar());     // was on its way
                    Play(rig, Limits.TrafficLookSeconds + 0.05);
                    Check.Equal(0, rig.Host.Cars.Count, "still there, time " + i);
                }
                // Once a second, not once a frame.
                int calls = Looks(rig.Host);
                Play(rig, 5);
                Check.That(Looks(rig.Host) - calls >= 4 && Looks(rig.Host) - calls <= 5, "looks in 5 s: " + (Looks(rig.Host) - calls));
                return "";
            });

            Add(list, "TF8", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "world.set_traffic(false)", "false not the host");
                Says(rig, pack, "world.set_traffic(true)", "false not the host");
                Check.Equal(0, Looks(rig.Host), "the game was asked");
                // Not the host any more: nothing is written, also at the end.
                rig.Host.IsAuthority = true;
                var scope = Open(pack, "one");
                In(rig, pack, scope, TrafficOff);
                rig.Host.IsAuthority = false;
                Play(rig, 3);
                pack.EndScope(scope, "test", false);
                Check.Equal("off", Puts(rig.Host), "written by a joined player");
                return "";
            });

            Add(list, "TF9", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "print('after', world.set_traffic(false)) print('back', world.set_traffic(true))");
                Logged(rig, "after false the mode or script has ended");
                Logged(rig, "back false the mode or script has ended");
                Check.Equal(0, Looks(rig.Host), "the game was asked");
                return "";
            });

            Add(list, "TF10", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                foreach (var wrong in new[] { "nil", "0", "'off'", "" })
                    Errors(rig, pack, "world.set_traffic(" + wrong + ")", "bad argument #1 to 'world.set_traffic' (boolean expected)");
                Check.Equal(0, Looks(rig.Host), "the game was asked");
                return "";
            });

            Add(list, "TF11", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var scope = Open(pack, "one");
                In(rig, pack, scope, "world.set_traffic(false) world.set_traffic(true) world.set_traffic(false)");
                Check.Equal("off on off", Puts(rig.Host), "the calls");
                Check.Equal(1, scope.Ends.Count, "held once");
                pack.EndScope(scope, "test", false);
                Check.Equal("off on off on", Puts(rig.Host), "put back once");
                Back(rig, "ended");
                return "";
            });

            Add(list, "TF12", () =>
            {
                var (rig, _) = RaceOff(stop: "print('from on_stop', world.set_traffic(false))");
                SwitchTo(rig, "case:m");
                SwitchTo(rig, "none");
                Logged(rig, "from on_stop true");
                Back(rig, "on_stop");
                return "";
            });

            // A wish whose scope never ended: the world going drops it all the same.
            Add(list, "TF13", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var lost = Open(pack, "lost");
                In(rig, pack, lost, TrafficOff);
                pack.Scopes.Remove(lost);
                rig.S.StopAll("world unloading", true);
                int calls = Looks(rig.Host);
                Play(rig, 3);
                Check.Equal(calls, Looks(rig.Host), "looked at in the next world");
                return "";
            });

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
