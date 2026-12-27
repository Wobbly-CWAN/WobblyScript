using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What scripts do to players: TA1 state fields, TA2 teleport, TA3 tint, TA4 banner replace, TA7 free_spots,
    // TN1 one waiting command per joined player, TB3 banner targets forgotten.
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
            In(rig, pack, scope, "log.info('says', " + expression + ")");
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
                var pack = rig.Load("case", "");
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
                Ids(rig, 18);
                var asked = new List<bool>();
                rig.Module("t.act").Function("check", c => asked.Add(c.Require("t.act.go")));
                rig.Host.Permissions.Add("1 t.act.go");
                string main =
                    "commands.register{ name='tp', who='everyone', run=function(p) p:teleport(1, 2, 3, { done=function() " +
                    "use('t.act', 1).check() error('x') end }) end }\n" +
                    "modes.register{ id='m', on_start=function() players.find('0'):teleport(1, 2, 3, { done=function() log.info('mode done') end }) end }";
                var pack = rig.Load("case", main, Uses(("t.act", 1)));
                var scope = Open(pack, "a");
                In(rig, pack, scope, "z = players.find('0') function told(q, ok, why) log.info('done', q.name, q == z, ok, why) " +
                    "timer.after(60, function() end) end");

                // what is refused, and nothing is asked of the game
                foreach (var bad in new[] { "0/0, 0, 0", "0, 0/0, 0", "0, 0, 0/0", "math.huge, 0, 0", "0, -math.huge, 0",
                    "1990.5, 0, 0", "0, -1991, 0", "0, 0, 1991", "0, 0, 0, { yaw = 0/0 }", "0, 0, 0, { yaw = math.huge }" })
                    Says(rig, pack, "z:teleport(" + bad + ")", "false bad position");
                Errors(rig, pack, "z:teleport(1, 2, 3, { speed = 1 })", "unknown option speed");
                Errors(rig, pack, "z:teleport(1, 2, 3, { 5 })", "unknown option");
                Errors(rig, pack, "z:teleport(1, 2, 3, { done = 1 })", "done must be a function");
                Errors(rig, pack, "z:teleport(1, 2, 3, { yaw = '1' })", "yaw must be a number");
                Errors(rig, pack, "z:teleport(1, 2, 3, 4)", "table expected");
                Errors(rig, pack, "z:teleport(1, 2)", "number expected");
                Check.Equal(0, rig.Host.Teleports.Count, "asked for a refused one");

                // once, later, in the caller's scope; id 0; the answer after the call returned
                In(rig, pack, scope, "log.info('asked', z:teleport(1990, -1990, 3.5, { yaw = 90, done = told }))");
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
                In(rig, pack, scope, "z.teleport(1, 2, 3, { done = function(q, ok) log.info('sync', ok) end }) log.info('returned')");
                var logs = rig.Host.Logs;
                Check.That(logs.FindIndex(l => l.EndsWith("returned")) < logs.FindIndex(l => l.EndsWith("sync true")),
                    "called directly: " + Lines(rig));
                Check.That(rig.Host.Teleports.Last().Yaw == null, "a yaw from nowhere");

                // every status has Lua's words
                foreach (var (status, why) in new[] { ("NotAuthority", "not the host"), ("NoCharacter", "no character"), ("Dead", "dead"),
                    ("InCutscene", "in a cutscene"), ("StillSeated", "still seated"), ("Busy", "busy"), ("TargetLeft", "player left"),
                    ("NotInWorld", "not in a world"), ("NotArrived", "not arrived"), ("Unavailable", "unavailable"), ("Failed", "failed"),
                    ("RespawnNotAllowed", "failed"), ("SomethingNew", "failed") })
                {
                    rig.Host.TeleportStatus = status;
                    In(rig, pack, scope, "z:teleport(1, 2, 3, { done = function(q, ok, why) log.info('" + status + "', ok, why) end })");
                    Logged(rig, status + " false " + why);
                }
                rig.Host.TeleportStatus = null;
                rig.Host.TeleportsNow = false;
                rig.Host.Moves.Clear();

                // one per player, 16 per pack, with or without done
                In(rig, pack, scope, "all = players.all() n = 0 for i = 1, 16 do if all[i]:teleport(1, 2, 3) then n = n + 1 end end " +
                    "log.info('moved', n)");
                Logged(rig, "moved 16");
                Says(rig, pack, "all[17]:teleport(1, 2, 3)", "false busy");
                Says(rig, pack, "all[1]:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[0](null);
                Says(rig, pack, "all[17]:teleport(1, 2, 3)", "true");
                Says(rig, pack, "all[2]:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[1]("Dead");
                Says(rig, pack, "all[2]:teleport(1, 2, 3)", "true");
                foreach (var m in rig.Host.Moves.ToList()) m(null);
                rig.Host.Moves.Clear();

                // not after a mode switch, and the slot is free once the answer came
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Says(rig, pack, "z:teleport(1, 2, 3)", "false busy");
                rig.S.RequestMode("none");
                rig.Run(3);
                Says(rig, pack, "z:teleport(1, 2, 3)", "false busy");
                rig.Host.Moves[0](null);
                rig.Idle();
                Check.That(!rig.Host.Logged("mode done"), "called after its scope ended");
                Says(rig, pack, "z:teleport(1, 2, 3)", "true");

                // a player who left answers at once; a game call that throws
                In(rig, pack, scope, "gone = players.find('17')");
                rig.Host.RemovePlayer(17);
                In(rig, pack, scope, "log.info('left', gone:teleport(1, 2, 3, { done = told }))");
                Logged(rig, "left true");
                Logged(rig, "done P17 false false player left");
                rig.Host.TeleportThrows = true;
                Says(rig, pack, "all[3]:teleport(1, 2, 3)", "false unavailable");
                rig.Host.TeleportThrows = false;
                Says(rig, pack, "all[3]:teleport(1, 2, 3)", "true");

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
                return rig.Host.Teleports.Count + " moves";
            });

            Add(list, "TA3", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                rig.Host.NewBody(0);
                rig.Host.NewBody(1);
                var pack = rig.Load("case", "modes.register{ id='m', on_start=function() players.find('0'):tint(0, 1, 0) end }");
                var a = Open(pack, "a");
                In(rig, pack, a, "z = players.find('0') q = players.find('1') r = players.find('2')");

                // newest scope wins, the older one comes back, then the default
                Says(rig, pack, "z:tint(nil)", "true");
                Check.Equal(0, rig.Host.Paints.Count, "painted for nothing");
                In(rig, pack, a, "log.info('red', z:tint(1, 0, 0))");
                Logged(rig, "red true");
                Check.Equal("1,0,0", Last(rig, 0), "red, at once");
                Check.Equal(1, rig.Host.Paints.Count, "one send");
                var b = Open(pack, "b");
                rig.Run(20);
                In(rig, pack, b, "z:tint(0, 1, 0)");
                Check.Equal("0,1,0", Last(rig, 0), "green over red");
                rig.Run(20);
                pack.EndScope(b, "test", false);
                Check.Equal("1,0,0", Last(rig, 0), "red is back when green's scope ends");
                pack.EndScope(a, "test", false);
                Check.Equal("1,1,1 smooth", Last(rig, 0), "the default when none is left");
                rig.Run(20);

                a = Open(pack, "a");
                b = Open(pack, "b");
                In(rig, pack, a, "z:tint(1, 0, 0)");
                rig.Run(20);
                In(rig, pack, b, "z:tint(0, 1, 0)");
                rig.Run(20);
                In(rig, pack, a, "z:tint(0, 0, 1)");
                Check.Equal("0,0,1", Last(rig, 0), "asking again is the newest");
                rig.Run(20);
                In(rig, pack, a, "z:tint(nil)");
                Check.Equal("0,1,0", Last(rig, 0), "nil gives the older colour back");
                rig.Run(20);
                In(rig, pack, b, "z.tint(nil)");
                Check.Equal("1,1,1 smooth", Last(rig, 0), "nil gives the default back");
                rig.Run(20);

                // values are clamped, NaN is an error
                In(rig, pack, a, "z:tint(2, -1, 0.5)");
                Check.Equal("1,0,0.5", Last(rig, 0), "clamped");
                rig.Run(20);
                In(rig, pack, a, "z:tint(math.huge, -math.huge, 1)");
                Check.Equal("1,0,1", Last(rig, 0), "infinity clamped");
                Errors(rig, pack, "z:tint(0/0, 0, 0)", "not a number");
                Errors(rig, pack, "z:tint(1, 0, 0/0)", "not a number");
                Errors(rig, pack, "z:tint(1, 0)", "number expected");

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
                In(rig, pack, a, "log.info('nobody', r:tint(0, 1, 1))");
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
                In(rig, pack, a, "n = 0 spin = timer.every(0, function() for i = 1, 2 do n = n + 1 if n <= 100 then " +
                    "q:tint(n / 100, 0, 0) end end end)");
                rig.Run(63);
                In(rig, pack, a, "timer.cancel(spin) log.info('changes', n >= 100)");
                Logged(rig, "changes true");
                rig.Run(40);
                Check.That(rig.Host.Paints.Skip(sent).Count(p => p.At - from <= 1.0) <= 5, "too many: " + (rig.Host.Paints.Count - sent));
                Check.Equal("1,0,0", Last(rig, 1), "the latest colour");
                sent = rig.Host.Paints.Count;
                In(rig, pack, a, "for i = 1, 50 do q:tint(0, 1, 0) q:tint(nil) end");
                Check.Equal(sent + 1, rig.Host.Paints.Count, "nil and back in one frame");
                rig.Run(20);
                Check.Equal("1,1,1 smooth", Last(rig, 1), "ends on nil");
                // the gap holds right after the default went too
                rig.Run(20);
                In(rig, pack, a, "q:tint(0, 1, 0)");
                rig.Run(20);
                In(rig, pack, a, "q:tint(nil)");
                Check.Equal("1,1,1 smooth", Last(rig, 1), "the default, at once");
                In(rig, pack, a, "q:tint(0, 1, 0)");
                Check.Equal("1,1,1 smooth", Last(rig, 1), "sent right after the default");
                rig.Run(20);
                Check.Equal("0,1,0", Last(rig, 1), "and then");
                In(rig, pack, a, "q:tint(nil)");
                rig.Run(20);

                // a deferred default still goes when the scope ends first
                rig.Run(20);
                In(rig, pack, a, "q:tint(0, 1, 0) q:tint(nil)");
                Check.Equal("0,1,0", Last(rig, 1), "the default waits for the gap");
                pack.EndScope(a, "test", false);
                Check.Equal("1,1,1 smooth", Last(rig, 1), "left coloured");

                // one undo per scope, however often
                a = Open(pack, "a");
                In(rig, pack, a, "for i = 1, 1000 do z:tint(1, 0, 0) q:tint(0, 0, 1) end");
                Check.Equal(1, a.Ends.Count, "undo actions");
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
                Says(rig, pack, "z:tint(0, 0, 0)", "false not the host");
                rig.Host.NewBody(0);
                rig.Run(70);
                pack.EndScope(a, "test", false);
                rig.Run(20);
                Check.Equal(sent, rig.Host.Paints.Count, "sent without authority");
                rig.Host.IsAuthority = true;

                // an ended scope, and a player who left
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "log.info('after', z:tint(1, 0, 0))");
                Logged(rig, "after false stopped");
                Check.Equal(sent, rig.Host.Paints.Count, "painted from an ended scope");
                a = Open(pack, "a");
                In(rig, pack, a, "r:tint(1, 0, 0)");
                rig.Run(40);
                rig.Host.RemovePlayer(2);
                rig.Run(40);
                sent = rig.Host.Paints.Count;
                Says(rig, pack, "r:tint(1, 1, 0)", "false player left");
                pack.EndScope(a, "test", false);
                Check.Equal(sent, rig.Host.Paints.Count, "painted a player who left");

                // the pack faults
                a = Open(pack, "a");
                In(rig, pack, a, "z:tint(1, 0, 0)");
                Check.Equal("1,0,0", Last(rig, 0), "before the fault");
                pack.Fault("test");
                Check.Equal("1,1,1 smooth", Last(rig, 0), "not undone at a fault");

                // the game can't: said so, logged once; and everything goes back when the world ends
                var other = rig.Load("other", "");
                var o = Open(other, "o");
                In(rig, other, o, "z = players.find('0')");
                rig.Run(20);
                rig.Host.BodyThrows = true;
                Says(rig, other, "z:tint(1, 0, 0)", "false unavailable");
                Says(rig, other, "z:tint(1, 0, 0)", "false unavailable");
                Check.Equal(1, rig.Host.LogCount("colouring a player failed"), "log lines");
                rig.Host.BodyThrows = false;
                In(rig, other, o, "z:tint(0, 1, 0)");
                rig.S.StopAll("world unloading", true);
                Check.Equal("1,1,1 smooth", Last(rig, 0), "not undone when the world ends");
                return rig.Host.Paints.Count + " sends";
            });

            Add(list, "TA4", () =>
            {
                var rig = new Rig();
                Ids(rig, 2);
                var pack = rig.Load("case", "");
                var a = Open(pack, "a");
                var b = Open(pack, "b");
                In(rig, pack, a, "q = players.find('1') function say(t, k, to) local ok, why = notify.banner(to, t, k and { replace = k }) " +
                    "assert(ok, why) end");
                In(rig, pack, a, "say('first') say('Ann is it', 'it') say('Bob is it', 'it') say('Ann is it', 'it') say('clock', 'clock')");
                Check.Equal(2, a.QueuedBanners, "one per key");
                In(rig, pack, b, "say = function(t, k) assert(notify.banner(nil, t, { replace = k })) end say('Cy is it', 'it')");
                Check.Equal(1, a.QueuedBanners, "the replaced one left its scope");
                Check.Equal(1, b.QueuedBanners, "and counts for the new one");
                Check.Equal(a.QueuedBanners, rig.S.Banners.Count(a), "count a");
                Check.Equal(b.QueuedBanners, rig.S.Banners.Count(b), "count b");
                pack.EndScope(b, "test", false);
                Check.Equal(1, a.QueuedBanners, "a's clock stays");
                In(rig, pack, a, "function say(t, k, to) local ok, why = notify.banner(to, t, k and { replace = k }) assert(ok, why) end " +
                    "say('Dee is it', 'it') say('Ann is it', 'it')");
                rig.Run(600);
                Check.Equal("first,clock,Ann is it", string.Join(",", rig.Host.Banners.Select(x => x.Text)), "sent");

                // a key lets the same text go again; without one it doesn't, also after a keyed send
                rig.Run(300);
                rig.Host.Banners.Clear();
                In(rig, pack, a, "say('same', 'k')");
                rig.Run(260);
                Says(rig, pack, "notify.banner(nil, 'same')", "false duplicate");
                Says(rig, pack, "notify.banner(nil, 'same', { replace = 'k' })", "true");
                Check.Equal(2, rig.Host.Banners.Count, "both sent");

                // per target, and per pack; a full queue still takes a replacement
                rig.Run(600);
                rig.Host.Banners.Clear();
                var other = rig.Load("other", "");
                var o = Open(other, "o");
                In(rig, pack, a, "say('now') say('all', 'k') say('mine', 'k', q) say('mine2', 'k', q)");
                In(rig, other, o, "assert(notify.banner(nil, 'theirs', { replace = 'k' }))");
                In(rig, pack, a, "say('x1')");
                Says(rig, pack, "notify.banner(nil, 'x2')", "false queue full");
                Says(rig, pack, "notify.banner(nil, 'x2', { replace = 'new' })", "false queue full");
                In(rig, pack, a, "say('all2', 'k')");
                rig.Run(1200);
                Check.Equal("now,all2,theirs,x1", string.Join(",", rig.Host.Banners.Where(x => x.Target == null).Select(x => x.Text)), "everyone");
                Check.Equal("mine,mine2", string.Join(",", rig.Host.Banners.Where(x => x.Target == 1u).Select(x => x.Text)), "player 1");

                // the options
                Errors(rig, pack, "notify.banner(nil, 't', 'it')", "table expected");
                Errors(rig, pack, "notify.banner(nil, 't', { })", "replace must be a string");
                Errors(rig, pack, "notify.banner(nil, 't', { replace = 1 })", "replace must be a string");
                Errors(rig, pack, "notify.banner(nil, 't', { replace = '' })", "replace must be a string");
                Errors(rig, pack, "notify.banner(nil, 't', { replace = string.rep('k', 33) })", "replace must be a string");
                Errors(rig, pack, "notify.banner(nil, 't', { replace = 'k', also = 1 })", "unknown option also");
                Errors(rig, pack, "notify.banner(nil, 't', { 'k' })", "unknown option");
                Says(rig, pack, "notify.banner(nil, 'long key', { replace = string.rep('k', 32) })", "true");
                Says(rig, pack, "notify.banner(q, 'nil options', nil)", "true");
                return "";
            });

            Add(list, "TA7", () =>
            {
                var rig = new Rig();
                Ids(rig, 2);
                for (int i = 0; i < 3; i++) rig.Host.FreeSpots.Add(new Vec3 { X = i + 1, Y = 2.5f, Z = -i });
                var pack = rig.Load("case", "");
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
                Says(rig, pack, "spots(z, 16)", "nil too soon");
                Says(rig, pack, "spots(q, 16)", "nil too soon");
                Check.Equal(1, rig.Host.SpotCalls, "calls");
                rig.Run(70);
                Says(rig, pack, "spots(q, 16)", "3 1,2.5,0 2,2.5,-1 3,2.5,-2");

                // another pack has its own second
                var other = rig.Load("other", "");
                Says(rig, other, "#players.find('0'):free_spots(1)", "1");

                // refusals look for nothing and don't use the second up
                rig.Run(70);
                rig.Host.States[(0, PlayerState.Seated)] = true;
                Says(rig, pack, "spots(z, 1)", "nil seated");
                rig.Host.States[(0, PlayerState.Seated)] = false;
                rig.Host.States[(0, PlayerState.InWater)] = true;
                Says(rig, pack, "spots(z, 1)", "nil in water");
                rig.Host.States.Clear();
                var zed = rig.Host.PlayerList[0];
                var lost = zed;
                lost.HasPosition = false;
                rig.Host.PlayerList[0] = lost;
                Says(rig, pack, "spots(z, 1)", "nil no position");
                rig.Host.PlayerList[0] = zed;
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "spots(q, 1)", "nil player left");
                rig.Host.FreeSpots.Clear();
                Says(rig, pack, "spots(z, 1)", "0 ");
                return "";
            });

            Add(list, "TN1", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                string main = "commands.register{ name='work', who='everyone', run=function(p) for i = 1, 200000 do end log.info('worked', p.name) end }";
                var pack = rig.Load("case", main);
                rig.Load("other", main);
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
                return "";
            });

            Add(list, "TB3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                In(rig, pack, Open(pack, "a"), "assert(notify.banner(players.find('1'), 'hi'))");
                rig.S.UnloadAll("reload");
                pack = rig.Load("case", "");
                Says(rig, pack, "notify.banner(players.find('1'), 'hi')", "true");
                Check.Equal(2, rig.Host.Banners.Count, "a target was remembered");
                return "";
            });
        }
    }
}
