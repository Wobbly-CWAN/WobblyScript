using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // position:forward and right, and number boards.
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

        private static void Boards12(List<GateCase> list)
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
        }

        private static void For(Rig rig, double seconds) => rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));
    }
}
