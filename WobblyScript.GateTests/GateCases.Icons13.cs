using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary><c>player:hide_icon</c> and <c>player:show_icon</c>: what goes to which PC, and that nobody stays hidden.</summary>
    internal static partial class GateCases
    {
        private sealed class IconRig
        {
            public readonly Rig Rig = new Rig();
            public readonly PackRuntime Pack;
            private int scopes;

            /// <summary>Player 0 on the host's PC, 1 and 2 together on PC 5, 3 on PC 6; all with a body. p0 to p3 in Lua.</summary>
            public IconRig()
            {
                Rig.Host.PlayerList.Clear();
                Rig.Host.AddPlayer(0, "Zed", true, primary: true);
                for (uint i = 1; i < 4; i++)
                {
                    Rig.Host.AddPlayer(i, "P" + i, false, primary: i != 2);
                    Rig.Host.OnPc(i, i < 3 ? 5u : 6u);
                }
                for (uint i = 0; i < 4; i++) Rig.Host.BodyIds[i] = (int)i + 1;
                Pack = Rig.Load("case", "");
            }

            public Scope Scope()
            {
                var scope = Open(Pack, "icons" + ++scopes);
                Run(scope, "p0 = players.find('0') p1 = players.find('1') p2 = players.find('2') p3 = players.find('3')");
                return scope;
            }

            public void Run(Scope scope, string code) => In(Rig, Pack, scope, code);
            public void Wait(double seconds) => Rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));
            public double Now => Rig.Host.Time;

            public List<(double At, string What, uint Id, uint Pc, ulong Stamp)> Since(int mark) => Rig.Host.IconSends.Skip(mark).ToList();
            public int Mark => Rig.Host.IconSends.Count;
            public int Count(int mark, string what, uint? pc = null) => Since(mark).Count(s => s.What == what && (pc == null || s.Pc == pc));
            public string Pcs(int mark, string what) => string.Join(",", Since(mark).Where(s => s.What == what).Select(s => s.Pc).Distinct().OrderBy(p => p));

            public void NewBody(uint id) => Rig.Host.BodyIds[id] += 10;

            public void StampsRise()
            {
                foreach (var pair in Rig.Host.IconSends.Where(s => s.Stamp > 0).GroupBy(s => (s.Id, s.Pc)))
                {
                    ulong last = 0;
                    foreach (var s in pair)
                    {
                        Check.That(s.Stamp > last, "stamp " + s.Stamp + " after " + last + " for player " + s.Id + " on PC " + s.Pc);
                        last = s.Stamp;
                    }
                }
            }
        }

        private static void Icons13Cases(List<GateCase> list)
        {
            // Hidden: blocked at once and every 2 s, with an empty name, and never on the player's own PC.
            Add(list, "HI1", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                r.Wait(1);
                Check.Equal(0, r.Mark, "sends before anybody asked");
                r.Run(a, "print('on', p1:hide_icon())");
                Logged(r.Rig, "on true");
                Check.Equal("6", r.Pcs(0, "block"), "blocked at once: not the player's own PC");
                Check.Equal("6", r.Pcs(0, "unname"), "the empty name with the block");
                Check.Equal(1, r.Count(0, "forget"), "the joiners' copy taken out");
                Check.Equal(1, r.Count(0, "host off"), "the host's screen");
                var first = r.Since(0).First(s => s.What == "block");
                Check.That(first.Stamp >= r.Rig.Host.NetClock() + 29_000, "the stamp is not 30 s ahead: " + first.Stamp);
                int mark = r.Mark;
                r.Wait(10);
                Check.That(r.Count(mark, "block") >= 4 && r.Count(mark, "block") <= 6, "blocks in 10 s: " + r.Count(mark, "block"));
                Check.Equal(r.Count(mark, "block"), r.Count(mark, "unname"), "an empty name with every block");
                var times = r.Since(mark).Where(s => s.What == "block").Select(s => s.At).ToList();
                Check.That(times.Zip(times.Skip(1), (x, y) => y - x).All(d => d > 1.9 && d < 2.1), "not every 2 s");
                Check.Equal(0, r.Count(0, "link") + r.Count(0, "name"), "showed while hidden");

                // a host player: every PC; a player of PC 6: PC 5 only, once for its two players
                mark = r.Mark;
                r.Run(a, "p0:hide_icon()");
                Check.Equal("5,6", r.Pcs(mark, "block"), "a host player is hidden from both PCs");
                mark = r.Mark;
                r.Run(a, "p3:hide_icon()");
                Check.Equal("5", r.Pcs(mark, "block"), "not PC 6, its own");
                Check.Equal(1, r.Since(mark).Count(s => s.What == "block" && s.Id == 3), "one per PC");
                r.StampsRise();
                return r.Count(0, "block") + " blocks";
            });

            // A new body: blocked and unnamed at once, the name again at 0.25, 0.5 and 1 s. A joiner is blocked at once.
            Add(list, "HI2", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                r.Run(a, "p1:hide_icon()");
                r.Wait(2.2);
                int mark = r.Mark;
                double from = r.Now;
                r.NewBody(1);
                r.Wait(1.5);
                Check.Equal(1, r.Count(mark, "forget"), "forget on a new body");
                Check.That(r.Count(mark, "host off") >= 1, "the host's screen on a new body");
                var names = r.Since(mark).Where(s => s.What == "unname").Select(s => Math.Round(s.At - from, 2)).ToList();
                foreach (var at in new[] { 0.0, 0.25, 0.5, 1.0 })
                    Check.That(names.Any(n => n > at - 0.001 && n < at + 0.05), "no empty name at " + at + ": " + string.Join(" ", names));
                Check.That(r.Since(mark).Any(s => s.What == "block" && s.At - from < 0.05), "no block at once");
                Check.Equal("6", r.Pcs(mark, "unname"), "never to the player's own PC");

                r.Wait(2);
                mark = r.Mark;
                r.Rig.Host.AddPlayer(4, "P4", false, primary: true);
                r.Rig.Host.OnPc(4, 7);
                r.Rig.Frame();
                Check.Equal(1, r.Count(mark, "block", 7), "a joiner blocked at once");
                Check.Equal(1, r.Count(mark, "unname", 7), "and unnamed");

                // the same PC number with another first player
                r.Wait(0.1);
                r.Rig.Host.RemovePlayer(3);
                r.Rig.Host.AddPlayer(6, "P3 again", false, primary: true);
                r.Rig.Host.OnPc(6, 6);
                mark = r.Mark;
                r.Rig.Frame();
                Check.Equal(1, r.Count(mark, "block", 6), "a PC that joined again under its old number");
                r.StampsRise();
                return "ok";
            });

            // Holders add up; the last one's show sends name, then character, to every other PC, and then it's quiet.
            Add(list, "HI3", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                var b = r.Scope();
                r.Run(a, "print('free', p1:show_icon())");
                Logged(r.Rig, "free true");
                Check.Equal(0, r.Mark, "show without hide sends nothing");

                int ends = a.Ends.Count;
                r.Run(a, "for i = 1, 100 do p1:hide_icon() end");
                Check.Equal(1, r.Count(0, "block"), "asked 100 times");
                Check.Equal(ends + 1, a.Ends.Count, "undo actions");
                r.Run(b, "p1:hide_icon()");
                r.Wait(40);
                r.Run(a, "p1:show_icon()");
                r.Wait(3);
                Check.Equal(0, r.Count(0, "link") + r.Count(0, "name"), "shown while the other holds");

                int mark = r.Mark;
                r.Pack.EndScope(b, "test", false);
                var sent = r.Since(mark);
                Check.Equal("name,link", string.Join(",", sent.Where(s => s.Pc == 6).Select(s => s.What)), "in the call that ended the scope");
                Check.Equal(1, r.Count(mark, "putback"), "for later joiners");
                Check.Equal(1, r.Count(mark, "host on"), "the host's screen");
                Check.That(sent.All(s => s.Pc != 5), "sent to the player's own PC");
                r.Wait(20);
                Check.Equal(1, r.Count(mark, "link"), "no resend to a PC that was there long before");

                // the watch is over once the clock is past the stamps: a new body is the game's then
                r.Wait(20);
                mark = r.Mark;
                r.NewBody(1);
                r.Wait(1);
                Check.Equal(0, r.Since(mark).Count, "sends after the watch");
                r.StampsRise();
                return "ok";
            });

            // Nobody stays hidden: a scope's end, a pack stopped for an error, StopAll and a reload all show, and the watch lives on.
            Add(list, "HI4", () =>
            {
                foreach (var how in new[] { "show_icon", "scope", "fault", "stop", "reload" })
                {
                    var r = new IconRig();
                    var a = r.Scope();
                    r.Run(a, "p1:hide_icon() p3:hide_icon()");
                    r.Wait(3);
                    int mark = r.Mark;
                    if (how == "show_icon") r.Run(a, "p1:show_icon() p3:show_icon()");
                    else if (how == "scope") r.Pack.EndScope(a, "test", false);
                    else if (how == "stop") r.Rig.S.StopAll("test", true);
                    else if (how == "reload") r.Rig.S.UnloadAll("test");
                    else
                    {
                        r.Run(a, "task.every(0.1, function() while true do end end)");
                        for (int i = 0; i < 5000 && r.Pack.Info.State != PackState.Faulted; i++) r.Rig.Frame();
                        Check.Equal(PackState.Faulted, r.Pack.Info.State, "the pack: " + r.Rig.LastErrors());
                    }
                    Check.Equal("6", string.Join(",", r.Since(mark).Where(s => s.What == "link" && s.Id == 1).Select(s => s.Pc).Distinct()), how + ": player 1");
                    Check.Equal("5", string.Join(",", r.Since(mark).Where(s => s.What == "link" && s.Id == 3).Select(s => s.Pc).Distinct()), how + ": player 3");
                    Check.Equal(2, r.Since(mark).Count(s => s.What == "name"), how + ": names");

                    r.Wait(5);
                    mark = r.Mark;
                    r.NewBody(1);
                    r.Wait(0.5);
                    Check.Equal("name,link", string.Join(",", r.Since(mark).Where(s => s.Id == 1 && s.Pc == 6).Select(s => s.What)), how + ": a new body in the watch");
                    Check.Equal(1, r.Since(mark).Count(s => s.What == "host on"), how + ": the host's screen");
                    Check.Equal(0, r.Count(mark, "block"), how + ": blocked again");
                    r.StampsRise();
                }
                return "5 ends";
            });

            // A PC that joined less than 30 s before the show gets it again after 6 and 15 s, unless the player is hidden again.
            Add(list, "HI5", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                r.Run(a, "p1:hide_icon()");
                r.Wait(35);
                r.Rig.Host.AddPlayer(4, "P4", false, primary: true);
                r.Rig.Host.OnPc(4, 7);
                r.Wait(10);
                int mark = r.Mark;
                double from = r.Now;
                r.Run(a, "p1:show_icon()");
                r.Wait(25);
                var late = r.Since(mark).Where(s => s.What == "link" && s.Pc == 7).Select(s => Math.Round(s.At - from)).ToList();
                Check.Equal("0 6 15", string.Join(" ", late), "to the joiner");
                Check.Equal(3, r.Count(mark, "name", 7), "the name with each");
                Check.Equal(1, r.Count(mark, "link", 6), "once to the PC that was there");

                r = new IconRig();
                a = r.Scope();
                r.Run(a, "p1:hide_icon()");
                r.Wait(1);
                r.Run(a, "p1:show_icon()");
                r.Wait(2);
                r.Run(a, "p1:hide_icon()");
                mark = r.Mark;
                r.Wait(20);
                Check.Equal(0, r.Count(mark, "link") + r.Count(mark, "name"), "resent while hidden again");
                r.Wait(20);
                mark = r.Mark;
                r.Run(a, "p1:show_icon()");
                r.Wait(3);
                Check.Equal(1, r.Count(mark, "link"), "a resend from before the second hiding");
                r.StampsRise();
                return "ok";
            });

            // No body at the show, a send that fails, a player or a PC that leaves, and the world's end.
            Add(list, "HI6", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                r.Run(a, "p1:hide_icon()");
                r.Wait(40);
                r.Rig.Host.BodyIds.Remove(1);
                int mark = r.Mark;
                r.Run(a, "p1:show_icon()");
                r.Wait(40);
                Check.Equal(1, r.Count(mark, "name"), "the name once while there's no body");
                Check.Equal(0, r.Count(mark, "link") + r.Count(mark, "putback"), "a character without a body");
                r.Rig.Host.BodyIds[1] = 99;
                mark = r.Mark;
                r.Wait(1);
                Check.Equal(1, r.Count(mark, "link"), "sent when the body came");
                Check.Equal(1, r.Count(mark, "putback"), "and for joiners");

                r.Run(a, "p1:hide_icon()");
                r.Wait(1);
                r.Rig.Host.LinkFails = 3;
                mark = r.Mark;
                double from = r.Now;
                r.Run(a, "p1:show_icon()");
                r.Wait(3);
                var at = r.Since(mark).Where(s => s.What == "link").Select(s => s.At - from).ToList();
                Check.That(at.Count == 1 && at[0] > 0.55 && at[0] < 0.75, "the fourth try, 0.2 s apart: " + string.Join(" ", at));

                r.Run(a, "p1:hide_icon()");
                r.Wait(1);
                r.Rig.Host.LinkFails = 5;
                mark = r.Mark;
                r.Run(a, "p1:show_icon()");
                r.Wait(3);
                Check.Equal(0, r.Count(mark, "link"), "a sixth try");
                Check.That(r.Rig.Host.Logged("failed 5 times"), "not said");

                // the player leaves
                r.Run(a, "p1:hide_icon()");
                r.Rig.Host.RemovePlayer(1);
                mark = r.Mark;
                r.Wait(5);
                r.Pack.EndScope(a, "test", false);
                Check.Equal(0, r.Since(mark).Count, "sends for who left");

                // a PC leaves while its show is owed: the others still get theirs and the watch ends
                a = r.Scope();
                r.Run(a, "p0:hide_icon()");
                r.Rig.Host.BodyIds.Remove(0);
                r.Run(a, "p0:show_icon()");
                r.Rig.Host.RemovePlayer(3);
                r.Wait(1);
                r.Rig.Host.BodyIds[0] = 50;
                mark = r.Mark;
                r.Wait(45);
                Check.Equal("5", r.Pcs(mark, "link"), "to PC 5 only");
                r.NewBody(0);
                mark = r.Mark;
                r.Wait(1);
                Check.Equal(0, r.Since(mark).Count, "the watch didn't end");

                // the world ends
                a = r.Scope();
                r.Run(a, "p0:hide_icon()");
                r.Rig.S.StopAll("world unloading", true);
                r.Rig.S.Icons.Clear();
                mark = r.Mark;
                r.NewBody(0);
                r.Wait(3);
                Check.Equal(0, r.Since(mark).Count, "sends after the world ended");
                r.StampsRise();
                return "ok";
            });

            // One PC's send throws: the others get theirs. The refusals.
            Add(list, "HI7", () =>
            {
                var r = new IconRig();
                var a = r.Scope();
                r.Rig.Host.IconThrows.Add(5);
                r.Run(a, "print('on', p0:hide_icon())");
                Logged(r.Rig, "on true");
                r.Wait(5);
                Check.That(r.Count(0, "block", 6) >= 2, "the other PC");
                int mark = r.Mark;
                r.Run(a, "p0:show_icon()");
                Check.Equal("6", r.Pcs(mark, "link"), "the other PC's show");
                Check.Equal(1, r.Count(mark, "host on"), "the host's screen");
                Check.Equal(1, r.Rig.Host.LogCount("hiding or showing a player's icon failed"), "log lines");
                Check.Equal(PackState.Running, r.Pack.Info.State, "the pack's state");
                r.Rig.Host.IconThrows.Clear();

                r = new IconRig();
                a = r.Scope();
                r.Rig.Host.IconsOk = false;
                Says(r.Rig, r.Pack, "players.find('1'):hide_icon()", "false not available right now");
                Check.Equal(0, r.Mark, "sends when not available");
                r.Rig.Host.IconsOk = true;
                r.Run(a, "p1:hide_icon()");
                r.Rig.Host.IconsOk = false;
                mark = r.Mark;
                r.Run(a, "p1:show_icon()");
                Check.Equal(1, r.Count(mark, "link"), "showing doesn't ask");
                r.Rig.Host.IconsOk = true;

                mark = r.Mark;
                r.Rig.Host.IsAuthority = false;
                Says(r.Rig, r.Pack, "players.find('3'):hide_icon()", "false not the host");
                Says(r.Rig, r.Pack, "players.find('3'):show_icon()", "false not the host");
                r.Rig.Host.IsAuthority = true;
                var ended = Open(r.Pack, "ended");
                ended.Ended = true;
                r.Run(ended, "print('after', players.find('3'):hide_icon())");
                Logged(r.Rig, "after false the mode or script has ended");
                r.Run(a, "gone = players.find('3')");
                r.Rig.Host.RemovePlayer(3);
                Says(r.Rig, r.Pack, "(function() local p = players.find('3') return p == nil end)()", "true");
                r.Run(a, "print('gone', gone:hide_icon())");
                Logged(r.Rig, "gone false player left");
                Errors(r.Rig, r.Pack, "players.find('1'):hide_icon(true)", "takes no arguments");
                Errors(r.Rig, r.Pack, "players.find('1'):show_icon(1)", "takes no arguments");
                Errors(r.Rig, r.Pack, "players.find('1').hide_icon()", "call it with ':' like player:hide_icon()");
                return "ok";
            });
        }
    }
}
