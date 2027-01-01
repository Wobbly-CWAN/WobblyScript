using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The bundled Vote Kick pack over a fake Host Tools: VK1 loading, VK2 what the host is asked, VK3 a vote that passes, VK4 one that
    // fails and the waits after it, VK5 who can't be voted out, VK6 one vote per PC, VK7 early ends, VK8 leavers, VK9 who can
    // start, VK10 the kick comes from the ticker, VK11 a guest the host can't remove, VK12 the smallest game, VK13 the permission
    // taken back, VK14 no emote keys, VK15 the contract, VK16 the tally through the vote, ballots changed, joiners, cancel, offline,
    // VK17 the target gone as the vote passes, VK18 the permission never given, VK19 without Host Tools or with an old one. OPT1-OPT5
    // the manifest's "optional", HID1 which bundled packs are left out of the host's lists.
    internal static partial class GateCases
    {
        /// <summary>The bundled Vote Kick on a fake world. Player 0 is the host, the others have a PC each; ids from 0.</summary>
        private sealed class VoteGame
        {
            public readonly Rig Rig = new Rig();
            public readonly FakeHt Ht;
            public PackRuntime Pack;
            public TestHost Host => Rig.Host;
            public double Now => Host.Time;

            public VoteGame(int players = 5, Action<VoteGame> before = null, params string[] settings)
            {
                Host.PlayerList.Clear();
                Host.Session = SessionKind.CustomGame;
                for (uint i = 0; i < players; i++) Add(i);
                Ht = FakeHt.Add(Rig);
                Ht.Pc[0] = 0;
                Rig.Approved.Add("votekick/" + FakeHt.Grant);
                foreach (var s in settings) Host.Settings["votekick/" + s.Split('=')[0]] = s.Split('=')[1];
                before?.Invoke(this);
                Pack = Rig.Start(VotePack());
                Check.That(Pack != null, "Vote Kick didn't start: " + Rig.Last.Reason);
                Rig.Idle();
                Rig.Diff.Poll(Rig.S, Host);
            }

            public void Add(uint id, string name = null)
            {
                Host.AddPlayer(id, name ?? "P" + id, id == 0, primary: id == 0);
                Host.Place(id, 10 * id, 1, 0);
            }

            public void Run(double seconds)
            {
                double end = Now + seconds - 0.01;
                while (Now < end)
                {
                    Host.Time += 0.1 - Rig.FrameSeconds;
                    Rig.Frame();
                }
            }

            public void Cmd(uint player, string line)
            {
                var words = line.Split(' ');
                Rig.S.Commands.Run(words, player, !Host.PlayerById(player).Value.IsLocal, player == 0, out bool error);
                Check.That(!error, "the command was refused: " + line);
                Run(0.7);
            }

            public void Emote(uint player, bool up)
            {
                Ht.Emote(player, up ? "Thumbs Up" : "Thumbs Down");
                Run(0.7);
            }

            public List<string> Heard => Host.Banners.Where(b => b.Target == null).Select(b => b.Text).ToList();
            public List<string> Told(uint player) => Host.Banners.Where(b => b.Target == player).Select(b => b.Text).ToList();
            /// <summary>The last banner everyone got, once the banner queue is through.</summary>
            public string Last() { Run(4.5); return Heard.LastOrDefault(); }
            public string LastTold(uint player) { Run(4.5); return Told(player).LastOrDefault(); }

            public void Clean()
            {
                Check.That(Pack.Info.State == PackState.Running, "Vote Kick stopped: " + Pack.Info.Reason);
                foreach (var b in Host.Banners) BannerFits(b.Text);
            }
        }

        private static PackDir VotePack() => new BundledSource().List().First(d => d.Id == "votekick");

        private static void VoteKick(List<GateCase> list)
        {
            Add(list, "VK1", () =>
            {
                var rig = new Rig();
                rig.Host.Session = SessionKind.CustomGame;
                Check.That(rig.Start(VotePack()) == null, "it started without Host Tools");
                Check.Equal("needs Host Tools, which isn't installed", rig.Last.Reason, "reason");
                var m = rig.Last.Manifest;
                Check.Equal("Vote Kick 1.2.0 1.2 starters,needed,min_players,seconds,guest everyone,two_thirds,4,30,player",
                    m.Name + " " + m.Version + " " + m.MinRuntime + " " + string.Join(",", m.Settings.Select(s => s.Id)) + " " +
                    string.Join(",", m.Settings.Select(s => s.Default)), "manifest");
                Check.Equal("", BundledSource.DefaultHostPacks, "off by default");
                return "refused without Host Tools";
            });
            Add(list, "VK2", () =>
            {
                var rig = new Rig();
                rig.Host.Session = SessionKind.CustomGame;
                FakeHt.Add(rig);
                Check.That(rig.Start(VotePack()) != null, "it didn't start: " + rig.Last.Reason);
                var asked = Grants.Asked(rig.Last.Manifest, rig.S.Modules);
                Check.Equal(FakeHt.Grant + " " + FakeHt.Label, string.Join(";", asked.Select(a => a.Grant + " " + a.Label)), "asked");
                return "loads unticked; the host is asked";
            });
            Add(list, "VK3", () =>
            {
                var g = new VoteGame(5, x => x.Host.PlayerList[1] = Named(x.Host.PlayerList[1], "<b>Anna</b>"));
                g.Cmd(2, "votekick 1");
                Check.Equal("Vote: kick bAnna/b? Thumbs up = yes, thumbs down = no. 30 s", g.Heard.Single(), "start");
                // Electorate: PCs of 0, 2, 3 and 4; three of four are needed, and the starter answers like everyone else.
                g.Emote(2, true);
                g.Emote(3, true);
                Check.Equal(0, g.Ht.Kicks.Count, "two of four passed");
                g.Emote(4, true);
                var k = g.Ht.Kicks.Single();
                Check.Equal("1 pc voted out, 3 to 0, started by P2 The players here voted you out. False",
                    k.Id + " " + k.Scope + " " + k.Reason + " " + k.Message + " " + k.ForPlayer, "the kick");
                Check.Equal("bAnna/b was voted out, 3 to 0.", g.Last(), "result");
                g.Run(40);
                Check.Equal(1, g.Ht.Kicks.Count, "kicked again");
                g.Clean();
                return "3 of 4 by emote, one kick from the ticker";
            });
            Add(list, "VK4", () =>
            {
                var g = new VoteGame(5);
                g.Cmd(2, "votekick P1");
                g.Emote(3, true);
                g.Emote(4, true);
                g.Run(30);
                Check.Equal("Vote failed, 2 of 3 needed.", g.Last(), "silence counts as no");
                Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                double failedAt = g.Now;
                g.Cmd(2, "votekick P3");
                Check.That(g.LastTold(2).StartsWith("Wait "), "the gap between votes: " + g.Told(2).Last());
                g.Run(31);
                g.Cmd(2, "votekick P3");
                Check.That(g.LastTold(2).StartsWith("You started a vote a moment ago. Wait "), "starter cooldown: " + g.Told(2).Last());
                g.Cmd(3, "votekick P1");
                Check.That(g.LastTold(3).StartsWith("There was a vote against P1 a moment ago. Wait "), "target cooldown: " + g.Told(3).Last());
                // A rejoin under another id is the same PC number.
                g.Ht.Pc[9] = g.Ht.PcOf(1);
                g.Host.RemovePlayer(1);
                g.Add(9, "Back");
                g.Run(1);
                g.Cmd(3, "votekick Back");
                Check.That(g.LastTold(3).StartsWith("There was a vote against Back a moment ago."), "after a rejoin: " + g.Told(3).Last());
                g.Run(failedAt + 301 - g.Now);
                g.Cmd(2, "votekick P3");
                Check.That(g.Heard.Last().StartsWith("Vote: kick P3?"), "the starter after 5 min: " + g.Heard.Last());
                g.Cmd(0, "votecancel");
                g.Run(failedAt + 601 - g.Now);
                g.Cmd(3, "votekick Back");
                Check.That(g.Heard.Last().StartsWith("Vote: kick Back?"), "the target after 10 min: " + g.Heard.Last());
                g.Clean();
                return "fails on time; 30 s gap, 5 min starter, 10 min target PC";
            });
            Add(list, "VK5", () =>
            {
                var g = new VoteGame(6);
                g.Ht.Pc[1] = 0;
                g.Ht.Guests.Add(1);
                g.Ht.Staff.Add(2);
                g.Ht.Leaving.Add(3);
                void Refused(string target, string why)
                {
                    g.Cmd(4, "votekick " + target);
                    Check.Equal(why, g.LastTold(4), target);
                }
                Refused("P0", "You can't vote out the host's players.");
                Refused("P1", "You can't vote out the host's players.");
                Refused("P2", "You can't vote out the host's players.");
                Refused("P3", "P3 is already leaving.");
                g.Ht.Rated = true;
                Refused("P5", "Too many kicks lately. Try again in a few minutes.");
                g.Ht.Rated = false;
                Refused("P4", "You can't vote yourself out.");
                Refused("Nobody", "There is no player called Nobody.");
                g.Host.PlayerList[5] = Named(g.Host.PlayerList[5], "P4");
                Refused("p4", "2 players have that name. Use the number: 4, 5.");
                Check.Equal(0, g.Heard.Count, "a vote started");
                g.Clean();
                return "host's PC, staff, leaving, self, unknown, twice";
            });
            Add(list, "VK6", () =>
            {
                // 1 and 2 share a PC (2 is its guest), 3 and 4 share another, 5 and 6 have their own.
                var g = new VoteGame(7);
                g.Ht.Pc[1] = g.Ht.Pc[2] = 1;
                g.Ht.Pc[3] = g.Ht.Pc[4] = 2;
                g.Ht.Guests.Add(2);
                g.Ht.Guests.Add(4);
                g.Cmd(5, "votekick P1");
                Check.Equal("Vote: kick P1 and P2? Thumbs up = yes, thumbs down = no. 30 s", g.Heard.Last(), "the whole PC");
                // PCs 0, {3,4}, 5, 6: three of four. The target's PC has no vote; two players on one PC are one vote.
                g.Emote(2, true);
                g.Emote(1, true);
                g.Emote(3, true);
                g.Emote(4, true);
                g.Emote(5, true);
                Check.Equal(0, g.Ht.Kicks.Count, "a PC counted twice");
                g.Cmd(2, "yes");
                Check.Equal("You have no vote in this one.", g.LastTold(2), "the target's PC");
                g.Emote(6, true);
                Check.Equal("1 pc voted out, 3 to 0, started by P5", g.Ht.Kicks.Single().Id + " " + g.Ht.Kicks.Single().Scope + " " + g.Ht.Kicks.Single().Reason, "kick");
                Check.Equal("P1 and P2 were voted out, 3 to 0.", g.Last(), "result");
                // A guest alone: the rest of their PC has no vote in it either, another PC's guest does.
                g.Run(31);
                g.Cmd(5, "votekick P4");
                Check.Equal("Vote: kick P4? Thumbs up = yes, thumbs down = no. 30 s", g.Heard.Last(), "a guest");
                g.Cmd(3, "yes");
                Check.Equal("You have no vote in this one.", g.LastTold(3), "the guest's PC");
                g.Emote(2, true);
                g.Emote(0, true);
                g.Emote(5, true);
                Check.Equal("4 player", g.Ht.Kicks.Last().Id + " " + g.Ht.Kicks.Last().Scope, "only the guest");
                g.Clean();
                return "one vote per PC; the target's PC has none";
            });
            Add(list, "VK7", () =>
            {
                var g = new VoteGame(5);
                g.Cmd(2, "votekick P1");
                g.Emote(3, false);
                Check.Equal(1, g.Heard.Count, "one no of four ends nothing");
                g.Emote(4, false);
                Check.Equal("Vote failed, 0 of 3 needed.", g.Last(), "can't pass any more");
                g.Run(31);
                var h = new VoteGame(5, null, "needed=half");
                h.Cmd(2, "votekick P1");
                h.Emote(2, true);
                h.Emote(3, true);
                Check.Equal(0, h.Ht.Kicks.Count, "half of four isn't more than half");
                h.Emote(4, true);
                Check.Equal(1, h.Ht.Kicks.Count, "three of four");
                var a = new VoteGame(5, null, "needed=all");
                a.Cmd(2, "votekick P1");
                a.Emote(2, true);
                a.Emote(3, true);
                a.Emote(4, true);
                Check.Equal(0, a.Ht.Kicks.Count, "all means all");
                a.Emote(0, false);
                Check.Equal("Vote failed, 3 of 4 needed.", a.Last(), "one no ends it");
                g.Clean();
                return "ends as soon as it can't pass or has passed";
            });
            Add(list, "VK8", () =>
            {
                var g = new VoteGame(5);
                g.Cmd(2, "votekick P1");
                g.Host.RemovePlayer(1);
                g.Run(1);
                Check.Equal("P1 left.", g.Last(), "the target leaves");
                g.Run(31);
                // Neither passed nor failed: the same starter may ask again.
                g.Cmd(2, "votekick P3");
                Check.That(g.Heard.Last().StartsWith("Vote: kick P3?"), "cooldown after a leaver: " + g.Told(2).LastOrDefault());
                // PCs 0, 2, 4: two needed. 4 votes and leaves: the vote and the place go, two of two needed.
                g.Emote(4, true);
                g.Host.RemovePlayer(4);
                g.Run(1);
                g.Emote(2, true);
                Check.Equal(0, g.Ht.Kicks.Count, "a leaver's vote counted");
                g.Emote(0, true);
                Check.Equal("voted out, 2 to 0, started by P2", g.Ht.Kicks.Single().Reason, "the rest");
                var all = new VoteGame(4);
                all.Ht.Pc[2] = all.Ht.Pc[3] = 1;
                all.Ht.Guests.Add(3);
                all.Cmd(2, "votekick P3");
                all.Host.RemovePlayer(0);
                all.Run(1);
                Check.Equal(0, all.Ht.Kicks.Count, "nobody left to vote and it passed");
                g.Clean();
                return "target and voter leaving";
            });
            Add(list, "VK9", () =>
            {
                var h = new VoteGame(5, null, "starters=host");
                h.Cmd(2, "votekick P1");
                Check.Equal("Only the host can start a vote here.", h.LastTold(2), "a joined player");
                h.Cmd(0, "votekick P1");
                Check.That(h.Heard.Count == 1, "the host couldn't start");

                // 1 is the target, 2 stands 2 m from it, 3 elsewhere.
                h.Host.Place(2, 12, 1, 0);
                h.Run(40);
                int told = h.Host.Banners.Count;
                h.Emote(2, false);
                h.Emote(2, false);
                Check.Equal(told, h.Host.Banners.Count, "thumbs down starts nothing with host only");
                var choice = h.Pack.Info.Manifest.Settings.First(x => x.Id == "starters");
                Check.Equal("host,everyone Host only,Anyone (two thumbs down)",
                    string.Join(",", choice.Values) + " " + string.Join(",", choice.Labels), "the choices");

                // The default, and a value saved by an older version.
                foreach (var saved in new[] { new string[0], new[] { "starters=modded" } })
                {
                    var m = new VoteGame(5, null, saved);
                    m.Host.Place(2, 12, 1, 0);
                    m.Emote(2, false);
                    m.Emote(2, false);
                    Check.That(m.Heard.Count == 1, "thumbs down didn't start a vote with " + string.Join(",", saved));
                    m.Emote(3, true);
                    Check.Equal("Your vote counted.", m.LastTold(3), "a yes by emote");
                    m.Emote(4, false);
                    Check.Equal("Your vote counted.", m.LastTold(4), "a no by emote");
                    m.Emote(1, false);
                    Check.Equal(0, m.Told(1).Count, "the player voted on has no vote");
                }

                var g = new VoteGame(5);
                g.Host.Place(2, 12, 1, 0);
                g.Host.Place(3, 14.5f, 1, 0);
                g.Emote(2, false);
                Check.Equal("Thumbs down again to start a vote to kick P1.", g.LastTold(2), "the hint");
                Check.Equal(0, g.Heard.Count, "one thumbs down started it");
                g.Run(7);
                g.Emote(2, false);
                Check.Equal(0, g.Heard.Count, "7 s apart");
                g.Host.Place(3, 12.5f, 1, 0);
                g.Emote(2, false);
                Check.Equal(0, g.Heard.Count, "another player is nearest now");
                g.Emote(4, false);
                g.Emote(4, false);
                Check.Equal(0, g.Heard.Count, "nobody within 3 m");
                g.Emote(2, false);
                Check.That(g.Heard.Count == 1 && g.Heard[0].StartsWith("Vote: kick P3?"), "two near the same player: " + string.Join("|", g.Heard));
                // During the vote a thumbs down is a no, never another start. The starter's own counts after a moment.
                g.Run(4);
                g.Emote(2, false);
                g.Emote(1, false);
                g.Emote(4, false);
                Check.Equal("Vote failed, 0 of 3 needed.", g.Last(), "noes");
                g.Clean();
                return "host only; else thumbs down twice, also with a saved \"modded\"";
            });
            // The starter who keeps giving thumbs down doesn't vote No in their own vote right away.
            Add(list, "VK20", () =>
            {
                var g = new VoteGame(5);
                g.Host.Place(2, 12, 1, 0);
                g.Emote(2, false);
                g.Emote(2, false);
                Check.That(g.Heard.Count == 1 && g.Heard[0].StartsWith("Vote: kick P1?"), "the start: " + string.Join("|", g.Heard));
                int Counted() => g.Told(2).Count(t => t == "Your vote counted.");
                g.Run(0.3);             // 1 s after the start
                g.Emote(2, false);
                g.Run(2);
                Check.Equal(0, Counted(), "1 s after the start");
                g.Run(1.3);             // 5 s after it
                g.Emote(2, false);
                g.Run(4.5);
                Check.Equal(1, Counted(), "5 s after the start");
                g.Clean();
                return "a third thumbs down is no No until 4 s are over";
            });
            Add(list, "VK10", () =>
            {
                // The deciding answer is a joined player's cmd yes: the kick still acts for nobody.
                var g = new VoteGame(4);
                g.Cmd(2, "votekick P1");
                g.Cmd(2, "yes");
                g.Cmd(3, "yes");
                Check.Equal("False", g.Ht.Kicks.Single().ForPlayer.ToString(), "for a player");
                // The same call inside a command handler is what Host Tools refuses.
                g.Rig.Approved.Add("inside/" + FakeHt.Grant);
                var pack = g.Rig.Start(Rig.Dir("inside", "local hosttools = use('hosttools')\n" +
                    "commands.register{ id = 'out', who = 'everyone', run = function(p)\n" +
                    "  local ok, why = pcall(hosttools.kick, players.find('3'))\n  print('got ' .. tostring(ok) .. ' ' .. tostring(why)) end }",
                    ", \"uses\": { \"hosttools\": 1 }, \"permissions\": [\"hosttools.kick\"]"));
                Check.That(pack != null, "didn't start: " + g.Rig.Last.Reason);
                g.Rig.Idle();
                g.Cmd(2, "out");
                Check.That(g.Host.Logs.Any(l => l.Contains("got false") && l.Contains("not allowed")),
                    "inside a command: " + g.Rig.LastErrors() + " " + g.Host.Logs.LastOrDefault());
                Check.Equal(1, g.Ht.Kicks.Count, "kicks");
                g.Clean();
                return "the ticker kicks; a command handler may not";
            });
            Add(list, "VK11", () =>
            {
                var g = new VoteGame(5);
                g.Ht.Pc[1] = g.Ht.Pc[2] = 1;
                g.Ht.Guests.Add(2);
                g.Ht.KickFails = "not available right now";
                g.Cmd(3, "votekick P2");
                g.Emote(3, true);
                g.Emote(4, true);
                g.Emote(0, true);
                Check.Equal("This host can't remove a single guest.", g.Last(), "banner");
                Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                g.Run(31);
                g.Ht.KickFails = null;
                g.Cmd(3, "votekick P2");
                Check.That(g.Heard.Last().StartsWith("Vote: kick P2?"), "a cooldown: " + g.Told(3).LastOrDefault());
                g.Ht.KickFails = "the game didn't do it";
                g.Emote(3, true);
                g.Emote(4, true);
                g.Emote(0, true);
                Check.Equal("P2 couldn't be voted out.", g.Last(), "another word");
                g.Clean();
                return "no second kick, no cooldown";
            });
            Add(list, "VK12", () =>
            {
                var g = new VoteGame(3);
                g.Cmd(1, "votekick P2");
                Check.Equal("A vote needs at least 4 players.", g.LastTold(1), "three");
                var h = new VoteGame(3, null, "min_players=3");
                h.Cmd(1, "votekick P2");
                Check.That(h.Heard.Count == 1, "3 of 3 didn't start");
                g.Add(3);
                g.Run(1);
                g.Cmd(1, "votekick P2");
                Check.That(g.Heard.Count == 1, "four didn't start");
                return "4 by default";
            });
            Add(list, "VK13", () =>
            {
                var g = new VoteGame(5);
                g.Cmd(2, "votekick P1");
                g.Rig.Approved.Clear();
                g.Emote(2, true);
                g.Emote(3, true);
                g.Emote(4, true);
                Check.Equal("The host switched vote kicks off.", g.Last(), "mid-vote");
                Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                g.Run(31);
                g.Cmd(2, "votekick P1");
                Check.Equal("The host switched vote kicks off.", g.LastTold(2), "a new vote");
                g.Clean();
                return "taken back: no kick, no fault";
            });
            Add(list, "VK14", () =>
            {
                var g = new VoteGame(5);
                g.Ht.Up = g.Ht.Down = null;
                // Only the host's PC and PCs that have typed a command count.
                g.Cmd(3, "no");
                g.Cmd(2, "votekick P1");
                Check.Equal("Vote: kick P1? (players with mods vote) Type cmd yes or cmd no. 30 s", g.Heard.Last(), "start");
                g.Emote(4, true);
                g.Cmd(4, "yes");
                Check.Equal("You have no vote in this one.", g.LastTold(4), "not in the electorate");
                g.Cmd(2, "yes");
                g.Cmd(3, "yes");
                Check.Equal("voted out, 2 to 0, started by P2", g.Ht.Kicks.Single().Reason, "two of the three");
                g.Clean();
                return "console ballots only";
            });
            Add(list, "VK15", () =>
            {
                string text;
                using (var stream = typeof(GateCases).Assembly.GetManifestResourceStream("hosttools-contract.txt"))
                using (var reader = new StreamReader(stream)) text = reader.ReadToEnd();
                var wanted = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).OrderBy(l => l, StringComparer.Ordinal).ToList();
                var ht = FakeHt.Add(new Rig());
                var def = ht.Module.Def;
                var has = def.Functions.Keys.Select(f => "hosttools." + f)
                    .Concat(def.Events.Select(e => "event hosttools." + e))
                    .Concat(def.Things.Facts.Select(f => "fact hosttools." + f.Name))
                    .OrderBy(l => l, StringComparer.Ordinal).ToList();
                Check.Equal(string.Join(", ", wanted), string.Join(", ", has), "the fake and the contract");
                // And the pack calls nothing else.
                var lua = Encoding.UTF8.GetString(VotePack().Memory["server/main.lua"]);
                var code = System.Text.RegularExpressions.Regex.Replace(lua, "--[^\n]*", "");
                var called = System.Text.RegularExpressions.Regex.Matches(code, @"\bhosttools[.:]([a-z_]+)")
                    .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value)
                    .Select(n => (def.Events.Contains(n) ? "event " : def.Things.Fact(n) != null ? "fact " : "") + "hosttools." + n)
                    .Distinct().OrderBy(l => l, StringComparer.Ordinal).ToList();
                Check.Equal(string.Join(", ", wanted), string.Join(", ", called), "the pack and the contract");
                return wanted.Count + " names";
            });
            Add(list, "VK16", () =>
            {
                var g = new VoteGame(6, null, "seconds=45");
                g.Cmd(2, "votekick P1");
                double start = g.Host.Banners[0].At;
                g.Run(12);
                Check.Equal(3, g.Heard.Count, "tallies with nothing new, every 5 s");
                Check.Equal("Kick P1? 0 yes, 0 no, 4 yes needed. Thumbs up or down, 35 s", g.Heard.Last(), "tally");
                g.Emote(2, true);
                g.Emote(3, false);
                Check.Equal(3, g.Heard.Count, "a tally at once");
                g.Run(5);
                Check.That(g.Heard.Last().StartsWith("Kick P1? 1 yes, 1 no, 4 yes needed."), "next tally: " + g.Heard.Last());
                // The last answer counts, and who joins now has no vote.
                g.Emote(3, true);
                g.Add(9, "Late");
                g.Run(1);
                g.Cmd(9, "yes");
                Check.Equal("You have no vote in this one.", g.LastTold(9), "a joiner");
                g.Cmd(2, "votekick P3");
                Check.Equal("A vote is already running.", g.LastTold(2), "a second vote");
                g.Cmd(0, "votecancel");
                Check.Equal("The host cancelled the vote.", g.Last(), "cancel");
                g.Run(31);
                g.Cmd(2, "votekick P3");
                Check.That(g.LastTold(2).StartsWith("You started a vote a moment ago. Wait "), "the starter's wait after a cancel: " + g.Told(2).LastOrDefault());
                g.Cmd(3, "votekick P1");
                Check.That(g.LastTold(3).StartsWith("There was a vote against P1 a moment ago. Wait "), "the PC's wait after a cancel: " + g.Told(3).LastOrDefault());
                g.Cmd(3, "votekick P4");
                Check.That(g.Heard.Last().StartsWith("Vote: kick P4?"), "another starter and target after a cancel: " + g.Heard.Last());
                g.Cmd(0, "votecancel");
                Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                g.Clean();
                var off = new VoteGame(5);
                off.Host.Session = SessionKind.Offline;
                off.Cmd(2, "votekick P1");
                Check.Equal("Vote kicks work only in a hosted custom game.", off.LastTold(2), "outside a custom game");
                var whole = new VoteGame(6);
                whole.Cmd(2, "votekick P1");
                whole.Run(31);
                var tallies = whole.Heard.Where(t => t.StartsWith("Kick P1? ", StringComparison.Ordinal)).ToList();
                Check.Equal(5, tallies.Count, "tallies with no answers over 30 s: " + string.Join(" | ", tallies));
                Check.That(whole.Heard.Last().StartsWith("Vote failed", StringComparison.Ordinal), "the end: " + whole.Heard.Last());
                return "a tally every 5 s through the vote; cancel; joiners";
            });

            Add(list, "VK17", () =>
            {
                var g = new VoteGame(5);
                g.Cmd(2, "votekick P1");
                g.Emote(2, true);
                g.Emote(3, true);
                // No look at who left until the ticker has counted the deciding vote.
                g.Host.RemovePlayer(1);
                g.Rig.PollEvery = int.MaxValue;
                g.Emote(4, true);
                Check.Equal("P1 left.", g.Last(), "banner");
                g.Rig.PollEvery = 1;
                Check.Equal("", g.Rig.LastErrors(), "errors");
                Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                g.Run(31);
                g.Cmd(2, "votekick P3");
                Check.That(g.Heard.Last().StartsWith("Vote: kick P3?"), "the next vote: " + g.Told(2).LastOrDefault());
                g.Clean();
                return "gone as the vote passes: no kick, no error";
            });
            Add(list, "VK18", () =>
            {
                var g = new VoteGame(5, x => x.Rig.Approved.Clear());
                g.Cmd(2, "votekick P1");
                Check.Equal("The host switched vote kicks off.", g.LastTold(2), "answer");
                Check.Equal(0, g.Heard.Count, "a vote started");
                g.Clean();
                return "never ticked: loads and says so";
            });
            Add(list, "VK19", () =>
            {
                PackInfo Bundled(Rig rig)
                {
                    rig.Host.Session = SessionKind.CustomGame;
                    var dir = VotePack();
                    Check.That(dir.Bundled, "not bundled");
                    Check.That(rig.Start(dir) == null, "it started");
                    return rig.Last;
                }
                var none = new Rig();
                Check.Equal("Vote Kick needs Host Tools.", UsesCheck.HiddenNote(Bundled(none), none.S.Modules), "without");
                var old = new Rig();
                foreach (var name in ModuleRegistry.OldHostTools) old.Module(name, owner: "Host Tools");
                var info = Bundled(old);
                Check.That(UsesCheck.HiddenNote(info, old.S.Modules) == null, "hidden with an old Host Tools");
                Check.Equal("needs Host Tools 0.4.0 or newer, an older one is installed", info.Reason, "reason");
                return "hidden without Host Tools; an old one is named";
            });

            // ---- "optional"

            const string optional = ", \"optional\": { \"test.opt\": 1 }";
            const string extra = optional + ", \"permissions\": [\"test.opt\"]";
            ScriptModule Opt(Rig rig, string grant = "test.opt")
            {
                var m = rig.Module("test.opt", 1, grant, "Use the optional thing");
                m.Function("ping", c => c.Return(ScriptValue.Of("pong")));
                m.Event("rang");
                return m;
            }
            const string ask = "local m, why = use('test.opt')\nprint(m and m.ping() or why)";
            string Said(Rig rig) => rig.Host.Logs.Last(l => l.StartsWith("Info")).Substring(5);
            string Ran(Rig rig, string manifest)
            {
                var pack = rig.Start(Rig.Dir("opt", ask, manifest));
                Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                rig.Idle();
                return Said(rig);
            }
            Add(list, "OPT1", () =>
            {
                Check.That(Ran(new Rig(), extra).EndsWith("test.opt isn't installed"), "missing");
                return "a missing optional module doesn't stop the pack";
            });
            Add(list, "OPT2", () =>
            {
                var rig = new Rig();
                Opt(rig);
                rig.Approved.Add("opt/test.opt");
                Check.That(Ran(rig, extra).EndsWith("pong"), "present: " + Said(rig));
                return "present and approved";
            });
            Add(list, "OPT3", () =>
            {
                var rig = new Rig();
                Opt(rig);
                Check.That(Ran(rig, extra).EndsWith("Use the optional thing: not allowed by the host"), "unapproved: " + Said(rig));
                var without = new Rig();
                Opt(without);
                Check.That(Ran(without, optional).EndsWith("test.opt needs the permission test.opt in permissions"),
                    "unlisted: " + Said(without));
                var m = Rig.Info(Rig.Dir("opt", "", extra)).Manifest;
                Check.That(Grants.OptionalOnly(m, "test.opt", rig.S.Modules), "not optional only");
                Check.Equal("test.opt Use the optional thing", string.Join(";", Grants.Asked(m, rig.S.Modules).Select(a => a.Grant + " " + a.Label)), "asked");
                return "unapproved: nil and why, and the pack runs; the host is still asked";
            });
            Add(list, "OPT4", () =>
            {
                string Refused(string manifest)
                {
                    var rig = new Rig();
                    Check.That(rig.Start(Rig.Dir("opt", "", manifest)) == null, "loaded: " + manifest);
                    return rig.Last.Reason;
                }
                Check.Equal("test.opt is in uses and in optional", Refused(extra + ", \"uses\": { \"test.opt\": 1 }"), "both");
                Check.Equal("optional must be an object", Refused(", \"optional\": 3"), "not an object");
                Check.Equal("optional: a.b needs a major version number", Refused(", \"optional\": { \"a.b\": \"1\" }"), "no number");
                return "checked like uses";
            });
            Add(list, "OPT5", () =>
            {
                var rig = new Rig();
                var m = Opt(rig);
                rig.Approved.Add("opt/test.opt");
                var pack = rig.Start(Rig.Dir("opt", "use('test.opt').rang:connect(function() print('rang') end)", extra));
                rig.Idle();
                m.Raise("rang");
                rig.Idle();
                Check.That(rig.Host.Logs.Any(l => l.EndsWith("rang")), "no event: " + rig.LastErrors());
                int before = rig.Host.Logs.Count(l => l.EndsWith("rang"));
                rig.Approved.Clear();
                m.Raise("rang");
                rig.Idle();
                Check.Equal(before, rig.Host.Logs.Count(l => l.EndsWith("rang")), "an event after the permission went");
                return "events reach an optional user while allowed";
            });
            Add(list, "HID1", () =>
            {
                var rig = new Rig();
                var dir = Rig.Dir("needs", "", ", \"uses\": { \"t.none\": 1 }");
                dir.Bundled = true;
                var needs = Rig.Info(dir);
                var tag = Rig.Info(new BundledSource().List().First(d => d.Id == "tag"));
                var mine = Rig.Info(Rig.Dir("mine", "", ", \"uses\": { \"hosttools\": 1 }"));
                Check.Equal(needs.Manifest.Name + " needs t.none.", UsesCheck.HiddenNote(needs, rig.S.Modules), "without the module");
                Check.That(UsesCheck.HiddenNote(tag, rig.S.Modules) == null, "Tag hidden");
                Check.That(UsesCheck.HiddenNote(mine, rig.S.Modules) == null, "a pack the host put there hidden");
                rig.Module("t.none");
                Check.That(UsesCheck.HiddenNote(needs, rig.S.Modules) == null, "hidden with the module");
                return "only a bundled pack whose module nothing has";
            });
        }

        private static PlayerInfo Named(PlayerInfo p, string name)
        {
            p.Name = name;
            return p;
        }
    }
}
