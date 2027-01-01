using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // world.spawn's respawn, and player:drive's done.
    internal static partial class GateCases
    {
        private sealed class Respawner
        {
            public readonly Rig Rig = new Rig();
            public TestHost H => Rig.Host;
            public readonly PackRuntime Pack;
            public readonly Scope Scope;

            public Respawner()
            {
                BoardThings(Rig);
                Rig.Approved.Add("case/world.spawn");
                Pack = Rig.Load("case", "", Permits("world.spawn"));
                Scope = Open(Pack, "spawns");
                Run("function at(x, z) return position.new(x, 0, z or 0, 0) end " +
                    "function spawn(x, kind) return world.spawn(kind or 'flag', at(x), { respawn = true }) end");
            }

            public void Run(string code) => In(Rig, Pack, Scope, code);
            public void For(double seconds) => Rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));
            public void Says(string expression, string expected) => GateCases.Says(Rig, Pack, expression, expected);
            public int Lines(string line) => H.Logs.Count(l => l.EndsWith("] " + line));

            public void Blocked(int tries, string why = "blocked")
            {
                for (int i = 0; i < tries; i++) H.SpawnAnswers.Enqueue(why);
            }

            public TestHost.TestObject Standing => H.Objects.Values.Single(o => o.Alive);
            public void Lose() => H.Lose(Standing.Key);
            public void Gone(string name) => Run(name + ".gone:connect(function(why) print('gone " + name + "', why) end)");
        }

        private static void Respawn12(List<GateCase> list)
        {
            Add(list, "RW1", () =>
            {
                var r = new Respawner();
                r.Blocked(3);
                r.Run("o = world.spawn('flag', at(1), { respawn = true, done = function(x, ok, why) print('done', x == o, ok, why) end }) " +
                    "id = o.id");
                r.Gone("o");
                r.Says("tostring(o.is_valid) .. tostring(o.position) .. tostring(o:distance_to(at(0)) == math.huge) .. #world.objects()",
                    "falsenil" + "true0");
                r.For(5);
                r.Says("tostring(o.is_valid and o.id == id) .. #world.objects()", "true1");
                r.Lose();
                r.For(2);
                Check.Equal("1|5|0", r.Lines("done true true nil") + "|" + r.H.Objects.Count + "|" + r.Lines("gone o removed"), "done, tries, gone");
                Check.Equal(1, r.H.Logs.Count(l => l.Contains("] done ")), "done calls");
                return "there from the call, done once";
            });

            Add(list, "RW2", () =>
            {
                var r = new Respawner();
                r.Run("o = world.spawn('flag', at(1), { respawn = true, done = function() print('done') end })");
                r.Run("o.gone:connect(function(why) print('gone', why) end)");
                for (int i = 0; i < 2; i++)
                {
                    r.Lose();
                    r.For(0.2);
                    r.Says("tostring(o.is_valid)", "false");
                    r.For(1.3);
                    r.Says("tostring(o.is_valid and world.objects()[1] == o)", "true");
                }
                Check.Equal("3|1|0", r.H.Objects.Count + "|" + r.Lines("done") + "|" + r.H.Logs.Count(l => l.Contains("] gone")), "spawns, done, gone");
                return "the same handle, twice";
            });

            Add(list, "RW3", () =>
            {
                var r = new Respawner();
                r.Run("o = spawn(1, 'number_board_red') o.number = 7");
                r.For(1);
                Check.Equal("7", Numbers(r.Rig), "shown");
                r.Lose();
                r.For(0.2);
                r.Run("o.number = 9");
                r.For(2);
                Check.Equal("9", Numbers(r.Rig), "set while away");
                r.Lose();
                r.For(2);
                Check.Equal("9", Numbers(r.Rig), "kept");
                return "a board keeps its number";
            });

            Add(list, "RW4", () =>
            {
                var r = new Respawner();
                r.Run("o = world.spawn('flag', at(1), { respawn = true, anchored = true }) loose = spawn(20)");
                r.Run("o:release() o:teleport(at(5)) loose:anchor()");
                var first = r.H.Objects.Values.ToList();
                foreach (var o in first) r.H.Lose(o.Key);
                r.For(2);
                var back = r.H.Objects.Values.Where(o => o.Alive).OrderBy(o => o.X).ToList();
                Check.Equal("1:False 20:True", string.Join(" ", back.Select(o => o.X + ":" + o.Fixed)), "places and anchored");
                r.H.FixAnswer = "failed";
                r.Says("tostring(o:anchor())", "false");
                r.H.Lose(back[0].Key);
                r.For(2);
                Check.That(!r.H.Objects.Values.Single(o => o.Alive && o.X == 1).Fixed, "a refused anchor counted");
                return "back at its first place, anchored as last set";
            });

            Add(list, "RW5", () =>
            {
                var r = new Respawner();
                r.Run("live = spawn(1)");
                r.Blocked(1);
                r.Run("away = spawn(2)");
                r.H.HoldSpawns = true;
                r.Run("coming = spawn(3)");
                foreach (var name in new[] { "live", "away", "coming" })
                {
                    r.Gone(name);
                    r.Says("(function() " + name + ":remove() " + name + ":remove() return " + name + ".is_valid end)()", "false");
                }
                r.H.HoldSpawns = false;
                r.H.AnswerSpawns();
                r.For(5);
                Check.Equal("0|3|0", r.H.AliveObjects + "|" + r.H.Objects.Count + "|" + r.Rig.S.Objects.Count, "in the world, spawns, kept");
                foreach (var name in new[] { "live", "away", "coming" }) Check.Equal(1, r.Lines("gone " + name + " removed"), name);
                return "removed for good";
            });

            Add(list, "RW6", () =>
            {
                var r = new Respawner();
                var stays = Open(r.Pack, "pack");
                In(r.Rig, r.Pack, stays, "kept = world.spawn('flag', position.new(50, 0, 0), { respawn = true })");
                r.Run("live = spawn(1)");
                r.Blocked(1);
                r.Run("away = spawn(2)");
                r.H.HoldSpawns = true;
                r.Run("coming = spawn(3)");
                r.Pack.EndScope(r.Scope, "test", false);
                r.H.HoldSpawns = false;
                r.H.AnswerSpawns();
                r.For(5);
                Check.Equal("50|4|1", string.Join(" ", r.H.Objects.Values.Where(o => o.Alive).Select(o => o.X)) + "|" + r.H.Objects.Count + "|" +
                    r.Rig.S.Objects.Count, "in the world, spawns, kept");
                return "they go with their scope, live, away or on the way";
            });

            Add(list, "RW7", () =>
            {
                var r = new Respawner();
                r.H.HoldSpawns = true;
                r.Blocked(40);
                r.Run("for i = 1, 32 do spawn(i) end");
                r.For(1);
                r.Run("for i = 33, 40 do spawn(i) end");
                r.For(4);
                r.H.HoldSpawns = false;
                r.H.AnswerSpawns();
                for (int frame = 0, before = r.H.Objects.Count; frame < 150; frame++, before = r.H.Objects.Count)
                {
                    r.Rig.Frame();
                    Check.That(r.H.Objects.Count - before <= Limits.RespawnsPerLook, "tries in one look: " + (r.H.Objects.Count - before));
                }
                Check.Equal(40, r.H.AliveObjects, "all had their turn");
                r.Run("for i = 1, 32 do assert(spawn(100 + i)) end");

                var full = new Respawner();
                full.Blocked(1000);
                full.Run("for i = 1, 30 do spawn(i) end");
                full.For(3);
                full.Run("for i = 31, 60 do spawn(i) end");
                full.For(6);
                var tries = full.H.Objects.Values.GroupBy(o => o.X).Select(g => g.Count()).ToList();
                Check.That(tries.Count == 60 && tries.Min() >= 3, "the least tried: " + tries.Min());
                return "4 a look, the longest waiting first, no spawn tokens";
            });

            Add(list, "RW8", () =>
            {
                var r = new Respawner();
                r.Blocked(10000);
                for (int i = 0; i < 5; i++)
                {
                    r.Run("for i = 1, 30 do assert(spawn(i)) end");
                    r.For(3);
                }
                r.Says("select(2, spawn(151))", "too many at once");
                return "an away thing keeps its slot";
            });

            Add(list, "RW9", () =>
            {
                var r = new Respawner();
                r.Run("areas.circle(at(0), 5).object_entered:connect(function(o) print('in', o.id) end)");
                r.For(0.3);
                r.Run("o = spawn(1)");
                r.For(0.5);
                Check.Equal(1, r.Lines("in 1"), "entered");
                r.Lose();
                r.For(2.5);
                Check.Equal(2, r.Lines("in 1"), "entered again");
                return "enters its area again";
            });

            Add(list, "RW10", () =>
            {
                var d = new Driver();
                d.Run("car = world.spawn('sports_car', at(0), { respawn = true }) car.gone:connect(function(why) print('gone', why) end)");
                d.H.Sit(2, true);
                d.H.Driving[2] = 1;
                d.H.Objects[1].InUse = true;
                d.Drive("at(20)", "speed_boat");
                d.For(5);
                Check.Equal("1 2 3|0", d.Alive + "|" + d.H.Objects[3].X, "the old one in use, the boat, the car that came back");
                d.H.Objects[1].InUse = false;
                d.For(1.5);
                Check.Equal("2 3|0", d.Alive + "|" + d.Count("] gone"), "once it's empty, and gone events");
                Says(d.Rig, d.Pack(), "1", "1");
                return "the old one goes when empty, a new one stands there";
            });

            Add(list, "RW11", () =>
            {
                var r = new Respawner();
                Errors(r.Rig, r.Pack, "world.spawn('flag', at(1), { respawn = 1 })", "world.spawn: respawn must be true or false");
                // What the game's side answers for a place that isn't loaded.
                r.Blocked(14, "failed");
                int lines = r.H.Logs.Count;
                r.Run("o = world.spawn('flag', position.new(1, 0, 2), { respawn = true })");
                r.For(9);
                Check.Equal(lines, r.H.Logs.Count, "lines in the first 9 s");
                r.For(7);
                const string told = "[case] flag at (1.0, 0.0, 2.0) can't appear yet: that part of the map isn't loaded, or the game refused. It appears once it can";
                Check.Equal(told, string.Join(" | ", r.H.Logs.Skip(lines).Select(l => l.Substring(l.IndexOf('[')))), "lines");
                Check.Equal("15|1", r.H.Objects.Count + "|" + r.H.AliveObjects, "tries, then there");
                return "tried every second, one line";
            });

            Add(list, "RW12", () =>
            {
                var rig = new Rig();
                rig.Module("t.lib").Function("key", c => c.Args.ObjectKey(0));
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Load("case", "", Uses(("t.lib", 1)) + Permits("world.spawn"));
                var scope = Open(pack, "spawns");
                In(rig, pack, scope, "lib = use('t.lib') o = world.spawn('flag', position.new(1, 0, 2), { respawn = true })");
                rig.Idle();
                rig.Host.Lose(rig.Host.Objects.Values.Single(o => o.Alive).Key);
                rig.Run(12);
                Errors(rig, pack, "lib.key(o)", "(object is away right now, it comes back (check is_valid first))");
                In(rig, pack, scope, "o:remove()");
                Errors(rig, pack, "lib.key(o)", "(object is gone)");
                return "away and gone read differently";
            });

            const string done = "{ done = function(q, ok, why) print('done', ok, why) end }";
            Func<Driver, string> answers = d => string.Join(", ", d.H.Logs.Where(l => l.Contains("] done ")).Select(l => l.Substring(l.IndexOf("] done ") + 7)));
            void Drive(Driver d, string kind = "sports_car", string where = "at(20)") =>
                d.Run("print('drive', p:drive('" + kind + "', " + where + ", " + done + "))");

            Add(list, "DD1", () =>
            {
                var d = new Driver();
                d.H.HoldSeats = true;
                Drive(d);
                Said(d.Rig, "drive true");
                d.For(2);
                Check.Equal("", answers(d), "before they sit");
                d.H.AnswerSeats();
                d.For(1);
                Check.Equal("true nil", answers(d), "seated");
                return "done when they sit";
            });

            Add(list, "DD2", () =>
            {
                var blocked = new Driver();
                for (int i = 0; i < 42; i++) blocked.H.SpawnAnswers.Enqueue("blocked");
                Drive(blocked);
                blocked.For(2);
                Check.Equal("false blocked", answers(blocked), "blocked");

                var taken = new Driver();
                for (int i = 0; i < 3; i++) taken.H.SeatAnswers.Enqueue("seat taken");
                Drive(taken);
                taken.For(5);
                Check.Equal("false seat taken", answers(taken), "seat taken");

                var late = new Driver();
                late.H.HoldSpawns = true;
                Drive(late);
                late.For(Limits.DriveSeconds + 1);
                Check.Equal("false the game didn't do it", answers(late), "too long");
                Check.That(late.H.Logged("couldn't be put in sports_car: failed"), "the log keeps the game's word");
                return "why not, in a script's words";
            });

            Add(list, "DD3", () =>
            {
                var d = new Driver();
                d.H.TeleportsNow = false;
                d.Run("p:teleport(at(5))");
                Drive(d);
                Drive(d, "speed_boat", "at(40)");
                d.H.Moves.Last()(null);
                d.For(2);
                Check.Equal("false a newer move took its place, true nil", answers(d), "both answers");
                return "the replaced one hears it";
            });

            Add(list, "DD4", () =>
            {
                var d = new Driver();
                d.H.States[(2, PlayerState.Dead)] = true;
                Drive(d);
                d.For(20);
                Check.Equal("", answers(d), "while dead");
                d.H.States[(2, PlayerState.Dead)] = false;
                d.For(3);
                Check.Equal("true nil", answers(d), "with a body again");

                var left = new Driver();
                left.H.HoldSpawns = true;
                Drive(left);
                left.H.RemovePlayer(2);
                left.For(0.5);
                Check.Equal("false player left", answers(left), "left");

                var ended = new Driver();
                Drive(ended);
                ended.End();
                ended.For(3);
                Check.Equal("", answers(ended), "the mode ended");

                var refused = new Driver();
                refused.H.Available = false;
                Drive(refused);
                refused.For(1);
                Check.Equal("", answers(refused), "refused by the call");
                Errors(refused.Rig, refused.Pack(), "players.all()[1]:drive('sports_car', nil, { done = 1 })", "done");
                return "waits for a body, player left, nothing once ended";
            });

            Add(list, "RW13", () =>
            {
                var r = new Respawner();
                r.Run("o = spawn(1)");
                r.For(1);
                r.Rig.Approved.Remove("case/world.spawn");
                r.Lose();
                r.For(5);
                Check.Equal(0, r.H.Objects.Values.Count(o => o.Alive), "without the permission");
                r.Rig.Approved.Add("case/world.spawn");
                r.For(2);
                Check.Equal(1, r.H.Objects.Values.Count(o => o.Alive), "allowed again");
                return "";
            });

            // The toolkit logs each blocked try.
            Add(list, "RW14", () =>
            {
                var r = new Respawner();
                r.Blocked(1000);
                r.Run("o = spawn(1)");
                r.For(60);
                Check.That(r.H.Objects.Count <= 16, "tries in 60 s: " + r.H.Objects.Count);
                return r.H.Objects.Count + " tries in 60 s";
            });
        }
    }
}
