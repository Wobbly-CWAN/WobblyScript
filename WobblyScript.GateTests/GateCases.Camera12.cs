using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // player:set_camera.
    internal static partial class GateCases
    {
        private const string Fixed = "p:set_camera('fixed', position.new(0, 5, 0), position.new(0, 1, 10))";
        private const string FixedCall = "view 2 0 5 0 > 0 1 10";

        /// <summary>The camera calls since the last read.</summary>
        private static string Views(Movers m)
        {
            var calls = string.Join(", ", m.Host.ViewCalls);
            m.Host.ViewCalls.Clear();
            return calls;
        }

        private static void For(Movers m, double seconds) => m.Rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));

        // Movers, with player 3 "Cat" as q.
        private static Movers Watchers(params (string Id, string Runtime)[] packs)
        {
            var m = new Movers(packs.Length > 0 ? packs : new[] { ("a", "1.2") });
            m.Host.AddPlayer(3, "Cat", false);
            foreach (var id in packs.Length > 0 ? packs.Where(p => p.Runtime == "1.2").Select(p => p.Id) : new[] { "a" })
                m.Run(id, "q = players.all()[3]");
            return m;
        }

        private static void Camera12(List<GateCase> list)
        {
            Add(list, "CM1", () =>
            {
                var m = Watchers();
                m.Run("a", "log.info('a', " + Fixed + ")");
                Said(m.Rig, "a true");
                Check.Equal(FixedCall, Views(m), "one call");
                Check.Equal(1, m.Host.Signs.Count, "signs");
                For(m, 3);
                Check.Equal("", Views(m), "while it shows");
                m.Run("a", "p:set_camera('fixed', q.position, p.position)");
                Check.That(Views(m).StartsWith("view 2 "), "from and at of players' positions");
                return "one sign, one set";
            });

            Add(list, "CM2", () =>
            {
                var m = Watchers();
                m.Host.AddPlayer(4, "Dan", false);
                m.Run("a", "for _, x in ipairs(players.all()) do x:set_camera('fixed', position.new(0, 5, 0), position.new(0, 1, 10)) end");
                Check.Equal(4, m.Host.ViewCalls.Count, "calls");
                Check.Equal(1, m.Host.Signs.Count, "signs");
                return "";
            });

            Add(list, "CM3", () =>
            {
                var m = Watchers();
                m.Run("a", Fixed);
                m.Run("a", "p:set_camera('fixed', position.new(1, 5, 0), position.new(0, 1, 10))");
                Check.Equal(2, m.Host.Signs.Count, "both at first");
                For(m, 0.9);
                Check.Equal(2, m.Host.Signs.Count, "before 1 s");
                For(m, 0.2);
                Check.Equal(1, m.Host.Signs.Count, "after 1 s");
                return "";
            });

            Add(list, "CM4", () =>
            {
                string Back(string onStart, Action<Movers, PackRuntime> end)
                {
                    var m = Watchers();
                    m.Rig.Approved.Add("case/players.control");
                    var pack = m.Rig.Load12("case", "modes.register{ id='m', on_start=function() local p = players.all()[2] " + Fixed + " " +
                        onStart + " end }", Permits("players.control"));
                    m.Rig.S.RequestMode("case:m");
                    m.Rig.Run(3);
                    end(m, pack);
                    var calls = Views(m);
                    For(m, 1.2);
                    return calls + "; signs " + m.Host.Signs.Count;
                }

                const string back = FixedCall + ", view 2 own; signs 0";
                Check.Equal(back, Back("task.wait(100)", (m, pack) =>
                {
                    Check.Equal(FixedCall, string.Join(", ", m.Host.ViewCalls), "given back early");
                    m.Rig.S.RequestMode("none");
                    m.Rig.Frame();
                }), "mode end");
                Check.Equal(back, Back("error('x')", (m, pack) => { }), "error in on_start");
                Check.Equal(back, Back("task.wait(100)", (m, pack) => pack.Fault("test")), "pack dropped");
                Check.Equal(back, Back("modes.stop()", (m, pack) => { }), "modes.stop");

                var by = Watchers();
                by.Run("a", Fixed + " log.info('a', p:set_camera('player'))");
                Said(by.Rig, "a true");
                Check.Equal(FixedCall + ", view 2 own", Views(by), "by the call, in the frame");
                For(by, 1.2);
                Check.Equal(0, by.Host.Signs.Count, "signs");

                var still = Watchers();
                still.Run("a", Fixed);
                still.Pack("a").Fault("test");
                still.Host.Time += 1.2;
                still.Host.PumpViews();
                Check.Equal(0, still.Host.Signs.Count, "without a tick of the pack");
                return "own camera at once, the sign 1 s later";
            });

            Add(list, "CM5", () =>
            {
                var m = Watchers();
                m.Run("a", Fixed);
                Views(m);
                For(m, 2);
                Check.That(m.Host.ViewLooks >= 3 && m.Host.ViewLooks <= 4, "looks in 2 s: " + m.Host.ViewLooks);
                m.Host.ViewTaken.Add(2);
                For(m, 0.6);
                Check.Equal(FixedCall, Views(m), "set again");

                for (double end = m.Host.Time + 2; m.Host.Time < end;)
                {
                    m.Host.ViewTaken.Add(2);
                    m.Rig.Frame();
                }
                Check.That(m.Host.ViewCalls.Count >= 3 && m.Host.ViewCalls.Count <= 4, "every 0.5 s: " + Views(m));
                return "";
            });

            Add(list, "CM6", () =>
            {
                var m = Watchers();
                m.Run("a", "log.info('a', p:set_camera('player', q))");
                Said(m.Rig, "a true");
                Check.Equal("view 2 watches 3", Views(m), "watching");
                m.Host.RemovePlayer(3);
                m.Rig.S.PlayerGone(3);
                Check.Equal("view 2 own", Views(m), "the watched one left");
                For(m, 2);
                Check.Equal("", Views(m), "later");
                return "";
            });

            Add(list, "CM7", () =>
            {
                var m = Watchers(("a", "1.2"), ("b", "1.2"));
                m.Run("a", Fixed);
                m.Run("b", "p:set_camera('player', q)");
                Check.Equal(FixedCall + ", view 2 watches 3", Views(m), "the newest shows");
                m.Run("b", "p:set_camera('player')");
                Check.Equal(FixedCall, Views(m), "the other one's again");
                m.Run("b", "p:set_camera('player', q)");
                Views(m);
                m.Run("a", "p:set_camera('player')");
                Check.Equal("", Views(m), "an older one goes unseen");
                m.Run("b", "p:set_camera('player')");
                Check.Equal("view 2 own", Views(m), "none left");
                return "";
            });

            Add(list, "CM8", () =>
            {
                var m = Watchers();
                var rig = m.Rig;
                var pack = m.Pack("a");
                Keep(rig, pack, "p = players.all()[2] q = players.all()[3] a = position.new(0, 5, 0) b = position.new(0, 1, 10)");
                Errors(rig, pack, "p:set_camera()", "set_camera");
                Errors(rig, pack, "p:set_camera('top')", "the mode is");
                Errors(rig, pack, "p:set_camera('free')", "isn't built yet");
                Errors(rig, pack, "p:set_camera('fixed', a)", "needs from and at");
                Errors(rig, pack, "p:set_camera('fixed', a, a:offset(0, 0.05, 0))", "closer than 0.1 m");
                Errors(rig, pack, "p:set_camera('fixed', q, b)", "not a player");
                Errors(rig, pack, "p:set_camera('player', a)", "a player");
                Errors(rig, pack, "p:set_camera('fixed', a, b, 1)", "takes 3 arguments, got 4");
                Keep(rig, pack, "r, why = p:set_camera('fixed', nil, b)");
                Says(rig, pack, "tostring(r) .. ' ' .. why", "false no position");
                Says(rig, pack, "p:set_camera('fixed', a, position.new(0, 0, 1e9))", "false position out of range");

                m.Host.IsAuthority = false;
                Says(rig, pack, "p:set_camera('player')", "false not the host");
                m.Host.IsAuthority = true;
                Check.Equal("", Views(m), "refused");

                m.Host.ViewAnswer = "not available right now";
                Says(rig, pack, "p:set_camera('player', q)", "false not available right now");
                Check.Equal("view 2 watches 3, view 2 own", Views(m), "nothing before");
                In(rig, pack, Open(pack, "keeps"), Fixed);
                Views(m);
                m.Host.ViewAnswer = "not available right now";
                In(rig, pack, Open(pack, "other"), "log.info('a', p:set_camera('player', q))");
                Said(rig, "a false not available right now");
                Check.That(Views(m).StartsWith("view 2 watches 3, view 2 0 5 0"), "the one before is asked again");

                In(rig, pack, Open(pack, "late"), "p:set_camera('player', q)");
                Views(m);
                m.Host.ViewDone.Last()("not available right now");
                Check.That(rig.Host.Logs.Any(l => l.Contains("player:set_camera: Bob's camera couldn't be set")), "a log line");
                Check.Equal(FixedCall, Views(m), "the one below");

                for (int i = 1; i <= 4; i++) Says(rig, pack, "p:set_camera('fixed', a, position.new(" + i + ", 1, 10))", "true");
                Says(rig, pack, "p:set_camera('fixed', a, position.new(9, 1, 10))", "false too fast");
                Says(rig, pack, "q:set_camera('fixed', a, position.new(4, 1, 10))", "true");
                For(m, 1.1);
                Says(rig, pack, "p:set_camera('fixed', a, position.new(9, 1, 10))", "true");

                m.Host.RemovePlayer(3);
                Says(rig, pack, "p:set_camera('player', q)", "false player left");
                Says(rig, pack, "q:set_camera('player')", "false player left");

                var ended = Open(pack, "ended");
                In(rig, pack, ended, "go = function() log.info('e', " + Fixed + ") end");
                Views(m);
                pack.EndScope(ended, "over", false);
                Views(m);
                In(rig, pack, ended, "go()");
                Said(rig, "e false the mode or script has ended");

                var other = new Rig();
                var plain = other.Start(Rig.Dir12("case", ""));
                other.Host.AddPlayer(2, "Bob", false);
                Says(other, plain, "select(2, players.all()[1]:set_camera('player'))", "not allowed");
                return "errors and reasons";
            });

            Add(list, "CM9", () =>
            {
                var m = Watchers();
                m.Run("a", Fixed);
                Views(m);
                m.Host.RemovePlayer(2);
                m.Rig.S.PlayerGone(2);
                For(m, 1.2);
                Check.Equal("", Views(m), "calls for them");
                Check.Equal(0, m.Host.Signs.Count, "signs");
                return "";
            });

            Add(list, "CM10", () =>
            {
                var m = Watchers(("a", "1.2"), ("old", "1.1"));
                Says(m.Rig, m.Pack("old"), "(pcall(function() players.all()[2]:set_camera('player') end))", "false");
                Check.Equal("", Views(m), "calls");
                return "";
            });
        }
    }
}
