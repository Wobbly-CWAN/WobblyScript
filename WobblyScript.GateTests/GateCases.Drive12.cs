using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // player:drive, and anchor in a vehicle.
    internal static partial class GateCases
    {
        private sealed class Driver
        {
            public readonly Rig Rig = new Rig();
            public TestHost H => Rig.Host;
            private readonly Dictionary<string, (PackRuntime Pack, Scope Scope)> packs = new Dictionary<string, (PackRuntime, Scope)>();

            // Player 2 stands at 2 2 3 with a body; the game moves at once.
            public Driver(params string[] ids)
            {
                foreach (var (kind, group) in new[] { ("sports_car", "land"), ("speed_boat", "sea"), ("yellow_plane", "air") })
                    Rig.Things.Add(new SpawnRow { Id = kind, Kind = SpawnRow.VehicleKind, Group = group + " vehicles", Label = kind, Prefab = kind });
                H.TeleportsNow = H.TeleportsMove = true;
                Join(2);
                foreach (var id in ids.Length > 0 ? ids : new[] { "a" }) Load(id);
            }

            public PackRuntime Load(string id, params string[] permissions)
            {
                if (permissions.Length == 0) permissions = new[] { "world.spawn", "players.control" };
                foreach (var permission in permissions) Rig.Approved.Add(id + "/" + permission);
                var pack = Rig.Start(Rig.Dir12(id, "", Permits(permissions), "1.2"));
                Check.That(pack != null, id + " didn't start: " + Rig.Last.Reason);
                packs[id] = (pack, Open(pack, "drives"));
                Run("p = players.all()[2] function at(x, y, z) return position.new(x, y or 0, z or 0, 0) end", id);
                return pack;
            }

            public void Join(uint id)
            {
                H.AddPlayer(id, "P" + id, false);
                H.Looks[id] = new HoldLook(false, false, false);
                H.BodyIds[id] = 1;
                H.States[(id, PlayerState.Seated)] = false;
                For(0.2);
            }

            public PackRuntime Pack(string id = "a") => packs[id].Pack;
            public void Run(string code, string pack = "a") => In(Rig, packs[pack].Pack, packs[pack].Scope, code);
            public void For(double seconds) => Rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));
            public void End(string pack = "a") => packs[pack].Pack.EndScope(packs[pack].Scope, "test", false);

            public void Drive(string where = "at(20)", string kind = "sports_car", string pack = "a") =>
                Run("log.info('drive', p:drive('" + kind + "', " + where + "))", pack);

            /// <summary>The vehicle calls since the last read.</summary>
            public string Calls()
            {
                var calls = string.Join(", ", H.VehicleCalls);
                H.VehicleCalls.Clear();
                return calls;
            }

            public int Count(string part) => H.Logs.Count(l => l.Contains(part));
            public string Alive => string.Join(" ", H.Objects.Values.Where(o => o.Alive).Select(o => o.Key));
            public int Failures => Count("couldn't be put in");

            public void Events() => Run("p.seated:connect(function() log.info('sat') end) p.unseated:connect(function() log.info('stood') end)");

            // Every vehicle that was held has been let go.
            public void EachPlaceLeftOnce()
            {
                var kept = H.PlaceCalls.Where(c => c.StartsWith("keep ")).Select(c => "leave " + c.Substring(5)).ToList();
                var left = H.PlaceCalls.Where(c => c.StartsWith("leave ")).ToList();
                Check.That(kept.Count > 0, "no place was kept");
                Check.Equal(string.Join(" ", kept.OrderBy(c => c)), string.Join(" ", left.OrderBy(c => c)), "places let go");
            }

            public string At(long key) => H.Objects[key].X + " " + H.Objects[key].Z;

            // Players 3 on join, and all but the host drive to the same place.
            public void Race(int drivers, double yaw)
            {
                for (uint id = 3; id < 2 + drivers; id++) Join(id);
                Run("for _, q in ipairs(players.all()) do if q.id ~= '1' then q:drive('sports_car', position.new(100, 0, 0, " + yaw + ")) end end");
            }

            public void NoneHeld()
            {
                var held = H.VehicleCalls.Where(c => c.StartsWith("prepare ")).Select(c => c.Substring(8)).ToList();
                foreach (var key in held)
                    Check.That(H.VehicleCalls.Any(c => c == "free " + key || c == "free " + key + " fly"), "vehicle " + key + " is still held");
            }
        }

        private static void Drive12(List<GateCase> list)
        {
            Add(list, "DR1", () =>
            {
                var d = new Driver();
                d.Events();
                d.Drive();
                Said(d.Rig, "drive true");
                var car = d.H.Objects.Values.Single();
                Check.Equal("20 0 0", car.X + " " + car.Y + " " + car.Z, "the car's place");
                d.For(0.4);
                Check.Equal("prepare 1", d.Calls(), "before the car has settled");
                d.For(0.3);
                Check.Equal("let go 2, seat 2 1, free 1", d.Calls(), "seated");
                Check.Equal("1|0|0", d.Count("] sat") + "|" + d.Count("] stood") + "|" + d.H.Teleports.Count, "events and teleports");
                Check.That(!d.Rig.S.Moves.Busy(2) && d.Failures == 0, "not over");
                return "spawned, held, seated, let go";
            });

            Add(list, "DR2", () =>
            {
                var d = new Driver();
                d.Drive();
                d.For(1);
                d.Events();
                d.For(0.3);
                d.Calls();
                d.Drive("at(60)", "speed_boat");
                d.For(0.7);
                Check.Equal("prepare 2, let go 2, seat 2 1>2, free 2", d.Calls(), "car to boat");
                d.For(0.5);
                Check.Equal("1 2", d.Alive, "the old one at once");
                d.For(0.6);
                Check.Equal("2", d.Alive, "after a second");
                Check.Equal("0|0", d.Count("] sat") + "|" + d.Count("] stood"), "events");
                return "swapped without an event";
            });

            Add(list, "DR3", () =>
            {
                var d = new Driver();
                d.H.Airborne.Add(1);
                d.H.Ahead = false;
                d.Drive("at(0, 150)", "yellow_plane");
                d.For(0.6);
                Check.Equal("prepare 1, let go 2, seat 2 1", d.Calls(), "the pilot isn't looking ahead yet");
                d.For(0.2);
                d.H.Ahead = true;
                d.For(0.05);
                Check.Equal("free 1 fly", d.Calls(), "looking ahead");
                d.H.Airborne.Add(2);
                d.H.Ahead = false;
                d.Drive("at(60, 150)", "yellow_plane");
                d.For(1.3);
                Check.Equal("prepare 2, let go 2, seat 2 1>2", d.Calls(), "never looking ahead, within a second");
                d.For(0.4);
                Check.Equal("free 2 fly", d.Calls(), "after a second");
                d.Run("p:set_camera('fixed', at(0, 10), at(20))");
                d.H.Airborne.Add(3);
                d.Drive("at(120, 150)", "yellow_plane");
                d.For(0.6);
                Check.Equal("prepare 3, let go 2, seat 2 2>3, free 3 fly", d.Calls(), "with a script's camera");
                return "flies off when the pilot looks ahead, at the latest after 1 s";
            });

            Add(list, "DR4", () =>
            {
                var d = new Driver();
                d.H.Ahead = false;
                d.Drive("at(20)", "yellow_plane");
                d.For(0.7);
                Check.Equal("prepare 1, let go 2, seat 2 1, free 1", d.Calls(), "on the ground");
                return "stays";
            });

            Add(list, "DR5", () =>
            {
                var d = new Driver();
                d.H.Airborne.Add(1);
                d.Run("log.info('drive', p:drive('yellow_plane', at(0, 150))) log.info('anchor', p:anchor())");
                Said(d.Rig, "anchor true");
                d.For(0.7);
                Check.Equal("prepare 1, let go 2, seat 2 1, hold vehicle 2, free 1", d.Calls(), "held before our own hold ends");
                d.For(1);
                Check.Equal("", d.Calls(), "held");
                d.Run("p:release()");
                Check.Equal("let go 2", d.Calls(), "released");

                var c = new Driver();
                c.H.Sit(2, true);       // in a map car
                c.Run("p:drive('sports_car', at(20)) log.info('anchor', p:anchor())");
                Said(c.Rig, "anchor true");
                c.For(0.7);
                Check.Equal("prepare 1, let go 2, seat 2 1, hold vehicle 2, free 1", c.Calls(), "not the old car");
                return "anchor after drive holds the new vehicle";
            });

            Add(list, "DR6", () =>
            {
                var d = new Driver();
                d.Run("p:anchor()");
                d.For(1);
                d.Calls();
                d.Drive();
                d.For(0.7);
                Check.Equal("prepare 1, let go 2, seat 2 1, hold vehicle 2, free 1", d.Calls(), "a held player");
                d.For(1);
                Check.Equal("", d.Calls(), "still held");
                Check.That(d.H.VehiclesHeld.Contains(2), "not held");
                return "let go, seat, hold, free";
            });

            Add(list, "DR7", () =>
            {
                var d = new Driver();
                d.H.Sit(2, true);       // a map vehicle: none of ours
                d.Events();
                d.Drive();
                d.For(0.7);
                Check.Equal("prepare 1, let go 2, seat 2 1, free 1", d.Calls(), "out of a map car");
                d.Join(3);
                d.Run("p = players.all()[3]");
                d.H.Sit(3, true);       // a passenger of player 2
                d.Drive("at(60)");
                d.For(2);
                Check.Equal("prepare 2, let go 3, seat 3 2, free 2", d.Calls(), "a passenger");
                Check.Equal("1 2", d.Alive, "the other car");
                Check.Equal("0", d.Count("] stood").ToString(), "events");

                // The game gets them out of a map car and, frames later, into the new one.
                d.H.Sit(3, true);
                d.For(0.3);
                d.Events();
                d.H.HoldSeats = true;
                d.Drive("at(90)");
                d.For(0.7);
                d.H.Sit(3, false);
                d.For(0.5);
                d.H.AnswerSeats();
                d.For(0.3);
                Check.Equal("0|0", d.Count("] sat") + "|" + d.Count("] stood"), "events on the way");
                return "only they get out";
            });

            Add(list, "DR8", () =>
            {
                var d = new Driver();
                d.H.States[(2, PlayerState.Dead)] = true;
                d.H.Looks.Remove(2);
                d.Drive();
                Said(d.Rig, "drive true");
                d.For(20);
                Check.Equal("", d.Alive, "a vehicle for a dead player");
                d.Run("p:respawn(at(5))");
                d.For(0.1);
                Check.Equal(1, d.H.Respawns.Count, "the respawn waits behind the drive");
                d.H.Moves.Last()(null);
                d.H.States[(2, PlayerState.Dead)] = false;
                d.H.Looks[2] = new HoldLook(false, false, false);
                d.For(1.5);
                Check.Equal("prepare 1, let go 2, seat 2 1, free 1", d.Calls(), "with the new body");
                // Dead while the new vehicle settles: it goes, and they get another one.
                d.Drive("at(60)");
                d.For(0.1);
                d.H.Looks.Remove(2);
                d.For(1);
                Check.Equal("1", d.Alive, "the vehicle of a player without a body");
                d.H.Looks[2] = new HoldLook(false, false, false);
                d.For(2);
                Check.Equal("3", d.Alive, "driven with the next body");
                d.NoneHeld();
                return "waits for a body";
            });

            Add(list, "DR9", () =>
            {
                var d = new Driver();
                d.Join(3);
                d.H.Place(3, 20, 1, 0);
                d.Drive();
                var car = d.H.Objects[1];
                Check.Equal("26 0", car.X + " " + car.Z, "beside a player");
                d.For(1);
                d.Join(4);
                d.Run("p = players.all()[4]");
                d.Drive("at(24)");
                Check.Equal("36 0", d.At(2), "beside a driven vehicle");
                d.Run("world.spawn('golf_cart', at(200))");
                d.For(1);
                d.Drive("at(200)");
                Check.Equal("206 0", d.At(4), "beside an empty vehicle");

                var race = new Driver();
                race.Race(8, 0);
                var places = race.H.Objects.Values.Select(o => o.X + " " + o.Z).ToList();
                Check.Equal("100 0|106 0|94 0|112 0|88 0|118 0|82 0|100 -11", string.Join("|", places), "eight at one place");
                return "6 m steps, then a row behind";
            });

            Add(list, "DR10", () =>
            {
                var d = new Driver();
                d.H.Place(1, 500, 2, 3);        // the host stands at one of the places
                for (int i = 0; i < 42; i++) d.H.SpawnAnswers.Enqueue("blocked");
                d.Events();
                d.Drive();
                d.For(1);
                Check.Equal("42||1|0", d.H.Objects.Count + "|" + d.Alive + "|" + d.Failures + "|" + d.Count("] stood"), "tries, vehicles, lines, events");
                Said(d.Rig, "drive true");
                Check.That(d.H.Logged("P2 couldn't be put in sports_car: blocked") && !d.Rig.S.Moves.Busy(2), "the line, or still busy");
                return "42 places, then one log line";
            });

            Add(list, "DR11", () =>
            {
                var d = new Driver();
                d.H.SeatAnswers.Enqueue("seat taken");
                d.Drive();
                d.For(1.5);
                Check.Equal("prepare 1, let go 2, seat 2 1, free 1, prepare 2, let go 2, seat 2 2, free 2", d.Calls(), "once");
                Check.Equal("1 2|0", d.Alive + "|" + d.Failures, "the taken one stays");

                var t = new Driver();
                for (int i = 0; i < 3; i++) t.H.SeatAnswers.Enqueue("seat taken");
                t.Drive();
                t.For(4);
                Check.Equal("1 2 3|1", t.Alive + "|" + t.Failures, "three times");
                Check.Equal(3, t.H.Objects.Count, "no fourth");
                t.NoneHeld();
                return "a taken vehicle stays theirs; 3 tries";
            });

            Add(list, "DR12", () =>
            {
                var d = new Driver();
                d.H.Sit(2, true);
                d.For(0.3);
                for (int i = 0; i < 5; i++) d.H.SeatAnswers.Enqueue("failed");
                d.Run("p.unseated:connect(function() p:drive('sports_car', at(40)) end)");
                d.Drive();
                d.For(5);
                Check.Equal("2|2|", d.Count("couldn't be put in") + "|" + d.H.Objects.Count + "|" + d.Alive, "drives, vehicles");
                return "a drive from unseated can't loop";
            });

            Add(list, "DR13", () =>
            {
                foreach (var phase in new[] { "arriving", "waiting", "seating", "camera" })
                {
                    var d = new Driver();
                    d.Drive("at(20)");
                    d.For(1);
                    d.H.Objects[1].InUse = true;
                    d.H.HoldSpawns = phase == "arriving";
                    d.H.HoldSeats = phase == "seating";
                    d.H.Ahead = phase != "camera";
                    d.H.Airborne.Add(2);
                    d.Drive("at(60)", "yellow_plane");
                    d.For(phase == "waiting" || phase == "arriving" ? 0.2 : 0.7);
                    if (phase == "camera")
                    {
                        // Out of the old one, in the new one.
                        d.H.Objects[1].InUse = false;
                        d.H.Objects[2].InUse = true;
                    }
                    d.End();
                    Check.That(!d.Rig.S.Moves.Busy(2) && !d.Rig.S.Drives.Under(2), phase + ": not over");
                    d.H.AnswerSpawns();
                    d.H.AnswerSeats();
                    d.For(2);
                    // In the camera phase they sit in the new one, which goes when they get out.
                    Check.Equal(phase == "camera" ? "2" : "1", d.Alive, phase + ": vehicles");
                    Check.Equal(0, d.Failures, phase + ": lines");
                    if (phase == "camera") Check.That(d.H.VehicleCalls.Contains("free 2 fly"), "flying: keeps flying");
                    d.NoneHeld();
                    foreach (var o in d.H.Objects.Values) o.InUse = false;
                    d.For(1.5);
                    Check.Equal("", d.Alive, phase + ": once they're out");
                }
                return "nothing new, nothing held, the old one when empty";
            });

            Add(list, "DR14", () =>
            {
                foreach (var phase in new[] { "arriving", "waiting", "seating", "camera" })
                {
                    var d = new Driver();
                    d.Drive("at(20)");
                    d.For(1);
                    d.H.Objects[1].InUse = true;
                    d.H.HoldSpawns = phase == "arriving";
                    d.H.HoldSeats = phase == "seating";
                    d.H.Ahead = phase != "camera";
                    d.H.Airborne.Add(2);
                    d.Drive("at(60)", "yellow_plane");
                    d.For(phase == "waiting" || phase == "arriving" ? 0.2 : 0.7);
                    d.H.RemovePlayer(2);
                    d.For(0.3);
                    Check.That(!d.Rig.S.Moves.Busy(2) && !d.Rig.S.Drives.Under(2), phase + ": not over");
                    d.H.AnswerSpawns();
                    d.H.AnswerSeats();
                    d.For(2);
                    Check.Equal("1", d.Alive, phase + ": vehicles");
                    d.H.Objects[1].InUse = false;
                    d.For(1.5);
                    Check.Equal("|0", d.Alive + "|" + d.Failures, phase + ": once it's empty");
                    d.NoneHeld();
                    Check.Equal("", d.Rig.LastErrors(), phase + ": errors");
                }
                return "their vehicles go when empty";
            });

            Add(list, "DR15", () =>
            {
                var d = new Driver();
                d.H.TeleportsNow = false;
                d.Run("p:teleport(at(5)) p:drive('sports_car', at(20)) p:drive('speed_boat', at(40))");
                d.H.Moves.Last()(null);
                d.For(1);
                Check.Equal("speed_boat", string.Join(" ", d.H.Objects.Values.Select(o => o.Row.Id)), "vehicles");
                Check.Equal(0, d.Failures, "lines");
                return "the newer replaces the one not started";
            });

            Add(list, "DR16", () =>
            {
                var d = new Driver();
                d.Run("for name, x in pairs{ between = 50, there = 100 } do " +
                    "areas.circle(at(x), 8).entered:connect(function() log.info('in', name) end) end");
                d.For(0.3);
                d.Drive("at(100)");
                d.For(2);
                Check.Equal("1|0", d.Count("] in there") + "|" + d.Count("] in between"), "areas");
                return "entered where they arrive, not on the way";
            });

            Add(list, "DR17", () =>
            {
                var d = new Driver();
                var pack = d.Pack();
                Errors(d.Rig, pack, "players.all()[2]:drive('sports_cat')", "no kind 'sports_cat', did you mean 'sports_car'?");
                Errors(d.Rig, pack, "players.all()[2]:drive('beach_ball')", "can't be driven");
                Errors(d.Rig, pack, "players.all()[2]:drive('sports_car', position.new(20, 0, 0), 1)", "takes 2 arguments, got 3");
                const string Why = "select(2, players.all()[2]:drive('sports_car'))";
                Says(d.Rig, pack, "select(2, players.all()[2]:drive('sports_car', position.new(3000, 0, 0)))", "position out of range");
                d.H.Available = false;
                Says(d.Rig, pack, Why, "not available right now");
                d.H.Available = true;
                d.H.IsAuthority = false;
                Says(d.Rig, pack, Why, "not the host");
                d.H.IsAuthority = true;
                foreach (var (id, only) in new[] { ("b", "world.spawn"), ("c", "players.control") })
                    Says(d.Rig, d.Load(id, only), Why, "not allowed");
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(d.Rig, pack, ended, "log.info('ended', select(2, players.all()[2]:drive('sports_car')))");
                Said(d.Rig, "ended the mode or script has ended");
                d.Run("q = p d = q.drive");
                d.Run("for i = 1, 32 do world.spawn('golf_cart', at(i * 10, 0, 500)) end");
                d.Run("log.info('full', select(2, p:drive('sports_car')))");
                Said(d.Rig, "full too many at once");
                d.Run("modes = nil for _, o in ipairs(world.objects()) do o:remove() end");
                d.H.RemovePlayer(2);
                d.Run("log.info('gone', select(2, d(q, 'sports_car')))");
                Said(d.Rig, "gone player left");
                Check.Equal(32, d.H.Objects.Count, "a refused drive made a vehicle");
                return "errors and reasons";
            });

            Add(list, "DR18", () =>
            {
                foreach (var runtime in new[] { "1.0", "1.1" })
                {
                    var m = new Movers(("a", runtime));
                    m.Run("a", "log.info('a', p.drive == nil)");
                    Check.That(m.Host.Logs.Any(l => l.EndsWith("] a true")), runtime + " sees drive: " + Lines(m.Rig));
                }
                return "not for 1.0 and 1.1";
            });

            Add(list, "DR19", () =>
            {
                var d = new Driver();
                d.H.Sit(2, true);
                d.Run("log.info('anchor', p:anchor())");
                Said(d.Rig, "anchor true");
                d.For(2);
                Check.Equal("hold vehicle 2", d.Calls(), "held in the car");
                d.H.HoldCalls.Clear();
                d.H.Sit(2, false);      // they get out by themselves
                d.For(8);
                Check.Equal("let go 2", d.Calls(), "the car");
                Check.Equal("let go 2, stand 2", string.Join(", ", d.H.HoldCalls), "on foot");

                d.H.Sit(2, true);
                d.Run("p:release() p:anchor()");
                d.Calls();
                d.Run("p:anchor(at(9))");
                d.H.Sit(2, false);      // the move takes them out
                d.For(2);
                Check.Equal("let go 2", d.Calls(), "the car, before the move");
                Check.Equal(9f, d.H.Teleports.Last().X, "to the place");
                Check.That(!d.H.VehiclesHeld.Contains(2), "the car is still held");
                return "held in the car, on foot after getting out, moved by anchor(position)";
            });

            Add(list, "DR22", () =>
            {
                var d = new Driver();
                d.H.Sit(2, true);
                d.Run("p:anchor()");
                d.For(2);
                d.Calls();
                for (int i = 0; i < 42; i++) d.H.SpawnAnswers.Enqueue("blocked");
                d.Drive();
                d.For(2);
                Check.Equal("1|", d.Failures + "|" + d.Calls(), "failures, the car");
                Check.That(d.H.VehiclesHeld.Contains(2), "the car isn't held");
                return "a drive that fails leaves them held in their car";
            });

            Add(list, "DR20", () =>
            {
                var d = new Driver("a", "b");
                d.H.Sit(2, true);
                d.Run("p:anchor()");
                d.Run("p:anchor()", "b");
                d.Calls();
                d.Run("p:release()", "b");
                d.For(1);
                Check.Equal("", d.Calls(), "one still holds");
                Check.That(d.H.VehiclesHeld.Contains(2), "not held");
                d.End();
                Check.Equal("let go 2", d.Calls(), "the last one's scope ends");
                return "until the last one lets go";
            });

            Add(list, "DR21", () =>
            {
                var d = new Driver();
                d.Join(3);
                d.Join(4);
                d.Run(Race);
                d.For(1);
                Check.Equal(3, d.H.VehiclesHeld.Count, "on the start line");
                d.For(5);
                Check.Equal("0|3", d.H.VehiclesHeld.Count + "|" + d.H.Driving.Count, "go");
                for (int number = 1; number <= 10; number++)
                {
                    if (number == 3)
                    {
                        d.H.Sit(2, false);      // a crash
                        d.For(2);
                        Check.That(d.H.Driving.ContainsKey(2), "not back after the crash");
                    }
                    if (number == 5) d.H.RemovePlayer(4);
                    foreach (var id in new uint[] { 2, 3, 4 })
                    {
                        if (d.H.PlayerById(id) == null) continue;
                        d.H.Place(id, number * 100, 1, 0);
                        d.For(0.3);
                    }
                    d.For(1);
                }
                d.For(2);
                Check.That(d.H.Logged("Everyone has finished"), "not over: " + d.Rig.LastErrors() + Lines(d.Rig));
                Check.Equal("", d.Rig.LastErrors(), "errors");
                d.End();
                d.For(2);
                foreach (var o in d.H.Objects.Values) o.InUse = false;
                d.For(2);
                Check.Equal("|0", d.Alive + "|" + d.H.VehiclesHeld.Count, "vehicles and holds left");
                return "to the end, no vehicle left";
            });

            Add(list, "DR23", () =>
            {
                foreach (var yaw in new[] { 0, 90 })
                {
                    var d = new Driver();
                    d.Race(16, yaw);
                    d.For(2);
                    var cars = d.H.Objects.Values.ToList();
                    Check.Equal("16|0", cars.Count + "|" + d.Failures, "cars, failures");
                    for (int i = 0; i < cars.Count; i++)
                        for (int j = 0; j < i; j++)
                        {
                            float x = Math.Abs(cars[i].X - cars[j].X), z = Math.Abs(cars[i].Z - cars[j].Z);
                            var (side, back) = yaw == 0 ? (x, z) : (z, x);
                            Check.That(side > 5.9f || back > 10.9f, "cars " + j + " and " + i + " touch at yaw " + yaw);
                        }
                    if (yaw == 90)
                        Check.Equal("100 0|100 -6|100 6|100 -12|100 12|100 -18|100 18|89 0",
                            string.Join("|", cars.Take(8).Select(c => (int)Math.Round(c.X) + " " + (int)Math.Round(c.Z))), "turned");
                }
                return "16 at one place, whichever way they face";
            });

            Add(list, "DR24", () =>
            {
                var d = new Driver();
                for (int i = 0; i < 2; i++) d.H.SpawnAnswers.Enqueue("blocked");
                d.Drive("at(100)");
                d.For(1);
                Check.Equal("94 0|1|0", d.At(3) + "|" + d.H.Driving.Count + "|" + d.Failures, "car, driven, failures");
                d.EachPlaceLeftOnce();
                return "the third place";
            });

            Add(list, "DR25", () =>
            {
                var d = new Driver();
                d.H.PlaceAnswer = false;
                d.Drive();
                d.For(16);      // longer than a drive may take
                Check.Equal("0", d.H.Objects.Count.ToString(), "a vehicle before the map is there");
                d.H.PlaceAnswer = true;
                d.H.HoldSeats = true;
                d.For(3);       // 19 s in all
                d.H.AnswerSeats();
                d.For(0.3);
                Check.Equal("1|1|0", d.H.Objects.Count + "|" + d.H.Driving.Count + "|" + d.Failures, "cars, driven, failures");
                d.EachPlaceLeftOnce();
                return "loading isn't counted";
            });

            Add(list, "DR26", () =>
            {
                var d = new Driver();
                d.H.PlaceAnswer = null;
                d.Drive();
                d.For(1);
                Check.That(d.H.Logged("P2 couldn't be put in sports_car: failed") && !d.Rig.S.Moves.Busy(2), "the line, or still busy");
                Check.Equal("0|1", d.H.Objects.Count + "|" + d.Failures, "vehicles, failures");
                d.EachPlaceLeftOnce();
                return "a map that doesn't load fails the drive";
            });

            Add(list, "DR27", () =>
            {
                foreach (var way in new[] { "left", "ended", "stopped" })
                {
                    var d = new Driver();
                    d.H.PlaceAnswer = false;
                    d.Drive();
                    d.For(1);
                    if (way == "left") d.H.RemovePlayer(2);
                    else if (way == "ended") d.End();
                    else d.Rig.S.StopAll("end", false);
                    d.H.PlaceAnswer = true;
                    d.For(1);
                    Check.Equal("0", d.H.Objects.Count.ToString(), way + ": vehicles");
                    d.EachPlaceLeftOnce();
                }
                return "each way out while loading lets the place go";
            });

            Add(list, "DR28", () =>
            {
                var d = new Driver();
                d.Drive();
                d.For(1);
                d.EachPlaceLeftOnce();

                var taken = new Driver();
                for (int i = 0; i < 3; i++) taken.H.SeatAnswers.Enqueue("seat taken");
                taken.Drive();
                taken.For(4);
                taken.EachPlaceLeftOnce();

                var dead = new Driver();
                dead.Drive();
                dead.For(0.1);
                dead.H.Looks.Remove(2);
                dead.For(1);
                dead.EachPlaceLeftOnce();
                return "every kept place is let go once";
            });

            Add(list, "DR29", () =>
            {
                // Place 0 is refused, so the car goes to place 1, at x 106.
                string Car(Func<float, float, float, float?> ground, string kind = "sports_car")
                {
                    var d = new Driver();
                    d.H.Ground = ground;
                    d.H.SpawnAnswers.Enqueue("blocked");
                    d.Drive("at(100, 0.5)", kind);
                    d.For(1);
                    Check.Equal(0, d.Failures, "failures");
                    var car = d.H.Objects.Values.Last();
                    d.EachPlaceLeftOnce();
                    return car.X + " " + car.Y;
                }
                Check.Equal("106 2.5", Car((x, y, z) => x > 103 ? 2 : 0), "higher ground");
                Check.Equal("94 0.5", Car((x, y, z) => x > 103 ? (float?)null : 0), "no ground there");
                Check.Equal("106 0.5", Car((x, y, z) => x > 103 ? 2 : (float?)null), "asked in the air");
                Check.Equal("108 0.5", Car((x, y, z) => x > 103 ? 2 : 0, "speed_boat"), "a boat");
                return "a land vehicle keeps its height over the ground";
            });

            Add(list, "DR30", () =>
            {
                var d = new Driver();
                d.H.Place(2, 20, 0, 4.5f);
                d.Drive();
                var up = d.H.Teleports.Single();
                Check.Equal("20 5 0", up.X + " " + up.Y + " " + up.Z, "up first");
                return "a car is longer than it's wide";
            });

            Add(list, "DR31", () =>
            {
                foreach (var why in new[] { "dead", "no character" })
                {
                    var d = new Driver();
                    var answers = new List<string>();
                    d.Rig.S.Moves.Finished += (id, move, answer) => answers.Add(answer ?? "null");
                    d.H.HoldSeats = true;
                    d.H.SeatAnswers.Enqueue(why);
                    d.Drive();
                    d.For(0.7);
                    d.H.AnswerSeats();
                    d.H.Looks.Remove(2);
                    d.H.HoldSeats = false;
                    d.For(2);
                    Check.Equal("|", d.Alive + "|" + string.Join(" ", answers), why + ": while they have no body");
                    d.H.Looks[2] = new HoldLook(false, false, false);
                    d.For(2);
                    Check.Equal("2|1|null", d.Alive + "|" + d.H.Driving.Count + "|" + string.Join(" ", answers), why);
                    d.NoneHeld();
                    d.EachPlaceLeftOnce();
                }
                return "dead while being seated: waits for a body";
            });

            Add(list, "DR32", () =>
            {
                var d = new Driver();
                d.Drive();
                d.For(1);
                d.H.SeatAnswers.Enqueue("failed");
                d.Drive("at(60)");
                d.For(2);
                Check.Equal("|1", d.Alive + "|" + d.Failures, "a change that failed");

                var t = new Driver();
                t.Drive();
                t.For(1);
                for (int i = 0; i < 3; i++) t.H.SeatAnswers.Enqueue("seat taken");
                t.Drive("at(60)");
                t.For(4);
                Check.That(t.H.Objects[1].Alive && t.Failures == 1, "the car they still drive went");
                return "the old vehicle goes after a failed change, not after a taken seat";
            });
        }

        // plan-120-modes.md's race, with areas for the checkpoints.
        private const string Race = @"
local changes = { [4] = 'speed_boat', [8] = 'yellow_plane' }
local racers = {}
local function drive(player) player:drive(racers[player.id].kind, racers[player.id].place) end
for number = 1, 10 do
  areas.circle(position.new(number * 100, 0, 0), 30).entered:connect(function(player)
    local racer = racers[player.id]
    if not racer or number ~= racer.goal then return end
    if number == 10 then
      racers[player.id] = nil
      if not next(racers) then log.info('Everyone has finished') end
      return
    end
    racer.goal, racer.place = number + 1, position.new(number * 100, 0, 40, 90)
    if changes[number] then
      racer.kind = changes[number]
      drive(player)
    end
  end)
end
for _, player in ipairs(players.all()) do if player.id ~= '1' then
  racers[player.id] = { goal = 1, kind = 'sports_car', place = player.position }
  drive(player)
  player:anchor()
end end
players.unseated:connect(function(player) if racers[player.id] then drive(player) end end)
players.left:connect(function(player)
  racers[player.id] = nil
  if not next(racers) then log.info('Everyone has finished') end
end)
task.spawn(function()
  task.wait(5)
  for _, player in ipairs(players.all()) do player:release() end
end)
";
    }
}
