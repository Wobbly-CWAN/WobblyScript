using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What scripts do to players: TA1 state fields, TA2 teleport, TA3 tint, TA4 banner replace, TA7 free_spots,
    // TN1 one waiting command per joined player, TB3 banner targets forgotten,
    // TA5 settings, TA6 bundled packs, TA8 what does and doesn't count as a script's time,
    // TA9 a cut-off after few instructions is a stall.
    internal static partial class GateCases
    {
        // Ids from 0, as in the first world after the game starts.
        private static void Ids(Rig rig, int players)
        {
            rig.Host.PlayerList.Clear();
            rig.Host.AddPlayer(0, "Zed", true, primary: true);
            for (uint i = 1; i < players; i++) rig.Host.AddPlayer(i, "P" + i, false, primary: true);
        }

        private static Scope Open(PackRuntime pack, string name) => pack.NewScope("addon:" + name);

        // Runs code in a scope that stays.
        private static void In(Rig rig, PackRuntime pack, Scope scope, string code)
        {
            int before = rig.Host.LogCount("eval");
            rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, Fn = pack.Script.LoadString(code, null, "eval"), What = "eval" });
            rig.Idle();
            Check.Equal(before, rig.Host.LogCount("eval"), "failed: " + code + " | " + rig.LastErrors());
        }

        private static void Says(Rig rig, PackRuntime pack, string expression, string expected)
        {
            var scope = Open(pack, "says" + rig.Frames);
            int at = rig.Host.Logs.Count;
            In(rig, pack, scope, (pack.Old ? "log.info" : "print") + "('says', " + expression + ")");
            var line = rig.Host.Logs.Skip(at).FirstOrDefault(l => l.Contains("] says ")) ?? "";
            Check.Equal(expected, line.Substring(line.IndexOf("] says ", StringComparison.Ordinal) + 7), expression);
            pack.EndScope(scope, "said", false);
        }

        private static void Errors(Rig rig, PackRuntime pack, string code, string part)
        {
            Says(rig, pack, "(function() local ok, e = pcall(function() " + code + " end) return ok == false and string.find(tostring(e), \"" +
                part + "\", 1, true) ~= nil end)()", "true");
        }

        private static string Colour(Rgb c) => c.R + "," + c.G + "," + c.B;

        private static string Last(Rig rig, uint id)
        {
            var paints = rig.Host.Paints.Where(p => p.Id == id).ToList();
            return paints.Count == 0 ? "none" : Colour(paints[paints.Count - 1].Colour) + (paints[paints.Count - 1].Smooth ? " smooth" : "");
        }

        private static void Actions(List<GateCase> list)
        {
            Add(list, "TA1", () =>
            {
                var rig = new Rig();
                Ids(rig, 2);
                var pack = rig.Load12("case", "");
                var scope = Open(pack, "a");
                In(rig, pack, scope, "z = players.find('0') q = players.find('1')");
                var fields = new[] { ("is_dead", PlayerState.Dead), ("is_knocked_out", PlayerState.KnockedOut),
                    ("is_seated", PlayerState.Seated), ("is_in_water", PlayerState.InWater) };
                foreach (var (field, what) in fields)
                {
                    rig.Host.States.Clear();
                    Says(rig, pack, "z." + field, "nil");
                    rig.Host.States[(0, what)] = true;
                    rig.Host.States[(1, what)] = false;
                    Says(rig, pack, "z." + field + ", q." + field, "true false");
                    Errors(rig, pack, "z." + field + " = false", "");
                }
                foreach (var (_, what) in fields) rig.Host.States[(1, what)] = true;
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "q.is_dead, q.is_knocked_out, q.is_seated, q.is_in_water", "nil nil nil nil");

                rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, What = "reading",
                    Fn = pack.Script.LoadString("while true do local x = z.is_dead end", null, "eval") });
                rig.Idle();
                rig.Expect("reading aborted");
                rig.NextCallWorks(pack);
                return "4 fields";
            });

            Add(list, "TA2", () =>
            {
                var rig = new Rig();
                Ids(rig, 66);
                var asked = new List<bool>();
                rig.Module("t.act").Function("check", c => asked.Add(c.Require("t.act.go")));
                rig.Host.Permissions.Add("1 t.act.go");
                string main =
                    "commands.register{ id='tp', who='everyone', run=function(p) p:teleport(position.new(1, 2, 3), { done=function() " +
                    "use('t.act').check() error('x') end }) end }\n" +
                    "modes.register{ id='m', on_start=function() players.find('0'):teleport(position.new(1, 2, 3), { done=function() print('mode done') end }) end }";
                var pack = rig.Load12("case", main, Uses(("t.act", 1)) + Permits("players.control"));
                var scope = Open(pack, "a");
                In(rig, pack, scope, "z = players.find('0') function told(q, ok, why) print('done', q.name, q == z, ok, why) " +
                    "task.delay(60, function() end) end");

                // what is refused, and nothing is asked of the game
                foreach (var bad in new[] { "0/0, 0, 0", "0, 0/0, 0", "0, 0, 0/0", "math.huge, 0, 0", "0, -math.huge, 0",
                    "1990.5, 0, 0", "0, -1991, 0", "0, 0, 1991", "0, 0, 0, 0/0", "0, 0, 0, math.huge" })
                    Says(rig, pack, "z:teleport(position.new(" + bad + "))", "false position out of range");
                const string there = "z:teleport(position.new(1, 2, 3), ";
                Errors(rig, pack, there + "{ speed = 1 })", "unknown option speed");
                Errors(rig, pack, there + "{ 5 })", "unknown option");
                Errors(rig, pack, there + "{ done = 1 })", "done must be a function");
                Errors(rig, pack, there + "{ yaw = 1 })", "yaw is part of the position");
                Errors(rig, pack, there + "4)", "table expected");
                Errors(rig, pack, "z:teleport(1, 2)", "a position like");
                Check.Equal(0, rig.Host.Teleports.Count, "asked for a refused one");

                // once, later, in the caller's scope; id 0; the answer after the call returned
                In(rig, pack, scope, "print('asked', z:teleport(position.new(1990, -1990, 3.5, 90), { done = told }))");
                Logged(rig, "asked true");
                var move = rig.Host.Teleports[0];
                Check.Equal("0 1990 -1990 3.5 90", move.Id + " " + move.X + " " + move.Y + " " + move.Z + " " + move.Yaw, "what was asked");
                Check.That(!rig.Host.Logged("] done "), "too early");
                rig.Host.Moves[0](null);
                Check.That(!rig.Host.Logged("] done "), "called from inside the game's answer");
                rig.Idle();
                Logged(rig, "done Zed true true nil");
                Check.Equal(1, scope.Timers.Count, "not in the caller's scope");
                rig.Host.Moves[0](null);
                rig.Idle();
                Check.Equal(1, rig.Host.LogCount("] done "), "twice");

                // an answer before Teleport returns is queued too
                rig.Host.TeleportsNow = true;
                In(rig, pack, scope, "z:teleport(position.new(1, 2, 3), { done = function(q, ok) print('sync', ok) end }) print('returned')");
                var logs = rig.Host.Logs;
                Check.That(logs.FindIndex(l => l.EndsWith("returned")) < logs.FindIndex(l => l.EndsWith("sync true")),
                    "called directly: " + Lines(rig));
                Check.That(rig.Host.Teleports.Last().Yaw == null, "a yaw from nowhere");

                // every status has Lua's words ("Busy" is tried again: MQ cases)
                foreach (var (status, why) in new[] { ("NotAuthority", "not the host"), ("NoCharacter", "no character"), ("Dead", "dead"),
                    ("InCutscene", "in a cutscene"), ("StillSeated", "still seated"), ("TargetLeft", "player left"),
                    ("NotInWorld", "not in a world"), ("NotArrived", "not arrived"), ("Unavailable", "not available right now"), ("Failed", "the game didn't do it"),
                    ("RespawnNotAllowed", "the game didn't do it"), ("SomethingNew", "the game didn't do it") })
                {
                    rig.Host.TeleportStatus = status;
                    In(rig, pack, scope, "z:teleport(position.new(1, 2, 3), { done = function(q, ok, why) print('" + status + "', ok, why) end })");
                    Logged(rig, status + " false " + why);
                }
                rig.Host.TeleportStatus = null;
                rig.Host.TeleportsNow = false;
                rig.Host.Moves.Clear();

                // not told after a mode switch
                rig.S.RequestMode("case:m");
                rig.Run(3);
                rig.S.RequestMode("none");
                rig.Run(3);
                Check.Equal(1, rig.Host.Moves.Count, "the mode's move");
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();
                rig.Idle();
                Check.That(!rig.Host.Logged("mode done"), "called after its scope ended");

                // what is known at once is the answer, and done isn't called; a player who leaves on the way
                In(rig, pack, scope, "all = players.all() gone = players.find('17') away = players.find('16')");
                rig.Host.RemovePlayer(17);
                int before = rig.Host.Teleports.Count, told = rig.Host.LogCount("] done ");
                Says(rig, pack, "gone:teleport(position.new(1, 2, 3), { done = told })", "false player left");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "all[4]:teleport(position.new(1, 2, 3), { done = told })", "false not the host");
                rig.Host.IsAuthority = true;
                Check.Equal(before + " " + told, rig.Host.Teleports.Count + " " + rig.Host.LogCount("] done "), "asked, or told twice");
                In(rig, pack, scope, "print('leaving', away:teleport(position.new(1, 2, 3), { done = told }))");
                Logged(rig, "leaving true");
                rig.Host.RemovePlayer(16);
                rig.Host.Moves.Last()("TargetLeft");
                rig.Idle();
                Logged(rig, "done P16 false false player left");
                rig.Host.TeleportThrows = true;
                Says(rig, pack, "all[3]:teleport(position.new(1, 2, 3))", "false not available right now");
                rig.Host.TeleportThrows = false;
                Says(rig, pack, "all[3]:teleport(position.new(1, 2, 3))", "true");

                // refused at once over and over: the queue has a limit, whatever done asks for
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();
                rig.Idle();
                rig.Host.TeleportsNow = true;
                rig.Host.TeleportStatus = "Dead";
                rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, What = "eval", Fn = pack.Script.LoadString("local n, no = 0 " +
                    "for i = 1, 1000 do local ok, why = z:teleport(position.new(1, 2, 3), { done = function() end }) if ok then n = n + 1 else no = why end end " +
                    "print('flood', n < 300, no)", null, "eval") });
                int queued = 0;
                for (int i = 0; i < 200 && !rig.Host.Logged("] flood"); i++) { rig.Frame(); queued = Math.Max(queued, pack.Queue.Count); }
                Logged(rig, "flood true still busy, try again in a moment");
                Check.That(queued <= Limits.MaxQueue, "queued: " + queued);
                rig.Idle();
                rig.Host.TeleportStatus = null;
                rig.Host.TeleportsNow = false;

                // done keeps who it acts for, and a joined player's command: its errors don't count against the pack
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();
                foreach (uint who in new uint[] { 1, 2 })
                    for (int i = 0; i < 3; i++)
                    {
                        Check.Equal("sent to case", Cmd(rig, who, "tp", remote: true), "tp");
                        rig.Host.Moves.Last()(null);
                        rig.Idle();
                    }
                Check.Equal(PackState.Running, pack.Info.State, "a joined player's done counted: " + rig.LastErrors());
                Check.Equal("True True True False False False", string.Join(" ", asked), "it acts for who typed the command");
                int moves = rig.Host.Teleports.Count;

                // Goes in 3c: an old pack's one move per player, 64 per pack, and a flood of refused ones (1.2 queues: MQ1 to MQ14).
                {
                    rig = new Rig();
                    Ids(rig, 66);
                    var older = rig.Load("case", "modes.register{ id='m', on_start=function() players.find('0'):teleport(1, 2, 3, " +
                        "{ done=function() log.info('mode done') end }) end }");
                    var oldScope = Open(older, "a");
                    In(rig, older, oldScope, "z = players.find('0')");
                // one per player, 64 per pack, with or without done
                In(rig, older, oldScope, "all = players.all() n = 0 for i = 1, 64 do if all[i]:teleport(1, 2, 3) then n = n + 1 end end " +
                    "log.info('moved', n)");
                Logged(rig, "moved 64");
                Says(rig, older, "all[65]:teleport(1, 2, 3)", "false busy");
                Says(rig, older, "all[1]:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[0](null);
                Says(rig, older, "all[65]:teleport(1, 2, 3)", "true");
                Says(rig, older, "all[2]:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[1]("Dead");
                Says(rig, older, "all[2]:teleport(1, 2, 3)", "true");
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();

                // not after a mode switch, and the slot is free once the answer came
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Says(rig, older, "z:teleport(1, 2, 3)", "false busy");
                rig.S.RequestMode("none");
                rig.Run(3);
                Says(rig, older, "z:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[0](null);
                rig.Idle();
                Check.That(!rig.Host.Logged("mode done"), "called after its scope ended");
                Says(rig, older, "z:teleport(1, 2, 3)", "true");

                // refused at once over and over: the queue has a limit, whatever done asks for
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();
                rig.Idle();
                rig.Host.TeleportsNow = true;
                rig.Host.TeleportStatus = "Dead";
                rig.S.Enqueue(new WorkItem { Pack = older, Scope = oldScope, What = "eval", Fn = older.Script.LoadString("local n, no = 0 " +
                    "for i = 1, 1000 do local ok, why = z:teleport(1, 2, 3, { done = function() end }) if ok then n = n + 1 else no = why end end " +
                    "log.info('flood', n < 300, no, z:teleport(1, 2, 3))", null, "eval") });
                int most = 0;
                for (int i = 0; i < 200 && !rig.Host.Logged("] flood "); i++) { rig.Frame(); most = Math.Max(most, older.Queue.Count); }
                Logged(rig, "flood true busy true");
                Check.That(most <= Limits.MaxQueue, "queued: " + most);
                rig.Idle();
                rig.Host.TeleportStatus = null;
                rig.Host.TeleportsNow = false;

                }
                return moves + " moves";
            });

            Add(list, "TA3", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                rig.Host.NewBody(0);
                rig.Host.NewBody(1);
                var pack = rig.Load12("case", "modes.register{ id='m', on_start=function() players.find('0'):tint(color.rgb(0, 1, 0)) end }");
                var a = Open(pack, "a");
                In(rig, pack, a, "z = players.find('0') q = players.find('1') r = players.find('2')");

                // newest scope wins, the older one comes back, then the default
                Says(rig, pack, "z:tint(nil)", "true");
                Check.Equal(0, rig.Host.Paints.Count, "painted for nothing");
                In(rig, pack, a, "print('red', z:tint(color.rgb(1, 0, 0)))");
                Logged(rig, "red true");
                Check.Equal("1,0,0", Last(rig, 0), "red, at once");
                Check.Equal(1, rig.Host.Paints.Count, "one send");
                var b = Open(pack, "b");
                rig.Run(20);
                In(rig, pack, b, "z:tint(color.rgb(0, 1, 0))");
                Check.Equal("0,1,0", Last(rig, 0), "green over red");
                rig.Run(20);
                pack.EndScope(b, "test", false);
                Check.Equal("1,0,0", Last(rig, 0), "red is back when green's scope ends");
                pack.EndScope(a, "test", false);
                Check.Equal("1,1,1 smooth", Last(rig, 0), "the default when none is left");
                rig.Run(20);

                a = Open(pack, "a");
                b = Open(pack, "b");
                In(rig, pack, a, "z:tint(color.rgb(1, 0, 0))");
                rig.Run(20);
                In(rig, pack, b, "z:tint(color.rgb(0, 1, 0))");
                rig.Run(20);
                In(rig, pack, a, "z:tint(color.rgb(0, 0, 1))");
                Check.Equal("0,0,1", Last(rig, 0), "asking again is the newest");
                rig.Run(20);
                In(rig, pack, a, "z:tint(nil)");
                Check.Equal("0,1,0", Last(rig, 0), "nil gives the older colour back");
                rig.Run(20);
                In(rig, pack, b, "z:tint(nil)");
                Check.Equal("1,1,1 smooth", Last(rig, 0), "nil gives the default back");
                rig.Run(20);

                // Goes in 3c: an old pack's numbers are clamped (1.2's color.rgb refuses them, asserted below).
                var clamp = rig.Load("clamp", "");
                var cs = Open(clamp, "a");
                In(rig, clamp, cs, "w = players.find('0') w:tint(2, -1, 0.5)");
                Check.Equal("1,0,0.5", Last(rig, 0), "clamped");
                rig.Run(20);
                In(rig, clamp, cs, "w:tint(math.huge, -math.huge, 1)");
                Check.Equal("1,0,1", Last(rig, 0), "infinity clamped");
                rig.Run(20);
                clamp.EndScope(cs, "test", false);
                rig.Run(20);
                In(rig, pack, a, "z:tint(color.rgb(1, 0, 1))");
                Check.Equal("1,0,1", Last(rig, 0), "1.2 again");
                Errors(rig, pack, "color.rgb(2, 0, 0)", "color.rgb takes 0 to 1, got 2");
                Errors(rig, pack, "z:tint(color.rgb(0/0, 0, 0))", "color.rgb takes 0 to 1");
                Errors(rig, pack, "z:tint(color.rgb(1, 0, 0/0))", "color.rgb takes 0 to 1");
                Errors(rig, pack, "z:tint(color.rgb(1, 0))", "number expected");
                Errors(rig, pack, "z:tint(nil, 1, 0)", "player.tint takes 1 argument, got 3");
                Errors(rig, pack, "z:tint(nil, nil, 0)", "player.tint takes 1 argument, got 3");

                // a new body and the game's own colour are painted over
                rig.Run(20);
                int sent = rig.Host.Paints.Count;
                rig.Run(100);
                Check.Equal(sent, rig.Host.Paints.Count, "sent with nothing changed");
                rig.Host.NewBody(0);
                rig.Run(63);
                Check.Equal(sent + 1, rig.Host.Paints.Count, "a new body");
                Check.Equal("1,0,1", Last(rig, 0), "a new body");
                var body = rig.Host.Bodies[0];
                body.Now = new Rgb(1, 0.02f, 1);
                rig.Host.Bodies[0] = body;
                rig.Run(63);
                Check.Equal(sent + 2, rig.Host.Paints.Count, "the game's colour");
                // a new body is sent the colour even when it already shows it: the others haven't been told
                rig.Host.NewBody(0);
                body = rig.Host.Bodies[0];
                body.Now = new Rgb(1, 0, 1);
                rig.Host.Bodies[0] = body;
                rig.Run(63);
                Check.Equal(sent + 3, rig.Host.Paints.Count, "a new body in the same colour");

                // no body yet: kept, and painted when it comes
                In(rig, pack, a, "print('nobody', r:tint(color.rgb(0, 1, 1)))");
                Logged(rig, "nobody true");
                rig.Run(40);
                Check.Equal("none", Last(rig, 2), "painted without a body");
                rig.Host.NewBody(2);
                rig.Run(63);
                Check.Equal("0,1,1", Last(rig, 2), "painted when the body came");

                // at most four sends a second, and the latest colour wins
                rig.Run(20);
                sent = rig.Host.Paints.Count;
                double from = rig.Host.Time;
                In(rig, pack, a, "n = 0 spin = task.every(0, function() for i = 1, 2 do n = n + 1 if n <= 100 then " +
                    "q:tint(color.rgb(n / 100, 0, 0)) end end end)");
                rig.Run(63);
                In(rig, pack, a, "spin:cancel() print('changes', n >= 100)");
                Logged(rig, "changes true");
                rig.Run(40);
                Check.That(rig.Host.Paints.Skip(sent).Count(p => p.At - from <= 1.0) <= 5, "too many: " + (rig.Host.Paints.Count - sent));
                Check.Equal("1,0,0", Last(rig, 1), "the latest colour");
                sent = rig.Host.Paints.Count;
                In(rig, pack, a, "for i = 1, 50 do q:tint(color.rgb(0, 1, 0)) q:tint(nil) end");
                Check.Equal(sent + 1, rig.Host.Paints.Count, "nil and back in one frame");
                rig.Run(20);
                Check.Equal("1,1,1 smooth", Last(rig, 1), "ends on nil");
                // the gap holds right after the default went too
                rig.Run(20);
                In(rig, pack, a, "q:tint(color.rgb(0, 1, 0))");
                rig.Run(20);
                In(rig, pack, a, "q:tint(nil)");
                Check.Equal("1,1,1 smooth", Last(rig, 1), "the default, at once");
                In(rig, pack, a, "q:tint(color.rgb(0, 1, 0))");
                Check.Equal("1,1,1 smooth", Last(rig, 1), "sent right after the default");
                rig.Run(20);
                Check.Equal("0,1,0", Last(rig, 1), "and then");
                In(rig, pack, a, "q:tint(nil)");
                rig.Run(20);

                // a deferred default still goes when the scope ends first
                rig.Run(20);
                In(rig, pack, a, "q:tint(color.rgb(0, 1, 0)) q:tint(nil)");
                Check.Equal("0,1,0", Last(rig, 1), "the default waits for the gap");
                pack.EndScope(a, "test", false);
                Check.Equal("1,1,1 smooth", Last(rig, 1), "left coloured");

                // one undo per scope, however often
                a = Open(pack, "a");
                In(rig, pack, a, "for i = 1, 1000 do z:tint(color.rgb(1, 0, 0)) q:tint(color.rgb(0, 0, 1)) end");
                Check.Equal(1, a.Ends.Count, "undo actions");
                rig.Run(20);

                // a send that failed half-way is set right, for colours and for the default, but not tried for ever
                var h = Open(pack, "half");
                Rgb Now(uint id) => rig.Host.Bodies[id].Now;
                rig.Run(20);
                rig.Host.SetBodyFails = 1;
                In(rig, pack, h, "print('half', q:tint(color.rgb(1, 1, 0)))");
                Logged(rig, "half false not available right now");
                Check.Equal("1,1,0", Colour(Now(1)), "the fake's half paint");
                rig.Run(20);
                Check.Equal("0,0,1", Colour(Now(1)), "the older colour after a failed one");
                pack.EndScope(a, "test", false);
                rig.Run(20);
                In(rig, pack, h, "z:tint(color.rgb(1, 0, 0)) q:tint(color.rgb(1, 0, 0))");
                rig.Run(20);
                rig.Host.SetBodyFails = 4;
                rig.Host.Bodies[1] = new BodyColour { BodyId = 900, Now = Now(1), Default = new Rgb(1, 1, 1) };
                pack.EndScope(h, "test", false);
                rig.Run(80);
                Check.Equal("1,1,1 1,1,1", Colour(Now(0)) + " " + Colour(Now(1)), "left coloured after a failed undo");
                h = Open(pack, "half2");
                In(rig, pack, h, "q:tint(color.rgb(1, 0, 0))");
                rig.Run(20);
                rig.Host.NewBody(1);
                rig.Host.SetBodyFails = Limits.TintTries - 1;       // a success in between starts the count again
                rig.Run(120);
                Check.Equal("0 1,0,0", rig.Host.SetBodyFails + " " + Colour(Now(1)), "a repaint after failures");
                rig.Host.SetBodyFails = 1000;
                pack.EndScope(h, "test", false);
                rig.Run(400);
                Check.Equal(1000 - Limits.TintTries, rig.Host.SetBodyFails, "tries");
                rig.Host.SetBodyFails = 0;
                rig.Host.NewBody(1);
                a = Open(pack, "a");
                In(rig, pack, a, "z:tint(color.rgb(1, 0, 0)) q:tint(color.rgb(0, 0, 1))");
                rig.Run(20);

                // a mode switch
                rig.S.RequestMode("case:m");
                rig.Run(20);
                Check.Equal("0,1,0", Last(rig, 0), "the mode's colour");
                rig.S.RequestMode("none");
                rig.Run(3);
                Check.Equal("1,0,0", Last(rig, 0), "not undone at the mode switch");

                // not the host
                rig.Run(20);
                sent = rig.Host.Paints.Count;
                rig.Host.IsAuthority = false;
                Says(rig, pack, "z:tint(color.rgb(0, 0, 0))", "false not the host");
                rig.Host.NewBody(0);
                rig.Run(70);
                pack.EndScope(a, "test", false);
                rig.Run(20);
                Check.Equal(sent, rig.Host.Paints.Count, "sent without authority");
                rig.Host.IsAuthority = true;

                // an ended scope, and a player who left
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "print('after', z:tint(color.rgb(1, 0, 0)))");
                Logged(rig, "after false the mode or script has ended");
                Check.Equal(sent, rig.Host.Paints.Count, "painted from an ended scope");
                a = Open(pack, "a");
                In(rig, pack, a, "r:tint(color.rgb(1, 0, 0))");
                rig.Run(40);
                rig.Host.RemovePlayer(2);
                rig.Run(40);
                sent = rig.Host.Paints.Count;
                Says(rig, pack, "r:tint(color.rgb(1, 1, 0))", "false player left");
                pack.EndScope(a, "test", false);
                Check.Equal(sent, rig.Host.Paints.Count, "painted a player who left");

                // the pack faults
                a = Open(pack, "a");
                In(rig, pack, a, "z:tint(color.rgb(1, 0, 0))");
                Check.Equal("1,0,0", Last(rig, 0), "before the fault");
                pack.Fault("test");
                Check.Equal("1,1,1 smooth", Last(rig, 0), "not undone at a fault");

                // the game can't: said so, logged once; and everything goes back when the world ends
                var other = rig.Load12("other", "");
                var o = Open(other, "o");
                In(rig, other, o, "z = players.find('0')");
                rig.Run(20);
                rig.Host.BodyThrows = true;
                Says(rig, other, "z:tint(color.rgb(1, 0, 0))", "false not available right now");
                Says(rig, other, "z:tint(color.rgb(1, 0, 0))", "false not available right now");
                Check.Equal(1, rig.Host.LogCount("colouring a player failed"), "log lines");
                rig.Host.BodyThrows = false;
                In(rig, other, o, "z:tint(color.rgb(0, 1, 0))");
                rig.S.StopAll("world unloading", true);
                Check.Equal("1,1,1 smooth", Last(rig, 0), "not undone when the world ends");
                return rig.Host.Paints.Count + " sends";
            });

            Add(list, "TA10", () =>
            {
                var rig = new Rig();
                void Wait(double seconds) => rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));
                Ids(rig, 3);
                rig.Host.NewBody(0);
                rig.Host.NewBody(1);
                rig.Host.Dress(0);
                rig.Host.Dress(1);
                var pack = rig.Load12("case", "");
                var a = Open(pack, "a");
                var b = Open(pack, "b");
                In(rig, pack, a, "z = players.find('0') q = players.find('1') r = players.find('2')");
                TestHost.TestOutfit Of(uint id) => rig.Host.Outfits[id];
                int Off(uint id) => rig.Host.TakeOffs.Count(t => t.Id == id);
                int Back(uint id) => rig.Host.GiveBacks.Count(t => t.Id == id);

                In(rig, pack, a, "print('free', z:show_outfit())");
                Logged(rig, "free true");
                Check.Equal("0 0", rig.Host.TakeOffs.Count + " " + rig.Host.GiveBacks.Count, "a host call without a hold");

                int ends = a.Ends.Count;
                In(rig, pack, a, "print('off', z:hide_outfit())");
                Logged(rig, "off true");
                Check.That(!Of(0).Worn, "still dressed");
                Check.Equal(1, Off(0), "one take-off, at once");
                In(rig, pack, a, "for i = 1, 1000 do z:hide_outfit() end");
                Check.Equal(1, Off(0), "asked 1,000 times");
                Check.Equal(ends + 1, a.Ends.Count, "undo actions");

                // the wardrobe, then a new body
                Wait(1.1);
                Of(0).Worn = true;
                Wait(1.1);
                Check.That(!Of(0).Worn, "dressed again at a wardrobe");
                Check.Equal(2, Off(0), "take-offs after the wardrobe");
                rig.Host.NewBody(0);
                Check.That(Of(0).Worn, "the fake's new body is bare");
                Wait(1.1);
                Check.That(!Of(0).Worn, "a new body kept its outfit");

                // dressed before every frame: spaced
                Wait(1.1);
                int was = Off(0);
                double from = rig.Host.Time;
                while (rig.Host.Time < from + 3)
                {
                    Of(0).Worn = true;
                    rig.Frame();
                }
                Check.That(Off(0) - was <= 7 && Off(0) > was, "take-offs in 3 s: " + (Off(0) - was));

                // a parachute stays on until it is gone
                Wait(1.1);
                Of(0).Worn = true;
                Of(0).Parachute = true;
                was = Off(0);
                Wait(2);
                Check.Equal(was, Off(0), "took a parachute off");
                Of(0).Parachute = false;
                Wait(1.1);
                Check.That(!Of(0).Worn, "kept on after landing");

                // two scopes
                In(rig, pack, b, "z:hide_outfit()");
                Wait(1.1);
                In(rig, pack, a, "z:show_outfit()");
                Wait(1.1);
                Check.That(!Of(0).Worn && Back(0) == 0, "given back while held: " + Back(0));
                pack.EndScope(b, "test", false);
                Check.That(Of(0).Worn, "not given back at the last scope's end");
                Check.Equal(1, Back(0), "give-backs");

                // never undressed: nothing to give back
                Of(1).Worn = false;
                Wait(1.1);
                In(rig, pack, a, "q:hide_outfit()");
                Wait(1.1);
                In(rig, pack, a, "q:show_outfit()");
                Wait(1.1);
                Check.Equal(0, Back(1), "gave back what was never taken");

                // the scope ends
                In(rig, pack, a, "z:hide_outfit()");
                Check.That(!Of(0).Worn, "not held again");
                pack.EndScope(a, "test", false);
                Check.That(Of(0).Worn && Back(0) == 2, "not given back in the call that ended the scope: " + Back(0));

                // no body yet
                a = Open(pack, "a");
                Wait(1.1);
                In(rig, pack, a, "print('nobody', r:hide_outfit())");
                Logged(rig, "nobody true");
                Wait(1.1);
                Check.Equal(0, Off(2), "sent without a body");
                rig.Host.Dress(2);
                rig.Host.NewBody(2);
                Wait(1.1);
                Check.That(!Of(2).Worn && Off(2) == 1, "not taken off when the body came");

                // a player leaves while held
                rig.Host.RemovePlayer(2);
                int calls = rig.Host.TakeOffs.Count + rig.Host.GiveBacks.Count;
                Wait(2);
                pack.EndScope(a, "test", false);
                Check.Equal(calls, rig.Host.TakeOffs.Count + rig.Host.GiveBacks.Count, "host calls for who left");
                rig.Host.AddPlayer(2, "P2", false, primary: true);
                a = Open(pack, "a");
                In(rig, pack, a, "r = players.find('2') print('again', r:hide_outfit())");
                Logged(rig, "again true");

                // a take-off that fails half-way is undone
                Wait(1.1);
                pack.EndScope(a, "test", false);
                a = Open(pack, "a");
                Of(1).Worn = Of(1).Saved = true;
                Wait(1.1);
                rig.Host.TakeOffFails = 1;
                int backs = Back(1);
                In(rig, pack, a, "print('half', q:hide_outfit())");
                Logged(rig, "half false not available right now");
                Check.That(!Of(1).Worn, "the fake's half take-off");
                Wait(3);
                Check.That(Of(1).Worn && Back(1) == backs + 1, "left bare after a failed take-off");

                // the game can't: said so, logged once
                var other = rig.Load12("other", "");
                var o = Open(other, "o");
                In(rig, other, o, "z = players.find('0')");
                Wait(1.1);
                int logged = rig.Host.LogCount("taking off or giving back an outfit failed");
                int gave = rig.Host.GiveBacks.Count;
                rig.Host.OutfitThrows = true;
                Says(rig, other, "z:hide_outfit()", "false not available right now");
                Says(rig, other, "z:hide_outfit()", "false not available right now");
                Wait(3);
                Check.That(rig.Host.LogCount("taking off or giving back an outfit failed") <= logged + 1, "log lines");
                Check.That(rig.Host.Logged("taking off or giving back an outfit failed"), "not logged");
                Check.Equal(PackState.Running, other.Info.State, "the pack's state");
                Check.Equal(gave, rig.Host.GiveBacks.Count, "gave back what was never taken, on a retry");
                rig.Host.OutfitThrows = false;

                // not the host, an ended scope, a player who left
                calls = rig.Host.TakeOffs.Count + rig.Host.GiveBacks.Count;
                rig.Host.IsAuthority = false;
                Says(rig, pack, "z:hide_outfit()", "false not the host");
                rig.Host.IsAuthority = true;
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "print('after', z:hide_outfit())");
                Logged(rig, "after false the mode or script has ended");
                rig.Host.RemovePlayer(2);
                Says(rig, pack, "r:hide_outfit()", "false player left");
                Check.Equal(calls, rig.Host.TakeOffs.Count + rig.Host.GiveBacks.Count, "host calls after a refusal");

                Errors(rig, pack, "z:hide_outfit(true)", "takes no arguments");
                Errors(rig, pack, "z:show_outfit(1)", "takes no arguments");

                // without the colon
                Errors(rig, pack, "z.hide_outfit()", "call it with ':' like player:hide_outfit()");
                return rig.Host.TakeOffs.Count + " take-offs, " + rig.Host.GiveBacks.Count + " give-backs";
            });

            Add(list, "TA4", () =>
            {
                var rig = new Rig();
                Ids(rig, 2);
                var pack = rig.Load12("case", "");
                var a = Open(pack, "a");
                var b = Open(pack, "b");
                In(rig, pack, a, "q = players.find('1') function say(t, k, to) local o = k and { replace = k } local ok, why if to then ok, why = to:banner(t, o) else ok, why = players.banner(t, o) end " +
                    "assert(ok, why) end");
                In(rig, pack, a, "say('first') say('Ann is it', 'it') say('Bob is it', 'it') say('Ann is it', 'it') say('clock', 'clock')");
                Check.Equal(2, a.QueuedBanners, "one per key");
                In(rig, pack, b, "say = function(t, k) assert(players.banner(t, { replace = k })) end say('Cy is it', 'it')");
                Check.Equal(1, a.QueuedBanners, "the replaced one left its scope");
                Check.Equal(1, b.QueuedBanners, "and counts for the new one");
                Check.Equal(a.QueuedBanners, rig.S.Banners.Count(a), "count a");
                Check.Equal(b.QueuedBanners, rig.S.Banners.Count(b), "count b");
                pack.EndScope(b, "test", false);
                Check.Equal(1, a.QueuedBanners, "a's clock stays");
                In(rig, pack, a, "function say(t, k, to) local o = k and { replace = k } local ok, why if to then ok, why = to:banner(t, o) else ok, why = players.banner(t, o) end assert(ok, why) end " +
                    "say('Dee is it', 'it') say('Ann is it', 'it')");
                rig.Run(600);
                Check.Equal("first,clock,Ann is it", string.Join(",", rig.Host.Banners.Select(x => x.Text)), "sent");

                // a key lets the same text go again; without one it doesn't, also after a keyed send
                rig.Run(300);
                rig.Host.Banners.Clear();
                In(rig, pack, a, "say('same', 'k')");
                rig.Run(260);
                Says(rig, pack, "players.banner('same')", "false that banner was just shown");
                Says(rig, pack, "players.banner('same', { replace = 'k' })", "true");
                Check.Equal(2, rig.Host.Banners.Count, "both sent");

                // per target, and per pack; a full queue still takes a replacement
                rig.Run(600);
                rig.Host.Banners.Clear();
                var other = rig.Load12("other", "");
                var o = Open(other, "o");
                In(rig, pack, a, "say('now') say('all', 'k') say('mine', 'k', q) say('mine2', 'k', q)");
                In(rig, other, o, "assert(players.banner('theirs', { replace = 'k' }))");
                In(rig, pack, a, "say('x1')");
                In(rig, pack, a, "say('all2', 'k')");
                rig.Run(1200);
                Check.Equal("now,all2,theirs,x1", string.Join(",", rig.Host.Banners.Where(x => x.Target == null).Select(x => x.Text)), "everyone");
                Check.Equal("mine,mine2", string.Join(",", rig.Host.Banners.Where(x => x.Target == 1u).Select(x => x.Text)), "player 1");

                // Goes in 3c: an old pack is told when the queue is full (1.2 drops its own oldest instead).
                rig.Run(600);
                var old = rig.Load("old", "");
                In(rig, old, Open(old, "a"), "notify.banner(nil, 'o1') notify.banner(nil, 'o2', { replace = 'k' }) notify.banner(nil, 'o3') notify.banner(nil, 'o4')");
                Says(rig, old, "notify.banner(nil, 'o5')", "false queue full");
                Says(rig, old, "notify.banner(nil, 'o5', { replace = 'new' })", "false queue full");
                Says(rig, old, "notify.banner(nil, 'o6', { replace = 'k' })", "true");
                rig.Run(1200);

                // the options
                Errors(rig, pack, "players.banner('t', 'it')", "table expected");
                Errors(rig, pack, "players.banner('t', { })", "replace must be a string");
                Errors(rig, pack, "players.banner('t', { replace = 1 })", "replace must be a string");
                Errors(rig, pack, "players.banner('t', { replace = '' })", "replace must be a string");
                Errors(rig, pack, "players.banner('t', { replace = string.rep('k', 33) })", "replace must be a string");
                Errors(rig, pack, "players.banner('t', { replace = 'k', also = 1 })", "unknown option also");
                Errors(rig, pack, "players.banner('t', { 'k' })", "unknown option");
                Says(rig, pack, "players.banner('long key', { replace = string.rep('k', 32) })", "true");
                Says(rig, pack, "q:banner('nil options', nil)", "true");
                return "";
            });

            Add(list, "TA7", () =>
            {
                var rig = new Rig();
                Ids(rig, 2);
                for (int i = 0; i < 3; i++) rig.Host.FreeSpots.Add(new Vec3 { X = i + 1, Y = 2.5f, Z = -i });
                var pack = rig.Load12("case", "");
                var a = Open(pack, "a");
                In(rig, pack, a, "z = players.find('0') q = players.find('1') " +
                    "function spots(p, n) local l, why = p:free_spots(n) if not l then return 'nil ' .. why end local t = {} " +
                    "for _, s in ipairs(l) do t[#t + 1] = s.x .. ',' .. s.y .. ',' .. s.z end return #l .. ' ' .. table.concat(t, ' ') end");
                foreach (var bad in new[] { "0", "17", "-1", "1.5", "0/0", "math.huge" })
                    Errors(rig, pack, "z:free_spots(" + bad + ")", "a whole number from 1 to 16");
                Errors(rig, pack, "z:free_spots()", "number expected");
                Check.Equal(0, rig.Host.SpotCalls, "looked for a refused count");
                Says(rig, pack, "spots(z, 2)", "2 1,2.5,0 2,2.5,-1");
                Check.Equal(2, rig.Host.SpotsAsked, "count");
                for (int i = 1; i < Limits.SpotsBurst; i++) Says(rig, pack, "spots(z, 1)", "1 1,2.5,0");
                Says(rig, pack, "spots(z, 16)", "nil too soon");
                Says(rig, pack, "spots(q, 16)", "nil too soon");
                Check.Equal(Limits.SpotsBurst, rig.Host.SpotCalls, "calls");
                rig.Run(70);        // one more second's worth, one search
                Says(rig, pack, "spots(q, 16)", "3 1,2.5,0 2,2.5,-1 3,2.5,-2");
                Says(rig, pack, "spots(q, 16)", "nil too soon");

                // another pack has its own second
                var other = rig.Load12("other", "");
                Says(rig, other, "#players.find('0'):free_spots(1)", "1");

                // refusals look for nothing and don't use the second up
                rig.Run(70);
                rig.Host.States[(0, PlayerState.Seated)] = true;
                Says(rig, pack, "spots(z, 1)", "nil seated");
                rig.Host.States[(0, PlayerState.Seated)] = false;
                rig.Host.States[(0, PlayerState.InWater)] = true;
                Says(rig, pack, "spots(z, 1)", "nil in water");
                rig.Host.States.Clear();
                rig.Host.States[(0, PlayerState.Dead)] = true;
                Says(rig, pack, "spots(z, 1)", "nil dead");
                var zed = rig.Host.PlayerList[0];
                var lost = zed;
                lost.HasPosition = false;
                rig.Host.PlayerList[0] = lost;
                Says(rig, pack, "spots(z, 1)", "nil dead");
                rig.Host.States.Clear();
                Says(rig, pack, "spots(z, 1)", "nil no position");
                rig.Host.PlayerList[0] = zed;
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "spots(q, 1)", "nil player left");
                rig.Host.FreeSpots.Clear();
                Says(rig, pack, "spots(z, 1)", "0 ");
                rig.Run(70);
                rig.Host.SpotsThrow = true;
                Says(rig, pack, "spots(z, 1)", "nil not available right now");
                Says(rig, pack, "spots(z, 1)", "nil too soon");
                return "";
            });

            Add(list, "TA8", () =>
            {
                Rig rig = null;
                // Every look at the clock takes 1 ms: one before each instruction and one in each math.abs, 13 for each turn of
                // the loop. So 5 turns take 65 ms, 12 take 156 and 40 take 520.
                PackRuntime Ticking(string main)
                {
                    rig = new Rig();
                    rig.Clock.Ticks = () => rig.Clock.Now += rig.Clock.TicksPerMs;
                    return rig.Load12("case", main);
                }
                string Work(int calls) => "for i = 1, " + calls + " do math.abs(i) end ";
                string Mode(int calls) => "modes.register{ id = 'm', on_start = function() " + Work(calls) + "print('mode on') end }";
                bool Aborted() => rig.Host.Logged("aborted: deadline");

                Ticking(Work(12) + "print('loaded')");
                Check.That(rig.Host.Logged("loaded") && !Aborted(), "a slow main chunk: " + rig.LastErrors());
                var pack = Ticking(Work(40));
                Check.That(Aborted() && !pack.Live, "a main chunk without an end");
                // Goes in 3c: add-ons are old packs only.
                PackRuntime Old(string main) { Ticking(""); rig = new Rig(); rig.Clock.Ticks = () => rig.Clock.Now += rig.Clock.TicksPerMs; return rig.Load("case", main); }
                Old(Rig.AddOn(Work(5)));
                Check.That(!Aborted(), "an add-on's start gets 100 ms: " + rig.LastErrors());
                Old(Rig.AddOn(Work(12)));
                Check.That(Aborted(), "an add-on's start gets no more than 100 ms");

                Ticking(Mode(12));
                rig.S.RequestMode("case:m");
                rig.Idle();
                Check.That(rig.Host.Logged("mode on") && !Aborted() && rig.S.ActiveMode != null, "a slow on_start: " + rig.LastErrors());
                Ticking(Mode(40));
                rig.S.RequestMode("case:m");
                rig.Idle();
                Check.That(Aborted() && rig.S.ActiveMode == null, "an on_start without an end");

                // the game's own time: the longest call of a resume is left out, as for a module's
                void Slow(string code, bool passes, string what)
                {
                    rig = new Rig();
                    Ids(rig, 3);
                    rig.Host.TeleportsNow = true;
                    rig.Host.SlowMs = 110;
                    rig.Load12("case", "task.delay(0, function() local a, b = players.find('0'), players.find('1') " + code + " math.abs(1) print('through') end)");
                    rig.Run(5);
                    Check.Equal(passes, rig.Host.Logged("through"), what + ": " + rig.LastErrors());
                    Check.Equal(!passes, Aborted(), what + ", aborted");
                }
                Slow("a:teleport(position.new(1, 2, 3))", true, "one slow teleport");
                Slow("a:free_spots(4)", true, "one slow free_spots");
                Slow("a:teleport(position.new(1, 2, 3)) b:teleport(position.new(1, 2, 3))", false, "two slow teleports");
                return "250 ms to start, 100 ms otherwise, the longest game call left out";
            });

            Add(list, "TA9", () =>
            {
                // Each run logs a line first: the log folds repeated errors, so the runs are what gets counted.
                // Light: 300 turns of a loop, then two teleports of 110 ms. The longer one is the game's own time, the other
                // uses up the call's 100 ms: cut after 3,341 instructions, between a stall's lowest and highest count.
                // Heavy: every look at the clock takes 5 microseconds and every instruction looks, so the loop is cut after
                // 20,000 instructions.
                const string Light = "print('cut') local k = 0 for i = 1, 300 do k = k + i end a:teleport(position.new(1, 2, 3)) b:teleport(position.new(1, 2, 3))";
                const string Heavy = "print('cut') local n = 0 for i = 1, 40000 do n = n + i end";
                Rig rig = null;
                // Host time is separate, so the minute is counted in frames.
                PackRuntime Timers(string bodies, bool slowClock = true)
                {
                    rig = new Rig();
                    Ids(rig, 3);
                    rig.Host.TeleportsNow = true;
                    rig.Host.SlowMs = 110;
                    if (slowClock) rig.Clock.Ticks = () => rig.Clock.Now += rig.Clock.TicksPerMs / 200;
                    return rig.Start(Rig.Dir12("case", "local a, b = players.find('0'), players.find('1') " + bodies));
                }
                string Every(string body) => "task.every(0, function() " + body + " end) ";
                int CutOffs() => rig.Host.LogCount("[case] cut");
                void UntilCutOffs(int n)
                {
                    for (int i = 0; i < 2000 && CutOffs() < n; i++) rig.Frame();
                    Check.Equal(n, CutOffs(), "cut-offs: " + rig.LastErrors());
                }
                List<long> Counts() => rig.Host.Logs.Where(l => l.Contains("aborted: "))
                    .Select(l => System.Text.RegularExpressions.Regex.Match(l, @"after ([\d,]+) instructions"))
                    .Where(m => m.Success).Select(m => long.Parse(m.Groups[1].Value.Replace(",", ""))).ToList();

                var pack = Timers(Every(Light));
                UntilCutOffs(9);
                Check.Equal(PackState.Running, pack.Info.State, "after 9 stalls");
                UntilCutOffs(10);
                Check.Equal(PackState.Faulted, pack.Info.State, "after the 10th stall");
                Check.That(pack.Info.Reason.StartsWith("10 stalled calls in 60 s"), pack.Info.Reason);
                Check.That(rig.Host.Logs.Any(l => l.Contains("aborted: deadline") && l.Contains("counted as a stall")), rig.LastErrors());
                Check.That(Counts().Count > 0 && Counts().All(c => c >= 1_000 && c < 10_000), "counts " + string.Join(",", Counts()));

                pack = Timers(Every(Heavy));
                UntilCutOffs(2);
                Check.Equal(PackState.Running, pack.Info.State, "after 2 aborts");
                UntilCutOffs(3);
                Check.Equal(PackState.Faulted, pack.Info.State, "after the 3rd abort");
                Check.That(pack.Info.Reason.StartsWith("3 aborts in 60 s") && pack.Info.Reason.EndsWith("aborted: deadline"), pack.Info.Reason);
                Check.That(Counts().Count > 0 && Counts().All(c => c >= 10_000), "counts " + string.Join(",", Counts()));
                Check.That(!rig.Host.Logged("counted as a stall"), rig.LastErrors());

                // two counters: 2 aborts and 9 stalls
                pack = Timers("local h, l = 0, 0 " + Every("if h >= 2 then return end h = h + 1 " + Heavy)
                    + Every("if l >= 9 then return end l = l + 1 " + Light));
                UntilCutOffs(11);
                rig.Run(20);
                Check.Equal(11, CutOffs(), "cut-offs");
                Check.Equal(PackState.Running, pack.Info.State, "2 aborts and 9 stalls: " + pack.Info.Reason);

                // the window
                pack = Timers("local n = 0 " + Every("if n >= 9 then return end n = n + 1 " + Light)
                    + "local m = 0 task.every(70, function() if m >= 1 then return end m = 1 n = 0 end)");
                UntilCutOffs(9);
                for (double end = rig.Host.Time + 75; rig.Host.Time < end;) rig.Frame();
                for (int i = 0; i < 2000 && CutOffs() < 18; i++) rig.Frame();
                Check.Equal(18, CutOffs(), "cut-offs: " + rig.LastErrors());
                Check.Equal(PackState.Running, pack.Info.State, "9 stalls, 61 s, 9 stalls: " + pack.Info.Reason);

                // other kinds stay aborts
                pack = Timers(Every("local t = {} for i = 1, 100 do t[i] = string.rep('x', 4000000) end"), slowClock: false);
                for (int i = 0; i < 2000 && pack.Info.State != PackState.Faulted; i++) rig.Frame();
                Check.Equal(PackState.Faulted, pack.Info.State, "memory");
                Check.That(pack.Info.Reason.StartsWith("3 aborts in 60 s") && pack.Info.Reason.EndsWith("aborted: memory"), pack.Info.Reason);
                Check.That(Counts().Count > 0 && Counts().All(c => c < 10_000), "memory counts " + string.Join(",", Counts()));
                return "under 10,000 instructions a cut-off is a stall: ten a minute, not three";
            });

            Add(list, "TN1", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                string main = "commands.register{ id='work', who='everyone', run=function(p) for i = 1, 200000 do end print('worked', p.name) end }";
                var pack = rig.Load12("case", main);
                rig.Load12("other", main);
                string Ask(uint who, string name, bool remote)
                {
                    var answer = rig.S.Commands.Run(new[] { name }, who, remote, !remote, out bool error);
                    return (error ? "error: " : "") + answer;
                }
                Check.Equal("sent to case", Ask(1, "case:work", true), "first");
                Check.Equal("error: case is still running your last command", Ask(1, "case:work", true), "queued");
                rig.Frame();
                Check.That(pack.Queue.Count == 1 && !rig.Host.Logged("worked"), "it should be paused");
                Check.Equal("error: case is still running your last command", Ask(1, "case:work", true), "paused");
                Check.Equal("sent to case", Ask(2, "case:work", true), "another player");
                Check.Equal("sent to other", Ask(1, "other:work", true), "another pack");
                Check.Equal("sent to case", Ask(0, "case:work", false), "the host");
                Check.Equal("sent to case", Ask(0, "case:work", false), "the host again");
                rig.Idle();
                Check.Equal(5, rig.Host.LogCount("worked"), "ran");
                Check.Equal("sent to case", Ask(1, "case:work", true), "after it ended");
                rig.Idle();
                // only a command counts, not what an earlier one left behind
                rig.S.Enqueue(new WorkItem { Pack = pack, Scope = pack.CommandScope, What = "eval", RemoteFrom = 1, Fn = pack.Script.LoadString("", null, "eval") });
                Check.Equal("sent to case", Ask(1, "case:work", true), "with a timer of theirs waiting");
                return "";
            });

            Add(list, "TB3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                In(rig, pack, Open(pack, "a"), "assert(players.find('1'):banner('hi'))");
                rig.S.UnloadAll("reload");
                pack = rig.Load12("case", "");
                Says(rig, pack, "players.find('1'):banner('hi')", "true");
                Check.Equal(2, rig.Host.Banners.Count, "a target was remembered");
                return "";
            });

            // Settings: each manifest mistake refused with its text; the host's value, read live; a stale one gives the default.
            Add(list, "TA5", () =>
            {
                string Refusal(string settings)
                {
                    PackManifest.Parse(Rig.Manifest("case", ", \"settings\": " + settings), "case", out var error);
                    return error;
                }
                string Many(int n, Func<int, string> one) => string.Join(",", Enumerable.Range(0, n).Select(one));
                string Toggle(string id, string name = "N", string rest = "\"default\": true") =>
                    "{ \"id\": \"" + id + "\", \"name\": \"" + name + "\", \"type\": \"toggle\", " + rest + " }";
                string Choice(string rest) => "[{ \"id\": \"c\", \"name\": \"C\", \"type\": \"choice\", " + rest + " }]";
                string Values(int n) => Many(n, i => "\"v" + i + "\"");
                const string idRule = "settings: id must match [a-z0-9][a-z0-9_.-]{0,63}";
                const string control = ", without line breaks or other control characters";
                const string name = "settings: a: name must be 1 to 40 characters" + control;
                const string onOff = "settings: a: default must be true or false";
                const string count = "settings: c: values must be a list of 2 to 12";
                const string value = "settings: c: each value must be a string of 1 to 32 characters" + control + " or spaces at the ends";
                const string labels = "settings: c: labels must be a list of strings of 1 to 32 characters" + control + ", one for each value";
                const string oneOf = "settings: c: default must be one of the values";
                var cases = new (string Settings, string Error)[]
                {
                    ("{}", "settings must be a list"),
                    ("[" + Many(13, i => Toggle("s" + i)) + "]", "too many settings (max 12)"),
                    ("[" + Many(12, i => Toggle("s" + i)) + "]", null),
                    ("[]", null),
                    ("[1]", "settings: each one must be an object"),
                    ("[{ \"name\": \"N\", \"type\": \"toggle\", \"default\": true }]", idRule),
                    ("[" + Toggle("A") + "]", idRule),
                    ("[" + Toggle("a/b") + "]", idRule),
                    ("[" + Toggle("a") + "," + Toggle("a") + "]", "settings: 'a' is declared twice"),
                    ("[" + Toggle("a", "") + "]", name),
                    ("[" + Toggle("a", new string('n', 41)) + "]", name),
                    ("[" + Toggle("a", new string('n', 40)) + "]", null),
                    // a carriage return would write lines of its own into the config file: [Approved], <pack>/<grant> = true
                    ("[" + Toggle("a", "x\\r[Approved]\\rcase/x.y = true") + "]", name),
                    ("[" + Toggle("a", "x\\ny") + "]", name),
                    ("[" + Toggle("a", "x\\u0085y") + "]", name),
                    ("[{ \"id\": \"a\", \"name\": \"N\", \"default\": true }]", "settings: a: type must be toggle or choice"),
                    ("[{ \"id\": \"a\", \"name\": \"N\", \"type\": \"slider\", \"default\": true }]", "settings: a: type must be toggle or choice"),
                    ("[" + Toggle("a", rest: "\"default\": \"true\"") + "]", onOff),
                    ("[" + Toggle("a", rest: "\"default\": 1") + "]", onOff),
                    ("[" + Toggle("a", rest: "\"x\": 1") + "]", onOff),
                    (Choice("\"default\": \"v0\""), count),
                    (Choice("\"values\": \"v0\", \"default\": \"v0\""), count),
                    (Choice("\"values\": [\"v0\"], \"default\": \"v0\""), count),
                    (Choice("\"values\": [" + Values(13) + "], \"default\": \"v0\""), count),
                    (Choice("\"values\": [" + Values(12) + "], \"default\": \"v11\""), null),
                    (Choice("\"values\": [\"v0\", 2], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v0\", \"\"], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v0\", \"" + new string('v', 33) + "\"], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v0\", \"" + new string('v', 32) + "\"], \"default\": \"v0\""), null),
                    (Choice("\"values\": [\"v0\", \"v1 \"], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v0\", \" v1\"], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v0\", \"v\\r1\"], \"default\": \"v0\""), value),
                    (Choice("\"values\": [\"v 0\", \"v1\"], \"default\": \"v 0\""), null),
                    (Choice("\"values\": [\"v0\", \"v0\"], \"default\": \"v0\""), "settings: c: the value 'v0' is there twice"),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": \"ab\", \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\"], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", \"B\", \"C\"], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", 2], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", \"\"], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", \"" + new string('l', 33) + "\"], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", \"" + new string('l', 32) + "\"], \"default\": \"a\""), null),
                    (Choice("\"values\": [\"a\", \"b\"], \"labels\": [\"A\", \"B\\n\"], \"default\": \"a\""), labels),
                    (Choice("\"values\": [\"a\", \"b\"]"), oneOf),
                    (Choice("\"values\": [\"a\", \"b\"], \"default\": \"c\""), oneOf),
                    (Choice("\"values\": [\"2\", \"3\"], \"default\": 3"), oneOf),
                };
                foreach (var c in cases) Check.Equal(c.Error, Refusal(c.Settings), c.Settings);

                foreach (var (text, error) in new[] {
                    ("\"name\": \"a\\rb\"", "name must be 1 to 64 characters" + control),
                    ("\"name\": \"a\", \"modes\": [{ \"id\": \"m\", \"name\": \"a\\nb\" }]", "modes: name must be 1 to 64 characters" + control) })
                {
                    PackManifest.Parse("{ \"id\": \"case\", \"version\": \"1.0\", \"wobblyscript\": \"0.1\", " + text + " }", "case", out var refused);
                    Check.Equal(error, refused, text);
                }

                var rig = new Rig();
                Check.That(rig.Start(Rig.Dir12("bad", "", ", \"settings\": {}")) == null && rig.Last.Reason == "settings must be a list",
                    "the pack isn't refused: " + rig.Last.Reason);

                const string declared = ", \"settings\": [" +
                    "{ \"id\": \"minutes\", \"name\": \"Round length\", \"type\": \"choice\", \"values\": [\"2\",\"3\",\"10\"], \"labels\": [\"2 min\",\"3 min\",\"10 min\"], \"default\": \"3\" }," +
                    "{ \"id\": \"gather\", \"name\": \"Gather\", \"type\": \"toggle\", \"default\": true }," +
                    "{ \"id\": \"quiet\", \"name\": \"Quiet\", \"type\": \"toggle\", \"default\": false }," +
                    "{ \"id\": \"area\", \"name\": \"Area\", \"type\": \"choice\", \"values\": [\"off\",\"small\"], \"default\": \"small\" }]";
                const string all = "settings.minutes, type(settings.gather), tostring(settings.gather), tostring(settings.quiet), settings.area";
                var pack = rig.Load12("case", "print('loaded', " + all + ")", declared);
                Check.That(rig.Host.Logged("loaded 3 boolean true false small"), "defaults while loading: " + rig.LastErrors());

                string Line(string expected)
                {
                    Says(rig, pack, "table.concat({ " + all + " }, ' ')", expected);
                    return "";
                }
                rig.Host.Settings["case/minutes"] = "10";
                rig.Host.Settings["case/gather"] = "false";
                rig.Host.Settings["case/quiet"] = "true";
                rig.Host.Settings["case/area"] = "off";
                Line("10 boolean false true off");
                rig.Host.Settings["case/minutes"] = "4";        // no longer one of the values
                rig.Host.Settings["case/gather"] = "no";
                rig.Host.Settings["case/quiet"] = "True";
                rig.Host.Settings["case/area"] = "";
                Line("3 boolean true false small");
                rig.Host.Settings.Clear();
                rig.Host.Settings["other/minutes"] = "10";      // another pack's
                Line("3 boolean true false small");

                Errors(rig, pack, "return settings.nope", "this pack has no setting 'nope'");
                Errors(rig, pack, "return settings.Minutes", "this pack has no setting 'Minutes'");
                Errors(rig, rig.Load12("plain", ""), "return settings.minutes", "this pack has no setting 'minutes'");

                // what the host window and the world page show
                var minutes = pack.Info.Manifest.Settings[0];
                Check.Equal("10 min", minutes.Label("10"), "label");
                Check.Equal("3 min", minutes.Label("4"), "label of a stale value");
                Check.Equal("On", pack.Info.Manifest.Settings[1].Label(null), "a toggle's label");
                Check.Equal("small", pack.Info.Manifest.Settings[3].Label("small"), "labels default to the values");
                return "";
            });

            // The bundled packs: they load, a player's own copy wins, dev mode's stamp ignores them, and none is on by itself.
            Add(list, "TA6", () =>
            {
                const string id = "bundled-test";
                var root = Path.Combine(Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var sources = FolderSource.Installed(root, () => true);
                    var rig = new Rig();
                    var registry = new PackRegistry(rig.Host, sources);
                    registry.Scan();
                    var bundled = registry.Get(id);
                    Check.That(bundled != null && bundled.State == PackState.Off && bundled.Dir.Bundled, "not listed");
                    Check.Equal("server/main.lua shared/words.lua wobblyscript.json",
                        string.Join(" ", bundled.Dir.Memory.Keys.OrderBy(k => k, StringComparer.Ordinal)), "files");

                    // a fresh setup starts no pack
                    Check.Equal(0, registry.Packs.Count(BundledSource.DefaultOn), "packs on by default");
                    Check.Equal(0, HostPicks.Parse(BundledSource.DefaultHostPacks, "none").Packs.Count, "packs ticked in the host window");

                    rig.S.StartPack(bundled, Side.Server, SessionKind.Offline);
                    rig.Idle();
                    Check.That(rig.Host.Logged("hello from the bundle loud true"), "it didn't run: " + bundled.Reason + " " + rig.LastErrors());
                    rig.S.UnloadAll("reload");

                    var stamp = new System.Text.StringBuilder();
                    PackSource.Stamp(bundled.Dir, stamp);
                    Check.Equal("", stamp.ToString(), "stamp");
                    var watch = new DevWatch(sources);
                    watch.Watch(new[] { id }, 100, true);
                    Check.That(!watch.Poll(101) && !watch.Poll(102), "a reload with nothing changed");

                    WritePack(root, "scripts", id, "print('the player\\'s own')");
                    Write(root, "scripts", id, PackManifest.FileName, Rig.Manifest(id, runtime: "1.2"));
                    Check.That(!watch.Poll(103) && watch.Poll(104), "the player's copy doesn't reload");
                    registry.Scan(newWorld: true);
                    var own = registry.Get(id);
                    Check.That(!own.Dir.Bundled && own.Dir.Memory == null, "the bundled copy wins over CWAN/scripts");
                    Check.That(registry.Packs.Count(p => p.Id == id && p.State == PackState.Duplicate && p.Dir.Bundled) == 1, "the bundled copy isn't listed as skipped");
                    Check.That(!BundledSource.DefaultOn(own), "the player's copy is on by default");
                    rig.Host.Logs.Clear();
                    rig.S.StartPack(own, Side.Server, SessionKind.Offline);
                    rig.Idle();
                    Check.That(rig.Host.Logged("the player's own") && !rig.Host.Logged("hello from the bundle"), "which copy ran");
                    rig.S.UnloadAll("reload");

                    WritePack(root, "scripts-dev", id, "print('dev')");
                    Write(root, "scripts-dev", id, PackManifest.FileName, Rig.Manifest(id, runtime: "1.2"));
                    registry.Scan(newWorld: true);
                    Check.That(registry.Get(id).Dir.Folder.Contains("scripts-dev"), "the dev copy doesn't win");
                    return "";
                }
                finally { try { Directory.Delete(root, true); } catch (IOException) { } }
            });
        }
    }
}
