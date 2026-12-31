// Stage 15's Vote Kick rows (plan "110 launch tests", section 5, V1 to V10) with the client without our mods, and Z.
// The shipped pack is used against the client itself, its test copy (ws-test-vote) against the client's split-screen guest.
// No vote starts, and nobody is disconnected, unless the target is on the test client's connection. What the client saw is
// judged afterwards from its log (session110/judge.py), which reads the "TWOPC step" marks logged here.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private const string Kick = "votekick", KickGrant = "hosttools.kick";
        private const string HostsPlayers = "You can't vote out the host's players.";

        private ModPlayer voteC, voteG;             // the client's first player and its split-screen guest, as NeedPair found them
        private float voteFailedAt = -1f;           // when V2's vote ended: V2b rests on the waits it started
        private float kickedAt = -1f;               // when V8's kick took the client out
        private uint kickedId;
        private string kickedPc;
        private readonly HashSet<string> noted = new HashSet<string>(StringComparer.Ordinal);

        partial void MoreRows(List<JoinedRow> rows)
        {
            float wait = NetWaitSeconds.Value + BackWait;
            void Row(string id, string name, Func<IEnumerator> body, float limit) =>
                rows.Add(new JoinedRow { Id = id, Name = id + " " + name, Body = body, Limit = wait + limit });
            // WithClient puts the client back; V8 to V10 take it out on purpose.
            void Kept(string id, string name, Func<ModPlayer, IEnumerator> body, float limit) =>
                Row(id, name, () => WithClient(id, body, limit), limit + 120f);

            if (HostToolsBack)
            {
                Kept("V1", "two thumbs down against the host's player", V1, 200f);
                Kept("V2", "a vote nobody answers", V2, 150f);
                Kept("V2b", "the waits after it", V2b, 120f);
                Kept("V3", "cancelled, and the target leaving", V3, 300f);
                Kept("V4", "one vote per PC (test copy of the pack)", V4, 200f);
                Kept("V5", "the guest is voted out by thumbs (test copy of the pack)", V5, 240f);
                Kept("V6", "the permission taken back", V6, 150f);
                Kept("V7", "a vote during a Tag round", V7, 220f);
                Row("V8", "the client is voted out", V8, 200f);
                Row("V9", "it joins again", V9, 220f);
                Row("V10", "the wait after it left and came back", V10, 400f);
            }
            Row("L1", "load with the client watching", L1, 600f);
        }

        partial void ZBody(ref IEnumerator body)
        {
            // Not asked: left null, so that the hosted game is still put back.
            if (Asked("Z")) body = Z();
        }

        // ---------------------------------------------------------------- helpers

        private IEnumerator Say(ModPlayer who, string words)
        {
            var replies = new List<string>();
            yield return Cmd(who, "cmd " + words, replies);
        }

        private bool VoteStarted(int from, string pack) => LoggedSince(from, "[" + pack + "] vote against ");

        // A pack setting for the rows that need it; what it was before goes back with Z (RestoreTag).
        private void Setting(string pack, string id, string value)
        {
            var key = pack + "/" + id;
            var was = Stored(key);
            if (noted.Add(key) && pack == Kick && was != null) Undo("the setting " + key, () => Store(key, was));
            if (pack == TestPacks.Vote && noted.Add("remove " + key))
                Undo("the test copy's setting " + key, () => { Ws.Config.Remove(SettingKey(key)); Ws.Config.Save(); });
            Store(key, value);
            if (Stored(key) != value) Check("the setting " + key + " is " + value, false, Stored(key) ?? "no such entry");
        }

        // Permissions ticked, both packs' settings, the waits gone (ws reload, which also stops modes, so it comes first).
        private IEnumerator VoteSetup(string id, string starters, int minPlayers, int seconds)
        {
            Ws.ModeSetting.Value = "none";
            Approve(Kick, KickGrant);
            Approve(TestPacks.Vote, KickGrant);
            foreach (var pack in new[] { Kick, TestPacks.Vote })
            {
                Setting(pack, "starters", starters);
                Setting(pack, "needed", "two_thirds");
                Setting(pack, "min_players", minPlayers.ToString(CultureInfo.InvariantCulture));
                Setting(pack, "seconds", seconds.ToString(CultureInfo.InvariantCulture));
                Setting(pack, "guest", "player");
            }
            yield return Reload(id, Kick, TestPacks.Vote, TestPacks.Bridge);
        }

        private ModPlayer Second(ModPlayer first) =>
            Net.Players.FirstOrDefault(p => first != null && Allowed(p) && p.NetworkId != first.NetworkId);

        // The client's first player and its guest, asked for when it isn't in.
        private IEnumerator NeedPair(string id, Outcome o)
        {
            voteC = Client();
            voteG = Second(voteC);
            if (voteG == null)
            {
                yield return Order(id, "guest", 0, () => Second(voteC) != null, 50f, o);
                voteG = Second(voteC);
            }
            var g = voteG;
            if (g != null) yield return Until(() => !g.IsValid || Look(g), 30f, o);
            o.Ok = voteC != null && voteC.IsValid && g != null && g.IsValid && Look(g) && Client()?.NetworkId == voteC.NetworkId;
            Check(id + " the client's two players are in, the first one known", o.Ok,
                voteG == null ? "no guest" : "client " + (voteC == null ? "out" : Id(voteC)) + ", guest " + Id(voteG));
        }

        // The only way a row starts a vote. The test copy may only be aimed at the client's guest, the shipped pack only at
        // the test client's connection.
        private IEnumerator StartVote(string id, string pack, ModPlayer starter, ModPlayer target, Outcome o)
        {
            o.Ok = false;
            bool copy = pack == TestPacks.Vote;
            if (!Allowed(target) || (copy && (voteC == null || voteG == null || target.NetworkId != voteG.NetworkId || target.NetworkId == voteC.NetworkId)))
            {
                Check(id + " the vote's target is the test client" + (copy ? "'s guest" : ""), false, "the section stops, no vote is started");
                yield break;
            }
            int from = log.Count;
            yield return Say(starter, (copy ? "tvotekick " : "votekick ") + Id(target));
            yield return Until(() => VoteStarted(from, pack), 5f, o);
            Check(id + " a vote starts", o.Ok, o.Ok ? "" : "no 'vote against' line in 5 s");
        }

        // A start that has to be refused with a wait. The sentence isn't tested, only that it names a wait in the range that
        // tells which one: seconds for the pause between votes, 2 to 5 minutes the starter's, 6 to 10 the target's.
        private IEnumerator Refused(string id, string what, ModPlayer starter, ModPlayer target, string unit, int least, int most)
        {
            if (!Allowed(target)) { Check(id + " the vote's target is the test client", false, what + " isn't tried"); yield break; }
            var head = "[" + Kick + "] " + starter.Name + ": ";
            int from = log.Count;
            var o = new Outcome();
            yield return Say(starter, "votekick " + Id(target));
            yield return Until(() => LoggedSince(from, head) || VoteStarted(from, Kick), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains(head));
            var said = line?.Substring(line.IndexOf(head, StringComparison.Ordinal) + head.Length).Trim();
            var m = Regex.Match(said ?? "", @"Wait (\d+) (s|min)\b");
            int n = m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            Check(id + " " + what + " is refused with a wait of " + least + " to " + most + " " + unit,
                !VoteStarted(from, Kick) && m.Success && m.Groups[2].Value == unit && n >= least && n <= most,
                VoteStarted(from, Kick) ? "a vote started" : m.Success ? "Wait " + n + " " + m.Groups[2].Value : said == null ? "no answer in 10 s" : "no wait in the answer");
        }

        // The banner on this PC's screen: everyone's banners are the client's too.
        private IEnumerator Banner(string id, string text, float limit)
        {
            var o = new Outcome();
            yield return Until(() => OnScreen(text), limit, o);
            Check(id + " the banner '" + text + "' shows", o.Ok, o.Ok ? "after " + F(o.Seconds) + " s" : "not in " + F(limit) + " s");
        }

        // A banner of an earlier row may still be up.
        private IEnumerator NotShown(string text)
        {
            var o = new Outcome();
            yield return Until(() => !OnScreen(text), 12f, o);
        }

        private IEnumerator Stays(string check, ModPlayer p, float seconds)
        {
            float began = Time.realtimeSinceStartup;
            while (p != null && p.IsValid && Time.realtimeSinceStartup - began < seconds) yield return null;
            Check(check, p != null && p.IsValid, "left after " + F(Time.realtimeSinceStartup - began) + " s");
        }

        // The wheel's two keys as Host Tools gives them: [0] up, [1] down; null with a FAIL.
        private IEnumerator Thumbs(string id, List<string> keys)
        {
            keys.Clear();
            var o = new Outcome();
            int from = log.Count;
            const string mark = "b thumbs ";
            yield return Say(P(0), "b thumbs");
            yield return Until(() => LoggedSince(from, mark), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains(mark));
            if (line != null)
                keys.AddRange(line.Substring(line.IndexOf(mark, StringComparison.Ordinal) + mark.Length).Split('/')
                    .Select(k => k.Trim()).Where(k => k != "" && k != "nil"));
            if (keys.Count != 2) Check(id + " the two thumbs are known", false, line == null ? "no answer" : "not two keys");
        }

        private int Heard(int from, ModPlayer p, string key)
        {
            var end = "b emote " + Id(p) + " " + key;
            return log.Since(from).Count(l => l.TrimEnd().EndsWith(end, StringComparison.Ordinal));
        }

        private IEnumerator PcNumber(ModPlayer p, List<string> number)
        {
            number.Clear();
            var head = "b pc " + Id(p) + " ";
            int from = log.Count;
            var o = new Outcome();
            yield return Say(P(0), "b pc " + Id(p));
            yield return Until(() => LoggedSince(from, head), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains(head));
            var n = line?.Substring(line.IndexOf(head, StringComparison.Ordinal) + head.Length).Trim();
            number.Add(n == "nil" ? null : n);
        }

        // Host Tools' audit lines of kicks by that pack. The lines themselves hold names and IDs and are never logged.
        private static int AuditKicks(string pack)
        {
            var path = Path.Combine(Path.Combine(Paths.ConfigPath, "HostTools"), "audit.log");
            if (!File.Exists(path)) return 0;
            return File.ReadAllLines(path).Count(l =>
            {
                var parts = l.Split('\t');
                return parts.Length > 2 && parts[1] == "script " + pack && parts[2].StartsWith("kick", StringComparison.Ordinal);
            });
        }

        // The bridge heard Host Tools' event, and the audit log has the line, both with the pack as the one who did it.
        private IEnumerator KickRecorded(string id, string pack, int from, int auditBefore)
        {
            var o = new Outcome();
            var by = " script " + pack + " ";
            yield return Until(() => log.Since(from).Any(l => l.Contains("b kicked ") && l.Contains(by)) && AuditKicks(pack) > auditBefore, 10f, o);
            Check(id + " the kicked event says script " + pack, log.Since(from).Any(l => l.Contains("b kicked ") && l.Contains(by)));
            Check(id + " the audit log has a kick by script " + pack, AuditKicks(pack) > auditBefore, AuditKicks(pack) - auditBefore + " new lines");
        }

        // ---------------------------------------------------------------- V1 to V7

        private IEnumerator V1(ModPlayer c)
        {
            var o = new Outcome();
            var keys = new List<string>();
            yield return VoteSetup("V1", "everyone", 4, 30);
            yield return NeedPair("V1", o);
            if (!o.Ok) yield break;
            var g = voteG;
            yield return Thumbs("V1", keys);
            if (keys.Count != 2) yield break;
            var h1 = P(0);
            yield return Place(h1, home);
            yield return Place(c, Ground(Feet(h1) + Right * 1.5f));
            yield return Place(g, Ground(Feet(h1) + ahead * 12f));
            yield return Ready(c, o);
            bool apart = Flat(Body(c), Body(h1)) < 2.5f && Flat(Body(g), Body(h1)) > 8f && Flat(Body(g), Body(c)) > 8f
                && Flat(Body(P(1)), Body(c)) > 8f;
            Check("V1 the client stands by player 1, the others over 8 m away", apart,
                "player 1 " + F(Flat(Body(c), Body(h1))) + " m, guest " + F(Flat(Body(g), Body(c))) + " m, player 2 " + F(Flat(Body(P(1)), Body(c))) + " m");
            if (!apart) yield break;
            yield return NotShown(HostsPlayers);
            int all = log.Count, from = all;
            Step("V1", "thumbs");
            bool both = false;
            for (int i = 0; i < 3 && !both && c.IsValid; i++)
            {
                if (i > 0) yield return Wait(8f);
                from = log.Count;
                int since = from;
                yield return Order("V1", "downdown", 0, () => Heard(since, c, keys[1]) >= 2, 8f, o);
                both = o.Ok;
            }
            Check("V1 the host hears the client's two thumbs down", both, Heard(all, c, keys[1]) + " heard in all");
            if (!both) yield break;
            yield return Until(() => LoggedSince(from, HostsPlayers), 10f, o);
            Check("V1 the client is told the host's players can't be voted out", o.Ok);
            yield return Wait(5f);
            Check("V1 no vote starts", !VoteStarted(all, Kick));
            yield return Wait(15f);
        }

        private IEnumerator V2(ModPlayer c)
        {
            var o = new Outcome();
            yield return VoteSetup("V2", "modded", 4, 30);
            yield return NeedPair("V2", o);
            if (!o.Ok) yield break;
            const string result = "Vote failed, 0 of 1 needed.";
            yield return NotShown(result);
            yield return NotShown("yes needed");
            Step("V2", "start");
            yield return StartVote("V2", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            var tallies = new HashSet<string>(StringComparer.Ordinal);
            float began = Time.realtimeSinceStartup;
            while (!OnScreen(result) && Time.realtimeSinceStartup - began < 45f)
            {
                var text = OnScreen("yes needed");
                if (text) tallies.Add(text.text);
                yield return null;
            }
            voteFailedAt = Time.realtimeSinceStartup;
            Step("V2", "end");
            Check("V2 the vote fails, 0 of 1", OnScreen(result), "after " + F(voteFailedAt - began) + " s");
            Check("V2 4 to 6 tallies", tallies.Count >= 4 && tallies.Count <= 6, tallies.Count + " tallies");
            yield return Stays("V2 the client is still in 10 s later", c, 10f);
        }

        private IEnumerator V2b(ModPlayer c)
        {
            if (voteFailedAt < 0f) { Check("V2b V2's vote has failed in this run", false, "ask V2 with it"); yield break; }
            yield return Until(() => Time.realtimeSinceStartup - voteFailedAt > 31f, 40f, new Outcome());
            Step("V2b", "again");
            int from = log.Count;
            yield return Refused("V2b", "the same starter", P(0), c, "min", 2, 5);
            yield return Refused("V2b", "another starter against the same PC", P(1), c, "min", 6, 10);
            yield return Wait(10f);
            Check("V2b no vote starts", !VoteStarted(from, Kick));
        }

        private IEnumerator V3(ModPlayer c)
        {
            var o = new Outcome();
            yield return VoteSetup("V3", "modded", 4, 30);
            yield return NeedPair("V3", o);
            if (!o.Ok) yield break;
            yield return StartVote("V3", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            yield return Wait(6f);
            const string cancelled = "The host cancelled the vote.";
            yield return NotShown(cancelled);
            Step("V3", "cancel");
            yield return Say(P(0), "votecancel");
            float endedAt = Time.realtimeSinceStartup;
            yield return Banner("V3", cancelled, 10f);
            Step("V3", "again");
            yield return Refused("V3", "a start at once", P(0), c, "s", 1, 30);
            yield return Until(() => Time.realtimeSinceStartup - endedAt > 31f, 40f, o);
            yield return Refused("V3", "after the cancel, the same starter", P(0), c, "min", 2, 5);
            yield return Refused("V3", "after the cancel, another starter against the same PC", P(1), c, "min", 6, 10);

            yield return VoteSetup("V3", "modded", 4, 30);
            yield return NeedPair("V3", o);
            if (!o.Ok) yield break;
            var g = voteG;
            var left = " left.";
            yield return NotShown(left);
            Step("V3", "unguest");
            // Sent, not waited for: it has to happen while the vote runs.
            yield return Order("V3", "unguest", 8, () => true, 1f, o);
            yield return StartVote("V3", Kick, P(0), g, o);
            if (!o.Ok) yield break;
            yield return Until(() => !g.IsValid, 25f, o);
            if (!o.Ok) yield return Order("V3", "unguest", 0, () => !g.IsValid, 10f, o);
            Check("V3 the guest leaves", !g.IsValid);
            if (g.IsValid) yield break;
            yield return Banner("V3", left, 10f);
            int from = log.Count;
            yield return Say(P(0), "yes");
            yield return Until(() => LoggedSince(from, "No vote is running."), 10f, o);
            Check("V3 the vote ended with the target gone", o.Ok);
        }

        private IEnumerator V4(ModPlayer c)
        {
            var o = new Outcome();
            var keys = new List<string>();
            yield return VoteSetup("V4", "modded", 4, 30);
            yield return NeedPair("V4", o);
            if (!o.Ok) yield break;
            var g = voteG;
            yield return Thumbs("V4", keys);
            if (keys.Count != 2) yield break;
            const string tally = "1 yes, 0 no, 2 yes needed", result = "Vote failed, 0 of 2 needed.";
            yield return NotShown(tally);
            yield return NotShown(result);
            Step("V4", "start");
            yield return StartVote("V4", TestPacks.Vote, P(0), g, o);
            if (!o.Ok) yield break;
            int from = log.Count;
            var h2 = P(1);
            for (int i = 0; i < 2 && Heard(from, h2, keys[0]) == 0; i++)
            {
                var body = Pc(h2) ? Pc(h2).GetPlayerCharacter() : null;
                if (body) body.PlayEmote(keys[0]);
                yield return Until(() => Heard(from, h2, keys[0]) > 0, 5f, o);
            }
            Check("V4 player 2's thumbs up is heard", Heard(from, h2, keys[0]) > 0);
            yield return Banner("V4", tally, 15f);
            yield return Wait(3f);
            yield return Say(P(0), "tno");
            // Player 1's no replaces player 2's yes: both are the host's PC.
            yield return Banner("V4", result, 15f);
            yield return Stays("V4 the guest is still in 10 s later", g, 10f);
            Check("V4 the client is still in", c.IsValid);
        }

        private IEnumerator V5(ModPlayer c)
        {
            var o = new Outcome();
            var keys = new List<string>();
            yield return VoteSetup("V5", "modded", 4, 30);
            yield return NeedPair("V5", o);
            if (!o.Ok) yield break;
            var g = voteG;
            yield return Thumbs("V5", keys);
            if (keys.Count != 2) yield break;
            const string tally = "1 yes, 0 no, 2 yes needed", result = "was voted out, 2 to 0.";
            yield return NotShown(tally);
            yield return NotShown(result);
            int from = log.Count, audit = AuditKicks(TestPacks.Vote);
            Step("V5", "start");
            yield return Order("V5", "up", 8, () => true, 1f, o);
            yield return StartVote("V5", TestPacks.Vote, P(0), g, o);
            if (!o.Ok) yield break;
            yield return Until(() => Heard(from, c, keys[0]) > 0, 18f, o);
            if (!o.Ok) yield return Order("V5", "up", 0, () => Heard(from, c, keys[0]) > 0, 4f, o);
            Check("V5 the host hears the client's thumbs up", Heard(from, c, keys[0]) > 0);
            if (Heard(from, c, keys[0]) == 0) yield break;
            yield return Until(() => OnScreen(tally), 10f, o);
            Check("V5 the client's yes is in a tally before the host answers", o.Ok);
            if (!o.Ok) yield break;
            yield return Wait(4f);
            Step("V5", "hostyes");
            yield return Say(P(0), "tyes");
            yield return Banner("V5", result, 15f);
            yield return Until(() => !g.IsValid, 30f, o);
            Check("V5 the guest is out within 30 s", o.Ok);
            yield return Stays("V5 the client is still in 10 s later", c, 10f);
            yield return KickRecorded("V5", TestPacks.Vote, from, audit);
        }

        private IEnumerator V6(ModPlayer c)
        {
            var o = new Outcome();
            // Three players are in once the guest is voted out.
            yield return VoteSetup("V6", "modded", 3, 30);
            yield return StartVote("V6", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            yield return Wait(6f);
            const string off = "The host switched vote kicks off.";
            yield return NotShown(off);
            var approval = Ws.Approval(Kick, KickGrant);
            approval.Value = false;
            Step("V6", "off");
            yield return Say(P(0), "yes");
            yield return Banner("V6", off, 12f);
            Check("V6 the pack still runs", Pack(Kick)?.Info.State == PackState.Running, State(Kick));
            yield return Stays("V6 the client is still in 10 s later", c, 10f);
            approval.Value = true;
        }

        private IEnumerator V7(ModPlayer c)
        {
            var o = new Outcome();
            yield return VoteSetup("V7", "modded", 3, 30);
            yield return Place(c, Ground(home + ahead * 40f), o);
            if (!o.Ok) Info("V7 the client isn't put 40 m away: " + o.Detail);
            var minutes = TestPacks.TagTest + "/minutes";
            Store(minutes, TestPacks.OneMinute);
            if (Stored(minutes) != TestPacks.OneMinute) { Check("V7 Tag's round is one minute", false, Stored(minutes) ?? "no such entry"); yield break; }
            yield return NotShown("Vote failed");
            int from = log.Count;
            yield return Switch(TestPacks.TagTestKey, () => Ws.ModeSetting.Value = TestPacks.TagTestKey);
            yield return Until(() => Green2().Count > 0, 60f, o);
            Check("V7 the Tag round starts", o.Ok, "green: " + Green2().Count);
            if (!o.Ok) yield break;
            float began = Time.realtimeSinceStartup;
            Step("V7", "tagstart seconds=60");
            yield return Wait(8f);
            Step("V7", "vote");
            yield return StartVote("V7", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            // Tag's two clock texts: the last seconds of the round, and the time to the next one (a 15 s break).
            var clock = new Regex(@"(?:^|>)\s*(\d+) seconds!|Next round in (\d+) seconds");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            double worst = 0;
            bool result = false, failed = false;
            while (Time.realtimeSinceStartup - began < 80f)
            {
                float t = Time.realtimeSinceStartup - began;
                var text = OnScreen(" seconds!") ?? OnScreen("Next round in ");
                var m = text ? clock.Match(text.text) : Match.Empty;
                if (m.Success && seen.Add(m.Value))
                {
                    bool next = m.Groups[2].Success;
                    int says = int.Parse(m.Groups[next ? 2 : 1].Value, CultureInfo.InvariantCulture);
                    double rest = 60 + (next ? 15 : 0) - t;
                    Info("NUM v7_clock_says_s " + says + " loaded (real rest " + F(rest) + " s)");
                    worst = Math.Max(worst, Math.Abs(says - rest));
                }
                result |= OnScreen(" wins with ") || OnScreen("Tie with ");
                failed |= OnScreen("Vote failed");
                yield return null;
            }
            Check("V7 Tag's result banner arrives", result);
            Check("V7 the vote's result arrives", failed);
            Check("V7 Tag's clock texts are within 5 s of the real time", seen.Count > 0 && worst <= 5,
                seen.Count + " texts, worst " + F(worst) + " s (over 5: TALLY_GAP = 8)");
            Check("V7 no banner was refused as 'queue full'", !LoggedSince(from, "queue full"));
        }

        // ---------------------------------------------------------------- V8 to V10

        private IEnumerator V8()
        {
            var o = new Outcome();
            yield return NeedClient("V8", o);
            if (!o.Ok) yield break;
            yield return VoteSetup("V8", "modded", 3, 30);
            var c = Client();
            if (c == null) { Check("V8 the client is in", false, "it left"); yield break; }
            kickedId = c.NetworkId;
            var number = new List<string>();
            yield return PcNumber(c, number);
            kickedPc = number[0];
            Check("V8 the client's PC number is read", kickedPc != null);
            var hosts = Net.LocalPlayers.ToList();
            const string result = "voted out, 1 to 0.";
            yield return NotShown(result);
            int from = log.Count, audit = AuditKicks(Kick);
            yield return StartVote("V8", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            Step("V8", "hostyes");
            yield return Say(P(0), "yes");
            // The pack says its result as the kick is made: it is watched for from here on.
            bool said = false;
            yield return Until(() => { said |= OnScreen(result); return !c.IsValid; }, 30f, o);
            Check("V8 the client is out within 30 s", o.Ok);
            if (!o.Ok) yield break;
            kickedAt = Time.realtimeSinceStartup;
            // V9's mark, here: the client is back by itself before V9 may begin.
            Step("V9", "rejoin");
            float began = Time.realtimeSinceStartup;
            yield return Until(() => { said |= OnScreen(result); return Time.realtimeSinceStartup - began >= 2f; }, 3f, new Outcome());
            Info("V8 on the host's screen 2 s after: Host Tools' notice " + (OnScreen(" kicked ") ? "shown" : "not shown")
                + ", the pack's result " + (OnScreen(result) ? "shown" : "not shown"));
            yield return Shot("v8-host");
            yield return Until(() => { said |= OnScreen(result); return said; }, 8f, o);
            Check("V8 the banner '" + result + "' shows", said);
            Check("V8 no player of the host is gone", hosts.All(p => p.IsValid) && Net.LocalPlayers.Count == hosts.Count,
                Net.LocalPlayers.Count + " local players");
            yield return KickRecorded("V8", Kick, from, audit);
        }

        private IEnumerator V9()
        {
            if (kickedAt < 0f) { Check("V9 V8 voted the client out in this run", false, "ask V8 with it"); yield break; }
            var o = new Outcome();
            yield return Until(() => Client() != null || File.Exists(StopFile), Mathf.Max(1f, 120f - (Time.realtimeSinceStartup - kickedAt)), o);
            Check("V9 the client is back within 120 s", Client() != null, F(Time.realtimeSinceStartup - kickedAt) + " s");
            if (Client() == null) yield break;
            yield return NeedClient("V9", o);
            if (!o.Ok) yield break;
            var c = Client();
            var number = new List<string>();
            yield return PcNumber(c, number);
            Check("V9 the same PC number as before", kickedPc != null && number[0] == kickedPc, "before " + kickedPc + ", now " + number[0]);
            Info("V9 player id before " + kickedId + ", now " + c.NetworkId);
        }

        private IEnumerator V10()
        {
            var o = new Outcome();
            yield return NeedClient("V10", o);
            if (!o.Ok) yield break;
            yield return VoteSetup("V10", "modded", 3, 20);
            var c = Client();
            if (c == null) { Check("V10 the client is in", false, "it left"); yield break; }
            const string result = "Vote failed, 0 of 1 needed.";
            yield return NotShown(result);
            yield return StartVote("V10", Kick, P(0), c, o);
            if (!o.Ok) yield break;
            yield return Until(() => OnScreen(result), 30f, o);
            Check("V10 the vote fails", o.Ok);
            if (!o.Ok) yield break;
            float ended = Time.realtimeSinceStartup;
            if (!Allowed(c)) { Check("V10 the player to send out is the test client", false); yield break; }
            Step("V10", "disconnect");
            Info("V10 the client is sent out: " + c.Disconnect(this, null, false));
            yield return Until(() => !c.IsValid, 30f, o);
            Check("V10 the client is gone", o.Ok);
            if (!o.Ok) yield break;
            yield return NeedClient("V10", o);
            if (!o.Ok) yield break;
            yield return Until(() => Time.realtimeSinceStartup - ended > 31f, 40f, o);
            var back = Client();
            if (back == null) { Check("V10 the client is in", false, "it left"); yield break; }
            Step("V10", "again");
            int from = log.Count;
            yield return Refused("V10", "another starter after the PC came back", P(1), back, "min", 6, 10);
            yield return Wait(10f);
            Check("V10 no vote starts", !VoteStarted(from, Kick));
        }

        // ---------------------------------------------------------------- Z

        private static string BansFile => Path.Combine(Path.Combine(Paths.ConfigPath, "HostTools"), "bans.json");

        // platform and ID of every ban on disk; null when the file can't be read. Never logged.
        private static HashSet<(string Platform, string Id)> ReadBans()
        {
            var bans = new HashSet<(string, string)>();
            if (!File.Exists(BansFile)) return bans;
            try
            {
                var root = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(BansFile).TrimStart('\uFEFF'));
                foreach (Dictionary<string, object> ban in (List<object>)root["bans"])
                    bans.Add(((string)ban["platform"], (string)ban["id"]));
                return bans;
            }
            catch (Exception e) { Info("Z bans.json can't be read: " + e.GetType().Name); return null; }
        }

        // No pack here bans (gate LT3). One that is there all the same is taken out again through Host Tools, and is a FAIL.
        private void BansAsBefore()
        {
            var now = ReadBans();
            if (bansBefore == null || now == null)
            {
                Check("Z the ban list is as it was", false, bansBefore == null ? "it was never read" : "it can't be read");
                return;
            }
            var added = now.Except(bansBefore).ToList();
            int gone = bansBefore.Except(now).Count();
            var unban = added.Count == 0 ? null : AccessTools.Method("HostTools.Api:Unban", new[] { typeof(string), typeof(string), typeof(string) });
            foreach (var ban in added)
                if (unban != null) unban.Invoke(null, new object[] { ban.Platform, ban.Id, "selftest" });
            var after = added.Count == 0 ? now : ReadBans();
            Check("Z the ban list is as it was", added.Count == 0 && gone == 0,
                added.Count + " bans were added (" + (after == null ? "?" : after.Except(bansBefore).Count().ToString()) + " still there), " + gone + " are gone");
        }

        private IEnumerator Z()
        {
            BansAsBefore();
            if (hostTried && !OnMainMenu) yield return PutBackHosted();
            else Check("Z the game is on the main menu", OnMainMenu);
        }
    }
}
#endif
