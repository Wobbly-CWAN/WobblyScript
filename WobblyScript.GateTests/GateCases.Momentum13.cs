using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // player:drive with keep_speed: the new vehicle changes places with the old one.
    internal static partial class GateCases
    {
        private static void Keep(Driver d, string where = "nil", string kind = "speed_boat", string player = "p") =>
            d.Run(player + ":drive('" + kind + "', " + where + ", {keep_speed = true, done = function(_, ok, why) print('done', tostring(ok), tostring(why)) end})");

        // At the wheel of vehicle 1, at 20 0 0.
        private static Driver Driven()
        {
            var d = new Driver();
            d.Drive();
            d.For(2);
            d.Calls();
            d.H.PlaceCalls.Clear();
            return d;
        }

        // The same call without keep_speed, as for a reset.
        private static void Again(Driver d, string where) =>
            d.Run("p:drive('speed_boat', " + where + ", {done = function(_, ok, why) print('second', tostring(ok), tostring(why)) end})");

        // Where a change goes from `was` to `next`; low over the ground unless said.
        private static string Where(string was, string next, bool inWater, float depth, bool high = false, bool overWater = false)
        {
            SpawnRow Row(string id) => new SpawnRow
            {
                Id = id, Group = (id == "speed_boat" ? "sea" : id == "sea_plane" || id == "yellow_plane" ? "air" : "land") + " vehicles",
            };
            return ChangeRules.Here(Row(was), Row(next), inWater, () => depth, _ => high, null, () => overWater) ? "here" : "place";
        }

        private static void Momentum13(List<GateCase> list)
        {
            Add(list, "MO1", () =>
            {
                var d = Driven();
                d.Events();
                Keep(d);
                d.For(0.4);
                Check.Equal("prepare 2", d.Calls(), "waiting");
                Check.That(d.H.Objects[2].Y >= Limits.DriveParkMeters, "not over the driver: " + d.H.Objects[2].Y);
                Check.That(d.H.ChangeTries.Count == 0, "before it has settled");
                d.For(0.3);
                Check.Equal("2 1>2 here room", string.Join(", ", d.H.ChangeTries), "tries");
                Check.Equal("change 2 1>2 here", d.Calls(), "no free: the host let it go");
                Check.Equal("1 2", d.Alive, "the old one at once");
                Check.Equal(1, d.Count("] done true"), "done");
                d.For(1.1);
                Check.Equal("2", d.Alive, "after a second");
                Check.Equal("0|0|0", d.Count("] sat") + "|" + d.Count("] stood") + "|" + d.H.Teleports.Count, "events and teleports");
                d.EachPlaceLeftOnce();
                return "changed on the spot";
            });

            Add(list, "MO2", () =>
            {
                var d = Driven();
                d.H.Fits = false;
                Keep(d, "at(60)");
                d.For(0.1);
                Check.Equal(2, d.H.KeptPlaces.Count, "the parking spot and the place");
                d.For(1);
                Check.Equal("2 1>2 at 60 0 0 room", string.Join(", ", d.H.ChangeTries), "car to boat");
                Check.Equal("prepare 2, change 2 1>2 at 60 0 0", d.Calls(), "calls");
                d.EachPlaceLeftOnce();

                // A plane put in the air stays held until its pilot looks ahead.
                d.For(2);
                d.H.ChangeTries.Clear();
                d.H.Airborne.Add(3);
                d.H.Ahead = false;
                Keep(d, "at(60, 150)", "yellow_plane");
                d.For(1);
                Check.Equal("prepare 3, change 2 2>3 at 60 150 0", d.Calls(), "still held");
                d.H.Ahead = true;
                d.For(0.05);
                Check.Equal("free 3 fly", d.Calls(), "looking ahead");
                return "went to the place";
            });

            Add(list, "MO3", () =>
            {
                var d = Driven();
                bool full = true;
                d.H.ChangeRule = (place, room) => full ? "no room" : null;
                Keep(d, "at(60)");
                d.For(1.45);
                Check.That(d.H.ChangeTries.Count >= 7 && d.H.ChangeTries.Count <= 10, "every 0.1 s: " + d.H.ChangeTries.Count);
                d.For(0.3);
                full = false;
                d.For(0.3);
                Check.That(d.H.ChangeTries.All(t => t.StartsWith("2 1>2 here")), "went elsewhere: " + string.Join(", ", d.H.ChangeTries));
                Check.Equal("2 1>2 here room|2 1>2 here", d.H.ChangeTries[0] + "|" + d.H.ChangeTries.Last(), "air asked for in the first second only");
                Check.Equal(1, d.Count("] done true"), "done");
                return "later, on the spot";
            });

            Add(list, "MO4", () =>
            {
                var d = Driven();
                d.H.ChangeRule = (place, room) => place == null ? "no room" : null;
                d.Events();
                Keep(d, "at(60)");
                d.For(3.3);
                Check.That(d.H.ChangeTries.All(t => t.StartsWith("2 1>2 here")), "too early: " + d.H.ChangeTries.Last());
                d.For(1);
                Check.Equal("2 1>2 at 60 0 0", d.H.ChangeTries.Last(), "the place");
                Check.Equal("1|0|0", d.Count("] done true") + "|" + d.Count("] sat") + "|" + d.Count("] stood"), "done and events");

                // The place is taken: the one beside it.
                var beside = Driven();
                beside.H.Fits = false;
                beside.H.ChangeRule = (place, room) => place.Value.X == 60 ? "no room" : null;
                Keep(beside, "at(60)", "sports_car");
                beside.For(1.2);
                Check.Equal("2 1>2 at 60 0 0 room, 2 1>2 at 66 0 0 room", string.Join(", ", beside.H.ChangeTries), "beside");
                return "after 3 s at the place";
            });

            Add(list, "MO5", () =>
            {
                foreach (var (where, seconds) in new[] { ("at(60)", Limits.DriveMovingSeconds), ("nil", Limits.DriveHereSeconds) })
                {
                    var d = Driven();
                    d.H.ChangeRule = (place, room) => "no room";
                    Keep(d, where);
                    d.For(0.5 + seconds - 0.3);
                    Check.Equal("1 2|0", d.Alive + "|" + d.Count("] done"), where + ": too early");
                    d.For(0.6);
                    Check.Equal("1|1|1", d.Alive + "|" + d.Count("] done false blocked") + "|" + d.Failures, where + ": blocked");
                    Check.Equal("prepare 2, free 2", d.Calls(), where + ": calls");
                    Check.Equal(1L, d.H.Driving[2], where + ": the old one");
                    d.EachPlaceLeftOnce();
                }
                var water = Driven();
                water.H.Fits = false;
                Keep(water);
                water.For(4);
                Check.Equal("0|1", water.H.ChangeTries.Count + "|" + water.Count("] done false blocked"), "not possible here, no place");
                return "blocked, in the old one";
            });

            Add(list, "MO6", () =>
            {
                // While the new one settles, and while there's no room.
                foreach (var wait in new[] { 0.2, 1.5 })
                {
                    var d = Driven();
                    d.H.ChangeRule = (place, room) => "no room";
                    d.Events();
                    Keep(d);
                    d.For(wait);
                    d.Calls();
                    d.H.Sit(2, false);
                    d.For(2.5);
                    Check.Equal("1|1", d.Count("] stood") + "|" + d.Count("] done true"), wait + ": events");
                    Check.Equal(1, d.Count("] sat"), wait + ": seated again");
                    var calls = d.Calls();
                    Check.That(calls.EndsWith("free 2, prepare 3, let go 2, seat 2 3, free 3"), wait + ": " + calls);
                    Check.Equal("3", d.Alive, wait + ": one vehicle");
                    d.NoneHeld();
                }
                return "got out, then an ordinary drive";
            });

            Add(list, "MO7", () =>
            {
                var setups = new (string Name, Action<Driver> Do)[]
                {
                    ("on foot", d => { }),
                    ("passenger", d => d.H.Sit(2, true)),
                    ("dead", d =>
                    {
                        d.H.States[(2, PlayerState.Dead)] = true;
                        d.H.Looks.Remove(2);
                    }),
                    ("anchored", d =>
                    {
                        d.Drive();
                        d.For(2);
                        d.Run("p:anchor()");
                        d.Calls();
                    }),
                };
                foreach (var (name, setup) in setups)
                {
                    var seen = new List<string>();
                    foreach (var keep in new[] { false, true })
                    {
                        var d = new Driver();
                        setup(d);
                        if (keep) Keep(d, "at(60)", "sports_car");
                        else d.Drive("at(60)");
                        d.For(1);
                        d.H.States[(2, PlayerState.Dead)] = false;
                        if (!d.H.Looks.ContainsKey(2)) d.H.Looks[2] = new HoldLook(false, false, false);
                        d.For(2);
                        Check.Equal(0, d.H.ChangeTries.Count, name + ": a change");
                        seen.Add(d.Calls() + " | " + d.Alive);
                    }
                    Check.Equal(seen[0], seen[1], name);
                }
                return "today's drive";
            });

            Add(list, "MO8", () =>
            {
                var d = new Driver();
                d.Join(3);
                d.Run("q = players.all()[3] p:drive('sports_car', at(20)) q:drive('sports_car', at(20))");
                d.For(2);
                d.Calls();
                d.Run("q = players.all()[3] p:drive('speed_boat', nil, {keep_speed = true}) q:drive('speed_boat', nil, {keep_speed = true})");
                d.For(0.1);
                var a = d.H.Objects[3];
                var b = d.H.Objects[4];
                double apart = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                Check.That(apart >= Limits.DriveSideAir - 0.1, "parked " + apart + " m apart");
                d.For(0.7);
                Check.Equal(2, d.H.ChangeTries.Count, "changes");
                Check.That(d.H.Driving[2] + d.H.Driving[3] == 7 && d.H.Driving[2] != d.H.Driving[3], "driving " + d.H.Driving[2] + " " + d.H.Driving[3]);
                d.For(2);
                Check.Equal("3 4", d.Alive, "the old ones");
                return "both changed";
            });

            Add(list, "MO9", () =>
            {
                var d = Driven();
                d.Run("local function watch(x, name) areas.circle(position.new(x, 0, 0), 1).entered:connect(function() print('in ' .. name) end) end\n" +
                    "watch(30, 'thin') watch(45, 'between')");
                d.H.Place(2, 27, 1, 0);
                d.For(0.3);
                d.H.Fits = false;
                d.H.HoldSeats = true;
                bool full = true;
                d.H.ChangeRule = (place, room) => full ? "no room" : null;
                Keep(d, "at(50)");
                d.For(1);
                d.H.Place(2, 33, 1, 0);
                d.For(0.3);
                Check.Equal(1, d.Count("] in thin"), "driven through while waiting");
                d.H.Place(2, 40, 1, 0);
                d.For(0.3);
                full = false;
                d.For(0.3);
                d.H.AnswerSeats();
                d.For(0.5);
                Check.Equal("1|0|1", d.Count("] done true") + "|" + d.Count("] in between") + "|" + d.Count("] in thin"), "the jump to the place");
                return "counted while driving, not the jump";
            });

            Add(list, "MO10", () =>
            {
                var ends = new (string Name, Action<Driver> Do)[]
                {
                    ("scope", d => d.End()),
                    ("player", d => d.H.RemovePlayer(2)),
                    ("world", d => d.Rig.S.StopAll("world unloading", true)),
                };
                foreach (var (name, end) in ends)
                {
                    var d = Driven();
                    d.H.ChangeRule = (place, room) => "no room";
                    Keep(d, "at(60)");
                    d.For(1);
                    end(d);
                    d.For(2);
                    Check.That(!d.H.Objects[2].Alive, name + ": the new vehicle stays");
                    Check.That(!d.Rig.S.Drives.Under(2) && !d.Rig.S.Moves.Busy(2), name + ": not over");
                    Check.Equal(0, d.H.KeptPlaces.Count, name + ": the map is still held");
                    d.NoneHeld();
                }
                return "nothing left";
            });

            Add(list, "MO11", () =>
            {
                var d = Driven();
                Errors(d.Rig, d.Pack(), "players.all()[2]:drive('speed_boat', nil, {keep_speed = 1})", "keep_speed must be true or false");
                Check.Equal("", d.Calls(), "nothing made");
                d.Run("p:drive('speed_boat', nil, {keep_speed = false})");
                d.For(1);
                Check.Equal("prepare 2, let go 2, seat 2 1>2, free 2", d.Calls(), "false: today's drive");
                return "a boolean";
            });

            Add(list, "MO14", () =>
            {
                // Somebody in the way at a place: never lifted over them, the next place instead.
                var tries = new List<(float Up, float Along)>();
                foreach (var along in new[] { 0f, 1.5f, -1.5f })
                    foreach (var up in new[] { 0f, 0.4f, 0.9f }) tries.Add((up, along));
                var looked = new List<int>();
                int found = ChangeRules.Room(tries, i => tries[i].Along == 0f && tries[i].Up == 0f, i =>
                {
                    looked.Add(i);
                    return tries[i].Up > 0f;
                });
                Check.Equal("4|3 4", found + "|" + string.Join(" ", looked), "over somebody");
                // The heights stay for ground and map.
                Check.Equal(1, ChangeRules.Room(tries, i => false, i => tries[i].Up > 0f), "ground");
                Check.Equal(-1, ChangeRules.Room(tries, i => tries[i].Up == 0f, i => true), "somebody everywhere");
                return "not on top of anybody";
            });

            Add(list, "MO12", () =>
            {
                // A reset while a change waits: an ordinary drive takes the waiting one's place, whatever it waits for.
                var phases = new (string Name, Action<Driver> Before, double Wait, Action<Driver> After)[]
                {
                    ("loading", d => d.H.PlaceAnswer = false, 0.2, d => d.H.PlaceAnswer = true),
                    ("arriving", d => d.H.HoldSpawns = true, 0.2, d =>
                    {
                        d.H.HoldSpawns = false;
                        d.H.AnswerSpawns();
                    }),
                    ("settling", d => { }, 0.2, d => { }),
                    ("moving", d => { }, 1.2, d => { }),
                };
                foreach (var (name, before, wait, after) in phases)
                {
                    var d = Driven();
                    d.H.ChangeRule = (place, room) => "no room";
                    before(d);
                    Keep(d);
                    d.For(wait);
                    Again(d, "at(60)");
                    after(d);
                    d.For(3);
                    Check.Equal("1|1", d.Count("] done false a newer move took its place") + "|" + d.Count("] second true"), name + ": answers");
                    Check.Equal(1, d.Alive.Split(' ').Length, name + ": vehicles " + d.Alive);
                    Check.Equal(0, d.H.KeptPlaces.Count, name + ": the map is still held");
                    Check.That(!d.Rig.S.Moves.Busy(2), name + ": not over");
                    d.NoneHeld();
                }
                return "one vehicle, at the place";
            });

            Add(list, "MO13", () =>
            {
                // Once they change seats, the next drive waits its turn.
                var d = Driven();
                d.H.HoldSeats = true;
                Keep(d);
                d.For(0.8);
                Again(d, "at(60)");
                Check.Equal("0|0", d.Count("] done") + "|" + d.Count("] second"), "nothing answered yet");
                d.H.HoldSeats = false;
                d.H.AnswerSeats();
                d.For(4);
                Check.Equal("1|1|0", d.Count("] done true") + "|" + d.Count("] second true") + "|" + d.Count("newer move"), "both, in order");
                Check.Equal("3", d.Alive, "the last one");
                return "queued behind";
            });

            Add(list, "MO15", () =>
            {
                // A splash isn't water, and a boat is on the water also over a wave.
                Check.Equal("here", Where("sports_car", "sports_car", true, 0.3f), "car on a ford");
                Check.Equal("place", Where("sports_car", "speed_boat", true, 0.3f), "a boat needs more than a ford");
                Check.Equal("place", Where("sports_car", "sports_car", true, 1f), "car under water");
                Check.Equal("here", Where("sports_car", "speed_boat", true, 1f), "boat under the car");
                Check.Equal("place", Where("speed_boat", "sports_car", false, 0f), "boat over a wave to car");
                Check.Equal("here", Where("speed_boat", "speed_boat", false, 0f), "boat over a wave to boat");
                Check.Equal("place", Where("sea_plane", "sports_car", true, 0.3f), "a sea plane afloat");
                return "by the depth";
            });

            Add(list, "MO16", () =>
            {
                // A plane low over the sea: nothing that drives can appear there.
                Check.Equal("place", Where("sea_plane", "sports_car", false, 0f, overWater: true), "to a car over the sea");
                foreach (var kind in new[] { "hover_craft", "flying_car", "hamster_ball", "speed_boat", "yellow_plane" })
                    Check.Equal(kind == "speed_boat" ? "place" : "here", Where("sea_plane", kind, false, 0f, overWater: true), kind);
                Check.Equal("here", Where("yellow_plane", "sports_car", false, 0f), "low over land");
                Check.Equal("here", Where("sports_car", "sports_car", false, 0f, overWater: true), "a car on a bridge");
                return "the marker";
            });

            Add(list, "MO17", () =>
            {
                // A car pushed into a wall misses a little every frame: it gets so much in all, not every time.
                float given = 0;
                Check.That(ChangeRules.GiveBack(2.5f, ref given), "what a car loses after a change");
                Check.That(ChangeRules.GiveBack(0f, ref given) && ChangeRules.GiveBack(-1f, ref given) && given == 2.5f, "nothing missing");
                Check.That(ChangeRules.GiveBack(1.5f, ref given), "4 m/s in all");
                Check.That(!ChangeRules.GiveBack(0.5f, ref given), "more than 4 m/s in all");
                float once = 0;
                Check.That(!ChangeRules.GiveBack(4.5f, ref once), "a hit");
                return "4 m/s in all";
            });

            Add(list, "MO18", () =>
            {
                // A joined player's camera reads the direction in the frame of the change, so it's made facing that way.
                var d = Driven();
                d.H.Fits = false;
                Keep(d, "position.new(60, 0, 0, 90)");
                d.For(0.2);
                Check.Equal("90|0", d.H.Objects[2].Yaw + "|" + d.H.ChangeTries.Count, "to the place: made that way");
                d.For(0.5);
                Check.Equal("1|", d.H.ChangeTries.Count + "|" + string.Join(", ", d.H.Turns), "the change, without a turn");

                foreach (var (to, turns) in new[] { (10, ""), (40, "turn 2 40"), (350, ""), (320, "turn 2 320") })
                {
                    var here = Driven();
                    Keep(here);
                    here.For(0.2);
                    here.H.Objects[1].Yaw = to;
                    here.For(0.5);
                    Check.Equal(turns + "|1", string.Join(", ", here.H.Turns) + "|" + here.H.ChangeTries.Count, "on the spot, driven to " + to);
                }

                // Made as the old one faces, not as the driver stands.
                var turned = Driven();
                turned.H.Objects[1].Yaw = 70;
                Keep(turned);
                turned.For(0.2);
                Check.Equal("70|", turned.H.Objects[2].Yaw + "|" + string.Join(", ", turned.H.Turns), "on the spot: as the old one");

                var plain = Driven();
                Again(plain, "position.new(60, 0, 0, 90)");
                plain.For(1);
                Check.Equal(0, plain.H.Turns.Count, "without keep_speed");
                return "made in its final direction";
            });
        }
    }
}
