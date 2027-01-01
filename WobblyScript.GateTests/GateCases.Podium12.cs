using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // The podium: position:forward, number boards, and the example that uses them.
    internal static partial class GateCases
    {
        private static void BoardThings(Rig rig) => rig.Things.AddRange(new[]
        {
            Rig.Thing("number_board_blue", SpawnRow.BoardKind, "number boards", "Number board blue", "n1"),
            Rig.Thing("number_board_red", SpawnRow.BoardKind, "number boards", "Number board red", "n2"),
            Rig.Thing("foam_half_oblong", SpawnRow.PropKind, "building blocks", "Foam half Oblong", "h1"),
        });

        // A pack of 1.2 with a scope that stays; `b` is a red board that has arrived.
        private static (Rig, PackRuntime, Scope) Boards(bool arrived = true)
        {
            var rig = new Rig();
            BoardThings(rig);
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Load("case", "", Permits("world.spawn"));
            var scope = Open(pack, "boards");
            rig.Host.HoldSpawns = !arrived;
            In(rig, pack, scope, "b = world.spawn('number_board_red', position.new(1, 0, 2))");
            return (rig, pack, scope);
        }

        private static string Numbers(Rig rig)
        {
            var sent = string.Join(" ", rig.Host.Numbers.Select(n => n.Number));
            rig.Host.Numbers.Clear();
            return sent;
        }

        private static void Podium12(List<GateCase> list)
        {
            Add(list, "PD1", () =>
            {
                var (rig, pack, _) = Boards();
                Keep(rig, pack, "function at(p) return string.format('%.2f %.2f %.2f %g', p.x, p.y, p.z, p.yaw) end a = position.new(1, 2, 3, 0)");
                foreach (var (yaw, expected) in new[]
                         { (0, "1.00 2.00 8.00 0"), (90, "6.00 2.00 3.00 90"), (180, "1.00 2.00 -2.00 180"), (270, "-4.00 2.00 3.00 270") })
                    Says(rig, pack, "at(a:facing(" + yaw + "):forward(5))", expected);
                Says(rig, pack, "at(a:forward(-2))", "1.00 2.00 1.00 0");
                Errors(rig, pack, "position.new(1, 2, 3):forward(1)",
                    "position:forward: this position has no direction; use :facing(degrees) first");
                Errors(rig, pack, "a:forward()", "position:forward: a number of metres, got nil");
                Errors(rig, pack, "a.forward(1)", "pos:forward(metres)");
                Errors(rig, pack, "a:forward(1, 2)", "position.forward");
                return "four directions, back, no direction";
            });

            Add(list, "PD10", () =>
            {
                var (rig, pack, _) = Boards();
                Keep(rig, pack, "function at(p) return string.format('%.3f %.3f %.3f %g', p.x, p.y, p.z, p.yaw) end a = position.new(1, 2, 3, 0)");
                foreach (var yaw in new[] { 0, 37, 90, 270 })
                    foreach (var metres in new[] { 2, -2 })
                        Says(rig, pack, "tostring(at(a:facing(" + yaw + "):right(" + metres + ")) == at(a:facing(" + (yaw + 90) + "):forward(" +
                            metres + "):facing(" + yaw + ")))", "true");
                Says(rig, pack, "at(a:right(2))", "3.000 2.000 3.000 0");
                Errors(rig, pack, "position.new(1, 2, 3):right(1)",
                    "position:right: this position has no direction; use :facing(degrees) first");
                Errors(rig, pack, "a:right('2')", "position:right: a number of metres, got string");
                Errors(rig, pack, "a.right(1)", "pos:right(metres)");
                return "a quarter turn from forward, both ways";
            });

            Add(list, "PD2", () =>
            {
                var (rig, pack, _) = Boards(false);
                Says(rig, pack, "b.number", "0");
                Keep(rig, pack, "b.number = 7 b.number = 12");
                For(rig, 1);
                Check.Equal("", Numbers(rig), "before it arrives");
                Says(rig, pack, "b.number", "12");
                rig.Host.BoardsNotReady = true;
                rig.Host.AnswerSpawns();
                For(rig, 1);
                Check.Equal("", Numbers(rig), "while it can't take one");
                rig.Host.BoardsNotReady = false;
                For(rig, 1);
                Check.Equal("12", Numbers(rig), "once");
                Keep(rig, pack, "b.number = nil");
                For(rig, 1);
                Check.Equal("0", Numbers(rig), "nil");
                return "kept until it can be shown";
            });

            Add(list, "PD3", () =>
            {
                var (rig, pack, _) = Boards();
                foreach (var (set, shown) in new[] { (127, "127"), (-128, "-128"), (128, "127"), (-129, "-128") })
                {
                    Keep(rig, pack, (set < 0 ? "\n" : "") + "b.number = " + set);     // a line of its own below zero
                    For(rig, 1);
                    Check.Equal(shown, Numbers(rig), "shown for " + set);
                    Says(rig, pack, "b.number", set.ToString(CultureInfo.InvariantCulture));
                }
                Check.Equal(2, rig.Host.LogCount("the board shows"), rig.LastErrors());
                Check.That(rig.Host.Logged("the board shows 127, the most it can; the script set 128"), rig.LastErrors());
                Check.That(rig.Host.Logged("the board shows -128, the least it can; the script set -129"), rig.LastErrors());
                Keep(rig, pack, "for i = 200, 210 do b.number = i end");
                Check.Equal(2, rig.Host.LogCount("the board shows"), "once per line");
                return "127 and -128, once per line";
            });

            Add(list, "PD4", () =>
            {
                var (rig, pack, scope) = Boards();
                In(rig, pack, scope, "f = world.spawn('flag', position.new(0, 0, 0))");
                Errors(rig, pack, "b.number = '12'", "board.number: a whole number, got \\\"12\\\"");
                Errors(rig, pack, "b.number = 12.5", "board.number: a whole number, got 12.5; math.floor(12.5) gives 12");
                Errors(rig, pack, "b.number = true", "board.number: a whole number, got boolean");
                Errors(rig, pack, "b.number = 0/0", "board.number: a whole number, got NaN");
                Errors(rig, pack, "b.number = 1/0", "board.number: a whole number, got ");
                foreach (var code in new[] { "f.number = 1", "local x = f.number" })
                    Errors(rig, pack, code, "flag has no number. These have one: number_board_blue, number_board_red");
                Errors(rig, pack, "b.kind = 'x'", "kind");
                Says(rig, pack, "b.number, b:anchor(), b:release()", "0 true true");
                Says(rig, pack, "b:anchor()", "true");
                Check.That(!rig.Host.Objects.Values.First(o => o.Row.Kind == SpawnRow.BoardKind).Fixed, "anchor changes nothing");
                Keep(rig, pack, "b:remove()");
                Errors(rig, pack, "b.number = 1", "number_board_red is gone");
                Errors(rig, pack, "local x = b.number", "number_board_red is gone");
                For(rig, 1);
                Check.Equal("", Numbers(rig), "nothing sent");
                return "errors";
            });

            Add(list, "PD5", () =>
            {
                var (rig, pack, _) = Boards();
                for (int i = 1; i <= 50; i++)
                {
                    Keep(rig, pack, "b.number = " + i);
                    For(rig, 0.02);
                }
                For(rig, 1);
                var sent = rig.Host.Numbers.Select(n => n.Number).ToList();
                double seconds = rig.Host.Time;
                Check.That(sent.Count >= 3 && sent.Count <= 2 + seconds / Limits.BoardNumberSeconds, sent.Count + " sent");
                Check.That(sent.Count <= 14, sent.Count + " sent for 50 changes");
                Check.Equal(50, sent.Last(), "the newest");
                return sent.Count + " of 50";
            });

            Add(list, "PD6", () =>
            {
                var (rig, pack, _) = Boards();
                Keep(rig, pack, "b.number = 3");
                For(rig, 1);
                Check.Equal("3", Numbers(rig), "shown");
                Says(rig, pack, "b:teleport(position.new(5, 0, 5))", "true");
                For(rig, 1);
                Check.Equal("3", Numbers(rig), "on the new one");
                return "set again after a teleport";
            });

            Add(list, "PD7", () =>
            {
                foreach (var players in new[] { 1, 2, 3, 5, 8, 16 }) Podium(players);
                // Somebody leaves before the places are taken, or while they're held.
                Podium(5, leaves: 1);
                Podium(5, leaves: 5);
                // The mode is stopped before anybody is held, or during the scene.
                Podium(3, stops: 1);
                Podium(8, stops: 5);
                return "1 to 16 players, a leaver, a stopped mode";
            });

            Add(list, "PD8", () =>
            {
                // Spawned as block, board, place by place: something is in the way of both for place 2.
                PodiumRefused(null, null, "blocked", "blocked", null, null);
                return "a refused block and board: that player stays on the ground";
            });

            Add(list, "PD9", () =>
            {
                PodiumRefused("blocked", "blocked", "blocked", "blocked", "blocked", "blocked");
                return "everything refused";
            });
        }

        private static void For(Rig rig, double seconds) => rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));

        // The example pack, run to its end. At `leaves` seconds player 2 goes; at `stops` seconds the mode is switched off.
        private static void Podium(int players, double leaves = 0, double stops = 0)
        {
            var (rig, pack) = PodiumRig(players);
            var host = rig.Host;
            var what = players + " players" + (leaves > 0 ? ", one left" : "") + (stops > 0 ? ", stopped" : "");
            var everyone = Enumerable.Range(1, players).Select(i => (uint)i).ToList();
            rig.S.RequestMode("podium:podium");

            // Before anything appears: everybody held at a free place, the first three in front of their blocks.
            Seconds(rig, 1);
            Check.Equal(0, host.AliveObjects, what + ": nothing yet");
            Check.Equal(players, host.Teleports.Count, what + ": one teleport each");
            Check.Equal(players, host.Teleports.Select(t => t.Id).Distinct().Count(), what + ": everybody moved");
            var first = Spots(players);
            for (int i = 0; i < Math.Min(3, players); i++) first[i] = (first[i].X, 0, 3);
            Check.That(first.All(s => host.Teleports.Count(t => At(t, s)) == 1), what + ": waiting places " +
                string.Join(", ", host.Teleports.Select(t => t.X + " " + t.Y + " " + t.Z)));
            Check.That(everyone.All(id => host.ViewCalls.Contains("view " + id + " 0 5.2 8 > 0 2.5 0")),
                what + ": cameras first " + string.Join(", ", host.ViewCalls.Take(3)));

            if (stops != 1 && leaves != 1) Seconds(rig, 4);
            if (leaves > 0)
            {
                host.RemovePlayer(2);
                rig.S.PlayerGone(2);
                everyone.Remove(2);
                if (leaves == 1) Seconds(rig, 4);
            }

            if (stops != 1)
            {
                Check.Equal(Math.Min(3, players), Alive(rig, "foam_half_oblong").Count, what + ": blocks");
                Check.Equal(Math.Min(3, players), Alive(rig, "number_board_blue").Count, what + ": boards");
                Check.Equal(Math.Min(3, players), host.Numbers.Select(n => n.Key).Distinct().Count(), what + ": numbers");
                Check.That(everyone.All(id => rig.S.Anchors.Holds(id)), what + ": held");
                var spots = Spots(players);
                var waiting = spots.Take(3).Select(p => (p.X, 0.0, 3.0)).ToList();
                foreach (var t in host.Teleports)
                    Check.That(spots.Concat(waiting).Any(p => At(t, p)), what + ": a place at " + t.X + " " + t.Y + " " + t.Z);
                var last = everyone.Select(id => host.Teleports.Last(t => t.Id == id)).ToList();
                Check.That(last.All(t => spots.Any(p => At(t, p))), what + ": on their places " +
                    string.Join(", ", last.Select(t => t.X + " " + t.Y + " " + t.Z)));
                Check.Equal(everyone.Count, last.Select(t => (t.X, t.Z)).Distinct().Count(), what + ": own places");
                Check.That(everyone.All(id => host.ViewCalls.Contains("view " + id + " 0 5.2 8 > 0 2.5 0")),
                    what + ": cameras " + string.Join(", ", host.ViewCalls.Take(3)));
            }

            if (stops > 0) rig.S.RequestMode("none");
            Seconds(rig, stops > 0 ? 3 : 20);
            Check.That(!everyone.Any(id => rig.S.Anchors.Holds(id)), what + ": let go");
            Check.That(everyone.All(id => host.ViewCalls.LastOrDefault(c => c.StartsWith("view " + id + " ")) is var last
                && last == "view " + id + " own"), what + ": own cameras");
            Check.Equal(0, host.Signs.Count, what + ": signs");
            Check.Equal(0, host.AliveObjects, what + ": things");
            Clean(rig, pack);
        }

        // The players and the example, with the middle at 0 0 0 facing along z.
        private static (Rig, PackRuntime) PodiumRig(int players)
        {
            var rig = new Rig();
            BoardThings(rig);
            var host = rig.Host;
            for (uint id = 2; id <= players; id++) host.AddPlayer(id, "P" + id, false);
            host.FeetAt[1] = new ScriptPosition(0, 0, 0, 0);
            host.TeleportsNow = true;
            return (rig, StartExample(rig, "podium"));
        }

        private static bool At((uint Id, float X, float Y, float Z, float? Yaw) t, (double X, double Y, double Z) p) =>
            Math.Abs(p.X - t.X) < 0.01 && Math.Abs(p.Y - t.Y) < 0.01 && Math.Abs(p.Z - t.Z) < 0.01;

        // A scene in which the toolkit refuses some pieces, given as the answers to the six spawns.
        private static void PodiumRefused(params string[] answers)
        {
            var (rig, pack) = PodiumRig(3);
            var host = rig.Host;
            foreach (var answer in answers) host.SpawnAnswers.Enqueue(answer);
            host.HoldSpawns = true;                     // the toolkit answers some frames later, never inside the call
            rig.S.RequestMode("podium:podium");
            Seconds(rig, 3);
            host.AnswerSpawns();
            Seconds(rig, 2);

            var there = Enumerable.Range(0, 3).Select(i => answers[2 * i] == null).ToList();
            var expected = Spots(3).Select((p, i) => there[i] ? p : (p.X, 0.0, 3.0)).ToList();
            var everyone = new uint[] { 1, 2, 3 };
            Check.Equal(answers.Count(a => a == null) / 2, Alive(rig, "foam_half_oblong").Count, "blocks");
            Check.Equal(answers.Count(a => a == null) / 2, Alive(rig, "number_board_blue").Count, "boards");
            Check.That(everyone.All(id => rig.S.Anchors.Holds(id)), "held");
            var last = everyone.Select(id => host.Teleports.Last(t => t.Id == id)).ToList();
            Check.That(expected.All(p => last.Count(t => At(t, p)) == 1),
                "places " + string.Join(", ", last.Select(t => t.X + " " + t.Y + " " + t.Z)));
            foreach (var t in last)
                Check.Equal(there[expected.FindIndex(p => At(t, p))] ? 2 : 1, host.Teleports.Count(x => x.Id == t.Id),
                    "teleports of " + t.Id);

            Seconds(rig, 20);
            Check.That(!everyone.Any(id => rig.S.Anchors.Holds(id)), "let go");
            Check.That(everyone.All(id => host.ViewCalls.Last(c => c.StartsWith("view " + id + " ")) == "view " + id + " own"),
                "own cameras");
            Check.Equal(0, host.AliveObjects, "things");
            Clean(rig, pack);
        }

        // Where the places are, with the middle at 0 0 0 facing along z: first place to +x, the others left and right.
        private static List<(double X, double Y, double Z)> Spots(int players)
        {
            var spots = new List<(double, double, double)>();
            for (int place = 1; place <= players; place++)
            {
                int pair = (place - 4) / 2;
                spots.Add(place <= 3 ? ((2 - place) * 3.4, 2.0 * (4 - place) / 3, 0.0)
                    : ((place % 2 == 0 ? -1 : 1) * (7.3 + 1.2 * pair), 0.0, -1.5 * pair));
            }
            return spots;
        }
    }
}
