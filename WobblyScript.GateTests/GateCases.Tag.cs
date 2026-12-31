using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // The bundled Tag pack: TG1 rules.lua, TG2 a whole round, TG3 "it" leaving, dying and being two, TG4 joining, TG5 waiting
    // and gathering, TG6 the play area, TG13 a busy teleport is asked again, TG7 seats, knock-outs and height, TG8 switching off, TG9 16 players for 10 minutes,
    // TG10 every banner fits the game's box, TG14 "it" without an outfit, TG11 the self-test's copy of the pack and the lines it types,
    // TG12 the first start of a session, with .NET still compiling.
    internal static partial class GateCases
    {
        /// <summary>The bundled Tag on a fake world. Ids from 0; player i stands at x = 10 i.</summary>
        private sealed class TagGame
        {
            public readonly Rig Rig;
            public PackRuntime Pack;
            public TestHost Host => Rig.Host;
            public double Now => Host.Time;

            private readonly string id;

            public TagGame(int players, string minutes = "2", string area = "off", bool gather = false, PackDir from = null, bool realClock = false, bool outfit = true)
            {
                Rig = new Rig(realClock);
                Host.PlayerList.Clear();
                for (uint i = 0; i < players; i++) Add(i);
                var dir = from ?? new BundledSource().List().First(d => d.Id == "tag");
                id = dir.Id;
                Host.Settings[id + "/minutes"] = minutes;
                Host.Settings[id + "/area"] = area;
                Host.Settings[id + "/gather"] = gather ? "true" : "false";
                Host.Settings[id + "/outfit"] = outfit ? "true" : "false";
                Host.TeleportsNow = true;
                Pack = Rig.Start(dir);
                Check.That(Pack != null, "Tag didn't start: " + Rig.Last.Reason);
                Rig.Idle();
                Rig.Diff.Poll(Rig.S, Host);
            }

            public void Add(uint id, string name = null)
            {
                Host.AddPlayer(id, name ?? "P" + id, id == 0, primary: id == 0);
                Put(id, 10 * id);
                Host.NewBody(id);
            }

            public void Put(uint id, float x, float y = 1, float z = 0) => Host.Place(id, x, y, z);

            public float X(uint id) => Host.PlayerById(id).Value.X;

            public void Start()
            {
                Rig.S.RequestMode(id + ":tag");
                Run(0.2);
            }

            // A tenth of a second a frame: one tick of the mode each.
            public void Run(double seconds)
            {
                double end = Now + seconds - 0.01;
                while (Now < end)
                {
                    Host.Time += 0.1 - Rig.FrameSeconds;
                    Rig.Frame();
                }
            }

            public void Until(double at) => Run(at - Now);

            public void State(uint id, PlayerState what, bool? value) => Host.States[(id, what)] = value;

            public List<uint> Its() => Host.PlayerList
                .Where(p => Host.Bodies.TryGetValue(p.Id, out var b) && b.Now.G == 1 && b.Now.R < 0.5f)
                .Select(p => p.Id).OrderBy(i => i).ToList();

            public List<uint> Dressed() => Host.PlayerList
                .Where(p => Host.Outfits.TryGetValue(p.Id, out var o) && o.Worn).Select(p => p.Id).OrderBy(i => i).ToList();

            public uint It()
            {
                var its = Its();
                Check.Equal(1, its.Count, "how many are it (" + string.Join(",", its) + ") after " + Said());
                return its[0];
            }

            public uint Runner(params uint[] not) => Host.PlayerList.Select(p => p.Id).Where(i => !Its().Contains(i) && !not.Contains(i)).Min();

            public List<string> Texts() => Host.Banners.Select(b => b.Text).ToList();
            public int Count(string part) => Host.Banners.Count(b => b.Text.Contains(part));
            public string Said() => string.Join(" / ", Texts().Skip(Math.Max(0, Host.Banners.Count - 6)));
            public double At(string part) => Host.Banners.First(b => b.Text.Contains(part)).At;

            public void Heard(string text, string what) => Check.That(Texts().Contains(text), what + ": no \"" + text + "\" in " + Said());

            /// <summary>Starts the mode and waits out the head start.</summary>
            public void Play()
            {
                Start();
                Run(10);
                Check.That(Count("seconds to run") > 0, "no round: " + Said() + " | " + Rig.LastErrors());
            }

            public void Clean()
            {
                Check.That(Pack.Live && !Host.Logs.Any(l => l.StartsWith("Error")), "errors: " + Rig.LastErrors());
            }
        }

        // The game's banner (Notification-Canvas): its font's advances for ' ' to '~' at 50 points, drawn at 29 in a box 354.71
        // wide with room for 4 lines, the same at every screen shape. Bold adds 3.5 a character. The three long banners of
        // the first in-game run come out with the game's own widths and line breaks.
        private const float BannerWide = 354.71f, BannerScale = 29f / 50f;
        private static readonly float[] BannerAdvance =
        {
            17.58f, 14.42f, 19.8f, 34.69f, 31f, 40.5f, 33.8f, 11.19f, 21.92f, 21.27f, 21.83f, 40.28f, 11.19f, 22.7f, 13.64f, 23.05f,
            33.34f, 24.73f, 32.11f, 31.89f, 25.52f, 33.69f, 29.42f, 31.78f, 25.86f, 29.42f, 11.75f, 12.53f, 28.38f, 28.98f, 28.38f, 23.64f,
            47.48f, 29.66f, 34.28f, 34.91f, 34.47f, 30.16f, 29.08f, 32.45f, 32.34f, 20.92f, 23.05f, 31.52f, 26.7f, 42.14f, 37.41f, 36.69f,
            31.22f, 36.59f, 32.23f, 31f, 30.67f, 30.77f, 32.78f, 42.19f, 36.28f, 30.44f, 35.94f, 21.19f, 23.52f, 20.84f, 31.78f, 27.56f,
            31.78f, 25.95f, 27.64f, 24.95f, 26.86f, 24.61f, 17.8f, 29.89f, 23.52f, 10.08f, 11.55f, 22.83f, 11.86f, 40.28f, 25.95f, 25.95f,
            29.66f, 27.86f, 24.52f, 21.05f, 20.14f, 24.66f, 24.66f, 32.3f, 26.42f, 25.36f, 26.27f, 31.73f, 22.7f, 31.73f, 40.92f
        };

        private static List<string> BannerLines(string text)
        {
            var glyphs = new List<(char C, float Width)>();
            bool bold = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (string.CompareOrdinal(text, i, "<b>", 0, 3) == 0) { bold = true; i += 2; continue; }
                if (string.CompareOrdinal(text, i, "</b>", 0, 4) == 0) { bold = false; i += 3; continue; }
                char c = text[i];
                glyphs.Add((c, ((c >= ' ' && c <= '~' ? BannerAdvance[c - ' '] : 36f) + (bold ? 3.5f : 0f)) * BannerScale));
            }
            var lines = new List<string>();
            int start = 0, space = -1;
            float x = 0;
            string Cut(int to) => new string(glyphs.Skip(start).Take(to - start).Select(g => g.C).ToArray());
            for (int i = 0; i < glyphs.Count; i++)
            {
                if (glyphs[i].C == ' ') space = i;
                else if (x + glyphs[i].Width > BannerWide)
                {
                    int end = space >= start ? space : i;
                    lines.Add(Cut(end));
                    start = space >= start ? space + 1 : i;
                    i = start - 1;
                    x = 0;
                    space = -1;
                    continue;
                }
                x += glyphs[i].Width;
            }
            lines.Add(Cut(glyphs.Count));
            return lines;
        }

        private static void BannerFits(string text)
        {
            var lines = BannerLines(text);
            Check.That(lines.Count <= 4, lines.Count + " lines: " + string.Join(" / ", lines));
        }

        private static void Tag(List<GateCase> list)
        {
            Add(list, "TG1", () =>
            {
                var g = new TagGame(2);
                const string r = "require('shared/rules')";
                void Is(string expression, string expected) => Says(g.Rig, g.Pack, expression, expected);
                Is("table.concat({" + string.Join(",", new[] { 2, 6, 7, 12, 13, 16 }.Select(n => r + ".it_count(" + n + ")")) + "}, ' ')", "1 1 2 2 3 3");
                string Touch(string x, string y, string z, string seated) =>
                    r + ".touches({x=0,y=0,z=0}, {x=" + x + ",y=" + y + ",z=" + z + "}, " + seated + ")";
                Is(Touch("1.2", "0", "0", "false"), "true");
                Is(Touch("0", "0", "1.21", "false"), "false");
                Is(Touch("0.9", "0", "0.9", "false"), "false");
                Is(Touch("3", "0", "0", "true"), "true");
                Is(Touch("3.01", "0", "0", "true"), "false");
                Is(Touch("0", "-1.8", "0", "false"), "true");
                Is(Touch("0", "1.81", "0", "false"), "false");
                Is(Touch("0", "1.81", "0", "true"), "false");
                Is(r + ".names({'Ann'})", "Ann");
                Is(r + ".names({'Ann','Bob'})", "Ann and Bob");
                Is(r + ".names({'Ann','Bob','Cy'})", "Ann, Bob and Cy");
                // The core drops what a banner would draw as markup, the pack cuts to the banner's width.
                Check.Equal("bAnn/b", Texts.CleanName("<b>Ann</b>"), "markup");
                Check.Equal("AnnBob", Texts.CleanName("Ann\nBob"), "a line break");
                Check.Equal("Player", Texts.CleanName("< >"), "nothing left");
                Is(r + ".fit('" + Texts.CleanName("<<abcdefghijklmnopqrstu") + "')", "abcdefghijklmnop");
                string Line(string what, params (string Name, double Score)[] rows) => r + "." + what + "(" + r + ".ranking({" +
                    string.Join(",", rows.Select((x, i) => "{id=" + i + ",name='" + x.Name + "',score=" +
                        x.Score.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}")) + "}))";
                Is(Line("score_line", ("Cy", 40.9), ("Ann", 142.2), ("Bob", 98), ("Di", 1)), "Ann wins with 142! Bob 98, Cy 40");
                Is(Line("score_line", ("Ann", 50), ("Bob", 48.9)), "Ann wins with 50! Bob 48");
                Is(Line("score_line", ("Ann", 49.5), ("Bob", 50)), "Tie with 50! Bob and Ann");
                Is(Line("score_line", ("A", 9), ("B", 9), ("C", 9), ("D", 9)), "Tie with 9! A, B and C");
                Is(Line("score_line", ("Ann", 3)), "Ann wins with 3!");
                Is(Line("standings", ("Bob", 98), ("Ann", 142)), "Ann 142, Bob 98");
                // Stage 9's copy of the pack (WobblyScriptSelfTest/TagPack.cs) hangs its log line on this one.
                using (var main = new System.IO.StreamReader(typeof(BundledSource).Assembly.GetManifestResourceStream("packs/tag/server/main.lua")))
                    Check.That(main.ReadToEnd().Contains("  if now >= S.head_until and touches(now, its, runners) then changed = true end\n"),
                        "TagPack.cs needs the head start line");
                return "it_count, touches, names, clean, score lines";
            });

            Add(list, "TG2", () =>
            {
                var g = new TagGame(2);
                g.Start();
                g.Heard("Tag! Green is it. Don't let green touch you", "the intro");
                uint it = g.It(), runner = g.Runner();
                Check.Equal(0, g.Count("seconds to run"), "the start banner waits its turn");
                g.Run(4.5);
                g.Heard("<b>P" + it + "</b> is it! 5 seconds to run", "the start");
                double shown = g.At("seconds to run");

                // the head start counts from when the banner shows
                g.Put(runner, g.X(it) + 1);
                g.Until(shown + 4.6);
                Check.Equal(it, g.It(), "tagged in the head start");
                g.Until(shown + 5.5);
                Check.Equal(runner, g.It(), "a touch after the head start");
                double tagged = g.Now;
                g.Heard("<b>P" + runner + "</b> is it!", "the tag");
                g.Until(tagged + 4);
                Check.Equal(runner, g.It(), "the old it is protected for 5 s");
                g.Until(tagged + 6);
                Check.Equal(it, g.It(), "and then it isn't");
                g.Put(runner, 500);

                // whoever is it now scores nothing from here on
                uint free = runner;
                g.Until(shown + 61);
                Check.Equal(1, g.Count("1 minute left! Still it: P" + it), "one minute: " + g.Said());
                g.Until(shown + 112);
                Check.Equal(1, g.Count("10 seconds!"), "ten seconds: " + g.Said());
                g.Until(shown + 120);
                var line = g.Texts().FirstOrDefault(t => t.Contains("wins with")) ?? "";
                Check.That(line.StartsWith("P" + free + " wins with 1") && line.Contains("! P" + it + " "), "the score line: " + line + " / " + g.Said());
                int winner = int.Parse(line.Split(' ')[3].TrimEnd('!')), loser = int.Parse(line.Split(' ').Last());
                Check.That(winner > 100 && loser < 15 && winner + loser <= 121, "time as it counted: " + line);
                Check.Equal(0, g.Its().Count, "tints after the round");
                double ended = g.At("wins with");
                Check.That(g.Host.Paints.Last().At >= ended - 0.001, "the line goes before the colours");
                g.Until(ended + 4);
                Check.Equal(0, g.Count("Next round"), "too early");
                g.Until(ended + 7);
                g.Heard("Next round in 10 seconds", "the break");
                g.Until(ended + 13);
                Check.Equal(0, g.Its().Count, "it in the break");
                g.Until(ended + 17);
                Check.Equal(runner, g.It(), "not first it twice running");
                Check.Equal(2, g.Count("seconds to run"), "the next round");
                Check.Equal(1, g.Count("Tag! Green is it"), "the intro once");
                g.Clean();

                // a new "it" waits 3 s, also for a third player
                g = new TagGame(3);
                g.Play();
                it = g.It();
                runner = g.Runner();
                uint third = g.Runner(runner);
                g.Put(runner, g.X(it) + 1);
                g.Run(0.3);
                Check.Equal(runner, g.It(), "the tag");
                tagged = g.Now;
                g.Put(it, 300);
                g.Put(third, g.X(runner) + 1);
                g.Until(tagged + 2.4);
                Check.Equal(runner, g.It(), "the new it tagged before its 3 s");
                g.Until(tagged + 3.5);
                Check.Equal(third, g.It(), "and after");

                // the nearest one, then the lowest id
                g = new TagGame(4);
                g.Play();
                it = g.It();
                var others = g.Host.PlayerList.Select(p => p.Id).Where(i => i != it).OrderBy(i => i).ToList();
                g.Put(it, 100);
                g.Put(others[0], 101.1f);
                g.Put(others[1], 99);
                g.Put(others[2], 101);
                g.Run(0.1);
                g.Run(0.3);
                Check.Equal(others[1], g.It(), "nearest, then lowest id");
                g.Clean();

                // a time that has to wait for its turn says what's left when it shows
                g = new TagGame(2);
                g.Play();
                it = g.It();
                runner = g.Runner();
                double end = g.At("seconds to run") - 4 + 120;
                g.Until(end - 11);
                g.Put(runner, g.X(it) + 1);
                g.Run(0.5);
                Check.Equal(runner, g.It(), "the late tag");
                g.Until(end - 1);
                Check.Equal(0, g.Count("10 seconds!"), "a late 10 seconds: " + g.Said());
                var late = g.Host.Banners.Single(b => b.Text.EndsWith(" seconds!"));
                double left = int.Parse(late.Text.Split(' ')[0]);
                Check.That(left < 9 && Math.Abs(end - late.At - left) < 0.7, late.Text + " with " + (end - late.At) + " s left");
                g.Clean();
                return "head start, protection, wait, scores, lines, next round";
            });

            Add(list, "TG3", () =>
            {
                // "it" leaves
                var g = new TagGame(3);
                g.Play();
                uint it = g.It();
                int said = g.Count("is it!");
                g.Host.RemovePlayer(it);
                g.Run(5);
                uint next = g.It();
                Check.Equal(said + 1, g.Count("is it!"), "no banner for the new it");
                g.Heard("<b>P" + next + "</b> is it!", "leaving");

                // and in the same tick as a tag
                g = new TagGame(4);
                g.Play();
                it = g.It();
                uint runner = g.Runner();
                g.Put(runner, g.X(it) + 1);
                g.Host.RemovePlayer(it);
                g.Run(5);
                g.It();
                g.Clean();

                // two "it" reach one runner: the lowest id tags
                g = new TagGame(7);
                g.Play();
                var its = g.Its();
                Check.Equal(2, its.Count, "seven players");
                Check.Equal(1, g.Count(" are it!"), "the banner: " + g.Said());
                uint a = its[0], b = its[1];
                uint high = g.Host.PlayerList.Select(p => p.Id).Where(i => !its.Contains(i)).Max();
                uint low = g.Runner(high);
                g.Put(high, g.X(a) + 1);
                g.Run(0.3);
                Check.That(g.Its().SequenceEqual(new[] { b, high }.OrderBy(i => i)), "a tags: " + string.Join(",", g.Its()));
                g.Put(a, 400);
                g.Run(3.5);
                g.Put(low, g.X(b) + 1);
                g.Run(0.3);
                Check.That(g.Its().SequenceEqual(new[] { low, high }.OrderBy(i => i)), "b tags: " + string.Join(",", g.Its()));
                g.Put(b, 500);
                g.Run(3.5);
                uint victim = g.Runner(a, b);
                g.Put(low, 600);
                g.Put(high, 602);
                g.Put(victim, 601);
                g.Run(0.3);
                Check.That(g.Its().SequenceEqual(new[] { high, victim }.OrderBy(i => i)), "the lowest id tags: " + string.Join(",", g.Its()));
                g.Clean();

                // "it" dies and comes back within 15 s, the body gone for a while
                g = new TagGame(3);
                g.Play();
                it = g.It();
                runner = g.Runner();
                g.State(it, PlayerState.Dead, true);
                g.Host.Place(it, g.X(it), 1, 0, false);
                g.Run(9);
                Check.Equal(it, g.It(), "a death moved the role");
                g.Put(runner, g.X(it) + 1);
                g.Run(1);
                Check.Equal(it, g.It(), "a dead it tagged");
                g.Put(it, 10 * it);
                g.State(it, PlayerState.Dead, false);
                g.Put(runner, g.X(it) + 1);
                double back = g.Now;
                g.Until(back + 2.5);
                Check.Equal(it, g.It(), "back: it waits 3 s");
                g.Until(back + 4.5);
                Check.Equal(runner, g.It(), "and then tags");

                // away for 15 s: a runner takes over
                g = new TagGame(3);
                g.Play();
                it = g.It();
                g.State(it, PlayerState.Dead, true);
                double died = g.Now;
                g.Until(died + 14);
                Check.That(g.Its().SequenceEqual(new[] { it }), "too soon away");
                g.Until(died + 17);
                Check.That(g.It() != it, "a dead it kept the role");

                // no position and not dead: away at once
                g = new TagGame(3);
                g.Play();
                it = g.It();
                g.Host.Place(it, 0, 0, 0, false);
                g.Run(1);
                Check.That(g.It() != it, "an it without a position kept the role");

                // everyone dead, then back
                g = new TagGame(3);
                g.Play();
                it = g.It();
                foreach (uint i in new uint[] { 0, 1, 2 }) g.State(i, PlayerState.Dead, true);
                g.Run(20);
                foreach (uint i in new uint[] { 0, 1, 2 }) g.State(i, PlayerState.Dead, false);
                g.Run(5);
                g.It();
                Check.Equal(0, g.Count("waiting"), "the round ended");
                g.Clean();

                // "it" leaves while its teleport to the start is out
                g = new TagGame(3, gather: true);
                g.Host.TeleportsNow = false;
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 3 }, new Vec3 { X = -3 } });
                g.Start();
                Check.Equal(2, g.Host.Teleports.Count, "moves asked");
                g.Host.RemovePlayer(2);
                g.Host.Moves[0](null);
                g.Run(1);
                g.It();
                g.Clean();
                return "leaving, two it, dying, away";
            });

            Add(list, "TG4", () =>
            {
                var g = new TagGame(3, area: "160", gather: true);
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 5 }, new Vec3 { X = -5 } });
                g.Play();
                uint it = g.It();
                int moves = g.Host.Teleports.Count;

                // no body yet: the move waits for one, and the protection with it
                g.Add(3);
                g.Host.Place(3, 0, 0, 0, false);
                g.Run(3);
                Check.Equal(moves, g.Host.Teleports.Count, "moved without a body");
                g.Put(3, 70);
                g.Run(0.3);
                Check.Equal(moves + 1, g.Host.Teleports.Count, "not moved to the start");
                Check.Equal(3u, g.Host.Teleports.Last().Id, "who was moved");
                double arrived = g.Now;
                g.Put(it, 100);
                g.Put(3, 101);
                g.Until(arrived + 4);
                Check.Equal(it, g.It(), "a joiner is protected");
                g.Until(arrived + 6);
                Check.Equal(3u, g.It(), "and then isn't");

                // a slow one who joined in the break: protected once they have a body
                var slow = new TagGame(3);
                slow.Play();
                slow.Until(slow.At("seconds to run") + 122);
                Check.Equal(0, slow.Its().Count, "not the break");
                slow.Add(3);
                slow.Host.Place(3, 0, 0, 0, false);
                slow.Until(slow.At("seconds to run") + 145);
                uint green = slow.It();
                slow.Put(green, 100);
                slow.Put(3, 101);
                slow.Run(4);
                Check.Equal(green, slow.It(), "a joiner from the break is protected");
                slow.Run(2);
                Check.Equal(3u, slow.It(), "and then isn't");
                slow.Clean();

                // twice the same id changes nothing; a new id starts at 0
                g.Rig.S.RaisePlayer("player_joined", 3, g.Host.PlayerById(3).Value);
                g.Run(1);
                Check.Equal(3u, g.It(), "joined twice");
                g.Put(it, 200);
                g.Host.RemovePlayer(1);
                g.Run(1);
                g.Add(9, "P1");
                g.Run(1);
                g.Until(g.At("seconds to run") + 121);
                var line = g.Texts().Last(t => t.Contains("with"));
                Check.That(!line.StartsWith("P1 "), "a rejoined player kept points: " + line);
                g.Clean();

                // no play area: a joiner isn't moved
                g = new TagGame(3, area: "off", gather: true);
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 5 }, new Vec3 { X = -5 } });
                g.Play();
                moves = g.Host.Teleports.Count;
                g.Add(3);
                g.Run(2);
                Check.Equal(moves, g.Host.Teleports.Count, "moved with no play area");

                // a late joiner counts 0
                g = new TagGame(2);
                g.Play();
                g.Run(60);
                g.Add(2);
                g.Until(g.At("seconds to run") + 121);
                line = g.Texts().First(t => t.Contains("wins with"));
                int at = line.IndexOf("P2 ", StringComparison.Ordinal);
                Check.That(at >= 0, "the joiner isn't listed: " + line);
                int points = int.Parse(line.Substring(at + 3).Split(',')[0]);
                Check.That(points > 40 && points < 70, "the joiner's points: " + line);
                g.Clean();
                return "joining mid-round";
            });

            Add(list, "TG5", () =>
            {
                // down to one and back
                var g = new TagGame(2);
                g.Play();
                g.Host.RemovePlayer(1);
                double left = g.Now;
                g.Until(left + 4.5);
                Check.Equal(0, g.Count("waiting"), "ended too soon");
                g.Until(left + 6);
                g.Heard("Tag is waiting for another player", "down to one");
                Check.Equal(0, g.Its().Count, "tints while waiting");
                g.Run(30);
                Check.Equal(1, g.Count("waiting"), "said once");
                Check.Equal(0, g.Count("wins with") + g.Count("tie"), "scores without a round");
                g.Add(2);
                g.Run(10);
                g.It();
                Check.Equal(2, g.Count("seconds to run"), "it starts by itself");

                // one of two dead for 8 s: the round goes on
                g = new TagGame(2);
                g.Play();
                uint runner = g.Runner();
                g.State(runner, PlayerState.Dead, true);
                g.Run(8);
                g.State(runner, PlayerState.Dead, false);
                g.Run(2);
                Check.Equal(0, g.Count("waiting"), "a death ended the round");

                // alone: no gather until the second comes, then around the host as they are then
                g = new TagGame(1, area: "40", gather: true);
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 103 }, new Vec3 { X = 97 } });
                g.Start();
                g.Run(5);
                g.Heard("Tag is waiting for another player", "alone");
                Check.Equal(0, g.Host.SpotCalls, "gathered alone");
                g.Put(0, 100);
                g.Add(2);
                g.Run(1);
                Check.Equal(1, g.Host.SpotCalls, "no gather");
                Check.Equal(16, g.Host.SpotsAsked, "spots asked");
                Check.Equal((2u, 103f), (g.Host.Teleports.Single().Id, g.Host.Teleports.Single().X), "the move");
                g.Put(2, 130);
                g.Run(12);
                Check.Equal(1, g.Host.Teleports.Count, "the area isn't round the host");

                // after waiting it gathers again
                g.Host.RemovePlayer(2);
                g.Run(6);
                g.Add(3);
                g.Run(3);
                Check.Equal(2, g.Host.SpotCalls, "no second gather");
                g.Clean();

                // the round waits for every answer, or 15 s; a refusal is an answer
                g = new TagGame(3, gather: true);
                g.Host.TeleportsNow = false;
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 3 }, new Vec3 { X = -3 } });
                g.Start();
                g.Run(3);
                g.Host.Moves[0](null);
                g.Run(1);
                Check.Equal(0, g.Its().Count, "started with a move out");
                g.Host.Moves[1]("Dead");
                g.Run(0.5);
                g.It();

                g = new TagGame(3, gather: true);
                g.Host.TeleportsNow = false;
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 3 }, new Vec3 { X = -3 } });
                double began = g.Now;
                g.Start();
                g.Until(began + 14.5);
                Check.Equal(0, g.Its().Count, "didn't wait");
                g.Until(began + 16);
                g.It();

                g = new TagGame(3, gather: true);
                g.Host.TeleportThrows = true;
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 3 }, new Vec3 { X = -3 } });
                g.Start();
                g.It();

                // too little room: nobody moves, said once, tried again next round
                g = new TagGame(3, area: "40", gather: true);
                g.Host.FreeSpots.Add(new Vec3 { X = 3 });
                g.Play();
                g.It();
                Check.Equal(0, g.Host.Teleports.Count, "moved with too few spots");
                const string room = "Tag: the host needs open ground around them to gather everyone";
                g.Heard(room, "no room");
                Check.That(g.Host.Logged(room), "not logged");
                g.Put(2, 500);
                g.Run(10);
                Check.Equal(0, g.Host.Teleports.Count, "an area without a start spot");
                g.Until(g.At("seconds to run") + 137);
                Check.Equal(2, g.Count("seconds to run"), "next round");
                Check.Equal(2, g.Host.SpotCalls, "not tried again");
                Check.Equal(1, g.Count(room), "said twice");
                g.Clean();
                return "waiting, gathering";
            });

            Add(list, "TG6", () =>
            {
                var g = new TagGame(3, area: "40", gather: true);
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 5 }, new Vec3 { X = -5 } });
                g.Play();
                uint it = g.It();
                uint runner = g.Host.PlayerList.Select(p => p.Id).First(i => i != 0 && i != it);
                uint other = g.Host.PlayerList.Select(p => p.Id).First(i => i != runner && i != it);
                g.Put(other, -20);
                if (it != 0) g.Put(it, 20);
                int moves = g.Host.Teleports.Count;

                // height doesn't count
                g.Put(runner, 39, 60);
                g.Run(10);
                Check.Equal(moves, g.Host.Teleports.Count, "sent back from above the area");

                g.Put(runner, 41);
                double out_ = g.Now;
                g.Until(out_ + 7.5);
                Check.Equal(moves, g.Host.Teleports.Count, "sent back too soon");
                g.Until(out_ + 9);
                Check.Equal(moves + 1, g.Host.Teleports.Count, "not sent back");
                Check.Equal(runner, g.Host.Teleports.Last().Id, "who");
                Check.Equal((float?)null, g.Host.Teleports.Last().Yaw, "they keep looking the way they were");

                // three times; the answer doesn't matter
                g.Until(out_ + 40);
                Check.Equal(moves + 3, g.Host.Teleports.Count, "three returns");

                // then out of play until back inside
                g.Put(it, 39.9f);
                g.Run(2);
                Check.Equal(it, g.It(), "tagged while out of play");
                g.Put(runner, 39);
                g.Run(0.5);
                Check.Equal(runner, g.It(), "back inside and still out");
                g.Clean();

                // an "it" who stays outside: 3 returns of 8 s, then 15 s, and someone else takes over
                g.Put(it, 0);
                g.Put(runner, 300);
                out_ = g.Now;
                g.Until(out_ + 14);
                Check.Equal(runner, g.It(), "the role moved too soon");
                g.Until(out_ + 17);
                Check.That(g.It() != runner, "nobody can be tagged while it stays outside");
                g.Clean();

                // the spot farthest from "it", and a fresh count each round
                g = new TagGame(3, area: "40", gather: true);
                g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 5 }, new Vec3 { X = -5 } });
                g.Play();
                it = g.It();
                runner = g.Runner();
                g.Put(it, 30);
                g.Put(runner, -60);
                g.Run(9);
                Check.Equal((runner, -5f), (g.Host.Teleports.Last().Id, g.Host.Teleports.Last().X), "the far spot");
                g.Put(it, -30);
                g.State(runner, PlayerState.Dead, true);
                g.Put(runner, 0);
                g.Run(1);
                moves = g.Host.Teleports.Count;
                g.State(runner, PlayerState.Dead, false);
                g.Run(1);
                Check.Equal(moves + 1, g.Host.Teleports.Count, "back from the dead, not moved");
                Check.Equal((runner, 5f), (g.Host.Teleports.Last().Id, g.Host.Teleports.Last().X), "respawn: the far spot");
                g.Clean();
                return "play area";
            });

            Add(list, "TG13", () =>
            {
                TagGame g = null;
                uint it = 0, runner = 0, other = 0;
                int moves = 0;
                double out_ = 0;
                void New(string minutes = "2", bool later = false)
                {
                    g = new TagGame(3, minutes: minutes, area: "40", gather: true);
                    g.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 5 }, new Vec3 { X = -5 } });
                    g.Play();
                    if (later) g.Host.TeleportsNow = false;     // before the gathering it would never finish
                    it = g.It();
                    runner = g.Host.PlayerList.Select(p => p.Id).First(i => i != 0 && i != it);
                    other = g.Host.PlayerList.Select(p => p.Id).First(i => i != runner && i != it);
                    g.Put(other, -20);
                    if (it != 0) g.Put(it, 20);
                    moves = g.Host.Teleports.Count;
                }
                void Leave()
                {
                    g.Put(runner, 41);
                    out_ = g.Now;
                }
                int Asked() => g.Host.Teleports.Count;
                void Step(Func<bool> done, string what)
                {
                    for (int i = 0; i < 2000 && !done(); i++) g.Run(0.1);
                    Check.That(done(), what + ": " + g.Said());
                }

                // answered busy, bounded
                New();
                g.Host.TeleportStatus = "Busy";
                Leave();
                g.Until(out_ + 7.5);
                Check.Equal(moves, Asked(), "sent back too soon");
                g.Until(out_ + 9);
                Check.That(Asked() >= moves + 2, "not asked again: " + (Asked() - moves));
                g.Until(out_ + 14);
                Check.Equal(moves + 5, Asked(), "five asks, then it gives up");
                Check.That(g.Host.Teleports.Skip(moves).All(t => t.Id == runner), "all for the runner");
                g.Clean();

                // stops once it works
                New();
                g.Host.TeleportStatus = "Busy";
                Leave();
                g.Until(out_ + 7.5);
                Step(() => Asked() >= moves + 2, "a second ask");
                Check.Equal(moves + 2, Asked(), "two asks");
                g.Host.TeleportStatus = null;
                g.Run(1);
                Check.Equal(moves + 3, Asked(), "the third");
                g.Run(3);
                Check.Equal(moves + 3, Asked(), "asked on after it worked");
                g.Clean();

                // one player's move works while another's still waits: only the waiting one is asked again
                New();
                int For(uint id) => g.Host.Teleports.Skip(moves).Count(x => x.Id == id);
                g.Host.TeleportStatus = "Busy";
                Leave();
                g.Run(0.2);
                g.Put(other, -41);
                Step(() => For(runner) == 2, "the runner's second ask");
                Step(() => For(other) == 2, "the other's second ask");
                g.Host.TeleportStatus = null;
                Step(() => For(runner) == 3, "the runner's third ask");
                g.Host.TeleportStatus = "Busy";
                g.Run(1.5);
                Check.Equal(3, For(runner), "asked on after it worked, while another waits");
                Check.That(For(other) > 2, "the other wasn't asked again");
                g.Clean();

                // busy at once: the pack's own move is still under way
                New(later: true);
                Leave();
                g.Until(out_ + 9);
                Check.Equal(moves + 1, Asked(), "one ask");
                Check.Equal(1, g.Host.Moves.Count, "one answer waiting");
                g.State(runner, PlayerState.Dead, true);
                g.Put(runner, 0);
                g.Run(1);
                g.State(runner, PlayerState.Dead, false);
                g.Run(1);       // long enough for the respawn to be noticed: its move is refused and waits
                Check.Equal(moves + 1, Asked(), "refused before it reaches the game");
                g.Host.Moves.Last()(null);
                g.Run(1);
                Check.Equal(moves + 2, Asked(), "the respawn's move was dropped");
                Check.Equal(runner, g.Host.Teleports.Last().Id, "who");
                g.Clean();

                // the player leaves
                New();
                g.Host.TeleportStatus = "Busy";
                Leave();
                Step(() => Asked() >= moves + 1, "one ask");
                g.Host.RemovePlayer(runner);
                g.Run(4);
                Check.Equal(moves + 1, Asked(), "asked after the player left");
                g.Clean();

                // the round ends
                New(minutes: "2");
                Step(() => g.Count(" seconds!") == 1, "10 s left");
                g.Run(1);
                moves = Asked();
                Leave();
                g.Host.TeleportStatus = "Busy";
                Step(() => g.Its().Count == 0, "the round's end");
                int n = Asked();
                Check.That(n > moves && n < moves + 5, "asks before the end: " + (n - moves));
                g.Run(3);
                Check.Equal(n, Asked(), "asked again after the round");
                g.Clean();

                // the mode is switched off
                New();
                g.Host.TeleportStatus = "Busy";
                Leave();
                Step(() => Asked() >= moves + 1, "one ask");
                g.Rig.S.RequestMode("none");
                g.Run(4);
                Check.Equal(moves + 1, Asked(), "asked after the mode was switched off");
                g.Clean();
                return "a busy teleport is asked again, 5 times at most";
            });

            Add(list, "TG7", () =>
            {
                TagGame g = null;
                uint it = 0, runner = 0;
                // whether "it" at x 100 reaches the runner at 100 + dx, dy up
                bool Tags(float dx, float dy, Action<TagGame> set)
                {
                    g = new TagGame(3);
                    g.Play();
                    it = g.It();
                    runner = g.Runner();
                    set?.Invoke(g);
                    g.Put(it, 100);
                    g.Put(runner, 100 + dx, 1 + dy);
                    g.Run(0.5);
                    g.Clean();
                    return g.It() == runner;
                }
                Check.That(Tags(1.1f, 0, null), "1.1 m");
                Check.That(!Tags(1.3f, 0, null), "1.3 m on foot");
                Check.That(Tags(2.9f, 0, x => x.State(runner, PlayerState.Seated, true)), "2.9 m, seated");
                Check.That(!Tags(3.1f, 0, x => x.State(runner, PlayerState.Seated, true)), "3.1 m, seated");
                Check.That(Tags(0.5f, 1.7f, null), "1.7 m up");
                Check.That(!Tags(0.5f, 1.9f, null), "1.9 m up");
                Check.That(!Tags(0.5f, -1.9f, null), "1.9 m down");
                Check.That(!Tags(1, 0, x => x.State(it, PlayerState.Seated, true)), "it in a seat");
                Check.That(!Tags(1, 0, x => x.State(it, PlayerState.KnockedOut, true)), "it knocked out");
                Check.That(Tags(1, 0, x => x.State(runner, PlayerState.KnockedOut, true)), "a knocked out runner");
                Check.That(Tags(1, 0, x => x.State(runner, PlayerState.InWater, true)), "a swimming runner");
                Check.That(!Tags(1, 0, x => x.State(runner, PlayerState.Dead, true)), "a dead runner");

                // two players with one name, and a name with rich text in it
                g = new TagGame(0);
                g.Add(3, "<b>Ann");
                g.Add(4, "bAnn");
                g.Start();
                g.Run(10);
                uint first = g.It(), second = first == 3 ? 4u : 3u;
                g.Put(second, g.X(first) + 1);
                g.Run(0.5);
                g.Heard("<b>bAnn</b> is it!" + (first == 3 ? " 5 seconds to run" : ""), "the first Ann");
                g.Heard("<b>bAnn (2)</b> is it!" + (first == 4 ? " 5 seconds to run" : ""), "the second Ann");
                // and both names in the scores, at the round's end and when the mode goes off
                g.Run(130);
                bool Both(string text) => text.Contains("bAnn (2)") && text.Replace("bAnn (2)", "").Contains("bAnn");
                var line = g.Texts().FirstOrDefault(t => t.Contains(" wins with ") || t.StartsWith("Tie with "));
                Check.That(line != null && Both(line), "the score line: " + line);
                g.Put(second, 500);
                g.Run(60);
                g.Rig.S.RequestMode("none");
                g.Run(1);
                var over = g.Texts().Last();
                Check.That(over.StartsWith("Tag is over. ") && Both(over), "the last line: " + over);
                g.Clean();
                return "seats, knock-outs, height, names";
            });

            Add(list, "TG8", () =>
            {
                void Gone(TagGame g)
                {
                    g.Run(1);
                    Check.Equal(0, g.Its().Count, "tints left");
                    var scopes = g.Pack.Scopes.ToList();
                    Check.That(scopes.All(s => s.Mode == null), "the mode's scope is still there");
                    Check.Equal(0, scopes.Sum(s => s.Timers.Count + s.Handlers.Count + s.Sleepers.Count + s.QueuedBanners), "left behind");
                    Check.Equal(0, g.Pack.Queue.Count, "queued work");
                    g.Clean();
                }
                void Off(TagGame g)
                {
                    g.Rig.S.RequestMode("none");
                    g.Run(0.2);
                }

                var game = new TagGame(2);
                game.Play();
                game.Run(10);
                Off(game);
                game.Heard("Tag is over", "off early");
                Gone(game);
                int said = game.Host.Banners.Count;
                game.Run(20);
                Check.Equal(said, game.Host.Banners.Count, "more banners");

                game = new TagGame(2);
                game.Play();
                uint it = game.It(), runner = game.Runner();
                game.Run(30);
                Off(game);
                var last = game.Texts().Last();
                Check.That(last.StartsWith("Tag is over. P" + runner + " ") && last.EndsWith(", P" + it + " 0"), "with scores: " + last);
                Gone(game);

                // another banner under 4 s ago: the last one waits, and still shows after the mode
                game = new TagGame(2);
                game.Start();
                game.Run(5);
                said = game.Host.Banners.Count;
                Off(game);
                game.Run(10);
                Check.Equal(said + 1, game.Host.Banners.Count, "the waiting banner: " + game.Said());
                Check.Equal("Tag is over", game.Texts().Last(), game.Said());
                Gone(game);

                // while gathering; the answers come afterwards
                game = new TagGame(3, gather: true);
                game.Host.TeleportsNow = false;
                game.Host.FreeSpots.AddRange(new[] { new Vec3 { X = 3 }, new Vec3 { X = -3 } });
                game.Start();
                game.Run(5);
                Off(game);
                game.Heard("Tag is over", "off while gathering");
                foreach (var move in game.Host.Moves) move(null);
                game.Run(20);
                Check.Equal(0, game.Count("seconds to run"), "a round after the mode");
                Gone(game);

                // and on again
                game.Host.TeleportsNow = true;
                game.Start();
                game.Run(10);
                game.It();
                return "switched off";
            });

            Add(list, "TG9", () =>
            {
                var g = new TagGame(16, area: "80", gather: true);
                for (int i = 0; i < 16; i++) g.Host.FreeSpots.Add(new Vec3 { X = i % 4 * 2, Z = i / 4 * 2, Y = 1 });
                g.Host.TeleportsMove = true;
                g.Start();
                var random = new Random(1);
                double end = g.Now + 600;
                int most = 0, changes = 0;
                long total = 0, ticks = 0;
                var was = "";
                while (g.Now < end)
                {
                    foreach (var p in g.Host.PlayerList.ToList())
                    {
                        float Step() => (float)(random.NextDouble() * 1.6 - 0.8);
                        float x = Math.Max(-90, Math.Min(90, p.X + Step())), z = Math.Max(-90, Math.Min(90, p.Z + Step()));
                        // drawn back to the middle now and then, so they meet
                        if (random.Next(100) == 0) { x /= 10; z /= 10; }
                        g.Put(p.Id, x, 1, z);
                        if (random.Next(1500) == 0) g.State(p.Id, PlayerState.Dead, true);
                        else if (random.Next(40) == 0) g.State(p.Id, PlayerState.Dead, false);
                        if (random.Next(400) == 0) g.State(p.Id, PlayerState.Seated, random.Next(2) == 0);
                    }
                    g.Run(0.1);
                    total += g.Pack.FrameInstructions;
                    ticks++;
                    var its = g.Its();
                    most = Math.Max(most, its.Count);
                    var now = string.Join(",", its);
                    if (now != was) changes++;
                    was = now;
                }
                g.Clean();
                Check.That(g.Count("seconds to run") >= 4, "rounds: " + g.Count("seconds to run"));
                Check.That(changes > 30, "hardly any tags: " + changes);
                Check.Equal(3, most, "most it at once");
                long peak = g.Pack.PeakInstructions, average = total / ticks;
                Check.That(peak < 12000 && average < 5000, "instructions in a frame: " + peak + ", on average " + average);

                // the dearest places to be: everyone 2 m from every "it", then everyone sent back at once
                g = new TagGame(16, area: "80", gather: true);
                for (int i = 0; i < 16; i++) g.Host.FreeSpots.Add(new Vec3 { X = i % 4 * 2, Z = i / 4 * 2, Y = 1 });
                g.Play();
                var green = g.Its();
                foreach (var p in g.Host.PlayerList.ToList()) g.Put(p.Id, green.Contains(p.Id) ? 0 : 2);
                g.Pack.PeakInstructions = 0;
                g.Run(5);
                long crowd = g.Pack.PeakInstructions;
                Check.That(green.SequenceEqual(g.Its()), "a tag at 2 m");
                foreach (var p in g.Host.PlayerList.ToList()) g.Put(p.Id, 90);
                g.Pack.PeakInstructions = 0;
                int moves = g.Host.Teleports.Count;
                g.Run(9);
                Check.Equal(moves + 16, g.Host.Teleports.Count, "everyone is sent back");
                long bus = g.Pack.PeakInstructions;
                Check.That(crowd < 12000 && bus < 16000, "in a crowd " + crowd + ", all sent back " + bus);
                g.Clean();
                return "16 players, 10 minutes, peak " + peak + " instructions, average " + average + "; in a crowd " + crowd + ", all sent back " + bus;
            });

            Add(list, "TG14", () =>
            {
                TagGame Three(bool outfit = true, Action<TagGame> before = null)
                {
                    var t = new TagGame(3, outfit: outfit);
                    foreach (uint i in new uint[] { 0, 1, 2 }) t.Host.Dress(i);
                    before?.Invoke(t);
                    t.Play();
                    return t;
                }
                // everyone but these wears their outfit
                void Bare(TagGame t, string what, params uint[] bare)
                {
                    var want = t.Host.PlayerList.Select(p => p.Id).Where(i => !bare.Contains(i)).OrderBy(i => i);
                    Check.Equal(string.Join(",", want), string.Join(",", t.Dressed()), what + ": dressed");
                }

                var g = Three();
                uint it = g.It(), runner = g.Runner();
                Bare(g, "a round", it);

                // the role passes
                g.Put(runner, g.X(it) + 1);
                for (int i = 0; i < 50 && g.It() != runner; i++) g.Run(0.1);
                Check.Equal(runner, g.It(), "no tag");
                g.Run(0.2);
                Check.That(g.Dressed().Contains(it), "the old it is still bare");
                g.Run(0.4);
                Bare(g, "after a tag", runner);
                g.Put(it, 200);

                // "it" dies, the new body is dressed by the game
                it = runner;
                g.State(it, PlayerState.Dead, true);
                g.Run(1);
                g.Host.NewBody(it);
                g.State(it, PlayerState.Dead, false);
                g.Run(1.1);
                Check.Equal(it, g.It(), "a death moved the role");
                Bare(g, "respawned", it);

                // dead for 15 s: the role moves on
                g.State(it, PlayerState.Dead, true);
                g.Run(17);
                uint next = g.It();
                Check.That(next != it, "a dead it kept the role");
                g.Host.NewBody(it);
                g.State(it, PlayerState.Dead, false);
                Bare(g, "the role moved", next);
                g.Run(3);
                Bare(g, "and stays", next);

                // "it" leaves
                g.Host.RemovePlayer(next);
                g.Run(5);
                Bare(g, "it left", g.It());
                g.Clean();

                // mode off mid-round
                g = Three();
                g.Rig.S.RequestMode("none");
                g.Run(0.1);
                Bare(g, "mode off");
                Check.Equal(0, g.Its().Count, "tints left");

                // a fault
                g = Three();
                it = g.It();
                Bare(g, "before the fault", it);
                g.Pack.Fault("test");
                Bare(g, "after a fault");

                // the setting off
                g = Three(outfit: false);
                for (int tag = 0; tag < 2; tag++)
                {
                    it = g.It();
                    runner = g.Runner(tag == 0 ? it : 99u);
                    g.Put(runner, g.X(it) + 1);
                    g.Run(0.3);
                    Check.Equal(runner, g.It(), "no tag with the setting off");
                    g.Put(it, 100 + 100 * tag);
                    g.Run(6);
                }
                g.Run(130);
                Check.That(g.Count("wins with") + g.Count("Tie with") > 0, "no round end: " + g.Said());
                Check.Equal("0 0", g.Host.TakeOffs.Count + " " + g.Host.GiveBacks.Count, "outfit calls with the setting off");
                g.Clean();

                // every take-off fails: the round goes on
                g = Three(before: t => t.Host.TakeOffFails = 1000);
                for (int tag = 0; tag < 2; tag++)
                {
                    it = g.It();
                    runner = g.Runner();
                    g.Put(runner, g.X(it) + 1);
                    for (int i = 0; i < 60 && g.It() != runner; i++) g.Run(0.1);
                    Check.Equal(runner, g.It(), "no tag while take-offs fail");
                    g.Put(it, 100 + 100 * tag);
                    g.Run(4);
                }
                g.Run(130);
                Check.That(g.Count("wins with") + g.Count("Tie with") > 0, "no round end: " + g.Said());
                Check.Equal(PackState.Running, g.Pack.Info.State, "the pack: " + g.Rig.LastErrors());
                return "it bare, given back, setting off, failures";
            });

            // Alone in its process this is a cold start. The self-test runs it before anything else has warmed up MoonSharp.
            Add(list, "TG12", () =>
            {
                var g = new TagGame(4, area: "80", gather: true, realClock: true);
                for (int i = 0; i < 16; i++) g.Host.FreeSpots.Add(new Vec3 { X = i % 4 * 2, Z = i / 4 * 2, Y = 1 });
                double load = g.Pack.PeakMs;
                g.Pack.PeakMs = 0;
                g.Start();
                double start = g.Pack.PeakMs;
                g.Pack.PeakMs = 0;
                g.Run(20);
                g.It();
                g.Clean();
                return "load " + load.ToString("F1") + " ms, start " + start.ToString("F1") + " ms, then at most " + g.Pack.PeakMs.ToString("F1") + " ms";
            });

            Add(list, "TG10", () =>
            {
                const string wide = "WWWWWWWWWWWWWWWW";
                var seen = BannerLines("Bartholomew_2016 wins with 600! Maximiliana Rose 598, " + wide + " 597");
                Check.Equal("Bartholomew_2016 wins/with 600! Maximiliana Rose/598,/WWWWWWWWWWWWWW/WW 597", string.Join("/", seen), "as the game broke it");

                var g = new TagGame(2);
                string Lines(string names) => g.Rig.Eval(g.Pack, @"
  local R = require('shared/rules')
  local raw = { " + names + @" }
  local n, bold, rows = {}, {}, {}
  for i = 1, 3 do
    n[i] = R.fit(raw[i])
    local same = 1
    for j = 1, i - 1 do if raw[j] == raw[i] then same = same + 1 end end
    if same > 1 then n[i] = R.numbered(n[i], same + 13) end
    bold[i] = '<b>' .. n[i] .. '</b>'
    rows[i] = { id = i, name = n[i], score = 603 - 3 * i }
  end
  local tie = {}
  for i = 1, 3 do tie[i] = { id = i, name = n[i], score = 600 } end
  local out = { R.score_line(rows), R.score_line(tie), R.score_line({ tie[1], tie[2] }), 'Tag is over. ' .. R.standings(rows) }
  for k = 1, 3 do
    local some, plain = {}, {}
    for i = 1, k do some[i], plain[i] = bold[i], n[i] end
    out[#out + 1] = R.it_line(some) .. ' 5 seconds to run'
    out[#out + 1] = R.minute_line(plain)
  end
  return table.concat(out, '\n')").String;
                // Three names of any one character, different players and then one name three times.
                for (int c = 33; c < 127; c++)
                {
                    if (c == '<' || c == '>') continue;
                    string of = "string.rep(string.char(" + c + "), ";
                    foreach (var names in new[] { of + "20), " + of + "20) .. ' ', " + of + "20) .. '  '", of + "20), " + of + "20), " + of + "20)" })
                    {
                        var texts = Lines(names).Split('\n');
                        Check.Equal(10, texts.Length, "lines made");
                        foreach (var text in texts) BannerFits(text);
                    }
                }
                foreach (var text in Lines("'Bartholomew_2016', 'Maximiliana Rose', '" + wide + "'").Split('\n')) BannerFits(text);
                foreach (var whole in new[] { "Bartholomew_2016", "Maximiliana Rose", "WOBBLY DUCKS", "xX_Shadow_Xx", "TheRealGamer_123", "Wobbly Ducks_1" })
                    Says(g.Rig, g.Pack, "require('shared/rules').fit('" + whole + "')", whole);
                Says(g.Rig, g.Pack, "require('shared/rules').fit('" + wide + "')", "WWWWWWWWWW");
                Says(g.Rig, g.Pack, "require('shared/rules').numbered('Bartholomew_2016', 2)", "Bartholomew (2)");
                // What the self-test sends as the longest banners is what the rules make.
                var made = Lines("'Bartholomew_2016', 'Maximiliana Rose', '" + wide + "'").Split('\n');
                foreach (var (_, text, _) in TestPacks.LongBanners) Check.That(made.Contains(text), "not a line of the rules: " + text);

                // Whole games: every banner the mode itself says, with and without room to gather.
                int said = 0;
                foreach (bool room in new[] { true, false })
                {
                    g = new TagGame(0, gather: true);
                    for (uint i = 0; i < 13; i++) g.Add(i == 1 ? 13u : i, wide);
                    if (room) for (int i = 0; i < 16; i++) g.Host.FreeSpots.Add(new Vec3 { X = 10 * i, Y = 1, Z = 5 });
                    g.Start();
                    g.Run(200);      // into the second round, far enough for "Tag is over" to have the scores
                    g.Rig.S.RequestMode("none");
                    g.Run(5);
                    foreach (var part in new[] { "Green is it", "seconds to run", "Still it", " seconds!", "Next round in", "Tag is over. " })
                        Check.That(g.Count(part) > 0, "never said: " + part);
                    Check.Equal(room ? 0 : 1, g.Count("open ground"), "the warning");
                    foreach (var text in g.Texts()) BannerFits(text);
                    said += g.Texts().Count;
                    g.Clean();
                }
                BannerFits("Tag is waiting for another player");
                return said + " banners of whole games, and 92 characters, fit 4 lines";
            });

            Add(list, "TG11", () =>
            {
                var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var why = TestPacks.WriteTag(root);
                    Check.That(why == null, why);
                    var g = new TagGame(0, TestPacks.LongRound, gather: true, from: new FolderSource(root).List().Single());
                    g.Add(0);
                    g.Add(2089);
                    for (int i = 1; i <= 16; i++) g.Host.FreeSpots.Add(new Vec3 { X = 3 * i, Y = 40.25f, Z = -86.5f });
                    string Typed(string lua) => Ws(g.Rig, "ws run " + TestPacks.TagTest + " " + lua, actor: 0);
                    string Line(string part) => g.Host.Logs.LastOrDefault(l => l.Contains(part)) ?? "no \"" + part + "\": " + g.Rig.LastErrors();

                    Typed(TestPacks.SpotsLine(2089));
                    Check.That(Line("spots ").EndsWith("spots 16 3.000 40.250 -86.500"), Line("spots "));
                    Check.That(Line("moved ").EndsWith("moved true nil"), Line("moved "));
                    Check.Equal(2089u, g.Host.Teleports.Last().Id, "who was moved");
                    g.State(2089, PlayerState.Dead, true);
                    Typed(TestPacks.DeadLine(2089));
                    Check.That(Line("dead-spots ").EndsWith("dead-spots nil dead dead true"), Line("dead-spots "));
                    g.State(2089, PlayerState.Dead, false);

                    g.Start();
                    g.Put(0, 0);
                    g.Put(2089, 50);
                    g.Run(20);
                    Check.Equal(1, g.Host.LogCount("tag-ready"), "ready after the head start");
                    uint it = g.It(), runner = g.Runner();
                    g.Put(runner, g.X(it) + 1);
                    g.Run(0.2);
                    Check.Equal(runner, g.It(), "the copy tags");
                    g.Put(runner, g.X(it) + 50);     // apart, as the self-test puts them
                    g.Run(8);
                    Check.Equal(2, g.Host.LogCount("tag-ready"), "ready again after the waits");

                    // The move mode, switched off while its teleport is under way.
                    g.Rig.S.RequestMode("none");
                    g.Run(1);
                    g.Host.TeleportsNow = false;
                    g.Rig.S.RequestMode(TestPacks.MoveKey);
                    g.Run(0.2);
                    Check.That(Line("move asked ").EndsWith("move asked true nil to 48.000 40.250 -86.500"), Line("move asked "));
                    Check.Equal(1, g.Pack.PendingMoves.Count, "under way");
                    g.Rig.S.RequestMode("none");
                    g.Run(0.2);
                    Check.Equal(1, g.Pack.PendingMoves.Count, "still under way with the mode off");
                    g.Host.Moves.Last()(null);
                    g.Run(0.2);
                    Check.That(g.Pack.PendingMoves.Count == 0 && !g.Host.Logged("move done ran"), "its done ran, or its slot is taken");
                    Typed(TestPacks.AgainLine(2089));
                    Check.That(Line("again ").EndsWith("again true nil"), Line("again "));
                    g.Clean();
                    return "the pack, its ready line, the move mode and the three typed lines";
                }
                finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
            });
        }
    }
}
