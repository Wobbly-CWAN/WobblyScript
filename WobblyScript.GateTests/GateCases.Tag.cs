using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The bundled Tag pack: TG1 rules.lua, TG2 a whole round, TG3 "it" leaving, dying and being two, TG4 joining, TG5 waiting
    // and gathering, TG6 the play area, TG7 seats, knock-outs and height, TG8 switching off, TG9 16 players for 10 minutes.
    internal static partial class GateCases
    {
        /// <summary>The bundled Tag on a fake world. Ids from 0; player i stands at x = 10 i.</summary>
        private sealed class TagGame
        {
            public readonly Rig Rig = new Rig();
            public PackRuntime Pack;
            public TestHost Host => Rig.Host;
            public double Now => Host.Time;

            public TagGame(int players, string minutes = "2", string area = "off", bool gather = false)
            {
                Host.PlayerList.Clear();
                for (uint i = 0; i < players; i++) Add(i);
                Host.Settings["tag/minutes"] = minutes;
                Host.Settings["tag/area"] = area;
                Host.Settings["tag/gather"] = gather ? "true" : "false";
                Host.TeleportsNow = true;
                var dir = new BundledSource().List().First(d => d.Id == "tag");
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
                Rig.S.RequestMode("tag:tag");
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
                Is(Touch("1.6", "0", "0", "false"), "true");
                Is(Touch("0", "0", "1.61", "false"), "false");
                Is(Touch("1.2", "0", "1.2", "false"), "false");
                Is(Touch("3", "0", "0", "true"), "true");
                Is(Touch("3.01", "0", "0", "true"), "false");
                Is(Touch("0", "-1.8", "0", "false"), "true");
                Is(Touch("0", "1.81", "0", "false"), "false");
                Is(Touch("0", "1.81", "0", "true"), "false");
                Is(r + ".names({'Ann'})", "Ann");
                Is(r + ".names({'Ann','Bob'})", "Ann and Bob");
                Is(r + ".names({'Ann','Bob','Cy'})", "Ann, Bob and Cy");
                Is(r + ".clean('<b>Ann</b>')", "bAnn/b");
                Is(r + ".clean('<<abcdefghijklmnopqrstu')", "abcdefghijklmnop");
                Is(r + ".clean('Ann\\nBob')", "AnnBob");
                Is(r + ".clean('< >')", "Player");
                string Line(string what, params (string Name, double Score)[] rows) => r + "." + what + "(" + r + ".ranking({" +
                    string.Join(",", rows.Select((x, i) => "{id=" + i + ",name='" + x.Name + "',score=" +
                        x.Score.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}")) + "}))";
                Is(Line("score_line", ("Cy", 40.9), ("Ann", 142.2), ("Bob", 98), ("Di", 1)), "Ann wins with 142! Bob 98, Cy 40");
                Is(Line("score_line", ("Ann", 50), ("Bob", 48.9)), "Ann wins with 50! Bob 48");
                Is(Line("score_line", ("Ann", 49.5), ("Bob", 50)), "It's a tie! Bob and Ann with 50");
                Is(Line("score_line", ("A", 9), ("B", 9), ("C", 9), ("D", 9)), "It's a tie! A, B and C with 9");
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
                Check.Equal(1, g.Count("1 minute left. P" + it + " is it"), "one minute: " + g.Said());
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
                g.Put(others[0], 101.5f);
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
                g.Add(1);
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
                g.Add(1);
                g.Run(1);
                Check.Equal(1, g.Host.SpotCalls, "no gather");
                Check.Equal(16, g.Host.SpotsAsked, "spots asked");
                Check.Equal((1u, 103f), (g.Host.Teleports.Single().Id, g.Host.Teleports.Single().X), "the move");
                g.Put(1, 130);
                g.Run(12);
                Check.Equal(1, g.Host.Teleports.Count, "the area isn't round the host");

                // after waiting it gathers again
                g.Host.RemovePlayer(1);
                g.Run(6);
                g.Add(1);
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
                Check.That(Tags(1.5f, 0, null), "1.5 m");
                Check.That(!Tags(2.0f, 0, null), "2 m on foot");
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
                g.Add(1, "<b>Ann");
                g.Add(2, "bAnn");
                g.Start();
                g.Run(10);
                uint first = g.It(), second = first == 1 ? 2u : 1u;
                g.Put(second, g.X(first) + 1);
                g.Run(0.5);
                g.Heard("<b>bAnn</b> is it!" + (first == 1 ? " 5 seconds to run" : ""), "the first Ann");
                g.Heard("<b>bAnn (2)</b> is it!" + (first == 2 ? " 5 seconds to run" : ""), "the second Ann");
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

                // another banner under 4 s ago: the last one is dropped with the mode
                game = new TagGame(2);
                game.Start();
                game.Run(5);
                said = game.Host.Banners.Count;
                Off(game);
                game.Run(10);
                Check.Equal(said, game.Host.Banners.Count, "a queued banner outlived the mode: " + game.Said());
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
        }
    }
}
