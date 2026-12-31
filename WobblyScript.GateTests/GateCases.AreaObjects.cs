using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // area.object_entered and area.object_left, OE1 to OE14.
    internal static partial class GateCases
    {
        private const string ThingBox = "areas.box(position.new(0, 0, 0), 10, 4, 1)";

        private const string ThingHandlers =
            "a.object_entered:connect(function(o, by) log.info('ev in ' .. o.id .. ' ' .. (by and tostring(by.id) or 'nil')) end) " +
            "a.object_left:connect(function(o) log.info('ev out ' .. o.id) end)";

        // A 1.2 pack that may spawn, players 0 and 1 far off, and the area it listens to unless it connects later.
        private sealed class Pitch
        {
            public readonly Rig Rig = new Rig();
            public readonly PackRuntime Pack;

            public Pitch(string area = ThingBox, bool connect = true)
            {
                Ids(Rig, 2);
                for (uint i = 0; i < 2; i++) Rig.Host.Place(i, 500, 2, 500);
                Rig.Approved.Add("case/world.spawn");
                Pack = Started12(Rig, "case", "", Permits("world.spawn"));
                Do("a = " + area);
                if (connect) Connect();
            }

            public TestHost Host => Rig.Host;

            public void Do(string code) => Keep(Rig, Pack, code);
            public void Connect() => Do(ThingHandlers);

            public string Look() => Looks(Rig, () => { });
            public string After(Action change) => Looks(Rig, change);
            public string After(string code) => Looks(Rig, () => Do(code));

            /// <summary>Spawns a thing into the global <paramref name="name"/> and looks.</summary>
            public TestHost.TestObject Spawn(string name, float z, out string events, string kind = "beach_ball", float x = 0)
            {
                events = After(name + " = world.spawn('" + kind + "', position.new(" + Number(x) + ", 2, " + Number(z) + "))");
                return Host.Objects.Values.Last();
            }

            public TestHost.TestObject Spawn(string name, float z, string kind = "beach_ball", float x = 0) =>
                Spawn(name, z, out _, kind, x);

            public string To(TestHost.TestObject o, float z, float x = 0, float y = 2) => After(() =>
            {
                o.X = x;
                o.Y = y;
                o.Z = z;
            });

            private static string Number(float f) => f.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static void AreaObjectCases(List<GateCase> list)
        {
            Add(list, "OE1", () =>
            {
                var f = new Pitch();
                var ball = f.Spawn("b", -2.25f);
                Check.Equal("in 1 nil", f.To(ball, 0), "rolls in");
                Check.Equal("", f.Look(), "stays");
                Check.Equal("out 1", f.To(ball, 2.25f), "rolls out");
                return "";
            });

            Add(list, "OE2", () =>
            {
                var f = new Pitch();
                var ball = f.Spawn("b", -2.25f);
                Check.Equal("in 1 nil,out 1", f.To(ball, 2.25f), "through");
                Check.Equal("in 1 nil,out 1", f.To(ball, -2.25f), "and back");
                f.To(ball, -7.55f);
                Check.Equal("", f.To(ball, 7.55f), "a step of 15.1 m");
                return "";
            });

            Add(list, "OE3", () =>
            {
                var f = new Pitch();
                f.Spawn("b", -2.25f);
                Check.Equal("", f.After("b:teleport(position.new(0, 2, 2.25))"), "across");
                Check.Equal("in 1 nil", f.After("b:teleport(position.new(0, 2, 0))"), "into it");
                Check.Equal("out 1", f.After("b:teleport(position.new(0, 2, -2.25))"), "out of it");
                return "";
            });

            Add(list, "OE4", () =>
            {
                var f = new Pitch(connect: false);
                var ball = f.Spawn("b", 0);
                f.Look();
                Check.Equal("", f.After(f.Connect), "lay there");
                Says(f.Rig, f.Pack, "a:contains(b)", "true");
                Check.Equal("out 1", f.To(ball, 2.25f), "carried off");
                return "";
            });

            Add(list, "OE5", () =>
            {
                var f = new Pitch();
                f.Spawn("b", 0, out var events);
                Check.Equal("in 1 nil", events, "spawned inside");
                f.Host.HoldSpawns = true;
                f.Spawn("c", 0, out events);
                Check.Equal("", events, "not there yet");
                Check.Equal("in 2 nil", f.After(f.Host.AnswerSpawns), "arrives");
                Check.Equal("", f.Look(), "once");
                return "";
            });

            Add(list, "OE6", () =>
            {
                var f = new Pitch();
                var ball = f.Spawn("b", -2.25f);
                ball.HeldBy = 1;
                Check.Equal("", f.To(ball, 0), "carried in");
                Check.Equal("in 1 1", f.After(() => ball.HeldBy = null), "let go");
                Check.Equal("", f.After(() => ball.HeldBy = 1), "picked up");
                Check.Equal("out 1", f.To(ball, 2.25f), "carried out");
                ball.HeldBy = null;
                ball.HeldOther = true;
                Check.Equal("", f.To(ball, 0), "held by no hands");
                Check.Equal("in 1 nil", f.After(() => ball.HeldOther = false), "put down");
                return "";
            });

            Add(list, "OE7", () =>
            {
                var f = new Pitch();
                var ball = f.Spawn("b", -2.25f);
                void HeldOutside()
                {
                    f.To(ball, -2.25f);
                    f.After(() => ball.HeldBy = 1);
                    f.After(() => ball.HeldBy = null);
                }
                HeldOutside();
                Check.Equal("in 1 1", f.To(ball, 0), "thrown in");
                HeldOutside();
                f.Rig.Run((int)(11 / Rig.FrameSeconds));
                Check.Equal("in 1 nil", f.To(ball, 0), "11 s later");
                HeldOutside();
                f.Rig.Run((int)(2 / Rig.FrameSeconds));
                f.After(() => f.Host.RemovePlayer(1));
                Check.Equal("in 1 nil", f.To(ball, 0), "the player is gone");
                return "";
            });

            Add(list, "OE8", () =>
            {
                var f = new Pitch();
                void Spawn(string name)
                {
                    f.Spawn(name, 0);
                    f.Do(name + ".gone:connect(function(why) log.info('ev gone ' .. why) end)");
                }
                Spawn("b");
                Check.Equal("gone removed", f.After("b:remove()"), "removed");
                Check.Equal("", f.Look(), "nothing more");
                Spawn("c");
                Check.Equal("gone lost", f.After(() => f.Host.Lose(f.Host.Objects.Keys.Last())), "lost");
                Check.Equal("", f.Look(), "nothing more");
                return "";
            });

            Add(list, "OE9", () =>
            {
                var f = new Pitch();
                var cart = f.Spawn("b", -2.25f, "golf_cart");
                Check.Equal("", f.To(cart, 0), "a vehicle");
                f.Rig.Approved.Add("other/world.spawn");
                var other = Started12(f.Rig, "other", "", Permits("world.spawn"));
                Check.Equal("", f.After(() => Keep(f.Rig, other, "world.spawn('beach_ball', position.new(0, 2, 0))")), "another pack's");
                Check.That(!f.Host.Logs.Any(l => l.StartsWith("Error")), f.Rig.LastErrors());
                return "";
            });

            Add(list, "OE10", () =>
            {
                var f = new Pitch(connect: false);
                f.Spawn("b", 0);
                f.Rig.Run((int)(20 * Limits.LookSeconds / Rig.FrameSeconds));
                Check.Equal(0, f.Host.HeldReads, "nobody connected");
                f.Do("c = a.object_left:connect(function() end)");
                f.Look();
                Check.That(f.Host.HeldReads > 0, "not read");
                f.Do("c:disconnect()");
                f.Look();
                int reads = f.Host.HeldReads;
                f.Look();
                Check.Equal(reads, f.Host.HeldReads, "after disconnecting");
                f.Connect();
                Check.Equal("", f.Look(), "lay there when connected again");
                return "";
            });

            Add(list, "OE11", () =>
            {
                // As area.entered in AR8: what waits for the second still arrives after the first's handler acts.
                string Two(string act)
                {
                    var f = new Pitch(connect: false);
                    var one = f.Spawn("b", -2.25f);
                    var two = f.Spawn("c", -2.25f);
                    f.Do("a.object_entered:connect(function(o) log.info('ev in ' .. o.id) " + act + " end)");
                    f.Look();
                    var events = f.After(() => one.Z = two.Z = 0);
                    Check.That(!f.Host.Logs.Any(l => l.StartsWith("Error")), act + ": " + f.Rig.LastErrors());
                    return events;
                }
                Check.Equal("in 1,in 2", Two("o:remove()"), "removes the thing");
                Check.Equal("in 1,in 2", Two("a:remove()"), "removes the area");

                // Ending the mode that made it all: the same for things as for players.
                string Mode(string kind)
                {
                    var rig = new Rig();
                    Ids(rig, 2);
                    for (uint i = 0; i < 2; i++) rig.Host.Place(i, 500, 2, 500);
                    rig.Approved.Add("case/world.spawn");
                    var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() local a = " + ThingBox + " " +
                        "a." + kind + ":connect(function() log.info('ev in') modes.stop() end) " +
                        "b = world.spawn('beach_ball', position.new(0, 2, -2.25)) c = world.spawn('beach_ball', position.new(0, 2, -2.25)) end }",
                        Permits("world.spawn"));
                    rig.S.RequestMode("case:m");
                    rig.Run(20);
                    var events = Looks(rig, () =>
                    {
                        if (kind == "entered")
                            for (uint i = 0; i < 2; i++) rig.Host.Place(i, 0, 2, 0);
                        else
                            foreach (var o in rig.Host.Objects.Values) o.Z = 0;
                    });
                    Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error")), kind + ": " + rig.LastErrors());
                    return events;
                }
                Check.Equal(Mode("entered"), Mode("object_entered"), "ends the mode");
                return "";
            });

            Add(list, "OE12", () =>
            {
                var f = new Pitch();
                f.Spawn("b", 0);
                Check.Equal("", f.After(() => f.Host.ObjectPositionFailsOnce = true), "a read that fails");
                Check.Equal("", f.Look(), "still inside");
                Check.Equal(1, f.Host.LogCount("object failed:"), "warnings");
                return "";
            });

            Add(list, "OE13", () =>
            {
                var flat = new Pitch("areas.circle(position.new(0, 0, 0), 0.5)");
                var ball = flat.Spawn("b", -2.25f);
                Check.Equal("in 1 nil,out 1", flat.To(ball, 2.25f), "a circle without height");
                flat.To(ball, 2.25f, 0.6f);
                Check.Equal("", flat.To(ball, -2.25f, 0.6f), "past it");

                var tall = new Pitch("areas.circle(position.new(0, 0, 0), 0.5, {height = 4})");
                ball = tall.Spawn("b", -2.25f);
                Check.Equal("in 1 nil,out 1", tall.To(ball, 2.25f), "through");
                tall.To(ball, 2.25f, y: 4.1f);
                Check.Equal("", tall.To(ball, -2.25f, y: 4.1f), "over it");
                return "";
            });

            Add(list, "OE14", () =>
            {
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir12("case", "", runtime: "1.1"));
                rig.Idle();
                Says(rig, pack, "(function() local a = areas.circle(0, 0, 1) " +
                    "local _, e = pcall(function() return a.object_entered end) local _, n = pcall(function() return a.nothing end) " +
                    "return (tostring(e):gsub('object_entered', 'nothing')) == tostring(n) end)()", "true");
                return "";
            });
        }
    }
}
