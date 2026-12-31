using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Areas: AR1 entering and leaving a circle, AR2 heights and a turned box, AR3 dying, no body and leaving the game,
    // AR4 the cap, removing and scopes, AR5 contains and players, AR6 what is refused.
    internal static partial class GateCases
    {
        private const string AreaHandlers =
            "events.on('area_entered', function(a, p) log.info('ev in ' .. tostring(a) .. ' ' .. p.id) end)\n" +
            "events.on('area_left', function(a, p) log.info('ev out ' .. tostring(a) .. ' ' .. p.id .. ' ' .. p.name) end)\n";

        // As Events, after the next look at the areas.
        private static string Looks(Rig rig, Action change) => Events(rig, () =>
        {
            change();
            rig.Run((int)(Limits.LookSeconds / Rig.FrameSeconds) + 3);
        });

        // Players 0 (the host's) and 1, both far from the middle of the map.
        private static (Rig, PackRuntime, Scope) Map(int players = 2)
        {
            var rig = new Rig();
            Ids(rig, players);
            for (uint i = 0; i < players; i++) rig.Host.Place(i, 500, 2, 500);
            var pack = rig.Load("case", "");
            var scope = Open(pack, "listens");
            In(rig, pack, scope, AreaHandlers);
            return (rig, pack, scope);
        }

        // A player of a 1.2 pack (or an older one) who has been looked at once, beside an area at the middle of the map.
        private sealed class Walk
        {
            private readonly Rig rig = new Rig();
            private readonly PackRuntime pack;

            public Walk(string area, string runtime = "1.2")
            {
                Ids(rig, 1);
                At(0, -2.25f);
                pack = rig.Start(Rig.Dir12("case", "", runtime: runtime));
                rig.Idle();
                Make(area);
                Look();
            }

            public Walk() : this("box(position.new(0, 0, 0, 30), 10, 4, 1)") { }

            public TestHost Host => rig.Host;
            public AreaTable Areas => rig.S.Areas;

            public void Make(string area)
            {
                var on = pack.Old ? "events.on('area_entered', function() log.info('ev in') end) events.on('area_left', function() log.info('ev out') end)"
                    : "a.entered:connect(function() log.info('ev in') end) a.left:connect(function() log.info('ev out') end)";
                Keep(rig, pack, "local a = areas." + area + " " + on);
            }

            public string Look() => Looks(rig, () => { });

            /// <summary>Where the player is along the box's own depth, which the turn of 30 degrees takes to (0.5, 0.866).</summary>
            public void At(float x, float z, float y = 2) =>
                rig.Host.Place(0, x * 0.8660254f + z * 0.5f, y, -x * 0.5f + z * 0.8660254f);

            public string To(float x, float z, float y = 2)
            {
                At(x, z, y);
                return Look();
            }
        }

        private static void AreaCases(List<GateCase> list)
        {
            const string through = "in,out";
            string Steps(Walk p, params (float X, float Z, float Y)[] to) => string.Join("; ", to.Select(t => p.To(t.X, t.Z, t.Y)));

            Add(list, "XP1", () =>
            {
                var p = new Walk();
                Check.Equal(through, p.To(0, 2.25f), "through");
                Check.Equal(through, p.To(0, -2.25f), "and back");
                return "";
            });

            Add(list, "XP2", () =>
            {
                var p = new Walk();
                Check.Equal("; ", Steps(p, (5.1f, -2.25f, 2), (5.1f, 2.25f, 2)), "past its end");
                Check.Equal("; ", Steps(p, (0, 2.25f, 4.1f), (0, -2.25f, 4.1f)), "over it");
                return "";
            });

            Add(list, "XP3", () =>
            {
                var flat = new Walk("circle(position.new(0, 0, 0), 0.5)");
                Check.Equal(through, flat.To(0, 2.25f), "a circle without height");
                Check.Equal("; ", Steps(flat, (0.6f, 2.25f, 2), (0.6f, -2.25f, 2)), "past it");
                var tall = new Walk("circle(position.new(0, 0, 0), 0.5, {height = 4})");
                Check.Equal(through, tall.To(0, 2.25f), "through");
                Check.Equal("; ", Steps(tall, (0, 2.25f, 4.1f), (0, -2.25f, 4.1f)), "above its height");
                Check.Equal("", tall.To(3, -2.25f), "aside");
                Check.Equal(through, tall.To(-3, 2.25f, -1), "down through it");
                return "";
            });

            Add(list, "XP4", () =>
            {
                var p = new Walk();
                p.To(0, -7.55f);
                Check.Equal("", p.To(0, 7.55f), "a step of 15.1 m");
                Check.Equal(through, p.To(0, -7.4f), "one of 14.95 m");
                return "";
            });

            Add(list, "XP5", () =>
            {
                var p = new Walk();
                p.Host.BodyIds[0] = 1;
                Check.Equal("", p.To(0, 2.25f), "a new body");
                p.Host.States[(0, PlayerState.Seated)] = true;
                Check.Equal("", p.To(0, -2.25f), "sat down");
                Check.Equal(through, p.To(0, 2.25f), "both as before");
                p.Host.BodyIdThrows = true;
                Check.Equal("; ", Steps(p, (0, -2.25f, 2), (0, 2.25f, 2)), "no body to read");
                Check.Equal(1, p.Host.LogCount("reading a player's body failed"), "warnings");
                return "";
            });

            Add(list, "XP6", () =>
            {
                var p = new Walk();
                p.Areas.Moved(0);
                Check.Equal("", p.To(0, 2.25f), "moved");
                Check.Equal(through, p.To(0, -2.25f), "the next step");
                return "";
            });

            Add(list, "XP7", () =>
            {
                var p = new Walk("circle(position.new(50, 0, 50), 1)");
                p.At(0, 2.25f);
                p.Make("box(position.new(0, 0, 0, 30), 10, 4, 1)");
                Check.Equal("", p.Look(), "made after they passed");
                Check.Equal(through, p.To(0, -2.25f), "the next step");
                return "";
            });

            Add(list, "XP8", () =>
            {
                var p = new Walk();
                Check.Equal("in", p.To(0, 0), "ends inside");
                Check.Equal("out", p.To(0, 2.25f), "the next one outside");
                return "";
            });

            Add(list, "XP9", () =>
            {
                var p = new Walk("box(0, 0, 0, 10, 8, 1, {yaw = 30})", "1.1");
                Check.Equal("; ", Steps(p, (0, 2.25f, 2), (0, -2.25f, 2)), "a 1.1 pack");
                Check.Equal("in", p.To(0, 0), "it does listen");
                return "";
            });

            Add(list, "XP10", () =>
            {
                var p = new Walk();
                p.Host.States[(0, PlayerState.Dead)] = true;
                Check.Equal("", p.Look(), "dead");
                p.Host.States[(0, PlayerState.Dead)] = false;
                Check.Equal("", p.To(0, 2.25f), "alive on the other side");
                return "";
            });
            Add(list, "AR1", () =>
            {
                var (rig, pack, scope) = Map();
                rig.Host.Place(1, 3, 2, 4);       // 5 from the middle: on the edge
                Check.Equal("in area#1 1", Looks(rig, () => In(rig, pack, scope, "a = areas.circle(0, 0, 5)")), "inside at creation");
                Check.Equal("", Looks(rig, () => { }), "only once");
                Check.Equal("out area#1 1 P1", Looks(rig, () => rig.Host.Place(1, 3, 2, 4.01f)), "walks out");
                Check.Equal("", Looks(rig, () => rig.Host.Place(1, 50, 2, 0)), "stays out");
                Check.Equal("in area#1 1", Looks(rig, () => rig.Host.Place(1, 0, 2, 0)), "walks in");
                In(rig, pack, scope, "events.on('area_left', function(e) log.info('same', e == a) end)");
                Looks(rig, () => rig.Host.Place(1, 50, 2, 0));
                Check.That(rig.Host.Logged("] same true"), "the event's area isn't the one made");
                return "";
            });

            Add(list, "AR2", () =>
            {
                var (rig, pack, scope) = Map();
                In(rig, pack, scope, "p = players.find('1') flat = areas.circle(0, 0, 5) tall = areas.circle(0, 0, 5, {y = 10})\n" +
                    "high = areas.circle(0, 0, 5, {y = 10, height = 20}) box = areas.box(100, 10, 200, 10, 4, 2, {yaw = 30})");
                void Where(float x, float y, float z, string area, bool inside, string what)
                {
                    rig.Host.Place(1, x, y, z);
                    Says(rig, pack, area + ":contains(p)", inside ? "true" : "false");
                }
                Where(0, -900, 0, "flat", true, "a circle without y");
                Where(0, 9.9f, 0, "tall", false, "under");
                Where(0, 10, 0, "tall", true, "bottom");
                Where(0, 14, 0, "tall", true, "default height");
                Where(0, 14.1f, 0, "tall", false, "over");
                Where(0, 29.9f, 0, "high", true, "given height");
                Where(0, 30.1f, 0, "high", false, "over the given height");
                Where(5.05f, 2, 0, "flat", false, "beside");

                // The box's own axes in the world, turned 30 degrees as Unity turns: x to (0.866, -0.5), z to (0.5, 0.866).
                const float C = 0.8660254f, S = 0.5f;
                void Local(float x, float y, float z, bool inside, string face) =>
                    Where(100 + x * C + z * S, 10 + y, 200 - x * S + z * C, "box", inside, face);
                foreach (var sign in new[] { 1f, -1f })
                {
                    Local(sign * 4.95f, 0, 0, true, "x face");
                    Local(sign * 5.05f, 0, 0, false, "past the x face");
                    Local(0, sign * 1.95f, 0, true, "y face");
                    Local(0, sign * 2.05f, 0, false, "past the y face");
                    Local(0, 0, sign * 0.95f, true, "z face");
                    Local(0, 0, sign * 1.05f, false, "past the z face");
                    Local(sign * 4.95f, 0, sign * 0.95f, true, "corner");
                }
                return "";
            });

            Add(list, "AR3", () =>
            {
                var (rig, pack, scope) = Map();
                In(rig, pack, scope, "p = players.find('1') a = areas.circle(0, 0, 5)");
                Check.Equal("in area#1 1", Looks(rig, () => rig.Host.Place(1, 0, 2, 0)), "walks in");
                Check.Equal("out area#1 1 P1", Looks(rig, () => rig.Host.States[(1, PlayerState.Dead)] = true), "dies");
                Says(rig, pack, "a:contains(p), #a:players()", "false 0");
                Check.Equal("", Looks(rig, () => { }), "stays dead");
                Check.Equal("in area#1 1", Looks(rig, () => rig.Host.States[(1, PlayerState.Dead)] = false), "alive again");
                Check.Equal("out area#1 1 P1", Looks(rig, () => rig.Host.Place(1, 0, 2, 0, false)), "no body");
                Check.Equal("in area#1 1", Looks(rig, () => rig.Host.Place(1, 0, 2, 0)), "a body again");
                Check.Equal("out area#1 1 P1", Looks(rig, () => rig.Host.RemovePlayer(1)), "leaves the game");
                Says(rig, pack, "p.name, a:contains(p)", "P1 false");
                return "";
            });

            Add(list, "AR4", () =>
            {
                var (rig, pack, scope) = Map();
                var other = rig.Load("other", "");
                In(rig, other, Open(other, "listens"), AreaHandlers);
                var mine = Open(pack, "mine");
                In(rig, pack, mine, "for i = 1, " + (Limits.MaxAreas - 1) + " do assert(areas.circle(0, 0, 1)) end");
                In(rig, pack, scope, "kept = areas.circle(0, 0, 1)");
                Says(rig, pack, "select(2, areas.circle(0, 0, 1))", "too many");
                In(rig, other, Open(other, "o"), "assert(areas.circle(900, 900, 1))");
                In(rig, pack, scope, "kept:remove() kept:remove()");
                Says(rig, pack, "kept:valid()", "false");
                In(rig, pack, scope, "again = areas.circle(0, 0, 1)");
                Says(rig, pack, "again:valid(), tostring(again), again == again, again == kept", "true area#" + (Limits.MaxAreas + 1) + " true false");
                In(rig, pack, scope, "again:remove()");

                // Counted by a handler: the log takes only so many lines at once.
                In(rig, pack, scope, "n = 0 events.on('area_entered', function() n = n + 1 end)");
                var entered = Looks(rig, () => rig.Host.Place(1, 0, 2, 0));
                Check.Equal(Math.Min(Limits.MaxAreas - 1, Limits.LogBurstLines), entered.Split(',').Length, "lines, the owning pack's only");
                rig.Run(600);
                Says(rig, pack, "n", (Limits.MaxAreas - 1).ToString());
                Says(rig, pack, "#players.all()", "2");
                Check.Equal("", Looks(rig, () => pack.EndScope(mine, "over", false)), "a scope's end raises nothing");
                Check.Equal("", Looks(rig, () => rig.Host.Place(1, 500, 2, 500)), "its areas are gone");
                Check.Equal(1, rig.S.Areas.Count, "the other pack's stays");
                rig.S.StopAll("world unloading", true);
                Check.Equal(0, rig.S.Areas.Count, "after the world");
                return "";
            });

            Add(list, "AR5", () =>
            {
                var (rig, pack, scope) = Map(3);
                In(rig, pack, scope, "a = areas.circle(0, 0, 5) p = players.find('1')");
                void Order(string want) => Says(rig, pack,
                    "(function() local t = {} for _, q in ipairs(a:players()) do t[#t + 1] = q.id end return table.concat(t, ' ') end)()", want);
                Order("");
                rig.Host.Place(2, 1, 2, 0);
                rig.Host.Place(0, 0, 2, 1);
                Order("0 2");
                rig.Host.Place(1, 0, 2, 0);
                Order("0 1 2");     // at the call, not from the last look
                Says(rig, pack, "a:contains(p), a.contains(a, p), a:players()[2] == p", "true true true");
                Errors(rig, pack, "a:contains(1)", "bad argument #1");
                Errors(rig, pack, "a:contains(a)", "player or object expected");
                Errors(rig, pack, "a:contains()", "bad argument #1");

                // An object is inside by where it is, while it's valid.
                pack.Info.Manifest.Permissions.Add("world.spawn");
                rig.Approved.Add("case/world.spawn");
                rig.Host.HoldSpawns = true;
                In(rig, pack, scope, "o = world.spawn('flag', 1, 2, 0) far = world.spawn('flag', 9, 2, 0)");
                Says(rig, pack, "a:contains(o)", "false");
                rig.Host.AnswerSpawns();
                Says(rig, pack, "a:contains(o), a.contains(a, o), a:contains(far)", "true true false");
                In(rig, pack, scope, "o:move(9, 2, 0) far:move(0, 2, 1)");
                Says(rig, pack, "a:contains(o), a:contains(far)", "false true");
                In(rig, pack, scope, "far:remove()");
                Says(rig, pack, "a:contains(far)", "false");
                In(rig, pack, scope, "o:move(0, 2, 0) a:remove()");
                Says(rig, pack, "a:contains(o)", "false");
                return "";
            });

            Add(list, "AR6", () =>
            {
                var (rig, pack, _) = Map();
                string Why(string call) => "select(2, areas." + call + ")";
                foreach (var call in new[] { "circle(0, 0, 0.4)", "circle(0, 0, 2001)", "circle(0, 0, 0/0)", "circle(0, 0, 5, {y = 0, height = 0.4})",
                        "circle(0, 0, 5, {y = 0, height = 4001})", "box(0, 0, 0, 0.4, 1, 1)", "box(0, 0, 0, 1, 4001, 1)", "box(0, 0, 0, 1, 1, 0/0)" })
                    Says(rig, pack, Why(call), "bad size");
                foreach (var call in new[] { "circle(1991, 0, 5)", "circle(0, 0/0, 5)", "circle(0, 0, 5, {y = -1991})", "box(0, 1991, 0, 1, 1, 1)",
                        "box(0, 0, 0/0, 1, 1, 1)", "box(0, 0, 0, 1, 1, 1, {yaw = 0/0})" })
                    Says(rig, pack, Why(call), "bad position");
                foreach (var call in new[] { "circle(1990, -1990, 2000)", "circle(0, 0, 0.5, {y = 0, height = 4000})", "box(0, 0, 0, 0.5, 4000, 4000)" })
                    Says(rig, pack, "areas." + call + " ~= nil", "true");
                Errors(rig, pack, "areas.circle(0, 0, 5, {height = 3})", "height needs y");
                Errors(rig, pack, "areas.circle(0, 0, 5, {radius = 3})", "unknown option");
                Errors(rig, pack, "areas.box(0, 0, 0, 1, 1, 1, {y = 3})", "unknown option");
                Errors(rig, pack, "areas.circle(0, 0, 5, {y = 'a'})", "y must be a number");
                Errors(rig, pack, "areas.circle(0, 0)", "bad argument #3");
                rig.Host.IsAuthority = false;
                Says(rig, pack, Why("circle(0, 0, 5)"), "not the host");
                Says(rig, pack, Why("box(0, 0, 0, 1, 1, 1)"), "not the host");
                rig.Host.IsAuthority = true;
                return "";
            });

            Add(list, "AR7", () =>
            {
                var (rig, pack, scope) = Map();
                In(rig, pack, scope, PlayerHandlers);
                rig.Host.Place(1, 0, 2, 0);
                Looks(rig, () => In(rig, pack, scope, "a = areas.circle(0, 0, 5)"));
                Check.Equal("out area#1 1 P1,left 1", Looks(rig, () => rig.Host.RemovePlayer(1)), "leaving, the poll first");

                Looks(rig, () => rig.Host.AddPlayer(1, "P1", false));
                Looks(rig, () => rig.Host.Place(1, 0, 2, 0));
                Check.Equal("out area#1 1 P1,left 1", Looks(rig, () =>
                {
                    rig.Host.RemovePlayer(1);
                    rig.Host.Time += 0.2;
                    rig.S.Tick();       // the area look, before the poll
                }), "leaving, the area look first");

                int at = rig.Host.Logs.Count;
                rig.Host.AddPlayer(7, "Late", false);
                rig.Host.Place(7, 0, 2, 0);
                for (int i = 0; i < 2; i++)
                {
                    rig.Host.Time += 0.2;
                    rig.S.Tick();
                }
                Check.That(!rig.Host.Logs.Skip(at).Any(l => l.Contains("ev in area#1 7")), "entered before the packs were told about them");
                Check.Equal("joined 7,in area#1 7", Looks(rig, () => { }), "joining");
                return "";
            });

            Add(list, "AR9", () =>
            {
                // AR3's and AR7's moves with the players looked at as seldom as the plugin does, so that the area look runs
                // several times between two polls.
                var (rig, pack, scope) = Map();
                rig.PollEvery = 15;
                string Later(Action change) => Events(rig, () =>
                {
                    change();
                    rig.Run(2 * rig.PollEvery);
                });
                In(rig, pack, scope, PlayerHandlers);
                In(rig, pack, scope, "a = areas.circle(0, 0, 5)");
                Check.Equal("in area#1 1", Later(() => rig.Host.Place(1, 0, 2, 0)), "walks in");
                Check.Equal("out area#1 1 P1", Later(() => rig.Host.States[(1, PlayerState.Dead)] = true).Replace(",died 1", "").Replace("died 1,", ""), "dies");
                Check.Equal("in area#1 1", Later(() => rig.Host.States[(1, PlayerState.Dead)] = false), "alive again");
                Check.Equal("out area#1 1 P1", Later(() => rig.Host.Place(1, 0, 2, 0, false)), "no body");
                Check.Equal("in area#1 1", Later(() => rig.Host.Place(1, 0, 2, 0)), "a body again");
                Check.Equal("out area#1 1 P1,left 1", Later(() => rig.Host.RemovePlayer(1)), "leaves the game");

                for (uint id = 7; id < 7 + 4; id++)
                {
                    uint joins = id;
                    rig.Run(5);     // a different point between two polls each time
                    Check.Equal("joined " + joins + ",in area#1 " + joins, Later(() =>
                    {
                        rig.Host.AddPlayer(joins, "Late" + joins, false);
                        rig.Host.Place(joins, 0, 2, 0);
                    }), "joins");
                    Check.Equal("out area#1 " + joins + " Late" + joins + ",left " + joins, Later(() => rig.Host.RemovePlayer(joins)), "goes");
                }
                return "";
            });

            Add(list, "AR10", () =>
            {
                // A name an area doesn't have is an error; its methods want ':'.
                var (rig, pack, scope) = Map();
                In(rig, pack, scope, "a = areas.circle(0, 0, 5) b = areas.circle(0, 0, 5) p = players.find('1')");
                Errors(rig, pack, "return a.contain", "area has no member 'contain', did you mean 'contains'?");
                Errors(rig, pack, "return a.radius_of_it", "area has no member 'radius_of_it'");
                Errors(rig, pack, "a.contains(p)", "call it with ':' like box:contains(p)");
                Errors(rig, pack, "a.contains(b, p)", "call it with ':' like box:contains(p)");
                Errors(rig, pack, "a.players()", "call it with ':' like box:players()");
                Errors(rig, pack, "a.valid()", "call it with ':' like box:valid()");
                Errors(rig, pack, "a.remove()", "call it with ':' like box:remove()");
                Says(rig, pack, "a:valid(), b:valid()", "true true");
                return "";
            });

            Add(list, "AR8", () =>
            {
                // A mode switched off and a pack that faults take their areas with them.
                var (rig, pack, scope) = Map();
                var modes = rig.Load("modes", "modes.register{ id = 'm', on_start = function() areas.circle(0, 0, 1) end }\n");
                var addon = Open(modes, "addon");
                In(rig, modes, addon, "kept = areas.circle(0, 0, 1)");
                rig.S.RequestMode("modes:m");
                rig.Run(10);
                Check.Equal(2, rig.S.Areas.Count, "with the mode on");
                rig.S.RequestMode("none");
                rig.Run(10);
                Check.Equal(1, rig.S.Areas.Count, "after the mode");
                Says(rig, modes, "kept:valid()", "true");
                In(rig, pack, scope, "areas.circle(0, 0, 1)");
                In(rig, pack, Open(pack, "more"), "areas.circle(0, 0, 1)");
                pack.Fault("test");
                rig.Run(5);
                Check.Equal(1, rig.S.Areas.Count, "after the fault");

                // Nothing is made for a scope that has ended.
                var over = modes.NewScope("addon:over");
                modes.EndScope(over, "over", false);
                string Refused(Func<CallCtx, DynValue> make, params int[] args)
                {
                    var answer = make(new CallCtx
                    {
                        Pack = modes, Scope = over, Name = "areas",
                        Args = new CallbackArguments(args.Select(a => DynValue.NewNumber(a)).ToList(), false),
                    });
                    return answer.Type == DataType.Tuple ? answer.Tuple[1].String : "made";
                }
                Check.Equal("stopped", Refused(rig.S.Areas.Circle, 0, 0, 5), "areas.circle");
                Check.Equal("stopped", Refused(rig.S.Areas.Box, 0, 0, 0, 5, 5, 5), "areas.box");
                Check.Equal(1, rig.S.Areas.Count, "after the refusals");

                // Removed by its own handler, with a second player's event already waiting: it still arrives.
                (rig, pack, scope) = Map();
                rig.Host.Place(0, 0, 2, 0);
                rig.Host.Place(1, 1, 2, 0);
                In(rig, pack, scope, "events.on('area_entered', function(a, p) a:remove() log.info('removed in ' .. p.id, a:valid()) end)");
                Check.Equal("in area#1 0,in area#1 1", Looks(rig, () => In(rig, pack, scope, "areas.circle(0, 0, 5)")), "entered");
                Check.That(rig.Host.Logged("removed in 0 false") && rig.Host.Logged("removed in 1 false"), "the handler: " + rig.LastErrors());
                Check.Equal(0, rig.S.Areas.Count, "removed");
                Check.Equal("", Looks(rig, () => rig.Host.Place(1, 500, 2, 500)), "no event after");
                return "";
            });
        }
    }
}
