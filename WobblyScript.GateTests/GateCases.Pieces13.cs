using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // world.pieces: PI1 places, roll and colour, PI2 places changed on the way, PI3 the fewest changes, PI4 what goes with an
    // end, PI5 the limits, PI6 refusals, PI7 the work per frame, PI8 not a thing, PI9 a piece the game takes, PI10 the
    // permission, PI11 the errors, PI12 a removal that has to be asked again.
    internal static partial class GateCases
    {
        private const string PieceRows =
            "function row(n, z, from) local t = {} for i = 1, n do t[i] = position.new((from or 0) + i, 0, z or 0) end return t end\n" +
            "function told(p, ok, why) print('done', p == ring, ok, why, p.is_valid) end\n";

        // One pack that may spawn, with a scope that stays.
        private static (Rig, PackRuntime, Scope) Site(string id = "case")
        {
            var rig = new Rig();
            var pack = Spawner(rig, id, PieceRows);
            return (rig, pack, Open(pack, "site"));
        }

        // The x and z of every piece that is there, in order.
        private static string There(Rig rig) => string.Join(" ", rig.Host.AlivePieces
            .OrderBy(p => p.At.Z).ThenBy(p => p.At.X).Select(p => p.At.X + "," + p.At.Z));

        private static string Wanted(int n, int z, int from = 0) =>
            string.Join(" ", Enumerable.Range(from + 1, n).Select(x => x + "," + z));

        // As In, for code whose log lines carry its chunk name.
        private static void Logs(Rig rig, PackRuntime pack, Scope scope, string code)
        {
            rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, Fn = pack.Script.LoadString(code, null, "eval"), What = "eval" });
            rig.Idle();
        }

        private static void Pieces13Cases(List<GateCase> list)
        {
            Add(list, "PI1", () =>
            {
                var (rig, pack, scope) = Site();
                In(rig, pack, scope, "ring = world.pieces('beach_ball', { position.new(1, 2, 3, 90), " +
                    "{ place = position.new(4, 5, 6), roll = 90 }, position.new(1, 2, 3, 90), position.new(1.0002, 2, 3, 90.02), " +
                    "{ place = position.new(4, 5, 6), roll = 450 } }, { color = color.red, done = told })");
                Play(rig, 0.1);
                var made = rig.Host.Pieces.Values.OrderBy(p => p.Key).ToList();
                Check.Equal(2, made.Count, "pieces, equal places once");
                Check.Equal("b1 1,2,3 yaw 90 roll 0", made[0].Row.Prefab + " " + Told(made[0].At), "the first");
                Check.Equal("b1 4,5,6 yaw 0 roll 90", made[1].Row.Prefab + " " + Told(made[1].At), "the second");
                Says(rig, pack, "color.red", "#e53935");
                Check.That(made.All(p => p.Color.HasValue && Math.Abs(p.Color.Value.R - 0xe5 / 255f) < 0.001f &&
                    Math.Abs(p.Color.Value.G - 0x39 / 255f) < 0.001f), "the colour reached the host");
                Check.Equal(1, Count(rig, "] done true true nil true"), "done; " + rig.LastErrors());
                Says(rig, pack, "ring.is_valid, ring.color == color.red, #ring.places, ring.places[1].yaw, ring.places[2].roll, " +
                    "ring.places[2].place.y, tostring(ring)", "true true 2 90 90 5 pieces");
                In(rig, pack, scope, "local copy = ring.places copy[1] = nil copy[2] = nil");
                Says(rig, pack, "#ring.places", "2");
                int spawns = rig.Host.PieceSpawns;
                In(rig, pack, scope, "ring.places = ring.places ring.color = color.yellow");
                Play(rig, 0.1);
                Check.Equal(spawns, rig.Host.PieceSpawns, "read back and set again");
                Check.Equal(0, rig.Host.PieceMoves, "read back and set again: moves");
                Check.That(made.All(p => Math.Abs(p.Color.Value.G - 0xd8 / 255f) < 0.001f), "painted yellow");

                In(rig, pack, scope, "ring = world.pieces('flag', {}, { done = told })");
                Play(rig, 0.1);
                Check.Equal(2, Count(rig, "] done true true nil true"), "an empty list is done; " + rig.LastErrors());
                Says(rig, pack, "ring.is_valid, #ring.places, ring.color", "true 0 nil");
                Play(rig, 11);
                Check.Equal(2, Count(rig, "] done "), "once each");
                return "";
            });

            Add(list, "PI2", () =>
            {
                var (rig, pack, scope) = Site();
                rig.Host.HoldPieces = true;
                In(rig, pack, scope, "ring = world.pieces('flag', row(30), { done = told })");
                Check.Equal(16, rig.Host.PieceSpawns, "asked in the first frame");
                rig.Host.AnswerPieces(8);
                In(rig, pack, scope, "ring.places = row(12, 10)");
                Check.That(!rig.Host.Logged("] done "), "done while on the way");
                rig.Host.HoldPieces = false;
                rig.Host.AnswerPieces();
                Play(rig, 2);
                Check.Equal(Wanted(12, 10), There(rig), "the last wish; " + rig.LastErrors());
                Check.Equal(1, Count(rig, "] done true true nil true"), "done");
                return "";
            });

            Add(list, "PI3", () =>
            {
                var (rig, pack, scope) = Site();
                In(rig, pack, scope, "ring = world.pieces('flag', row(30))");
                Play(rig, 0.5);
                Check.Equal(30, rig.Host.AlivePieces.Count, "built");
                var h = rig.Host;
                h.PieceSpawns = h.PieceMoves = h.PieceRemoves = h.PiecePaints = 0;
                // The five that stay come last, beside the new places: only pieces that stay leave them alone.
                In(rig, pack, scope, "new = row(24, 1) for i = 1, 5 do new[#new + 1] = position.new(i, 0, 0) end ring.places = new");
                Play(rig, 0.5);
                Check.Equal("24 moves, 1 removals, 0 spawns", h.PieceMoves + " moves, " + h.PieceRemoves + " removals, " + h.PieceSpawns + " spawns",
                    "30 to 29");
                Check.Equal(Wanted(5, 0) + " " + Wanted(24, 1), There(rig), "places");
                int calls = h.PieceCalls;
                In(rig, pack, scope, "ring.places = new");
                Play(rig, 0.5);
                Check.Equal(calls, h.PieceCalls, "the same list again");
                return "";
            });

            Add(list, "PI4", () =>
            {
                var ends = new (string What, Action<Rig, PackRuntime, Scope> End)[]
                {
                    ("the mode ends", (r, p, s) => SwitchTo(r, "none")),
                    ("remove", (r, p, s) => In(r, p, s, "ring:remove() ring:remove()")),
                    ("the pack fails", (r, p, s) => p.Fault("test")),
                    ("the world changes", (r, p, s) => r.S.StopAll("world unloading", true)),
                };
                foreach (var e in ends)
                {
                    var rig = new Rig();
                    rig.Approved.Add("case/world.spawn");
                    var pack = rig.Start(Rig.Dir("case", PieceRows + "modes.register{ id = 'm', on_start = function() " +
                        "ring = world.pieces('flag', row(30), { done = told }) end }", Declares("m") + SpawnGrant, "1.3"));
                    Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                    rig.Idle();
                    var scope = Open(pack, "site");
                    rig.Host.HoldPieces = true;
                    SwitchTo(rig, "case:m");
                    rig.Host.AnswerPieces(8);
                    // "remove" has to come from a scope that can still run.
                    e.End(rig, pack, scope);
                    rig.Host.HoldPieces = false;
                    rig.Host.AnswerPieces();
                    Play(rig, 12);
                    Check.Equal(0, rig.Host.AlivePieces.Count, e.What + ": left; " + rig.LastErrors());
                    Check.That(rig.Host.PieceSpawns >= 16, e.What + ": nothing was building");
                    Check.That(!rig.Host.Logged("] done "), e.What + ": done ran");
                }
                // A mode's end takes only its own.
                var (own, owner, stays) = Site();
                In(own, owner, stays, "kept = world.pieces('flag', row(3))");
                var other = Open(owner, "other");
                In(own, owner, other, "ring = world.pieces('flag', row(3, 5))");
                Play(own, 0.2);
                owner.EndScope(other, "test", false);
                Play(own, 0.2);
                Check.Equal(Wanted(3, 0), There(own), "the other scope's stay");
                Says(own, owner, "ring.is_valid, kept.is_valid", "false true");
                return "";
            });

            Add(list, "PI5", () =>
            {
                var rig = new Rig();
                var a = Spawner(rig, "a", PieceRows);
                var b = Spawner(rig, "b", PieceRows);
                Scope sa = Open(a, "site"), sb = Open(b, "site");
                In(rig, a, sa, "ring = world.pieces('flag', row(400))");
                In(rig, b, sb, "ring = world.pieces('flag', row(" + (Limits.MaxPieces - 400) + ", 1))");
                Play(rig, 1);
                Check.Equal(600, rig.Host.AlivePieces.Count, "built; " + rig.LastErrors());
                int spawns = rig.Host.PieceSpawns;
                Says(rig, b, "world.pieces('flag', row(1, 2))", "nil too many at once");
                Play(rig, 0.2);
                Check.Equal(spawns, rig.Host.PieceSpawns, "nothing built");
                int before = rig.Host.Logs.Count;
                Logs(rig, b, sb, "for i = 1, 3 do ring.places = row(201, 2) end");
                Play(rig, 0.2);
                Says(rig, b, "#ring.places, ring.places[1].z", "200 1");
                Check.Equal(1, rig.Host.Logs.Skip(before).Count(l => l.Contains("too many pieces: 601 would be wanted, 600 is the most")),
                    "one line; " + rig.LastErrors());
                Check.Equal(0, rig.Host.PieceMoves, "nothing moved");
                In(rig, b, sb, "ring.places = row(200, 2)");
                Play(rig, 1);
                Says(rig, b, "#ring.places, ring.places[1].z", "200 2");

                // A joined player's command: each place counts with their things, 8 in all.
                var (r, pack, scope) = Site();
                Ids(r, 3);
                void Cmd(uint player, string code)
                {
                    r.Host.Time += 10;
                    r.S.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, What = "eval", RemoteFrom = player, Fn = pack.Script.LoadString(code, null, "eval"),
                    });
                    r.Idle();
                }
                Cmd(1, "thing = assert(world.spawn('flag', position.new(0, 0, 0))) ring = assert(world.pieces('flag', row(6)))");
                Cmd(1, "print('two more', select(2, world.pieces('flag', row(2, 1))))");
                Check.That(r.Host.Logged("] two more too many at once"), "two more than seven: " + r.LastErrors());
                Cmd(1, "one = assert(world.pieces('flag', row(1, 1)))");
                Cmd(1, "print('ninth', select(2, world.spawn('flag', position.new(0, 0, 0))))");
                Check.That(r.Host.Logged("] ninth too many at once"), "a thing after eight: " + r.LastErrors());
                Cmd(1, "ring.places = row(7)");
                Check.That(r.Host.Logged("too many for one joined player's command: 9 would be wanted, 8 is the most"), r.LastErrors());
                Says(r, pack, "#ring.places", "6");
                Cmd(2, "assert(world.pieces('flag', row(8, 2)))");
                In(r, pack, scope, "ring.places = row(20)");
                Says(r, pack, "#ring.places", "20");
                // What the pack adds by itself isn't the player's.
                Cmd(3, "mine = assert(world.pieces('flag', row(5, 3)))");
                In(r, pack, scope, "mine.places = row(12, 3)");
                Cmd(3, "print('after', world.spawn('flag', position.new(0, 0, 9)) ~= nil)");
                Check.That(r.Host.Logged("] after true"), "the pack's own places count for the player: " + r.LastErrors());
                return "";
            });

            Add(list, "PI6", () =>
            {
                var (rig, pack, scope) = Site();
                var h = rig.Host;
                h.PieceRule = at => "loading";
                In(rig, pack, scope, "ring = world.pieces('flag', row(30), { done = told })");
                Play(rig, 3);
                Check.That(h.PieceSpawns >= 3 && h.PieceSpawns <= 4, "one call a second, got " + h.PieceSpawns);
                h.PieceRule = null;
                Play(rig, 2);
                Check.Equal(30, h.AlivePieces.Count, "then all");
                Check.Equal(1, Count(rig, "] done true true nil true"), "done; " + rig.LastErrors());

                foreach (var (why, said) in new[] { ("loading", "the area isn't there yet"), ("failed", "the game didn't do it") })
                {
                    var (r, p, s) = Site();
                    r.Host.PieceRule = at => why;
                    In(r, p, s, "ring = world.pieces('flag', row(30), { done = told })");
                    Play(r, 9.5);
                    Check.That(!r.Host.Logged("] done "), why + ": done before 10 s");
                    Play(r, 1.5);
                    Check.Equal(1, Count(r, "] done true false " + said + " true"), why + ": " + r.LastErrors());
                    Check.That(r.Host.PieceSpawns <= 12, why + ": " + r.Host.PieceSpawns + " calls in 11 s");
                    r.Host.PieceRule = null;
                    Play(r, 2);
                    Check.Equal(30, r.Host.AlivePieces.Count, why + ": the pieces come later");
                    Check.Equal(1, Count(r, "] done "), why + ": no second done");
                }

                // One place that never works doesn't hold the others back, and answers that come later behave the same.
                var (one, op, os) = Site();
                one.Host.PieceRule = at => at.X == 1 ? "failed" : null;
                one.Host.HoldPieces = true;
                In(one, op, os, "ring = world.pieces('flag', row(30), { done = told })");
                for (int i = 0; i < 60; i++)
                {
                    Play(one, 0.05);
                    one.Host.AnswerPieces();
                }
                Check.Equal(Wanted(29, 0, 1), There(one), "the rest stands");
                Check.Equal(0, Count(one, "] done "), "not done yet");
                Play(one, 8);
                one.Host.AnswerPieces();
                Check.Equal(1, Count(one, "] done true false the game didn't do it true"), one.LastErrors());
                return "";
            });

            Add(list, "PI7", () =>
            {
                var (rig, pack, scope) = Site();
                var h = rig.Host;
                In(rig, pack, scope, "ring = world.pieces('flag', row(100))");
                Check.Equal(16, h.PieceSpawns, "the first frame");
                rig.Frame();
                Check.Equal(32, h.PieceSpawns, "the second");
                h.PieceMs = 1;
                rig.Frame();
                Check.Equal(34, h.PieceSpawns, "1 ms a call");
                h.PieceMs = 5;
                rig.Frame();
                Check.Equal(35, h.PieceSpawns, "5 ms a call");
                rig.Frame();
                Check.Equal(36, h.PieceSpawns, "one step at least");
                // Removals come first, then moves.
                h.PieceMs = 1;
                In(rig, pack, scope, "ring.places = row(30, 1)");
                Check.Equal(2, h.PieceRemoves + h.PieceMoves, "two steps in the frame of the change");
                Check.Equal(0, h.PieceMoves, "removals first");
                return "";
            });

            Add(list, "PI8", () =>
            {
                var (rig, pack, scope) = Site();
                In(rig, pack, scope, "local pen = areas.box(position.new(0, -2, 0), 100, 10, 100) " +
                    "pen.object_entered:connect(function(o) print('entered', o.kind) end) " +
                    "ring = world.pieces('flag', row(10))");
                Play(rig, 0.3);
                In(rig, pack, scope, "ring.places = row(10, 1)");
                Play(rig, 0.3);
                Says(rig, pack, "#world.objects()", "0");
                Check.That(!rig.Host.Logged("] entered "), "an area event");
                Check.Equal(0, rig.Host.Objects.Count, "things of the host");
                Fill(rig, pack, scope, "flag", Limits.MaxObjects);
                Says(rig, pack, "#world.objects()", "150");
                return "";
            });

            Add(list, "PI9", () =>
            {
                var (rig, pack, scope) = Site();
                In(rig, pack, scope, "ring = world.pieces('flag', row(5), { done = told })");
                Play(rig, 0.3);
                var lost = rig.Host.AlivePieces.Single(p => p.At.X == 3);
                lost.Alive = false;
                Play(rig, 2.1);
                Check.Equal(Wanted(5, 0), There(rig), "back; " + rig.LastErrors());
                Check.Equal(6, rig.Host.PieceSpawns, "only the one");
                Check.Equal(1, Count(rig, "] done "), "no second done");
                return "";
            });

            Add(list, "PI10", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", PieceRows, SpawnGrant.Replace("grants", "permissions"));
                var scope = Open(pack, "site");
                Says(rig, pack, "world.pieces('flag', row(3))", "nil not allowed");
                Play(rig, 0.2);
                Check.Equal(0, rig.Host.PieceSpawns, "nothing without the permission");
                rig.Approved.Add("case/world.spawn");
                rig.Host.PieceMs = 5;       // one a frame
                In(rig, pack, scope, "ring = world.pieces('flag', row(40), { done = told })");
                rig.Run(5);
                int made = rig.Host.PieceSpawns;
                Check.That(made > 0 && made < 20, "on the way: " + made);
                rig.Approved.Remove("case/world.spawn");
                In(rig, pack, scope, "ring.places = row(40, 1)");
                Play(rig, 2);
                Check.Equal(made, rig.Host.PieceSpawns, "nothing new");
                Check.Equal(0, rig.Host.PieceMoves, "no moves");
                Check.Equal(made, rig.Host.AlivePieces.Count, "what stands stays");
                rig.Approved.Add("case/world.spawn");
                Play(rig, 2);
                Check.Equal(Wanted(40, 1), There(rig), "goes on; " + rig.LastErrors());
                return "";
            });

            Add(list, "PI11", () =>
            {
                var (rig, pack, scope) = Site();
                rig.Things.Add(Rig.Thing("number_board_red", SpawnRow.BoardKind, "number boards", "Board", "n1"));
                // The call is on the chunk's second line.
                void Wrong(string code, string text)
                {
                    var at = Open(pack, "wrong" + rig.Frames);
                    int before = rig.Host.Logs.Count;
                    Logs(rig, pack, at, "local ok, e = pcall(function()\n" + code + "\nend) print('wrong', tostring(e))");
                    var line = rig.Host.Logs.Skip(before).FirstOrDefault(l => l.Contains("] wrong ")) ?? "";
                    Check.That(line.Contains("eval:2: " + text) || line.Contains("eval:(2,") && line.Contains(": " + text),
                        code + ": wanted \"" + text + "\" at line 2, got " + line);
                    pack.EndScope(at, "said", false);
                }
                const string At = "position.new(0, 0, 0)";
                Wrong("world.pieces('beach_bal', {})", "no kind 'beach_bal', did you mean 'beach_ball'?");
                Wrong("world.pieces('golf_cart', {})", "world.pieces: pieces are props, golf_cart is a vehicle");
                Wrong("world.pieces('number_board_red', {})", "world.pieces: pieces are props, number_board_red is a number board");
                Wrong("world.pieces('flag', 5)", "bad argument #2 to 'world.pieces' (table expected, got number)");
                Wrong("world.pieces('flag', { x = " + At + " })", "world.pieces: places must be a list");
                Wrong("world.pieces('flag', { " + At + ", " + At + ", 5 })", "world.pieces: places[3]: a position, got a number");
                Wrong("world.pieces('flag', { { roll = 1 } })", "world.pieces: places[1]: a position, got nil");
                Wrong("world.pieces('flag', { players.all()[1] })", "world.pieces: places[1]: a position, not a player: use player.position");
                Wrong("world.pieces('flag', { " + At + ", " + At + ", { place = " + At + ", rol = 1 } })", "world.pieces: places[3]: unknown key rol");
                Wrong("world.pieces('flag', { { place = " + At + ", roll = 'a' } })", "world.pieces: places[1]: roll must be a number");
                Wrong("world.pieces('flag', {}, { colour = color.red })", "world.pieces: unknown option colour");
                Wrong("world.pieces('flag', {}, { color = 5 })", "world.pieces: color takes a color like color.red, not a number");
                Wrong("world.pieces('flag', {}, { done = 5 })", "world.pieces: done must be a function");

                In(rig, pack, scope, "ring = world.pieces('flag', {})");
                Wrong("ring.places = 5", "pieces.places must be a list, got a number");
                Wrong("ring.places = { 5 }", "pieces.places[1]: a position, got a number");
                Wrong("ring.color = nil", "pieces.color takes a color like color.red, not nil");
                Wrong("ring.is_valid = false", "pieces.is_valid can't be set");
                Wrong("print(ring.place)", "pieces has no member 'place'");
                Wrong("ring.remove()", "call it with ':' like pieces:remove()");
                In(rig, pack, scope, "ring:remove()");
                Says(rig, pack, "ring.is_valid, #ring.places", "false 0");
                Wrong("ring.places = {}", "these pieces are gone");
                Wrong("ring.color = color.red", "these pieces are gone");

                // Refusals are nil and why.
                string Call(string places) => "world.pieces('flag', " + places + ")";
                Says(rig, pack, Call("{ position.new(3000, 0, 0) }"), "nil position out of range");
                Says(rig, pack, Call("{ position.new(0, 0/0, 0) }"), "nil position out of range");
                Says(rig, pack, Call("{ position.new(0, 0, 0, 0/0) }"), "nil position out of range");
                Says(rig, pack, Call("{ { place = " + At + ", roll = 0/0 } }"), "nil position out of range");
                Says(rig, pack, Call("row(601)"), "nil too many at once");
                rig.Host.KnownPrefabs = new HashSet<string> { "b1" };
                Says(rig, pack, Call("{}"), "nil not in this game version");
                rig.Host.KnownPrefabs = null;
                rig.Host.Available = false;
                Says(rig, pack, Call("{}"), "nil not available right now");
                rig.Host.Available = true;
                rig.Host.IsAuthority = false;
                Says(rig, pack, Call("{}"), "nil not the host");
                rig.Host.IsAuthority = true;
                Check.Equal(0, rig.Host.PieceSpawns, "nothing built");

                // A place out of range for pieces that are there: they stay, and the log says so.
                In(rig, pack, scope, "ring = world.pieces('flag', row(2))");
                Play(rig, 0.2);
                Logs(rig, pack, scope, "ring.places = { position.new(3000, 0, 0) }");
                Check.Equal(1, Count(rig, "position out of range. The pieces stay as they were"), rig.LastErrors());
                Says(rig, pack, "#ring.places", "2");

                rig.Host.PiecesTakeNoColor = true;
                In(rig, pack, scope, "a = world.pieces('beach_ball', row(3, 1), { color = color.red }) " +
                    "b = world.pieces('beach_ball', row(3, 2), { color = color.red })");
                Play(rig, 0.3);
                In(rig, pack, scope, "a.color = color.yellow");
                Play(rig, 0.3);
                Check.Equal(1, Count(rig, "beach_ball takes no color"), "one warning per kind: " + rig.LastErrors());
                Check.Equal(8, rig.Host.AlivePieces.Count, "they stand");
                return "";
            });

            Add(list, "PI12", () =>
            {
                var (rig, pack, scope) = Site();
                In(rig, pack, scope, "ring = world.pieces('flag', row(3))");
                Play(rig, 0.2);
                rig.Host.RefusePieceRemoves = true;
                In(rig, pack, scope, "ring:remove()");
                Check.Equal(3, rig.Host.AlivePieces.Count, "refused");
                rig.Host.RefusePieceRemoves = false;
                Play(rig, 1.2);
                Check.Equal(0, rig.Host.AlivePieces.Count, "asked again");
                return "";
            });
        }

        private static string Told(PieceAt a) => a.X + "," + a.Y + "," + a.Z + " yaw " + a.Yaw + " roll " + a.Roll;
    }
}
