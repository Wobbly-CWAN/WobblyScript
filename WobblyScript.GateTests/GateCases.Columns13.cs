using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // world.light_column: LC1 made and each look, LC2 one player's look, LC3 what goes with an end, LC4 the toolkit's
    // refusals, LC5 how many there can be, LC6 the permission, LC7 one the game took, LC8 a joined player's share,
    // LC9 a ding for one player, LC10 why there's none, LC11 a wrong call.
    internal static partial class GateCases
    {
        private const string ColumnRows =
            "function up(n, z) local t = {} for i = 1, n do t[i] = assert(world.light_column(position.new(i, 0, z or 0))) end return t end\n";

        private static (Rig, PackRuntime, Scope) Road()
        {
            var rig = new Rig();
            var pack = Spawner(rig, "case", ColumnRows);
            return (rig, pack, Open(pack, "road"));
        }

        private const string Column = "world.light_column(position.new(0, 0, 0))";

        private static void Columns13Cases(List<GateCase> list)
        {
            Add(list, "LC1", () =>
            {
                var (rig, pack, scope) = Road();
                In(rig, pack, scope, "c = world.light_column(position.new(1, 2, 3, 90))");
                var made = rig.Host.AliveColumns.Single();
                Check.Equal("1,2,3 Green", made.At.X + "," + made.At.Y + "," + made.At.Z + " " + made.Look, "made; " + rig.LastErrors());
                Says(rig, pack, "c.is_valid, tostring(c), c == c", "true light_column true");
                foreach (var (word, look) in new[]
                {
                    ("yellow", ColumnLook.Yellow), ("red", ColumnLook.Red), ("finish", ColumnLook.Finish),
                    ("hidden", ColumnLook.Hidden), ("green", ColumnLook.Green),
                })
                {
                    Says(rig, pack, "c:set_look('" + word + "')", "true");
                    Check.Equal(look, made.Look, word);
                    In(rig, pack, scope, "d = world.light_column(position.new(0, 0, 0), { look = '" + word + "' })");
                    Check.Equal(look, rig.Host.AliveColumns.Last().Look, "made " + word);
                    In(rig, pack, scope, "d:remove() d:remove()");
                    Says(rig, pack, "d.is_valid", "false");
                }
                // As a Lua string writes them.
                const string Five = "\\\"green\\\", \\\"yellow\\\", \\\"red\\\", \\\"finish\\\" or \\\"hidden\\\"";
                Errors(rig, pack, "world.light_column(position.new(0, 0, 0), { look = 'blue' })", Five + ", not \\\"blue\\\"");
                Errors(rig, pack, "world.light_column(position.new(0, 0, 0), { look = 5 })", Five + ", not a number");
                Errors(rig, pack, "world.light_column(position.new(0, 0, 0), { colour = 'red' })", "world.light_column: unknown option colour");
                Errors(rig, pack, "world.light_column(position.new(0, 0, 0), nil, 1)", "world.light_column takes 2 arguments");
                Errors(rig, pack, "world.light_column(5)", "a position like");
                Errors(rig, pack, "c:set_look('blue')", Five);
                Errors(rig, pack, "c.set_look('red')", "light_column:set_look(look)");
                Errors(rig, pack, "c.look = 'red'", "light_column has no member 'look'");
                Errors(rig, pack, "c.is_valid = false", "light_column.is_valid can't be set");
                Logs(rig, pack, scope, "print('none', world.light_column(nil))");
                Check.That(rig.Host.Logged("] none nil no position"), "no position: " + rig.LastErrors());
                Says(rig, pack, "world.light_column(position.new(3000, 0, 0))", "nil position out of range");
                Check.Equal(1, rig.Host.AliveColumns.Count, "one stands");
                rig.Host.IsAuthority = false;
                Says(rig, pack, Column, "nil not the host");
                return "";
            });

            Add(list, "LC2", () =>
            {
                var (rig, pack, scope) = Road();
                Ids(rig, 2);
                rig.Run(3);
                In(rig, pack, scope, "c = world.light_column(position.new(0, 0, 0), { look = 'hidden' }) " +
                    "a, b = players.all()[1], players.all()[2]");
                var made = rig.Host.AliveColumns.Single();
                Says(rig, pack, "c:set_look('yellow', b)", "true");
                Check.Equal("Hidden 1=Yellow", made.Look + " " + string.Join(" ", made.Own.Select(p => p.Key + "=" + p.Value)), "one player");
                Says(rig, pack, "c:set_look('red')", "true");
                Check.Equal(ColumnLook.Yellow, made.Own[1], "their own stays");
                Says(rig, pack, "c:set_look(nil, b)", "true");
                Check.Equal(0, made.Own.Count, "everybody's again");
                Errors(rig, pack, "c:set_look(nil)", "nil needs a player");
                Errors(rig, pack, "c:set_look()", "nil needs a player");
                Errors(rig, pack, "c:set_look('red', 5)", "light_column.set_look");
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "c:set_look('green', b)", "false player left");
                Says(rig, pack, "c:set_look(nil, b)", "false player left");
                In(rig, pack, scope, "c:remove()");
                Says(rig, pack, "c:set_look('green')", "false it's gone");
                Says(rig, pack, "c:set_look('green', a)", "false it's gone");
                return "";
            });

            Add(list, "LC3", () =>
            {
                var ends = new (string What, Action<Rig, PackRuntime> End)[]
                {
                    ("the mode ends", (r, p) => SwitchTo(r, "none")),
                    ("the pack fails", (r, p) => p.Fault("test")),
                    ("the world changes", (r, p) => r.S.StopAll("world unloading", true)),
                };
                foreach (var start in new[] { "up(3)", "up(3) error('broken')" })
                    foreach (var e in ends)
                    {
                        if (start.Contains("error") && e.What == "the mode ends") continue;     // it has ended by itself
                        var rig = new Rig();
                        rig.Approved.Add("case/world.spawn");
                        var pack = rig.Start(Rig.Dir("case", ColumnRows + "modes.register{ id = 'm', on_start = function() " + start +
                            " end }", Declares("m") + SpawnGrant, "1.3"));
                        Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                        rig.Idle();
                        SwitchTo(rig, "case:m");
                        if (start.Contains("error"))
                        {
                            Play(rig, 1);
                            Check.Equal(3, rig.Host.Columns.Count, "made; " + rig.LastErrors());
                        }
                        else
                        {
                            Check.Equal(3, rig.Host.AliveColumns.Count, e.What + ": made; " + rig.LastErrors());
                            e.End(rig, pack);
                            Play(rig, 1);
                        }
                        Check.Equal(0, rig.Host.AliveColumns.Count, start + ", " + e.What + ": left; " + rig.LastErrors());
                        Check.Equal(0, rig.S.Columns.Count, start + ", " + e.What + ": kept");
                    }
                // A mode's end takes only its own.
                var own = new Rig();
                own.Approved.Add("case/world.spawn");
                var owner = own.Start(Rig.Dir("case", ColumnRows + "modes.register{ id = 'm', on_start = function() up(2, 1) end }",
                    Declares("m") + SpawnGrant, "1.3"));
                own.Idle();
                var stays = Open(owner, "road");
                In(own, owner, stays, "kept = world.light_column(position.new(0, 0, 0))");
                SwitchTo(own, "case:m");
                Check.Equal(3, own.Host.AliveColumns.Count, "both; " + own.LastErrors());
                SwitchTo(own, "none");
                Play(own, 0.2);
                Check.Equal(1, own.Host.AliveColumns.Count, "the pack's stays");
                Says(own, owner, "kept.is_valid", "true");
                // A scope that has ended makes none.
                owner.EndScope(stays, "test", false);
                Says(own, owner, "kept.is_valid, kept:set_look('red')", "false false it's gone");
                return "";
            });

            Add(list, "LC4", () =>
            {
                var (rig, pack, _) = Road();
                foreach (var (result, said) in new[]
                {
                    ("NotAuthority", "not the host"), ("NoWorld", "not available right now"), ("Unavailable", "not in this game version"),
                    ("TooMany", "too many at once"), ("AreaNotLoaded", "the area isn't there yet"), ("Failed", "the game didn't do it"),
                    ("Something", "not available right now"),
                })
                {
                    rig.Host.ColumnRefusals.Enqueue(result);
                    Says(rig, pack, Column, "nil " + said);
                }
                Check.Equal(0, rig.Host.Columns.Count, "none made");
                return "";
            });

            Add(list, "LC5", () =>
            {
                var (rig, pack, scope) = Road();
                Says(rig, pack, "world.light_columns_free", "20");
                In(rig, pack, scope, "t = up(5)");
                Says(rig, pack, "world.light_columns_free", "15");
                rig.Host.OtherColumns = 15;
                Says(rig, pack, "world.light_columns_free", "0");
                Says(rig, pack, Column, "nil too many at once");
                rig.Host.OtherColumns = 40;
                Says(rig, pack, "world.light_columns_free", "0");
                rig.Host.OtherColumns = 0;
                In(rig, pack, scope, "t[1]:remove()");
                Says(rig, pack, "world.light_columns_free", "16");

                // The number is the toolkit's. The sources are only there in the repository, not in the game.
                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "WobblyScript", "Core", "LightColumns.cs")))
                    root = root.Parent;
                if (root == null) return "no sources here";
                foreach (var file in new[] { "Core/LightColumns.cs", "Core/LightColumnDescriptor.cs", "Game/LightColumns.cs" })
                    Check.That(!File.ReadAllText(Path.Combine(root.FullName, "WobblyScript", file)).Contains("32"), file + " has a 32");
                return "";
            });

            Add(list, "LC6", () =>
            {
                var rig = new Rig();
                var bare = rig.Load("bare", "");
                Says(rig, bare, Column, "nil not allowed");
                var pack = rig.Load("case", ColumnRows, SpawnGrant.Replace("grants", "permissions"));
                var scope = Open(pack, "road");
                Says(rig, pack, Column, "nil not allowed");
                Check.Equal(0, rig.Host.Columns.Count, "nothing without the permission");
                rig.Approved.Add("case/world.spawn");
                In(rig, pack, scope, "c = world.light_column(position.new(0, 0, 0))");
                rig.Approved.Remove("case/world.spawn");
                Says(rig, pack, Column, "nil not allowed");
                Says(rig, pack, "c.is_valid, c:set_look('red')", "true true");
                In(rig, pack, scope, "c:remove()");
                Check.Equal(0, rig.Host.AliveColumns.Count, "taken down");
                return "";
            });

            Add(list, "LC7", () =>
            {
                var (rig, pack, scope) = Road();
                In(rig, pack, scope, "a = world.light_column(position.new(0, 0, 0)) b = world.light_column(position.new(1, 0, 0))");
                foreach (var column in rig.Host.AliveColumns) rig.Host.EndColumn(column.Key, "Failed");
                Says(rig, pack, "a.is_valid, b.is_valid", "false false");
                Says(rig, pack, "a:set_look('red')", "false it's gone");
                In(rig, pack, scope, "a:remove()");
                Check.Equal(1, Count(rig, "[case] a light column ended by itself: the game didn't do it"), "one line; " + rig.LastErrors());
                Check.Equal(0, rig.S.Columns.Count, "kept");
                return "";
            });

            Add(list, "LC8", () =>
            {
                var (rig, pack, scope) = Road();
                Ids(rig, 3);
                void Cmd(uint player, string code)
                {
                    rig.Host.Time += 10;
                    rig.S.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, What = "eval", RemoteFrom = player, Fn = pack.Script.LoadString(code, null, "eval"),
                    });
                    rig.Idle();
                }
                Cmd(1, "thing = assert(world.spawn('flag', position.new(0, 0, 0))) t = up(7)");
                Cmd(1, "print('ninth', select(2, " + Column + "))");
                Check.That(rig.Host.Logged("] ninth too many at once"), "a column after eight: " + rig.LastErrors());
                Cmd(1, "print('thing', select(2, world.spawn('flag', position.new(0, 0, 0))))");
                Check.That(rig.Host.Logged("] thing too many at once"), "a thing after eight: " + rig.LastErrors());
                Cmd(1, "t[1]:remove() print('again', " + Column + " ~= nil)");
                Check.That(rig.Host.Logged("] again true"), "room again: " + rig.LastErrors());
                Cmd(2, "up(8, 1)");
                In(rig, pack, scope, "up(2, 2)");
                Check.Equal(17, rig.Host.AliveColumns.Count, "the other player's and the pack's own");
                return "";
            });

            Add(list, "LC9", () =>
            {
                var (rig, pack, scope) = Road();
                Ids(rig, 2);
                rig.Run(3);
                In(rig, pack, scope, "h = world.light_column(position.new(0, 0, 0), { look = 'hidden' }) " +
                    "g = world.light_column(position.new(1, 0, 0)) a, b = players.all()[1], players.all()[2]");
                var made = rig.Host.AliveColumns;
                Says(rig, pack, "h:ding(b)", "true");
                Says(rig, pack, "g:ding(a)", "true");
                Check.Equal(made[0].Key + ">1 " + made[1].Key + ">0",
                    string.Join(" ", rig.Host.Dings.Select(d => d.Key + ">" + d.Player)), "sent; " + rig.LastErrors());
                Check.Equal("Hidden 0 Green 0", made[0].Look + " " + made[0].Own.Count + " " + made[1].Look + " " + made[1].Own.Count,
                    "looks unchanged");
                return "";
            });

            Add(list, "LC10", () =>
            {
                var (rig, pack, scope) = Road();
                Ids(rig, 2);
                rig.Run(3);
                In(rig, pack, scope, "c = world.light_column(position.new(0, 0, 0)) a, b = players.all()[1], players.all()[2]");
                rig.Host.RefuseDings = true;
                Says(rig, pack, "c:ding(a)", "false not available right now");
                rig.Host.RefuseDings = false;
                // One that wasn't sent doesn't count; each player and each column has its own 0.2 s.
                Says(rig, pack, "c:ding(a)", "true");
                Says(rig, pack, "c:ding(a)", "false too soon");
                Says(rig, pack, "c:ding(b)", "true");
                rig.Host.Time += 0.25;
                Says(rig, pack, "c:ding(a)", "true");
                Check.Equal(3, rig.Host.Dings.Count, "sent");
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "c:ding(b)", "false player left");
                In(rig, pack, scope, "c:remove()");
                Says(rig, pack, "c:ding(a)", "false it's gone");
                In(rig, pack, scope, "d = world.light_column(position.new(0, 0, 0))");
                rig.Host.EndColumn(rig.Host.AliveColumns.Single().Key, "Failed");
                Says(rig, pack, "d:ding(a)", "false it's gone");
                return "";
            });

            Add(list, "LC11", () =>
            {
                var (rig, pack, scope) = Road();
                Ids(rig, 1);
                rig.Run(3);
                In(rig, pack, scope, "c = world.light_column(position.new(0, 0, 0)) a = players.all()[1]");
                Errors(rig, pack, "c:ding()", "light_column.ding");
                Errors(rig, pack, "c:ding(nil)", "light_column.ding");
                Errors(rig, pack, "c:ding(5)", "light_column.ding");
                Errors(rig, pack, "c:ding(a, a)", "light_column.ding takes 1 argument");
                Errors(rig, pack, "c.ding(a)", "light_column:ding(player)");
                Check.Equal(0, rig.Host.Dings.Count, "none sent");
                return "";
            });
        }
    }
}
