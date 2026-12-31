using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Errors in a pack of 1.2: the pack stays, and what keeps failing is stopped.
    internal static partial class GateCases
    {
        private const string Stopped = "stopped after 5 errors in a row";

        private static int Stops(Rig rig) => rig.Host.Logs.Count(l => l.Contains(Stopped));

        private static void Raises(Rig rig, int n)
        {
            for (int i = 0; i < n; i++) rig.S.RaisePlayer("player_unseated", 1000, new PlayerInfo { Name = "P" });
        }

        // A connection to players.unseated that fails unless good is set.
        private static (Rig, PackRuntime) Fragile()
        {
            var rig = new Rig();
            var pack = Loaded12(rig, "case");
            Keep(rig, pack, "players.unseated:connect(function() n = (n or 0) + 1 if not good then error('x') end end)");
            return (rig, pack);
        }

        private static void About(Rig rig, params uint[] ids)
        {
            foreach (var id in ids)
            {
                rig.S.RaisePlayer("player_unseated", id, new PlayerInfo { Name = "P" + id });
                rig.Idle();
            }
        }

        private static void Join(Rig rig, uint id)
        {
            rig.Host.AddPlayer(id, "P" + id, false, primary: true);
            rig.Run(3);
            rig.Idle();
        }

        private static void Errors12(List<GateCase> list)
        {
            Add(list, "EA1", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                rig.Run(3);
                Keep(rig, pack, "players.joined:connect(function() n = (n or 0) + 1 error('x') end)");
                for (uint id = 2; id <= 6; id++) Join(rig, id);
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(1, Stops(rig), "stopped lines");
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.That(!rig.Host.Feeds[0].Contains("only for"), rig.Host.Feeds[0]);
                Join(rig, 7);
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs after it was stopped");
                return "";
            });

            Add(list, "EA2", () =>
            {
                var (rig, pack) = Fragile();
                for (int i = 0; i < 5; i++)
                {
                    About(rig, 2);
                    Keep(rig, pack, "good = true");
                    About(rig, 3, 4);
                    Keep(rig, pack, "good = false");
                }
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.That(rig.Host.Feeds[0].Contains("only for P2: "), rig.Host.Feeds[0]);
                Keep(rig, pack, "n = 0 good = true");
                About(rig, 2, 3);
                Check.Equal(1.0, LuaNumber(pack, "n"), "stopped for 2 only");
                return "";
            });

            Add(list, "EA3", () =>
            {
                var (rig, pack) = Fragile();
                for (int i = 0; i < 4; i++) About(rig, 2, 3);
                Check.Equal(0, Stops(rig), "stopped lines; " + rig.LastErrors());
                About(rig, 2, 3);
                // Same log key: the second is counted, not written.
                Check.Equal(1, Stops(rig), "stopped lines");
                Check.That(rig.Host.Feeds[0].Contains("only for P2: "), rig.Host.Feeds[0]);
                Keep(rig, pack, "n = 0");
                About(rig, 2, 3, 4);
                Check.Equal(1.0, LuaNumber(pack, "n"), "stopped for each, not for a third");
                return "";
            });

            Add(list, "EA4", () =>
            {
                var (rig, pack) = Fragile();
                About(rig, 2, 3, 4, 2);
                Keep(rig, pack, "good = true");
                About(rig, 3);
                Keep(rig, pack, "good = false");
                About(rig, 2, 3, 4);
                Check.Equal(0, Stops(rig), "stopped lines");
                Keep(rig, pack, "n = 0");
                About(rig, 5);
                Check.Equal(1.0, LuaNumber(pack, "n"), "still connected");
                return "";
            });

            Add(list, "EA5", () =>
            {
                var (rig, pack) = Fragile();
                About(rig, 2, 3, 4);
                foreach (var id in new uint[] { 2, 3, 4 }) rig.S.PlayerGone(id);
                About(rig, 5, 6);
                Check.Equal(1, Stops(rig), "stopped lines; " + rig.LastErrors());
                Check.That(!rig.Host.Feeds[0].Contains("only for"), rig.Host.Feeds[0]);
                About(rig, 7);
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs");
                return "";
            });

            Add(list, "EA6", () =>
            {
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir12("case", "", runtime: "1.1"));
                rig.Run(3);
                Keep(rig, pack, "events.on('player_joined', function() error('x') end)");
                for (uint id = 2; id <= 6; id++) Join(rig, id);
                Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                Check.That(pack.Info.Reason.StartsWith("5 errors in "), pack.Info.Reason);
                return "";
            });

            Add(list, "ER1", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "task.every(1, function() a = (a or 0) + 1 error('boom') end) " +
                    "task.every(1, function() b = (b or 0) + 1 end) " +
                    "players.unseated:connect(function() c = (c or 0) + 1 error('bang') end)");
                Play(rig, 10);
                Check.Equal(5.0, LuaNumber(pack, "a"), "runs of the timer; " + rig.LastErrors());
                Check.That(LuaNumber(pack, "b") >= 9, "the other timer: " + LuaNumber(pack, "b"));
                Check.Equal(1, Stops(rig), "stopped lines");
                // Eight runs are queued at once: the three that haven't started when the fifth fails are dropped.
                Raises(rig, 8);
                rig.Idle();
                Check.Equal(5.0, LuaNumber(pack, "c"), "runs of the connection; " + rig.LastErrors());
                Check.Equal(2, Stops(rig), "stopped lines");
                Check.Equal(2, rig.Host.Feeds.Count, "feed lines");
                Check.That(rig.Host.Feeds[0].StartsWith("case ") && rig.Host.Feeds[0].Contains(": " + Stopped + ": ")
                    && rig.Host.Feeds[0].EndsWith("boom"), rig.Host.Feeds[0]);
                Check.That(rig.Host.Feeds[1].EndsWith("bang"), rig.Host.Feeds[1]);
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                return "";
            });

            Add(list, "ER2", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local function f(k) return function() _G[k] = (_G[k] or 0) + 1 local n = _G[k] " +
                    "if n ~= 5 and n < 10 then error('x') end end end " +
                    "task.every(1, f('a')) players.unseated:connect(f('c'))");
                Play(rig, 12);
                for (int i = 0; i < 12; i++)
                {
                    Raises(rig, 1);
                    rig.Idle();
                }
                Check.That(LuaNumber(pack, "a") >= 11, "the timer: " + LuaNumber(pack, "a") + "; " + rig.LastErrors());
                Check.Equal(12.0, LuaNumber(pack, "c"), "the connection");
                Check.Equal(0, Stops(rig), "stopped lines");
                return "";
            });

            const string hundred = "for i = 1, 100 do task.spawn(function() ran = (ran or 0) + 1 error('boom') end) end";

            Add(list, "ER3", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, hundred);
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                Check.Equal(100.0, LuaNumber(pack, "ran"), "ran");
                Check.Equal(0, Stops(rig), "stopped lines");
                return "";
            });

            Add(list, "ER4", () =>
            {
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir12("case", "", runtime: "1.1"));
                rig.Idle();
                Keep(rig, pack, hundred);
                Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                Check.That(pack.Info.Reason.StartsWith("5 errors in "), pack.Info.Reason);
                return "";
            });

            // Runs of one connection overlap: run n waits waits[n], and then fails unless n is good.
            (Rig, PackRuntime) Overlap(string waits, int good, int runs)
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local waits = {" + waits + "} players.unseated:connect(function() seq = (seq or 0) + 1 local n = seq " +
                    "task.wait(waits[n]) ended = (ended or 0) + 1 if n ~= " + good + " and n <= 6 then error('x') end print('went on') end)");
                Raises(rig, runs);
                rig.Idle();
                Play(rig, 4);
                Check.Equal((double)runs, LuaNumber(pack, "ended"), "ended; " + rig.LastErrors());
                return (rig, pack);
            }

            Add(list, "ER5", () =>
            {
                // The good run starts fifth and ends first: five errors follow it. The seventh is asleep when that happens.
                var (rig, pack) = Overlap("2, 2.1, 2.2, 2.3, 1, 2.4, 3", 5, 7);
                Check.Equal(1, Stops(rig), "stopped; " + rig.LastErrors());
                Check.Equal(2, rig.Host.LogCount("[case] went on"), "the good run and the one that was asleep");
                Raises(rig, 1);
                rig.Idle();
                Check.Equal(7.0, LuaNumber(pack, "seq"), "runs after it was stopped");
                // The good run starts last and ends before the fifth error: never five in a row.
                var (other, _) = Overlap("1, 1.1, 1.2, 1.3, 1.5, 1.4", 6, 6);
                Check.Equal(0, Stops(other), "stopped");
                return "";
            });

            Add(list, "ER6", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Sleep(rig, pack, 256, 1000);
                Keep(rig, pack, "players.unseated:connect(function() tries = (tries or 0) + 1 task.wait(1) end) " +
                    "task.every(0.5, function() timed = (timed or 0) + 1 task.wait(1) end)");
                for (int i = 0; i < 10; i++)
                {
                    Raises(rig, 1);
                    rig.Idle();
                }
                Play(rig, 7);
                Check.Equal(10.0, LuaNumber(pack, "tries"), "the connection; " + rig.LastErrors());
                Check.That(LuaNumber(pack, "timed") >= 10, "the timer: " + LuaNumber(pack, "timed"));
                Check.Equal(0, Stops(rig), "stopped lines");
                // Four errors and two aborts: an abort isn't an error in the row.
                Keep(rig, pack, "players.left:connect(function() n = (n or 0) + 1 if n == 5 or n == 6 or n == 8 then while true do end end " +
                    "error('x') end)");
                for (int i = 0; i < 6; i++)
                {
                    rig.S.RaisePlayer("player_left", 2, new PlayerInfo { Name = "B" });
                    rig.Idle();
                }
                Check.Equal(6.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(0, Stops(rig), "stopped after two aborts");
                rig.S.RaisePlayer("player_left", 2, new PlayerInfo { Name = "B" });
                rig.Idle();
                Check.Equal(1, Stops(rig), "the fifth error");
                Keep(rig, pack, "task.every(1, function() end) players.died:connect(function() while true do end end)");
                var scopes = pack.Scopes.ToList();
                rig.S.RaisePlayer("player_died", 2, new PlayerInfo { Name = "B" });
                rig.Idle();
                Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                foreach (var scope in scopes) CheckEmpty(scope, rig.S.Banners);
                Check.That(scopes.Count > 0 && pack.Scopes.Count == 0, "scopes of a faulted pack");
                Check.That(pack.Info.Reason.StartsWith("3 aborts in "), pack.Info.Reason);
                // Aborts more than 60 s apart don't add up (0, 31 and 62 s).
                rig = new Rig();
                pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.died:connect(function() while true do end end)");
                for (int i = 0; i < 3; i++)
                {
                    rig.S.RaisePlayer("player_died", 2, new PlayerInfo { Name = "B" });
                    rig.Idle();
                    rig.Host.Time += 31;
                }
                Check.Equal(PackState.Running, pack.Info.State, "aborts 31 s apart: " + rig.LastErrors());
                return "";
            });

            Add(list, "ER7", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "players.unseated:connect(function() n = (n or 0) + 1 for i = 1, 5 do pcall(error, 'x') " +
                    "pcall(task.spawn, 1) end end)");
                for (int i = 0; i < 10; i++)
                {
                    Raises(rig, 1);
                    rig.Idle();
                }
                Check.Equal(10.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(0, Stops(rig), "stopped lines");
                return "";
            });

            Add(list, "ER8", () =>
            {
                var rig = new Rig();
                var pack = Loaded12(rig, "case");
                Keep(rig, pack, "local t t = task.every(1, function() n = (n or 0) + 1 if n == 5 then t:cancel() end error('boom') end)");
                Play(rig, 9);
                Check.Equal(5.0, LuaNumber(pack, "n"), "runs; " + rig.LastErrors());
                Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("boom")), "error lines");
                Check.Equal(0, Stops(rig), "stopped lines");
                Check.Equal(0, rig.Host.Feeds.Count, "feed lines");
                Check.That(!rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), rig.LastErrors());
                Check.Equal(PackState.Running, pack.Info.State, rig.LastErrors());
                return "";
            });
        }
    }
}
