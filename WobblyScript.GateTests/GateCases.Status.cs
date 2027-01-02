using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // players.status and player:status. Player 1 is the host, player 2 joined.
    internal static partial class GateCases
    {
        private static (Rig, PackRuntime, Scope) Status2(bool toolkit = true)
        {
            var rig = With(2);
            if (!toolkit) rig.Host.NoToolkit.Add(2);
            var pack = rig.Load("case", "");
            var scope = Open(pack, "status");
            Play(rig, 6);      // past the wait for a first banner
            return (rig, pack, scope);
        }

        // What the toolkit's displays got, as id and line.
        private static string Drawn(Rig rig) =>
            string.Join(" ", rig.Host.Statuses.Select(s => s.Id + ":" + (s.Text ?? "nil")));

        private static void Status(List<GateCase> list)
        {
            Add(list, "SL1", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('Score 1')");
                Play(rig, 5);
                Check.Equal("1:Score 1 / 2:Score 1", Drawn(rig) + " / " + Sent(rig), "a line and a banner");
                In(rig, pack, s, "players.status('Score 1')");
                Play(rig, 5);
                Check.Equal("1:Score 1 / 2:Score 1", Drawn(rig) + " / " + Sent(rig), "the same text again");
                In(rig, pack, s, "players.status('a')");
                In(rig, pack, s, "players.status('b')");
                In(rig, pack, s, "players.status('a')");
                Play(rig, 5);
                Check.Equal("1:Score 1 1:a / 2:Score 1 2:a", Drawn(rig) + " / " + Sent(rig), "back before the gap ended");
                return "";
            });

            Add(list, "SL2", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('all') p = players.find('2') p:status('you')");
                Play(rig, 1);
                In(rig, pack, s, "players.status('new')");
                Play(rig, 1);
                Check.Equal("1:all 2:you 1:new", Drawn(rig), "their own wins");
                In(rig, pack, s, "p:status(nil)");
                Play(rig, 1);
                Check.Equal("1:all 2:you 1:new 2:new", Drawn(rig), "the common one is back");
                return "";
            });

            Add(list, "SL3", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "task.spawn(function() for i = 1, 20 do players.status('s' .. i) task.wait(0.09) end end)");
                Play(rig, 10);
                var lines = rig.Host.Statuses;
                Check.That(lines.Count <= 5 && lines.Last().Text == "s20", "lines: " + Drawn(rig));
                Check.Equal("2:s1 2:s20", Sent(rig), "banners");
                return lines.Count + " lines";
            });

            Add(list, "SL4", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('hi')");
                Play(rig, 10);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.AddPlayer(4, "P4", false);
                rig.Host.NoToolkit.Add(4);
                Play(rig, 0.8);
                Check.Equal("1:hi 2:hi 3:hi / ", Drawn(rig) + " / " + Sent(rig), "the line at once, no banner yet");
                Play(rig, 12);
                Check.Equal("4:hi", Sent(rig), "one banner");
                return "";
            });

            Add(list, "SL5", () =>
            {
                foreach (var older in new[] { true, false })
                {
                    var rig = With(2);
                    rig.Host.NoToolkit.Add(2);
                    var pack = rig.Load("case", (older ? "players.status('pack') " : "") +
                        "modes.register{ id = 'm', on_start = function() players.status('mode') end }");
                    Play(rig, 6);
                    SwitchTo(rig, "case:m");
                    Play(rig, 5);
                    SwitchTo(rig, "none");
                    Play(rig, 5);
                    Check.Equal(older ? "1:pack 1:mode 1:pack" : "1:mode 1:nil", Drawn(rig), "lines");
                    Check.Equal(older ? "2:pack 2:mode 2:pack" : "2:mode", Sent(rig), "banners");
                }
                return "";
            });

            Add(list, "SL6", () =>
            {
                var rig = With(2);
                rig.Load("a", "players.status('A')");
                Play(rig, 1);
                var b = rig.Load("b", "players.status('B')");
                Play(rig, 1);
                b.Stop("test", false);
                Play(rig, 1);
                Check.Equal("1:A 2:A 1:B 2:B 1:A 2:A", Drawn(rig), "lines");
                return "";
            });

            Add(list, "SL7", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "local p = players.find('2') for _, t in ipairs{ 'a', 'b', 'c', 'd' } do p:banner(t) end p:status('s')");
                Play(rig, 25);
                Check.Equal("2:a 2:b 2:c 2:d 2:s", Sent(rig), "the script's own first, none lost");
                return "";
            });

            Add(list, "SL8", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NotReady.Add(2);
                In(rig, pack, s, "players.status('x')");
                Play(rig, 2.5);
                rig.Host.NotReady.Remove(2);
                Play(rig, 8);
                Check.Equal("1:x 2:x / ", Drawn(rig) + " / " + Sent(rig), "a line and no banner");
                return "";
            });

            Add(list, "SL9", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "p = players.find('2') long = string.rep('x', 200) players.status(color.text(color.red, long))");
                Play(rig, 5);
                var x = new string('x', 200);
                Check.Equal("1:" + x, Drawn(rig), "the line without its colour");
                var banner = rig.Host.Banners.Single().Text;
                Check.Equal(x, banner, "too long for the banner with its colour");
                Refuses(rig, pack, "players.status(long .. 'y')", "players.status: 201 characters, at most 200. Shorten it");
                Refuses(rig, pack, "players.status(string.rep(color.text(color.red, 'a'), 60))",
                    "bytes with its colour tags, at most 1,000. Shorten it or use fewer colours");
                Refuses(rig, pack, "players.status('')", "players.status: the text is empty; players.status(nil) takes the line away");
                Refuses(rig, pack, "p:status(color.text(color.red, ''))", "player.status: the text is empty; player:status(nil) takes the line away");
                Refuses(rig, pack, "players.status(p, 'a')", "players.status(text) is for everyone, use player:status(text) for one");
                rig.Host.Statuses.Clear();
                In(rig, pack, s, "players.status('two\\r\\nlines')");
                Play(rig, 1);
                In(rig, pack, s, "players.status(7)");
                Play(rig, 1);
                In(rig, pack, s, "players.status(nil)");
                Play(rig, 1);
                Check.Equal("1:two lines 1:7 1:nil", Drawn(rig), "a line break, a number, nil");
                return "";
            });

            Add(list, "SL10", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('x') players.find('2'):status('own')");
                Play(rig, 5);
                rig.Host.RemovePlayer(2);
                Play(rig, 1);
                Check.Equal(1, rig.S.Statuses.Count, "texts after they left");
                rig.S.StopAll("test", true);
                Check.Equal("1:x 1:nil", Drawn(rig), "the line is taken away");
                Check.Equal(0, rig.S.Statuses.Count, "texts after the stop");

                (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('x')");
                Play(rig, 5);
                rig.S.UnloadAll("test");
                pack = rig.Load("case", "players.status('x')");
                Play(rig, 6);
                Check.Equal("2:x 2:x", Sent(rig), "nothing is remembered");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "local ok, why = players.status('y') return tostring(ok) .. ' ' .. why", "false not the host", "answer");
                return "";
            });

            Add(list, "SL11", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "p = players.find('2')");
                rig.Host.RemovePlayer(2);
                Says(rig, pack, "local ok, why = p:status('a') return tostring(ok) .. ' ' .. why", "false player left", "after they left");
                return "";
            });

            Add(list, "SL12", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('one')");
                Play(rig, 5);
                rig.Host.NoToolkit.Remove(2);      // their hello arrives
                Play(rig, 1);
                In(rig, pack, s, "players.status('two')");
                Play(rig, 5);
                Check.Equal("1:one 2:one 1:two 2:two / 2:one", Drawn(rig) + " / " + Sent(rig), "the line as soon as their PC can");
                return "";
            });

            Add(list, "SL13", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NotReady.Add(2);
                In(rig, pack, s, "players.status('one')");
                Play(rig, 10);
                Check.Equal("", Sent(rig), "no banner while not ready");
                rig.Host.NotReady.Remove(2);
                rig.Host.NoToolkit.Add(2);         // the toolkit gave up waiting
                Play(rig, 5);
                In(rig, pack, s, "players.status('two')");
                Play(rig, 5);
                Check.Equal("1:one 1:two / 2:one 2:two", Drawn(rig) + " / " + Sent(rig), "banners");
                return "";
            });

            Add(list, "SL14", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NotReady.Add(2);
                In(rig, pack, s, "players.status('all') players.find('2'):status('own')");
                Play(rig, 2);
                rig.Host.RemovePlayer(2);
                Play(rig, 1);
                rig.Host.NotReady.Remove(2);
                In(rig, pack, s, "players.status('later')");
                Play(rig, 10);
                Check.Equal("1:all 1:later /  / 1", Drawn(rig) + " / " + Sent(rig) + " / " + rig.S.Statuses.Count,
                    "nothing for them, their own text gone");
                return "";
            });

            // The toolkit counts colour tags when it cuts a banner.
            Add(list, "SL15", () =>
            {
                var (rig, pack, s) = Status2(false);
                string Tagged(int length) => "<color=red>" + new string('a', length - 19) + "</color>";
                var far = string.Concat(Enumerable.Repeat("<color=red>a</color>", 40));
                In(rig, pack, s, "players.banner('" + Tagged(200) + "')");
                Play(rig, 5);
                In(rig, pack, s, "players.find('2'):banner('" + Tagged(201) + "')");
                Play(rig, 5);
                In(rig, pack, s, "players.status('" + far + "')");
                Play(rig, 5);
                In(rig, pack, s, "players.status('" + Tagged(20) + "')");
                Play(rig, 5);
                Check.Equal(string.Join("|", Tagged(200), new string('a', 182), new string('a', 40), Tagged(20)),
                    string.Join("|", rig.Host.Banners.Select(b => b.Text)), "exactly at, one over, far over");
                return "";
            });

            // A banner is the whole PC's: two players on one PC without toolkit get the common text once, their own each.
            Add(list, "SL16", () =>
            {
                var (rig, pack, s) = Status2(false);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.NoToolkit.Add(3);
                rig.Host.OnPc(2, 7);
                rig.Host.OnPc(3, 7);
                Play(rig, 6);
                In(rig, pack, s, "players.status('all')");
                Play(rig, 5);
                Check.Equal("2:all", Sent(rig), "the common text");
                In(rig, pack, s, "players.find('3'):status('you')");
                Play(rig, 5);
                Check.Equal("2:all 3:you", Sent(rig), "their own");
                In(rig, pack, s, "players.find('2'):status('me') players.find('3'):status(nil)");
                Play(rig, 5);
                Check.Equal("2:all 3:you 2:me 3:all", Sent(rig), "the common text through the second player");
                return "";
            });

            Add(list, "SL17", () =>
            {
                var (rig, pack, s) = Status2(false);
                foreach (var text in new[] { "'Hide!'", "nil", "'Hide!'" })
                {
                    In(rig, pack, s, "players.status(" + text + ")");
                    Play(rig, 12);
                }
                Check.Equal("2:Hide! 2:Hide!", Sent(rig), "taken away, then the same text again");
                return "";
            });

            Add(list, "SL18", () =>
            {
                var (rig, pack, s) = Status2(false);
                rig.Host.StatusCalls = 0;
                In(rig, pack, s, "n = 0 task.every(0.01, function() n = n + 1 players.status('n' .. n) end)");
                Play(rig, 10);
                Check.That(rig.Host.StatusCalls <= 42, "calls in 10 s for two players: " + rig.Host.StatusCalls);
                Check.Equal(3, rig.Host.Banners.Count, "banners");
                return rig.Host.StatusCalls + " calls";
            });

            // A text for the whole PC counts as seen by the player who was skipped: their own, set again, is news.
            Add(list, "SL19", () =>
            {
                var (rig, pack, s) = Status2(false);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.NoToolkit.Add(3);
                rig.Host.OnPc(2, 7);
                rig.Host.OnPc(3, 7);
                Play(rig, 6);
                foreach (var code in new[] { "players.status('score')", "players.find('3'):status('it')",
                    "players.find('3'):status(nil)", "players.find('3'):status('it')" })
                {
                    In(rig, pack, s, code);
                    Play(rig, 12);
                }
                Check.Equal("2:score 3:it 3:it", Sent(rig), "their own text a second time");
                return "";
            });

            // A send that fails is tried again a second later, not in the next frame.
            Add(list, "SL20", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.StatusRefusal = "SendFailed";
                rig.Host.StatusCalls = 0;
                In(rig, pack, s, "players.status('x')");
                Play(rig, 2.5);
                Check.Equal(6, rig.Host.StatusCalls, "line tries in 2.5 s, two players");
                Play(rig, 10);
                Check.Equal(10, rig.Host.StatusCalls, "and then no more");
                Check.Equal("1:x 2:x", Sent(rig), "banners instead");

                (rig, pack, s) = Status2(false);
                rig.Host.BannerRefusal = "SendFailed";
                In(rig, pack, s, "players.status('x')");
                Play(rig, 2.5);
                Check.Equal(3, rig.Host.Banners.Count, "banner tries in 2.5 s");
                Play(rig, 10);
                Check.Equal(5, rig.Host.Banners.Count, "and then no more");
                return "";
            });
            StatusClocks(list);
        }

        // The texts of one player's toolkit line, and their banners.
        private static List<string> Lines(Rig rig, uint id) => rig.Host.Statuses.Where(s => s.Id == id).Select(s => s.Text ?? "nil").ToList();
        private static List<string> Got(Rig rig, uint id) => rig.Host.Banners.Where(b => b.Target == id).Select(b => b.Text).ToList();
        private static string Texts3(IEnumerable<string> texts) => string.Join(" | ", texts);

        // Options of players.status: one card with a clock that counts by itself, three banners at most without the toolkit.
        private static void StatusClocks(List<GateCase> list)
        {
            Add(list, "CLK1", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 65 })");
                Play(rig, 80);
                Check.Equal("1:05 left   Go", Texts3(Lines(rig, 2)), "lines");
                Check.Equal("", Sent(rig), "banners");
                return "";
            });

            Add(list, "CLK2", () =>
            {
                var (rig, pack, s) = Status2(false);
                rig.Host.NoToolkit.Add(1);
                rig.Host.StatusCalls = 0;
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 120, details = 'more' })");
                Play(rig, 140);
                Check.Equal("Go\n2 minutes left | Go\n1 minute left | Go\n10 seconds left", Texts3(Got(rig, 2)), "banners");
                Check.Equal(0, rig.Host.StatusCalls, "no call for a display that isn't there");
                return "3 banners";
            });

            Add(list, "CLK3", () =>
            {
                var seen = new List<string>();
                foreach (var loop in new[] { false, true })
                {
                    var (rig, pack, s) = Status2();
                    rig.Host.NoToolkit.Add(2);
                    var call = "players.status('Go', { ends_at = e, details = 'd' })";
                    In(rig, pack, s, "e = time.now() + 100 " + (loop ? "task.every(0.05, function() " + call + " end)" : call));
                    Play(rig, 8);
                    seen.Add(Texts3(Lines(rig, 1)) + " / " + Texts3(Got(rig, 2)));
                }
                Check.Equal("1:40 left   Go\nd / Go\n2 minutes left", seen[0], "one call");
                Check.Equal(seen[0], seen[1], "the same as with one call");
                return "no more sends";
            });

            Add(list, "CLK4", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NoToolkit.Add(2);
                In(rig, pack, s, "e = time.now() + 200 players.status('Go', { ends_at = e, details = 'one' })");
                Play(rig, 3);
                In(rig, pack, s, "players.status('Go', { ends_at = e, details = 'two' })");
                Play(rig, 1);
                var lines = Lines(rig, 1);
                Check.Equal("3:20 left   Go\none", lines.First(), "the first line");
                Check.That(lines.Count == 2 && lines[1].EndsWith(" left   Go\ntwo"), "lines: " + Texts3(lines));
                Check.Equal("Go\n3 minutes left", Texts3(Got(rig, 2)), "banners");
                return "";
            });

            Add(list, "CLK5", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NoToolkit.Add(2);
                In(rig, pack, s, "e = time.now() + 140 players.status('one', { ends_at = e })");
                Play(rig, 32);
                In(rig, pack, s, "players.status('two', { ends_at = e })");
                Play(rig, 1);
                Check.Equal("2:20 left   one | 1:48 left   two", Texts3(Lines(rig, 1)), "the clock goes on");
                Check.Equal("one\n2 minutes left | two\n2 minutes left", Texts3(Got(rig, 2)), "banners");
                return "";
            });

            Add(list, "CLK6", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.NoToolkit.Add(2);
                In(rig, pack, s, "players.status('Lap', { started_at = time.now() })");
                Play(rig, 75);
                Check.Equal("0:00   Lap", Texts3(Lines(rig, 1)), "counting up");
                Check.That(rig.Host.Screen(1) == "1:14   Lap" || rig.Host.Screen(1) == "1:15   Lap", "on screen: " + rig.Host.Screen(1));
                Check.Equal("Lap", Texts3(Got(rig, 2)), "no time and no warnings");
                rig.Host.Statuses.Clear();
                In(rig, pack, s, "players.status('Soon', { started_at = time.now() + 5 })");
                Play(rig, 16);
                Check.Equal("Soon | 0:00   Soon", Texts3(Lines(rig, 1)), "a start that is still to come has no clock before it");
                Check.That(rig.Host.Screen(1) == "0:10   Soon" || rig.Host.Screen(1) == "0:11   Soon", "on screen: " + rig.Host.Screen(1));
                return "";
            });

            Add(list, "CLK7", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 40 })");
                Play(rig, 6);
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 5 })");
                Play(rig, 10);
                Check.Equal("Go\n40 seconds left", Texts3(Got(rig, 2)), "no warning for an end moved close");
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 120 })");
                Play(rig, 130);
                Check.Equal("Go\n40 seconds left | Go\n1 minute left | Go\n10 seconds left", Texts3(Got(rig, 2)), "both again");
                return "";
            });

            Add(list, "CLK8", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 100 })");
                Play(rig, 58);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.AddPlayer(4, "P4", false);
                rig.Host.NoToolkit.Add(4);
                Play(rig, 0.8);
                Check.Equal("0:42 left   Go", Texts3(Lines(rig, 3)), "the line at once");
                Play(rig, 60);
                var got = Got(rig, 4);
                Check.That(got.Count == 2 && (got[0] == "Go\n41 seconds left" || got[0] == "Go\n40 seconds left")
                    && got[1] == "Go\n10 seconds left", "banners: " + Texts3(got));
                return got[0].Replace("\n", " / ");
            });

            Add(list, "CLK9", () =>
            {
                var rig = With(2);
                rig.Host.NoToolkit.Add(2);
                var a = rig.Load("a", "");
                var b = rig.Load("b", "");
                Play(rig, 2);
                Scope sa = Open(a, "s"), sb = Open(b, "s");
                In(rig, a, sa, "task.every(0.05, function() players.status('A') end)");
                Play(rig, 2);
                In(rig, b, sb, "task.every(0.05, function() players.status('B') end)");
                Play(rig, 20);
                Check.Equal("A | B", Texts3(Lines(rig, 1)), "lines");
                Check.Equal("A | B", Texts3(Got(rig, 2)), "banners");
                return "the one that changed last stays";
            });

            Add(list, "CLK10", () =>
            {
                var rig = With(2);
                rig.Host.NoToolkit.Add(2);
                var pack = rig.Load("case",
                    "modes.register{ id = 'm', on_start = function() players.status('mode', { ends_at = time.now() + 70, details = 'd' }) end }");
                Play(rig, 6);
                SwitchTo(rig, "case:m");
                Play(rig, 40);
                SwitchTo(rig, "none");
                int lines = Lines(rig, 1).Count;
                Check.Equal("nil", Lines(rig, 1).Last(), "cleared at once");
                Play(rig, 60);
                Check.Equal(lines, Lines(rig, 1).Count, "lines afterwards");
                Check.Equal("mode\n1 minute left", Texts3(Got(rig, 2)), "no later warning");
                return "";
            });

            Add(list, "CLK11", () =>
            {
                foreach (var same in new[] { true, false })
                {
                    var (rig, pack, s) = Status2(false);
                    rig.Host.AddPlayer(3, "P3", false);
                    rig.Host.NoToolkit.Add(3);
                    rig.Host.OnPc(2, 7);
                    rig.Host.OnPc(3, 7);
                    Play(rig, 6);
                    In(rig, pack, s, "local e = time.now() + 90 players.find('2'):status('a', { ends_at = e }) " +
                        "players.find('3'):status('" + (same ? "a" : "b") + "', { ends_at = e + 0.5 })");
                    Play(rig, 100);
                    Check.Equal(same ? "3 0" : "3 3", Got(rig, 2).Count + " " + Got(rig, 3).Count, "banners, same text " + same);
                }
                return "";
            });

            Add(list, "CLK12", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "p = players.find('2') function st(o) players.status('x', o) end");
                void No(string options, string text)
                {
                    Refuses(rig, pack, "players.status('x', " + options + ")", "players.status: " + text);
                    Refuses(rig, pack, "p:status('x', " + options + ")", "player.status: " + text);
                }
                No("{ countdown = 5 }", "unknown option countdown");
                No("{ [1] = 5 }", "unknown option 1");
                No("{ ends_at = 'soon' }", "ends_at must be a moment of time.now(), a finite number");
                No("{ started_at = true }", "started_at must be a moment of time.now(), a finite number");
                No("{ ends_at = 0/0 }", "ends_at must be a moment of time.now(), a finite number");
                No("{ started_at = 1/0 }", "started_at must be a moment of time.now(), a finite number");
                No("{ ends_at = time.now() + 25 * 3600 }", "ends_at is more than 24 hours away; it is a moment, such as time.now() + 60");
                No("{ started_at = time.now() - 25 * 3600 }", "started_at is more than 24 hours away; it is a moment, such as time.now() + 60");
                No("{ ends_at = math.huge }", "ends_at is more than 24 hours away; it is a moment, such as time.now() + 60");
                No("{ ends_at = 1, started_at = 1 }", "ends_at and started_at can't both be set");
                No("{ details = 5 }", "details must be a string");
                No("{ banner = 1 }", "banner must be true or false");
                No("{ banner = 'no' }", "banner must be true or false");
                No("{ details = '' }", "details is empty; leave it out for none");
                No("{ details = string.rep('x', 81) }", "details has 81 characters, at most 80. Shorten it");
                Refuses(rig, pack, "players.status(nil, { details = 'd' })", "players.status: a text is missing, options need one");
                Refuses(rig, pack, "p:status(nil, {})", "player.status: a text is missing, options need one");
                Refuses(rig, pack, "players.status('x', 5)", "(table expected, got number)");
                Refuses(rig, pack, "players.status('x', {}, 3)", "players.status takes 2 arguments, got 3");
                rig.Host.Statuses.Clear();
                In(rig, pack, s, "players.status('x', { details = color.text(color.red, string.rep('y', 78)) .. '\\r\\nz' }) " +
                    "players.status(nil, nil)");
                In(rig, pack, s, "players.status('x', { details = color.text(color.red, 'y') .. '\\nz', ends_at = time.now() - 30 })");
                Play(rig, 3);
                Check.Equal("0:00 left   x\ny z", Texts3(Lines(rig, 1)), "no tags, no breaks, a past end");
                return "";
            });

            Add(list, "CLK13", () =>
            {
                var said = new List<string>();
                foreach (var banners in new[] { 1, 3 })
                {
                    var (rig, pack, s) = Status2(false);
                    In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 30 })");
                    Play(rig, 19);
                    In(rig, pack, s, "local p = players.find('2') for i = 1, " + banners + " do p:banner('b' .. i) end");
                    Play(rig, 20);
                    said.Add(Texts3(Got(rig, 2).Where(t => !t.StartsWith("b"))));
                }
                Check.Equal("Go\n30 seconds left | Go\n7 seconds left", said[0], "late");
                Check.Equal("Go\n30 seconds left", said[1], "too late");
                return "";
            });

            Add(list, "CLK14", () =>
            {
                Check.Equal("1 minute left|2 minutes left|2 minutes left|3 minutes left|1 minute left|49 seconds left|1 second left",
                    string.Join("|", new[] { 89, 90, 149, 150, 50, 49, 1 }.Select(n => StatusClock.InWords(n))), "words");
                Check.Equal("180 2 1 0", string.Join(" ",
                    new[] { 180.0, 1.2, 0.2, -3 }.Select(n => StatusClock.Seconds(n, true))), "seconds left");
                return "";
            });

            // No clock in steps: a card goes out once, however long the clock runs, and the display counts every second.
            Add(list, "CLK15", () =>
            {
                foreach (var up in new[] { false, true })
                foreach (var loop in new[] { false, true })
                {
                    var (rig, pack, s) = Status2();
                    rig.Host.StatusCalls = 0;
                    var call = "players.status('Tag', { " + (up ? "started_at" : "ends_at") + " = e, details = 'd' })";
                    In(rig, pack, s, "e = time.now()" + (up ? " " : " + 600 ") +
                        (loop ? "task.every(0.05, function() " + call + " end)" : call));
                    var name = (up ? "up" : "down") + (loop ? ", called in a loop" : "");
                    Play(rig, 37.5);
                    Check.Equal(up ? "0:37   Tag\nd" : "9:23 left   Tag\nd", rig.Host.Screen(2), name + ", on screen");
                    Play(rig, 600);
                    Check.Equal(2, rig.Host.StatusCalls, name + ": one call for each player in 10 minutes");
                    var card = rig.Host.Cards.Last();
                    Check.That(Math.Abs((up ? card.Passed : card.Left).Value - (up ? 0 : 600)) < 0.6, name + ": the seconds of the card");
                }
                return "";
            });

            Add(list, "CLK16", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('Gate 1', { banner = false })");
                Play(rig, 12);
                Check.Equal("1:Gate 1 / ", Drawn(rig) + " / " + Sent(rig), "the line, and no banner");
                In(rig, pack, s, "players.status('Gate 5', { banner = true })");
                Play(rig, 12);
                Check.Equal("2:Gate 5", Sent(rig), "the next one that wants a banner");
                return "";
            });

            Add(list, "CLK17", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "ends = time.now() + 100 players.status('Gate 1', { ends_at = ends, banner = false })");
                Play(rig, 20);
                Check.Equal("", Texts3(Got(rig, 2)), "nothing for the text");
                In(rig, pack, s, "players.status('Gate 2', { ends_at = ends, banner = false })");
                Play(rig, 90);
                Check.Equal("Gate 2\n1 minute left | Gate 2\n10 seconds left", Texts3(Got(rig, 2)), "the two warnings");
                return "";
            });

            Add(list, "CLK18", () =>
            {
                var (rig, pack, s) = Status2(false);
                void Say(string text, string options = "")
                {
                    In(rig, pack, s, "players.status('" + text + "'" + options + ")");
                    Play(rig, 12);
                }
                Say("Go", ", { banner = false }");
                Say("Go");
                Check.Equal("Go", Texts3(Got(rig, 2)), "first quiet, then loud");
                rig.Host.Banners.Clear();
                Say("A");
                Say("B", ", { banner = false }");
                Say("A");
                Check.Equal("A | A", Texts3(Got(rig, 2)), "the same again after a quiet one");
                return "";
            });

            // A quiet text of one player on a PC is no banner that the other has seen.
            Add(list, "CLK19", () =>
            {
                var (rig, pack, s) = Status2(false);
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.NoToolkit.Add(3);
                rig.Host.OnPc(2, 7);
                rig.Host.OnPc(3, 7);
                Play(rig, 6);
                In(rig, pack, s, "players.find('2'):status('x', { banner = false }) players.find('3'):status('x')");
                Play(rig, 12);
                Check.Equal("3:x", Sent(rig), "one banner");
                return "";
            });

            // A PC that stops answering: its card is taken away, and banners take over with the time that is left.
            Add(list, "CLK20", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 200 })");
                Play(rig, 50);
                rig.Host.NoToolkit.Add(2);
                Play(rig, 160);
                Check.Equal("3:20 left   Go | nil", Texts3(Lines(rig, 2)), "the card goes");
                Check.Equal("Go\n3 minutes left | Go\n1 minute left | Go\n10 seconds left", Texts3(Got(rig, 2)), "banners");
                Check.Equal("3:20 left   Go", Texts3(Lines(rig, 1)), "the other player keeps theirs");
                return "";
            });

            // And one that answers again gets one card and no banner beside it.
            Add(list, "CLK21", () =>
            {
                var (rig, pack, s) = Status2(false);
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 200 })");
                Play(rig, 50);
                rig.Host.NoToolkit.Remove(2);
                Play(rig, 100);
                var card = rig.Host.Cards.Single(c => c.Id == 2);
                var first = rig.Host.Cards.First(c => c.Id == 1);
                Check.That(Math.Abs(card.Left.Value - (first.Left.Value - (card.At - first.At))) < 0.2,
                    "the seconds of that moment: " + card.Left);
                Play(rig, 60);
                Check.Equal(1, Lines(rig, 2).Count, "cards");
                Check.Equal("Go\n3 minutes left", Texts3(Got(rig, 2)), "no further banner");
                rig.Host.NoToolkit.Add(2);
                Play(rig, 10);
                Check.Equal("Go\n3 minutes left | Go", Texts3(Got(rig, 2)), "and the text again without the card");
                return "";
            });

            // A banner is the whole PC's, and somebody who reads the display got none.
            Add(list, "CLK22", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.NoToolkit.Add(3);
                rig.Host.OnPc(2, 7);
                rig.Host.OnPc(3, 7);
                Play(rig, 6);
                In(rig, pack, s, "players.status('Go', { ends_at = time.now() + 100 })");
                Play(rig, 110);
                Check.Equal("", Texts3(Got(rig, 2)), "none for the display");
                Check.Equal("Go\n2 minutes left | Go\n1 minute left | Go\n10 seconds left", Texts3(Got(rig, 3)), "all for the other");

                (rig, pack, s) = Status2();
                rig.Host.AddPlayer(3, "P3", false);
                rig.Host.OnPc(2, 7);
                rig.Host.OnPc(3, 7);
                Play(rig, 6);
                In(rig, pack, s, "players.status('Go')");
                Play(rig, 5);
                rig.Host.NoToolkit.Add(2);
                rig.Host.NoToolkit.Add(3);
                Play(rig, 10);
                Check.Equal("2:Go", Sent(rig), "one banner when both turn to banners");
                return "";
            });

            // A display that takes no card: banners, until the next change.
            Add(list, "CLK23", () =>
            {
                var (rig, pack, s) = Status2();
                rig.Host.StatusRefusal = "Failed";
                rig.Host.StatusCalls = 0;
                In(rig, pack, s, "players.status('a', { ends_at = time.now() + 100 })");
                Play(rig, 110);
                Check.Equal("a\n1 minute left | a\n10 seconds left", Texts3(Got(rig, 2).Skip(1)), "the warnings");
                Check.Equal(3, Got(rig, 2).Count, "banners");
                Check.Equal(10, rig.Host.StatusCalls, "five tries for each player");
                rig.Host.StatusRefusal = null;
                In(rig, pack, s, "players.status('b')");
                Play(rig, 2);
                Check.Equal("b", Texts3(Lines(rig, 2)), "the display again");
                return "";
            });

            // A card that can't be taken away yet: no banner beside it.
            Add(list, "CLK24", () =>
            {
                var (rig, pack, s) = Status2();
                In(rig, pack, s, "players.status('Go')");
                Play(rig, 3);
                rig.Host.NoToolkit.Add(2);
                rig.Host.NotReady.Add(2);
                Play(rig, 1);
                rig.Host.NoToolkit.Remove(2);
                rig.Host.NotReady.Remove(2);
                Play(rig, 3);
                Check.Equal("", Sent(rig), "no banner");
                rig.Host.NoToolkit.Add(2);
                rig.Host.StatusRefusal = "SendFailed";
                Play(rig, 2.5);
                Check.Equal("", Sent(rig), "none while the card may be up");
                rig.Host.StatusRefusal = null;
                Play(rig, 3);
                Check.Equal("Go | nil", Texts3(Lines(rig, 2)), "the card goes");
                Check.Equal("2:Go", Sent(rig), "then the banner");
                return "";
            });

            // Random orders of status lines, takings away, toolkits that stop and start answering and ended scripts: each player
            // has their line on the display or, without it, banners; never both, never neither.
            Add(list, "CLK25", () =>
            {
                const int seeds = 60;
                int checks = 0;
                for (int seed = 0; seed < seeds; seed++)
                {
                    var random = new Random(seed);
                    var rig = With(2, 3);
                    var host = rig.Host;
                    var pack = rig.Load("case", "");
                    var scopes = new[] { Open(pack, "x"), Open(pack, "y") };
                    var log = new List<string>();
                    int sets = 0;
                    var lines = new Dictionary<(int Scope, uint To), (string Text, bool Quiet, int At)>();     // To 0: everyone's
                    for (int step = 0; step < 25; step++)
                    {
                        int what = random.Next(6), c = random.Next(2);
                        uint id = (uint)random.Next(1, 4);
                        if (what <= 2)
                        {
                            uint to = random.Next(2) == 0 ? 0u : id;
                            var text = "T" + ++sets;
                            bool quiet = random.Next(4) == 0;
                            string time = random.Next(3) == 0 ? "ends_at = time.now() + " + random.Next(5, 90) + "," :
                                random.Next(3) == 0 ? "started_at = time.now() + " + random.Next(-5, 8) + "," : "";
                            In(rig, pack, scopes[c], (to == 0 ? "players.status(" : "players.find('" + to + "'):status(") +
                                "'" + text + "', {" + time + (quiet ? "banner = false" : "") + "})");
                            lines[(c, to)] = (text, quiet, sets);
                            log.Add("set " + to + " " + text + " " + time + (quiet ? " quiet" : ""));
                        }
                        else if (what == 3)
                        {
                            uint to = random.Next(2) == 0 ? 0u : id;
                            In(rig, pack, scopes[c], to == 0 ? "players.status(nil)" : "players.find('" + to + "'):status(nil)");
                            lines.Remove((c, to));
                            log.Add("nil " + to);
                        }
                        else if (what == 4)
                        {
                            if (!host.NoToolkit.Remove(id)) host.NoToolkit.Add(id);
                            host.NotReady.Remove(id);
                            log.Add("toolkit " + id + " " + !host.NoToolkit.Contains(id));
                        }
                        else
                        {
                            foreach (var key in lines.Keys.Where(k => k.Scope == c).ToList()) lines.Remove(key);
                            pack.EndScope(scopes[c], "end", false);
                            scopes[c] = Open(pack, "z" + step);
                            log.Add("end");
                        }
                        double wait = random.Next(2) == 0 ? 0.1 : 25;
                        Play(rig, wait);
                        if (wait < 20) continue;
                        for (uint p = 1; p <= 3; p++)
                        {
                            checks++;
                            // the player's own line, else everyone's; the newest of the two scripts'
                            var own = lines.Where(l => l.Key.To == p).OrderBy(l => l.Value.At).Select(l => l.Value).LastOrDefault();
                            var want = own.Text != null ? own
                                : lines.Where(l => l.Key.To == 0).OrderBy(l => l.Value.At).Select(l => l.Value).LastOrDefault();
                            var screen = host.Screen(p);
                            bool card = !host.NoToolkit.Contains(p);
                            var banner = host.Banners.LastOrDefault(b => b.Target == p).Text;
                            bool ok = want.Text == null ? screen == null
                                : card ? screen != null && Regex.IsMatch(screen, "\\b" + want.Text + "\\b")
                                : screen == null && (want.Quiet || (banner ?? "").Split('\n')[0] == want.Text || (banner ?? "").EndsWith("left"));
                            Check.That(ok, "seed " + seed + ", player " + p + ", display " + card + ": wants " + want.Text + ", screen " +
                                screen + ", banner " + banner + ": " + string.Join("; ", log.Skip(Math.Max(0, log.Count - 8))));
                        }
                    }
                }
                return checks + " checks";
            });
        }
    }
}
