using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The player events and what scripts do to a player's body: PE1 died and respawned, PE2 seated, unseated and the order,
    // PE3 first looks, leaving and a full queue, PR1 respawn, PS1 shake.
    internal static partial class GateCases
    {
        private const string PlayerHandlers =
            "players.joined:connect(function(p) print('ev joined ' .. p.id) end)\n" +
            "players.left:connect(function(p) print('ev left ' .. p.id) end)\n" +
            "players.died:connect(function(p) print('ev died ' .. p.id) end)\n" +
            "players.respawned:connect(function(p) print('ev respawned ' .. p.id) end)\n" +
            "players.seated:connect(function(p) print('ev seated ' .. p.id) end)\n" +
            "players.unseated:connect(function(p) print('ev unseated ' .. p.id) end)\n";

        // The events raised by the frames that follow, as "died 1,seated 1".
        private static string Events(Rig rig, Action change)
        {
            int at = rig.Host.Logs.Count;
            change();
            rig.Idle();
            return string.Join(",", rig.Host.Logs.Skip(at).Where(l => l.Contains("] ev "))
                .Select(l => l.Substring(l.IndexOf("] ev ", StringComparison.Ordinal) + 5)));
        }

        private static (Rig, PackRuntime) Listening(int players)
        {
            var rig = new Rig();
            Ids(rig, players);
            var pack = rig.Load12("case", "");
            In(rig, pack, Open(pack, "listens"), PlayerHandlers);
            return (rig, pack);
        }

        private static void PlayerEvents(List<GateCase> list)
        {
            Add(list, "PE1", () =>
            {
                var (rig, _) = Listening(2);
                var states = rig.Host.States;
                void Dead(bool? v, string want, string what) =>
                    Check.Equal(want, Events(rig, () => states[(1, PlayerState.Dead)] = v), "dead " + what);
                void Body(int? v, string want, string what) => Check.Equal(want, Events(rig, () =>
                {
                    if (v.HasValue) rig.Host.BodyIds[1] = v.Value;
                    else rig.Host.BodyIds.Remove(1);
                }), "body " + what);

                Dead(true, "", "first read");
                Dead(false, "", "back");
                Dead(true, "died 1", "false to true");
                Dead(true, "", "still dead");
                Dead(null, "", "no read");
                Dead(true, "", "true after no read");
                Dead(false, "", "alive");
                Dead(null, "", "no read while alive");
                Dead(true, "died 1", "true after no read while alive");
                Dead(false, "", "alive again");

                Body(5, "", "first body");
                Body(6, "respawned 1", "a new body without a death");
                Body(null, "", "no body");
                Body(6, "", "the same body again");
                Body(7, "respawned 1", "another");
                Body(null, "", "none");
                Body(8, "respawned 1", "a new one after none");

                states[(1, PlayerState.Dead)] = true;
                Events(rig, () => { });
                Check.Equal("respawned 1", Events(rig, () =>
                {
                    states[(1, PlayerState.Dead)] = false;
                    rig.Host.BodyIds[1] = 9;
                }), "the game's respawn after a death");

                rig.Host.BodyIdThrows = true;
                Check.Equal("", Events(rig, () => rig.Host.BodyIds[1] = 10), "a throwing read");
                rig.Run(100);
                Check.Equal(1, rig.Host.LogCount("reading a player's state failed"), "logged once");
                rig.Host.BodyIdThrows = false;
                Check.Equal("respawned 1", Events(rig, () => { }), "once it reads again");
                return "";
            });

            Add(list, "PE2", () =>
            {
                var (rig, _) = Listening(2);
                var states = rig.Host.States;
                void Seat(bool? v, string want) => Check.Equal(want, Events(rig, () => states[(1, PlayerState.Seated)] = v), "seated " + v);
                Seat(false, "");
                Seat(true, "seated 1");
                Seat(true, "");
                Seat(null, "");
                Seat(false, "unseated 1");
                Seat(null, "");
                Seat(false, "");

                states[(1, PlayerState.Dead)] = false;
                rig.Host.BodyIds[1] = 1;
                Events(rig, () => { });
                Check.Equal("died 1,respawned 1,seated 1", Events(rig, () =>
                {
                    states[(1, PlayerState.Dead)] = true;
                    states[(1, PlayerState.Seated)] = true;
                    rig.Host.BodyIds[1] = 2;
                }), "one look");
                states[(1, PlayerState.Dead)] = false;
                Events(rig, () => { });
                Check.Equal("died 1,respawned 1,unseated 1", Events(rig, () =>
                {
                    states[(1, PlayerState.Dead)] = true;
                    states[(1, PlayerState.Seated)] = false;
                    rig.Host.BodyIds[1] = 3;
                }), "one look, getting up");
                return "";
            });

            // A state that was never read is only recorded when it first reads: nothing was seen to change.
            Add(list, "PE4", () =>
            {
                var (rig, _) = Listening(2);
                var states = rig.Host.States;
                Check.Equal("", Events(rig, () => states[(1, PlayerState.Seated)] = true), "seated at the first read");
                Check.Equal("unseated 1", Events(rig, () => states[(1, PlayerState.Seated)] = false), "then getting up");
                Check.Equal("", Events(rig, () => states[(2, PlayerState.Dead)] = true), "dead at the first read");
                return "";
            });

            Add(list, "PE3", () =>
            {
                var (rig, pack) = Listening(2);
                var states = rig.Host.States;
                Check.Equal("joined 7", Events(rig, () =>
                {
                    states[(7, PlayerState.Dead)] = true;
                    states[(7, PlayerState.Seated)] = true;
                    rig.Host.BodyIds[7] = 1;
                    rig.Host.AddPlayer(7, "Late", false);
                }), "a player who joins dead and seated");
                Check.Equal("left 7", Events(rig, () => rig.Host.RemovePlayer(7)), "leaving dead and seated");
                Check.Equal("joined 7", Events(rig, () =>
                {
                    states[(7, PlayerState.Dead)] = false;
                    rig.Host.AddPlayer(7, "Late", false);
                }), "back again");

                states[(1, PlayerState.Dead)] = false;
                states[(1, PlayerState.Seated)] = false;
                rig.Host.BodyIds[1] = 1;
                Events(rig, () => { });
                // 1.2 runs joined again for those already there (M4, EV cases); nothing else.
                Check.Equal("joined 0,joined 1,joined 7", Events(rig, () =>
                {
                    rig.Diff.Reset();
                    states[(1, PlayerState.Dead)] = true;
                    states[(1, PlayerState.Seated)] = true;
                    rig.Host.BodyIds[1] = 2;
                }), "after Reset the first look only records");

                states[(0, PlayerState.Dead)] = false;
                states[(1, PlayerState.Dead)] = false;
                states[(7, PlayerState.Dead)] = false;
                Events(rig, () => { });
                for (int i = 0; i < Limits.MaxQueue; i++)
                    rig.S.Enqueue(new WorkItem { Pack = pack, Scope = pack.LoadScope, What = "filler", Fn = pack.Script.LoadString("", null, "filler") });
                states[(0, PlayerState.Dead)] = true;
                states[(1, PlayerState.Dead)] = true;
                rig.Host.RemovePlayer(7);
                rig.Diff.Poll(rig.S, rig.Host);
                Check.Equal(1, pack.Queue.Count(w => w.What.StartsWith("players.left", StringComparison.Ordinal)), "player_left is kept");
                Check.Equal(0, pack.Queue.Count(w => w.What.StartsWith("players.died", StringComparison.Ordinal)), "player_died is dropped");
                Check.Equal(1, rig.Host.LogCount("too much waiting: event player_died dropped"), "one warning");
                return "";
            });

            Add(list, "PR1", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                rig.Approved.Add("case/players.control");
                var pack = rig.Load12("case", "", Permits("players.control"));
                var scope = Open(pack, "a");
                In(rig, pack, scope, "p = players.find('1') q = players.find('2')\n" +
                    "function said(who, ok, why) print('done', who.id, ok, why) end");
                void Next() => rig.Host.Time += 1.01;
                void Answer(string status)
                {
                    var move = rig.Host.Moves[0];
                    rig.Host.Moves.RemoveAt(0);
                    move(status);
                    rig.Idle();
                }

                Says(rig, pack, "p:respawn()", "true");
                var first = rig.Host.Respawns[0];
                Check.That(first.Id == 1 && first.At == null && first.Yaw == null, "the game's own spot");
                Says(rig, pack, "q:respawn()", "true");
                Answer(null);
                Answer(null);
                Says(rig, pack, "p:respawn()", "false too soon");
                Next();
                Says(rig, pack, "p:respawn(position.new(1, 2, 3, 90))", "true");
                var placed = rig.Host.Respawns[rig.Host.Respawns.Count - 1];
                Check.That(placed.At.HasValue && placed.At.Value.X == 1 && placed.At.Value.Y == 2 && placed.At.Value.Z == 3 && placed.Yaw == 90,
                    "the place");
                Answer(null);
                Next();
                int called = rig.Host.Respawns.Count;
                foreach (var bad in new[] { "position.new(3000, 2, 3)", "position.new(0/0, 2, 3)", "position.new(1, 2, 3, 0/0)" })
                    Says(rig, pack, "p:respawn(" + bad + ")", "false position out of range");
                foreach (var old in new[] { "{x = 1}", "{x = 1, y = 2}", "{y = 2, z = 3}" })
                    Errors(rig, pack, "p:respawn(" + old + ")", "use player:respawn(position.new(");
                Errors(rig, pack, "p:respawn({yaw = 0/0})", "yaw is part of the position");
                Check.Equal(called, rig.Host.Respawns.Count, "game calls for bad places");
                Errors(rig, pack, "p:respawn({height = 1})", "unknown option");
                Errors(rig, pack, "p:respawn({done = 1})", "done must be a function");
                Errors(rig, pack, "p:respawn(position.new('a', 2, 3))", "number expected");

                foreach (var (status, said) in new[] { ((string)null, "true nil"), ("RespawnNotAllowed", "false respawn not allowed"),
                        ("Dead", "false dead"), ("Something", "false the game didn't do it") })
                {
                    Next();
                    int at = rig.Host.Logs.Count;
                    rig.Host.RespawnAnswers.Enqueue(status);
                    In(rig, pack, scope, "p:respawn({done = said})");
                    Check.That(rig.Host.Logs.Skip(at).Any(l => l.EndsWith("] done 1 " + said, StringComparison.Ordinal)), "done for " + status);
                }

                Next();
                var ending = Open(pack, "ending");
                In(rig, pack, ending, "players.find('1'):respawn({done = function() print('late done') end})");
                pack.EndScope(ending, "gone", false);
                Answer(null);
                Check.That(!rig.Host.Logged("late done"), "done after the scope ended");

                Next();
                rig.Host.RespawnThrows = true;
                Says(rig, pack, "p:respawn()", "false not available right now");
                rig.Host.RespawnThrows = false;
                Next();
                Says(rig, pack, "p:respawn()", "true");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "q:respawn()", "false not the host");
                rig.Host.IsAuthority = true;
                rig.Host.RemovePlayer(2);
                Says(rig, pack, "q:respawn()", "false player left");

                // Goes in 3c: before 1.2 a player has one move at a time (1.2 queues them, the MQ cases).
                var older = new Rig();
                Ids(older, 3);
                older.Approved.Add("case/players.control");
                var before = older.Load("case", "", ", \"grants\": [\"players.control\"]");
                In(older, before, Open(before, "a"), "p = players.find('1')");
                Says(older, before, "p:respawn()", "true");
                Says(older, before, "p:respawn()", "false busy");
                Says(older, before, "p:teleport(1, 2, 3)", "false busy");
                return "";
            });

            Add(list, "PS1", () =>
            {
                var rig = new Rig();
                Ids(rig, 3);
                rig.Approved.Add("case/players.control");
                var pack = rig.Load12("case", "", Permits("players.control"));
                In(rig, pack, Open(pack, "a"), "p = players.find('1') q = players.find('2')");
                foreach (var (call, seconds, strength) in new[] { ("0.05, 2", 0.1f, 0.5f), ("9, -1", 5f, 0f), ("1.5, 0.25", 1.5f, 0.25f) })
                {
                    Says(rig, pack, "p:shake(" + call + ")", "true");
                    var last = rig.Host.Shakes[rig.Host.Shakes.Count - 1];
                    Check.That(last.Id == 1 && last.Seconds == seconds && last.Strength == strength, "clamps " + call);
                }
                Says(rig, pack, "p:shake(1, 0.1)", "true");     // one player again at once
                Says(rig, pack, "q:shake(1, 0.1)", "true");
                Errors(rig, pack, "q.shake(1, 0.1)", "call it with ':'");
                Errors(rig, pack, "p:shake(0/0, 0.1)", "bad argument #1");
                Errors(rig, pack, "p:shake(1, 0/0)", "bad argument #2");
                Errors(rig, pack, "p:shake(1)", "bad argument #2");
                rig.Host.ShakeOk = false;
                Says(rig, pack, "p:shake(1, 0.1)", "false not available right now");
                rig.Host.ShakeOk = true;
                Says(rig, pack, "p:shake(1, 0.1)", "true");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "p:shake(1, 0.1)", "false not the host");
                rig.Host.IsAuthority = true;
                rig.Host.RemovePlayer(2);
                Says(rig, pack, "q:shake(1, 0.1)", "false player left");
                return "";
            });
        }
    }
}
