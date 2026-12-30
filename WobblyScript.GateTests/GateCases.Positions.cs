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
        private const string NotPosition = "a position like player.position or position.new(x, y, z)";

        // Every call of core that takes a position: its name, the argument's number, the call with the argument at @,
        // and what it answers first when it refuses.
        private static readonly (string Name, int Arg, string Call, string Answer)[] Takers =
        {
            ("player.teleport", 1, "p:teleport(@)", "false"),
            ("world.spawn", 2, "world.spawn('flag', @)", "nil"),
            ("object.teleport", 1, "o:teleport(@)", "false"),
            ("areas.circle", 1, "areas.circle(@, 5)", "nil"),
            ("areas.box", 1, "areas.box(@, 4, 4, 4)", "nil"),
        };

        private static void NothingDone(Rig rig, string at)
        {
            Check.Equal(0, rig.Host.Teleports.Count, at + ": teleports");
            Check.Equal(0, rig.Host.ObjectMoves.Count, at + ": moves");
            Check.Equal(1, rig.Host.Objects.Count, at + ": objects");
            Check.Equal(1, rig.S.Areas.Count, at + ": areas");
        }

        private static string Point(double x, double y, double z) => "position.new(" +
            x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ", " +
            y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ", " +
            z.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ")";

        // Whether the area "box" of the pack holds Alice with her body there.
        private static string Holds(Rig rig, PackRuntime pack, double x, double y, double z)
        {
            rig.Host.Place(1, (float)x, (float)y, (float)z);
            var result = rig.Eval(pack, "return box:contains(players.all()[1])");
            Check.That(result != null, "contains: " + rig.LastErrors());
            return result.ToPrintString();
        }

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

            Add(list, "PO2", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.FeetAt[1] = new ScriptPosition(11.5, 19.25, 31.75, 45);
                Says(rig, pack, "return tostring(p:teleport(p.position))", "true", "teleport");
                Check.Equal(1, rig.Host.Teleports.Count, "teleports");
                Check.Equal(((uint)1, 11.5f, 19.25f, 31.75f, (float?)45f), rig.Host.Teleports[0], "where");
                return "";
            });

            Add(list, "PO3", () =>
            {
                var (rig, pack) = Kept12();
                foreach (var (name, arg, call, answer) in Takers)
                {
                    // nil is logged once for a line, however often it runs.
                    Says(rig, pack, "for i = 1, 2 do local _ = " + call.Replace("@", "nil") + " end return 'ran'", "ran", name + " twice");
                    Check.Equal(1, rig.Host.LogCount(name + ": no position"), name + ": log lines");
                    foreach (var (value, why) in new[]
                    {
                        ("nil", "no position"), ("position.new(0/0, 0, 0)", "position out of range"),
                        ("position.new(0, 1e9, 0)", "position out of range"), ("position.new(0, 0, 0, 1/0)", "position out of range"),
                        ("position.new(0, 0, 0, 1e300)", "position out of range"),
                    })
                        Says(rig, pack, "local r, why = " + call.Replace("@", value) + " return tostring(r) .. ' ' .. tostring(why)",
                            answer + " " + why, name + " " + value);
                    var bad = "bad argument #" + arg + " to '" + name + "' (";
                    foreach (var (value, why) in new[]
                    {
                        ("{ x = 1, y = 2, z = 3 }", NotPosition), ("1, 2, 3", NotPosition),
                        ("p", "a position, not a player: use player.position"), ("o", "a position, not an object: use object.position"),
                    })
                        Refuses(rig, pack, "local _ = " + call.Replace("@", value), bad + why + ")");
                    NothingDone(rig, name);
                }
                return Takers.Length + " calls";
            });

            // The three refusals whose words 1.2 changed, each beside what a 1.1 pack goes on getting.
            Add(list, "PO14", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("newer/spawn");
                rig.Approved.Add("older/spawn");
                var newer = rig.Load12("newer", "", Asks("spawn"));
                var older = rig.Start(Rig.Dir12("older", "", Asks("spawn"), runtime: "1.1"));
                Check.That(older != null, "1.1 didn't load: " + rig.Last.Reason);
                void Both(string what, string spawn12, string word12, string spawn11, string word11)
                {
                    const string answer = " return tostring(r) .. ' ' .. tostring(why)";
                    Says(rig, newer, "local r, why = " + spawn12 + answer, "nil " + word12, what);
                    Says(rig, older, "local r, why = " + spawn11 + answer, "nil " + word11, what + ", 1.1");
                }
                Both("far", "world.spawn('flag', position.new(0, 1e9, 0))", "position out of range",
                    "world.spawn('flag', 0, 1e9, 0)", "bad position");
                Both("anchored vehicle", "world.spawn('golf_cart', position.new(0, 0, 0), { anchored = true })", "vehicles can't be anchored",
                    "world.spawn('golf_cart', 0, 0, 0, { fixed = true })", "vehicles can't be fixed");
                string Until(string spawn) => "for i = 1, 100 do local o, why = " + spawn +
                    " if not o then return why end o:remove() end return 'never refused'";
                Says(rig, newer, Until("world.spawn('flag', position.new(0, 0, 0))"), "too soon", "spawns");
                Says(rig, older, Until("world.spawn('flag', 0, 0, 0)"), "too fast", "spawns, 1.1");
                return "";
            });

            Add(list, "PO4", () =>
            {
                var rig = new Rig();
                var grant = CorePermissions.PlayersControl;
                rig.Approved.Add("spawns/" + grant);
                var pack = rig.Load12("spawns", "", Asks(grant));
                int made = 0;
                void Respawns(string args, Vec3? at, float? yaw, bool done)
                {
                    rig.Host.Time += 60;
                    rig.Host.RespawnAnswers.Enqueue(null);
                    Says(rig, pack, "heard = nil return tostring(players.all()[1]:respawn(" + args + "))", "true", args);
                    Check.Equal(++made, rig.Host.Respawns.Count, args + ": respawns");
                    var got = rig.Host.Respawns[made - 1];
                    Check.Equal(at.HasValue ? at.Value.X + " " + at.Value.Y + " " + at.Value.Z : "nowhere",
                        got.At.HasValue ? got.At.Value.X + " " + got.At.Value.Y + " " + got.At.Value.Z : "nowhere", args + ": place");
                    Check.Equal(yaw, got.Yaw, args + ": yaw");
                    Says(rig, pack, "return tostring(heard)", done ? "true" : "nil", args + ": done");
                }
                var spot = new Vec3 { X = 1, Y = 2, Z = 3 };
                Respawns("", null, null, false);
                Respawns("position.new(1, 2, 3, 90)", spot, 90, false);
                Respawns("{ done = function(p, ok) heard = ok end }", null, null, true);
                Respawns("position.new(1, 2, 3, 90), { done = function(p, ok) heard = ok end }", spot, 90, true);
                Respawns("nil, { done = function(p, ok) heard = ok end }", null, null, true);
                foreach (var key in new[] { "x", "y", "z" })
                    Refuses(rig, pack, "players.all()[1]:respawn({ " + key + " = 1 })",
                        "player:respawn: use player:respawn(position.new(x, y, z))");
                Refuses(rig, pack, "players.all()[1]:respawn({ done = function() end }, {})",
                    "bad argument #2 to 'player.respawn' (nothing goes after the options)");
                Refuses(rig, pack, "players.all()[1]:respawn(1, 2, 3)", "bad argument #1 to 'player.respawn' (" + NotPosition + ")");
                Check.Equal(made, rig.Host.Respawns.Count, "respawns after the errors");
                return "";
            });

            Add(list, "PO5", () =>
            {
                var (rig, pack) = Kept12();
                Says(rig, pack, "return world.spawn('flag', position.new(1, 2, 3, 37), { anchored = true }) ~= nil", "true", "anchored");
                var made = rig.Host.Objects[rig.Host.Objects.Keys.Max()];
                Check.Equal("1 2 3 37 True", made.X + " " + made.Y + " " + made.Z + " " + made.Yaw + " " + made.Fixed, "spawned");
                Says(rig, pack, "local r, why = world.spawn('golf_cart', position.new(0, 0, 0), { anchored = true }) " +
                    "return tostring(r) .. ' ' .. why", "nil vehicles can't be anchored", "a vehicle");
                Says(rig, pack, "local r, why = world.spawn('nothing', position.new(0, 0, 0)) return tostring(r) .. ' ' .. why",
                    "nil unknown thing", "unknown");
                Refuses(rig, pack, "world.spawn('flag', position.new(0, 0, 0), { yaw = 90 })",
                    "world.spawn" + YawHint);
                Refuses(rig, pack, "world.spawn('flag', position.new(0, 0, 0), { fixed = true })",
                    "world.spawn: fixed is called anchored since 1.2");
                Refuses(rig, pack, "world.spawn('flag', position.new(0, 0, 0), { colour = 1 })", "world.spawn: unknown option colour");
                Check.Equal(2, rig.Host.Objects.Count, "objects");
                return "";
            });

            Add(list, "PO6", () =>
            {
                var (rig, pack) = Kept12();
                // An add-on's areas stay; a case's Eval would take its own away again.
                pack = rig.Load12("round", Rig.AddOn("box = areas.circle(position.new(100, 10, 200), 5, { height = 2 })"));
                foreach (var (y, inside) in new[] { (9.9, "false"), (10.1, "true"), (11.9, "true"), (12.1, "false") })
                    Check.Equal(inside, Holds(rig, pack, 103, y, 200), "height 2, y " + y);
                Check.Equal("false", Holds(rig, pack, 105.1, 11, 200), "outside the ring");
                var endless = rig.Load12("endless", Rig.AddOn("box = areas.circle(position.new(100, 10, 200), 5)"));
                foreach (var y in new[] { -5000.0, 10, 5000 })
                    Check.Equal("true", Holds(rig, endless, 103, y, 200), "no height, y " + y);
                Refuses(rig, pack, "areas.circle(position.new(0, 0, 0), 9000)", "areas.circle: radius is 0.5 to 2000, got 9000");
                Refuses(rig, pack, "areas.circle(position.new(0, 0, 0), 0/0)", null);
                Refuses(rig, pack, "areas.circle(position.new(0, 0, 0), 5, { height = 0.1 })", "areas.circle: height is 0.5 to 4000, got 0.1");
                Refuses(rig, pack, "areas.circle(position.new(0, 0, 0), 5, { y = 3 })", "areas.circle: y is part of the position");
                return "";
            });

            Add(list, "PO7", () =>
            {
                var rig = new Rig();
                const double x = 100, floor = 10, z = 200, width = 4, height = 2, depth = 10;
                int checks = 0;
                foreach (var yaw in new[] { 0, 45, 90 })
                {
                    var pack = rig.Load12("box" + yaw, Rig.AddOn("box = areas.box(position.new(100, 10, 200, " + yaw + "), 4, 2, 10)"));
                    double turn = yaw * Math.PI / 180, cos = Math.Cos(turn), sin = Math.Sin(turn);
                    foreach (var sideX in new[] { -1, 1 })
                        foreach (var sideZ in new[] { -1, 1 })
                            foreach (var (off, inside) in new[] { (-0.05, "true"), (0.05, "false") })
                            {
                                // A corner in the box's own axes, turned as Unity turns.
                                double lx = sideX * (width / 2 + off), lz = sideZ * (depth / 2 + off);
                                Check.Equal(inside, Holds(rig, pack, x + lx * cos + lz * sin, floor + 1, z - lx * sin + lz * cos),
                                    "yaw " + yaw + " corner " + sideX + "," + sideZ + " by " + off);
                                checks++;
                            }
                    foreach (var (y, inside) in new[] { (floor - 0.05, "false"), (floor + 0.05, "true"),
                        (floor + height - 0.05, "true"), (floor + height + 0.05, "false") })
                    {
                        Check.Equal(inside, Holds(rig, pack, x, y, z), "yaw " + yaw + " y " + y);
                        checks++;
                    }
                }
                var sizes = rig.Load12("sizes", "");
                Refuses(rig, sizes, "areas.box(position.new(0, 0, 0), 0.1, 2, 2)", "areas.box: width is 0.5 to 4000, got 0.1");
                Refuses(rig, sizes, "areas.box(position.new(0, 0, 0), 2, 9000, 2)", "areas.box: height is 0.5 to 4000, got 9000");
                Refuses(rig, sizes, "areas.box(position.new(0, 0, 0), 2, 2, -1)", "areas.box: depth is 0.5 to 4000, got -1");
                return checks + " points";
            });

            Add(list, "PO8", () =>
            {
                var rig = new Rig();
                var doors = rig.Kind<string>("door", _ => true);
                rig.Module("test.door").Function("get", c => c.Return(ScriptValue.Of(doors, "d")));
                rig.Module("test.paint").Function("red", c => c.Return(ScriptValue.Of(new ScriptColor(255, 0, 0))));
                rig.Approved.Add("far/spawn");
                rig.Host.AddPlayer(2, "Bob", false);
                rig.Host.FeetAt[1] = new ScriptPosition(0, 0, 0);
                rig.Host.FeetAt[2] = new ScriptPosition(0, 3, 4);
                var pack = rig.Load12("far", Rig.AddOn(
                    "a, b = players.find('1'), players.find('2') spot = position.new(0, 0, 0, 90) " +
                    "o = world.spawn('flag', position.new(6, 8, 0, 45)) area = areas.circle(spot, 5) " +
                    "door = use('test.door', 1).get() red = use('test.paint', 1).red() " +
                    "function far(d) if d == math.huge then return 'huge' end return d end"),
                    Uses(("test.door", 1), ("test.paint", 1)) + Asks("spawn"));
                Says(rig, pack, "return type(o) .. type(door) .. type(red)", "userdatauserdatauserdata", "made");
                Says(rig, pack, "return far(spot:distance_to(position.new(3, 4, 0, 10))) .. ' ' .. far(spot:distance_to(b)) " +
                    ".. ' ' .. far(spot:distance_to(o))", "5 5 10", "from a position");
                Says(rig, pack, "return far(a:distance_to(position.new(3, 4, 0))) .. ' ' .. far(a:distance_to(b)) " +
                    ".. ' ' .. far(a:distance_to(o))", "5 5 10", "from a player");
                Says(rig, pack, "return far(o:distance_to(position.new(6, 8, 5))) .. ' ' .. far(o:distance_to(a)) " +
                    ".. ' ' .. far(o:distance_to(o))", "5 10 0", "from an object");
                Says(rig, pack, "return far(spot:distance_to(nil)) .. far(a:distance_to(nil)) .. far(o:distance_to())",
                    "hugehugehuge", "to nil");
                rig.Host.FeetAt[2] = null;
                Says(rig, pack, "return far(spot:distance_to(b)) .. far(a:distance_to(b)) .. far(b:distance_to(spot)) " +
                    ".. far(o:distance_to(b)) .. far(b:distance_to(b))", "hugehugehugehugehuge", "no body");
                rig.Host.Lose(rig.Host.Objects.Keys.Single());
                Says(rig, pack, "return far(spot:distance_to(o)) .. far(o:distance_to(spot))", "hugehuge", "lost object");
                foreach (var from in new[] { "spot", "a", "o" })
                {
                    foreach (var target in new[] { "5", "'spot'", "red", "area", "{ x = 1 }" })
                        Refuses(rig, pack, "local _ = " + from + ":distance_to(" + target + ")",
                            "bad argument #1 to 'distance_to' (a position, player or object)");
                    Refuses(rig, pack, "local _ = " + from + ":distance_to(door)", "a door has no position");
                }
                Refuses(rig, pack, "local _ = spot.distance_to(position.new(1, 1, 1))", "call it with ':' like pos:distance_to(target)");
                return "";
            });

            Add(list, "PO9", () =>
            {
                var (rig, pack) = Kept12();
                const string read = "return at.x .. ' ' .. at.y .. ' ' .. at.z .. ' ' .. at.yaw";
                Says(rig, pack, "local at = position.new(1, 2, 3, 90):offset(1, 10, 100) " + read, "2 12 103 90", "offset");
                Says(rig, pack, "local at = position.new(1, 2, 3, 90):facing(180) " + read, "1 2 3 180", "facing");
                Says(rig, pack, "local at = position.new(1, 2, 3) " + read, "1 2 3 0", "no yaw");
                Refuses(rig, pack, "local _ = position.new(1, nil, 3)", "bad argument #2 to 'position.new' (number expected, got nil)");
                Refuses(rig, pack, "local _ = position.new(1, 2, 3, 'n')", "bad argument #4 to 'position.new' (number expected, got string)");
                return "";
            });

            Add(list, "PO10", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.FreeSpots.Add(new Vec3 { X = 1.5f, Y = 2, Z = 3 });
                rig.Host.FreeSpots.Add(new Vec3 { X = 4, Y = 5, Z = 6 });
                Says(rig, pack, "local s = p:free_spots(2) assert(p:teleport(s[1])) " +
                    "return #s .. ' ' .. tostring(s[2]) .. ' ' .. s[2].yaw", "2 (4.0, 5.0, 6.0) 0", "spots");
                Check.Equal(((uint)1, 1.5f, 2f, 3f, (float?)0f), rig.Host.Teleports.Single(), "teleport");
                return "";
            });

            Add(list, "PO11", () =>
            {
                var (rig, pack) = Kept12();
                Says(rig, pack, "return tostring(o:teleport(o.position))", "true", "kept");
                var moved = rig.Host.ObjectMoves.Single();
                Check.Equal("0 0 0 0", moved.X + " " + moved.Y + " " + moved.Z + " " + moved.Yaw, "kept: where");
                var made = rig.Host.Objects[moved.Key];
                made.X = 7.5f;
                made.Y = 8.25f;
                made.Z = 9;
                made.Yaw = 37;
                Says(rig, pack, "return tostring(o:teleport(o.position))", "true", "turned");
                moved = rig.Host.ObjectMoves[1];
                Check.Equal("7.5 8.25 9 37", moved.X + " " + moved.Y + " " + moved.Z + " " + moved.Yaw, "where");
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
