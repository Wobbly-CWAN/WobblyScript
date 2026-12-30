// Stage 8 is stage 3 plus what stage 3 leaves out (slice 2 plan, section 11): some gate cases at the title, another mod's
// module in two versions, require, a task and pack commands in the hosted world, the ws commands, and dev mode's reload.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        // Stage 9 is stage 8 plus Tag (Stage9.cs).
        private bool Full => stage == 8 || stage == 9 || Short;

        private bool Tagged => stage == 9 || TagOnly || Short || TwoPc;

        // Stages 12 and 13: the two-PC run, parts A and B (TwoPc.cs). Steam only.
        private bool TwoPc => stage == 12 || stage == 13 || stage == 15;

        // Stage 10: the window, one hosted game with Tag's section, and the offline look afterwards.
        private bool TagOnly => stage == 10;

        // Stage 11: stage 9 without what Game Pass passed on 2026-12-27 and nothing later needs: the gates, the module and command
        // checks, the join during a switch, the reach, paint, death and mode-off checks.
        private bool Short => stage == 11 || stage == 16;     // 16 starts as 11 (Il2Cpp/Stage16.cs)

        private bool Hosts => stage == 3 || Full || Tagged;      // two-PC: the host machine only, see Awake

        private static readonly Regex Stage8Gates = new Regex("^(F|P|G|R|T)\\d|^(A1|C2[5-9]|C30|E16)$");
        private static readonly Regex ClockGates = new Regex("^(B10|B2[789]|C32)$");

        private ScriptModule adminV1, adminV2;

        private void RegisterAdminModules()
        {
            adminV1 = AdminModule(1);
            adminV2 = AdminModule(2);
        }

        private ScriptModule AdminModule(int major)
        {
            var module = ScriptModules.Register(this, "test.admin", major);
            module.Event("ping");
            module.Function("version", c => c.Return(ScriptValue.Of((double)major)));
            module.Function("actor", c => c.Return(ScriptValue.Of(c.Actor?.NetworkId.ToString(CultureInfo.InvariantCulture))));
            return module;
        }

        // ---------------------------------------------------------------- dev mode's switch and folder

        private static string DevRoot => Path.Combine(Paths.GameRootPath, "CWAN", "scripts-dev");

        private bool devNoted, notedDev, createdDevRoot;

        private static ConfigEntry<bool> DevEntry() => (ConfigEntry<bool>)Ws.Config["Dev", "DevMode"];

        private void NoteDev()
        {
            if (!devNoted)      // stages 15 and 16 come here more than once: the first answer is the player's
            {
                notedDev = DevEntry().Value;
                createdDevRoot = !Directory.Exists(DevRoot);
                devNoted = true;
            }
            DevEntry().Value = false;
        }

        private void RestoreDev()
        {
            if (!devNoted) return;
            DevEntry().Value = notedDev;
            if (!Directory.Exists(DevRoot)) return;
            foreach (var dir in Directory.GetDirectories(DevRoot, "ws-test-*")) Directory.Delete(dir, true);
            if (createdDevRoot && !Directory.EnumerateFileSystemEntries(DevRoot).Any()) Directory.Delete(DevRoot);
        }

        // ---------------------------------------------------------------- the console, as typed

        // cmd has a 0.5 s cooldown per player, and what a command queued has run by then.
        private const float CommandGap = 0.7f;

        private IEnumerator Cmd(ModPlayer who, string line, List<string> replies)
        {
            replies.Clear();
            ModConsole.Execute(this, who, line, (t, e) => replies.Add(t));
            yield return Wait(CommandGap);
        }

        private static IEnumerator Typed(string line, List<string> replies)
        {
            replies.Clear();
            KitProbe.RunLine(line, (t, e) => replies.Add(t));
            yield return Wait(CommandGap);
        }

        private bool LoggedSince(int from, string part) => log.Since(from).Any(l => l.Contains(part));

        private static string Joined(List<string> replies) => string.Join(" | ", replies);

        // ---------------------------------------------------------------- the hosted world

        private IEnumerator ModulesAndCommands()
        {
            const string one = "[" + TestPacks.AdminOne + "] ", two = "[" + TestPacks.AdminTwo + "] ";
            Check("H4b test.admin 1 and 2 are registered", adminV1.Registered && adminV2.Registered,
                (adminV1.Problem ?? "") + " " + (adminV2.Problem ?? ""));
            Check("H4b both packs run", Ws.Registry.Get(TestPacks.AdminOne).State == PackState.Running
                && Ws.Registry.Get(TestPacks.AdminTwo).State == PackState.Running, State(TestPacks.AdminOne) + "; " + State(TestPacks.AdminTwo));
            var o = new Outcome();
            yield return Until(() => Logged(one + "task woke") && Logged(one + "ping v1") && Logged(two + "ping v2"), 10f, o);
            Check("H4b version 1 of the module, and require of a shared file", Logged(one + "module v1, shared ran"));
            Check("H4b version 2 beside it", Logged(two + "module v2"));
            Check("H4b the task woke after its second", Logged(one + "task woke, a second on: true"));
            Check("H4b each pack hears its own version's event", Logged(one + "ping v1") && Logged(two + "ping v2"));

            var replies = new List<string>();
            var p1 = Net.LocalPlayers[0];
            // In the first world after the game starts this is 0, which once hid player 1 from every script.
            Info("H4b player 1's NetworkId is " + p1.NetworkId);
            Check("H4b the scripts see player 1", Ws.Scheduler.Host.Players().Any(p => p.Id == p1.NetworkId && p.IsPrimary), "network id " + p1.NetworkId);
            yield return Cmd(p1, "cmd", replies);
            Check("H4b cmd lists both commands for player 1", replies.Any(r => r.StartsWith("echo")) && replies.Any(r => r.StartsWith("hostonly")),
                Joined(replies));
            int from = log.Count;
            yield return Cmd(p1, "cmd echo a \"b c\"", replies);
            Check("H4b cmd passes the words, a quoted one whole", LoggedSince(from, one + "echo a|b c host=true"), Joined(replies));
            from = log.Count;
            yield return Cmd(p1, "cmd hostonly", replies);
            Check("H4b player 1 runs the host's command", LoggedSince(from, one + "hostonly ran"), Joined(replies));

            var joined = new Outcome();
            yield return JoinLocalPlayer(joined);
            bool second = joined.Ok && Net.LocalPlayers.Count > 1;
            Check("H4b a second local player joins", second);
            if (!second) yield break;
            var p2 = Net.LocalPlayers[1];
            yield return Cmd(p2, "cmd", replies);
            Check("H4b cmd lists only the command for everyone for player 2",
                replies.Any(r => r.StartsWith("echo")) && !replies.Any(r => r.StartsWith("hostonly")), Joined(replies));
            from = log.Count;
            yield return Cmd(p2, "cmd hostonly", replies);
            Check("H4b player 2 is refused the host's command",
                replies.Contains("only the host can use hostonly") && !LoggedSince(from, one + "hostonly ran"), Joined(replies));
            yield return Cmd(p2, "cmd echo two", replies);
            Check("H4b player 2 runs the other", LoggedSince(from, one + "echo two host=false"), Joined(replies));
            Info("H4b a remote caller (call.From) needs a second PC and isn't run here; gate T2 covers its rules");

            yield return WsTyped(p1);

            var dropped = new Outcome();
            yield return DropLocalPlayer(dropped);
            Check("H4b the second player leaves", dropped.Ok);
            // A new round, so that H5 counts its joins from one that came after this player.
            yield return Switch("none", () => Ws.ModeSetting.Value = "none");
            yield return Switch(RoundKey, () => Ws.ModeSetting.Value = RoundKey);
            Check("H4b ends with the round mode on", Ws.Scheduler.ActiveMode?.Key == RoundKey);
        }

        private IEnumerator WsTyped(ModPlayer p1)
        {
            const string one = "[" + TestPacks.AdminOne + "] ", run = "ws run " + TestPacks.AdminOne + " ";
            var replies = new List<string>();
            yield return Typed(run + "log.info(\"not yet\")", replies);
            Check("H4c ws run needs dev mode", replies.Any(r => r.StartsWith("ws run needs dev mode")), Joined(replies));
            DevEntry().Value = true;
            yield return Frames(3);

            int from = log.Count;
            yield return Typed(run + "log.info(\"two  spaces\", 'and \"quotes\"')", replies);
            Check("H4c ws run keeps double spaces and quotes", LoggedSince(from, one + "two  spaces and \"quotes\""), Joined(replies));
            from = log.Count;
            yield return Typed(run + "log.info('unpaired \" here')", replies);
            Check("H4c a quote without its partner is refused and nothing runs",
                replies.Count == 1 && replies[0] == "A quote isn't closed." && !LoggedSince(from, "unpaired"), Joined(replies));

            const string actor = "log.info(\"run actor\", use(\"test.admin\", 1).actor())";
            from = log.Count;
            yield return Typed(run + actor, replies);
            Check("H4c ws run acts for the player who typed it", log.Since(from).Any(l => l.TrimEnd().EndsWith(one + "run actor " + p1.NetworkId)),
                Joined(replies));
            from = log.Count;
            yield return Typed(run + actor + " -- p2", replies);
            Check("H4c a line that ends in p2 is player 2's, who may not use ws",
                replies.Contains("Only the host's player 1 can do that.") && !LoggedSince(from, one + "run actor"), Joined(replies));

            yield return Typed(run + "error(\"boom8\")", replies);
            yield return Typed("ws errors " + TestPacks.AdminOne, replies);
            Check("H4c ws errors shows the error", replies.Any(r => r.Contains("boom8")), Joined(replies));
            yield return Typed("ws budget " + TestPacks.AdminOne, replies);
            const string cost = "\\d+ instructions, \\d+\\.\\d\\d ms, \\d+\\.\\d\\d MB";
            Check("H4c ws budget says what the pack cost", replies.Count == 1
                && Regex.IsMatch(replies[0], "^" + TestPacks.AdminOne + ": last frame " + cost + "; peak " + cost + "$"), Joined(replies));
            yield return Typed("ws modules", replies);
            Check("H4c ws modules lists both versions", replies.Any(r => r.StartsWith("test.admin 1.0, ")) && replies.Any(r => r.StartsWith("test.admin 2.0, ")),
                Joined(replies));
            DevEntry().Value = false;

            var console = AccessTools.TypeByName("ModdingToolkit.ConsoleBehaviour");
            var instance = console == null ? null : AccessTools.Property(console, "Instance")?.GetValue(null, null);
            Check("H4c the toolkit's console is there", instance != null);
            if (instance == null) yield break;
            KitProbe.RunLine("ws errors " + TestPacks.AdminOne, null);
            KitProbe.RunLine("ws budget " + TestPacks.AdminOne, null);
            AccessTools.Method(console, "Open").Invoke(instance, null);
            yield return Frames(5);
            yield return Shot("console-ws");
            AccessTools.Method(console, "Close").Invoke(instance, null);
            yield return Frames(5);
        }

        // Hosted, the round mode on, the permission taken back since the window ticked it.
        private IEnumerator HostedReload()
        {
            Check("H8b the round mode is on before ws reload", Ws.Scheduler.ActiveMode?.Key == RoundKey);
            DevEntry().Value = true;
            yield return Frames(3);
            reloadedAt = log.Count;
            var replies = new List<string>();
            yield return Typed("ws reload", replies);
            Check("H8b ws reload answers", replies.Contains("reloading the script packs"), Joined(replies));
            var o = new Outcome();
            yield return Until(() => Logged("reloading the script packs: ws reload"), 10f, o);
            Check("H8b the packs reload", o.Ok);
            yield return Wait(3f);
            Check("H8b the reload ran the mode's on_stop", Logged("round stopped"));
            Check("H8b the reload ends at mode none", Ws.Scheduler.ActiveMode == null && Ws.ModeSetting.Value == "none",
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", setting " + Ws.ModeSetting.Value);
            var grant = Ws.Registry.Get(TestPacks.Grant);
            Check("H8b the permission stays taken back: the pack isn't loaded",
                !Approved().Value && grant.State == PackState.NotLoaded && grant.Reason == NotOk, Approved().Value + ", " + State(TestPacks.Grant));
            yield return Cmd(Net.LocalPlayers[0], "cmd echo again", replies);
            Check("H8b players still get the commands", Logged("[" + TestPacks.AdminOne + "] echo again host=true"), Joined(replies));
            DevEntry().Value = false;
        }

        // ---------------------------------------------------------------- the offline world, dev mode on

        private IEnumerator DevReloads()
        {
            const string dev = "[" + TestPacks.Dev + "] ";
            int Changes() => CountLines("reloading the script packs: files changed");
            Check("H10 the dev test pack runs from CWAN/scripts/", Logged(dev + "dev installed"), State(TestPacks.Dev));
            Check("H10 nothing has reloaded yet", Changes() == 0, Changes().ToString());
            var o = new Outcome();
            string[] copies = { "dev copy one", "dev copy number two" };
            for (int i = 0; i < copies.Length; i++)
            {
                TestPacks.WriteDev(DevRoot, copies[i]);
                yield return Until(() => Changes() > i, 10f, o);
                yield return Wait(3.5f);    // long enough for a second reload to show
                Check("H10 '" + copies[i] + "' in scripts-dev reloads once", Changes() == i + 1 && Logged(dev + copies[i]),
                    Changes() + " reloads, " + State(TestPacks.Dev));
            }

            var replies = new List<string>();
            TestPacks.WriteDev(DevRoot, "dev copy the third");
            KitProbe.RunLine("ws reload", (t, e) => replies.Add(t));      // the same frame as the write
            yield return Until(() => Logged("reloading the script packs: ws reload"), 10f, o);
            yield return Wait(3.5f);
            Check("H10 a write and ws reload in one frame reload once", CountLines("reloading the script packs: ws reload") == 1
                && Changes() == copies.Length && Logged(dev + "dev copy the third"), Changes() + " by change; " + Joined(replies));
            DevEntry().Value = false;
            yield return Typed("ws reload", replies);
            Check("H10 ws reload needs dev mode", replies.Any(r => r.StartsWith("ws reload needs dev mode")), Joined(replies));
        }
    }
}
