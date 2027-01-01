// Stage 3's hosting: the toolkit's Custom Multiplayer Game window as a player uses it, with SafeHost's checks around it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        protected override IEnumerator Run()
        {
            Info("RUN stage=" + stage);
            if (!OnlyIsKnown()) { Finish(); yield break; }
            // One left by an earlier run would stop every section.
            if ((Tier1 || stage == 16) && File.Exists(DriverStop)) File.Delete(DriverStop);
            if (stage == 15) { yield return Stage15(); yield break; }
#if !NET6_0_OR_GREATER
            // Both machines of a two-PC run have NetRole set; neither takes the kit's network flow, which can't host a custom game.
            if (TwoPc) { yield return IsNetClient ? TwoPcClient() : TwoPcHost(); yield break; }
#endif
            if (!Hosts) { yield return base.Run(); yield break; }
            yield return HostedRun();
        }
    }

    public partial class SelfTest
    {
        private bool tripped;
        private string installError = "not installed";
        // [Host] as it was before the window was opened; put back by Restore.
        private bool hostNoted;
        private string notedPacks, notedMode;

        private const string AllowRow = "Allow Grant test: " + GrantLabel;
        private const string RefusedLine = TestPacks.Grant + " can't run in this game: needs your OK: " + GrantLabel;
        private const string NotOk = "needs your OK: " + GrantLabel;

        private void InstallSafeHost()
        {
            try { SafeHost.Install(); installError = null; }
            catch (Exception e)
            {
                installError = e.GetType().Name + ": " + e.Message;
                Check(Edition.InstallCheck, false, installError);
            }
        }

        private IEnumerator HostedRun()
        {
            yield return Wait(3f);
            yield return CloseEarlyAccessNotice();
            var signIn = new Outcome();
            yield return WaitForSignIn(signIn);
            if (!signIn.Ok) { Finish(); yield break; }
            yield return WaitForSaveList(300f);
            log = new LogCapture(true);
            yield return Guard("M1b a cold start of Tag", Sync(ColdStart));
            yield return Guard("M6 packs on disk", Sync(PackChecks));
            if (Full && !Short) yield return Guard("M3 gate cases", Gates(Stage8Gates.IsMatch), 1500f);
            else if (TagOnly) yield return Guard("M3 clock gates", Gates(ClockGates.IsMatch), 120f);
            TestPacks.WriteGrant(ScriptsRoot);
            NoteApproval();
            Approved().Value = false;
            var ready = new Outcome();
            yield return Guard("H0 prepare", PrepareHosting(ready));
            if (!ready.Ok) { Finish(); yield break; }
            StartCoroutine(Tripwire());

            var reopened = new Outcome();
            yield return Guard("H2 window cancelled", CancelledWindow(reopened));
            if (tripped) yield break;
            if (!reopened.Ok) { Finish(); yield break; }
            var hosted = new Outcome();
            yield return Guard("H3 custom game", CustomGame(hosted), 600f);
            if (tripped) yield break;
            if (!hosted.Ok) { SafeHost.Leave(); Finish(); yield break; }
            yield return Guard("H4 hosted world", HostedWorld());
            if (tripped) yield break;
            if (Full && !Short) yield return Guard("H4b modules, commands and ws", ModulesAndCommands());
            if (tripped) yield break;
            if (!TagOnly && !Short) yield return Guard("H5 split-screen during a switch", JoinDuringSwitch());
            if (tripped) yield break;
            if (Tagged) yield return TagSection();
            if (tripped) yield break;
            if (TagOnly)
            {
                yield return Guard("H8 leave", LeaveHosted());
                if (tripped) yield break;
                AllHostingsClosed(1);
                yield return Guard("T14 offline world", OfflineAfterTag(), 400f);
                if (tripped) yield break;
                Finish();
                yield break;
            }
            yield return Guard("H6 world page", WorldPageNote("This game's packs were picked", "world-page-hosted", HostedPage));
            if (tripped) yield break;
            yield return Guard("H8 leave", LeaveHosted());
            if (tripped) yield break;
            yield return Guard("H8b hosting with the permission, H7 trip to Space", AllowedGame(), 1200f);
            if (tripped) yield break;
            // A section that stopped half-way leaves its game running; the next one starts from the main menu.
            yield return Guard("back to the main menu after H8b", BackToMenu("H8b"), 180f);
            if (tripped) yield break;
            yield return Guard("H9 the game's own Host button", VanillaHost(), 600f);
            if (tripped) yield break;
            yield return Guard("back to the main menu after H9", BackToMenu("H9"), 180f);
            if (tripped) yield break;
            yield return Guard("H10 offline world", OfflineWorld(), 900f);
            if (tripped) yield break;
            if (stage == 9) yield return Guard("1.10 without Host Tools", NoHostTools(), 400f);
            if (tripped) yield break;
            if (stage == 16)
            {
                yield return GamePassSections();
                if (tripped) yield break;
                AskedRan();
            }
            Finish();
        }

        // Stage 0's world rows (W0 to W8) at the end of stage 15, so that one launch runs both, with stage 8's module and
        // dev packs loaded beside them. A reload in developer mode first: faults from earlier rows last for the session.
        private IEnumerator OfflineRows()
        {
            // [Test] Only can leave out the hosted part, which is what writes these rows' packs in stage 15.
            if (!wroteHello)
            {
                Skip("W stage 0 rows", "no section of this run wrote " + TestPacks.Hello);
                yield break;
            }
            var world = new Outcome();
            yield return EnterWorld(SaveSlot.Value, world);
            Check("W offline world for the stage 0 rows", world.Ok);
            if (!world.Ok) yield break;
            NoteDev();
            TestPacks.WriteStage8(ScriptsRoot);
            DevEntry().Value = true;
            yield return Frames(3);
            yield return Typed("ws reload", new List<string>());
            yield return Wait(2f);
            DevEntry().Value = false;
            yield return Frames(3);
            unloaded = false;
            log?.Dispose();
            log = new LogCapture(true);
            yield return StageZeroRows();
        }

        // Nothing to do after a section that ended as it should. Starting a game while one is still up is what makes the game
        // say "Something went wrong Error: 0".
        private IEnumerator BackToMenu(string after)
        {
            var m = HawkNetworkManager.InstanceExists ? HawkNetworkManager.DefaultInstance : null;
            if (OnMainMenu && (m == null || !m.IsConnected())) yield break;
            Info("NOTE " + after + " left a game running: leaving it");
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu && (m == null || !m.IsConnected()), 120f, o);
            Check(after + ": the game it left running is left", o.Ok, "on the main menu " + OnMainMenu);
            yield return Wait(3f);
        }

        private IEnumerator PrepareHosting(Outcome ready)
        {
            yield return null;
            ready.Ok = false;
            CheckRegistered("H0");
            var why = installError ?? SafeHost.Prepare();
            ready.Ok = PrepareChecks(why);
        }

        /// <summary>From Prepare to the end of the run: the first problem leaves the game and ends the run.</summary>
        private IEnumerator Tripwire()
        {
            int read = 0;
            while (!tripped)
            {
                var why = SafeHost.Problem();
                var lines = log.Since(read);
                read += lines.Count;
                if (lines.Any(l => l.Contains("SteamP2P: OnLobbyCreated"))) why = "a Steam lobby was created";
                if (why != null)
                {
                    tripped = true;
                    SafeHost.Leave();
                    Check("SAFE nobody else can be in the game", false, why);
                    Finish();       // restores, then quits
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>On the main menu: opens the window. False in <paramref name="open"/> when it can't.</summary>
        private IEnumerator OpenHostWindow(Outcome open)
        {
            open.Ok = false;
            var page = UnityEngine.Object.FindObjectsOfType<UIMainMenuWorldCanvas>(true).FirstOrDefault(c => c);
            Check("H1 the window is available", ModHostSetup.Available && page);
            if (!ModHostSetup.Available || !page) yield break;
            page.Show();
            yield return Frames(3);
            Check("H1 the World page shows Custom Game", KitProbe.HostSetupButtonShown);
            Check("H1 the button opens the window", KitProbe.PressHostSetupButton());
            yield return Until(() => KitProbe.Window(null) != null, 5f, open);
            yield return Frames(3);
        }

        /// <summary>The window is open and picked: Start, the slot, the character, and the hosted world.</summary>
        private IEnumerator HostFromWindow(string at, int slot, int sockets, Outcome hosted)
        {
            hosted.Ok = false;
            var o = new Outcome();
            if (!CloseBeforeHosting()) yield break;
            var why = SafeHost.Problem();
            Check("SAFE still closed to others before Start", why == null, why ?? "");
            if (why != null || tripped) yield break;
            Check(at + " no custom session before Start", !ModHostSetup.IsCustomSession);
            KitProbe.Press(null, "Start");
            var picker = UnitySingleton<UISaveSystemCanvas>.Instance;
            var load = picker ? picker.saveSystemLoad : null;
            yield return Until(() => load && load.IsShowing() && load.buttons.Count > 0 && load.loadingCount <= 0, 20f, o);
            Check(at + " Start opens the save slot picker", o.Ok);
            if (!o.Ok) yield break;
            var button = Edition.Seq(load.buttons).FirstOrDefault(b => b && b.saveSlot == slot && b.slotInfo != null);
            Check(at + " the picker lists slot " + slot, button != null);
            if (button == null) yield break;
            int character = Math.Max(0, button.slotInfo.lastSelectedPlayerSlot);
            button.onPressed?.Invoke(slot, button.slotInfo);
            var chooser = picker.playerSelector;
            yield return Until(() => chooser && chooser.IsShowing(), 20f, o);
            Check(at + " the slot opens the character picker", o.Ok);
            if (!o.Ok) yield break;
            yield return Frames(3);
            chooser.OnPressed(character);
            yield return UntilInWorld(240f, o);
            var m = HawkNetworkManager.DefaultInstance;
            hosted.Ok = o.Ok && !tripped && m.IsServer() && !m.IsOffline();
            Check(at + " the game is hosted and the world is in", hosted.Ok, Edition.HostState());
            SocketsSoFar(at, sockets);
            Check(at + " it is a custom session on the picked slot", ModHostSetup.IsCustomSession && ModHostSetup.Current?.Slot == slot);
        }

        private static string RowLabel(PackInfo info) => ((info.Manifest?.Name ?? info.Id) + " " + info.Manifest?.Version).TrimEnd();

        private static ConfigEntry<string> HostEntry(string key) => (ConfigEntry<string>)Ws.Config["Host", key];

        private void RestoreHostConfig()
        {
            if (!hostNoted) return;
            HostEntry("Packs").Value = notedPacks;
            HostEntry("Mode").Value = notedMode;
            Ws.Draft.Load(notedPacks, notedMode);
        }

        private static KitProbeRow Box(IReadOnlyList<KitProbeRow> rows, string id)
        {
            var info = Ws.Registry.Get(id);
            var label = info == null ? null : RowLabel(info);
            return rows.FirstOrDefault(r => r.Kind == "checkbox" && r.Label == label);
        }

        private bool Ticked(string id) => Box(KitProbe.Rows(null), id)?.Checked == true;

        private static KitProbeRow AllowBox(IReadOnlyList<KitProbeRow> rows) =>
            rows.FirstOrDefault(r => r.Kind == "checkbox" && r.Label == AllowRow);

        private bool Allowed() => AllowBox(KitProbe.Rows(null))?.Checked == true;

        private IEnumerator CancelledWindow(Outcome reopened)
        {
            reopened.Ok = false;
            notedPacks = HostEntry("Packs").Value;
            notedMode = HostEntry("Mode").Value;
            hostNoted = true;
            Info("[Host] before: Packs='" + notedPacks + "' Mode='" + notedMode + "'");
            var open = new Outcome();
            yield return OpenHostWindow(open);
            Check("H2 the window opens", open.Ok);
            if (!open.Ok) yield break;

            var rows = KitProbe.Rows(null);
            var all = string.Join(" | ", rows.Select(r => r.ToString()));
            Info("window rows: " + all);
            Check("H2 the window has the Script packs header", rows.Any(r => r.Kind == "header" && r.Label == "Script packs"), all);
            var mode = rows.FirstOrDefault(r => r.Label == "Starting game mode");
            Check("H2 the starting mode row, with its icon", mode != null && mode.Kind == "choice" && mode.HasIcon, mode?.ToString() ?? all);
            foreach (var info in Ws.Registry.Packs)
            {
                var box = Box(rows, info.Id);
                // A bundled pack without its module has a note in place of its checkbox.
                var hidden = UsesCheck.HiddenNote(info, Ws.Scheduler.Modules);
                if (hidden != null)
                    Check("H2 " + info.Id + " has its note and no checkbox", box == null && rows.Any(r => r.Kind == "note" && r.Label == hidden), box?.ToString() ?? all);
                else
                    Check("H2 a checkbox for " + info.Id + " with its version and an icon", box != null && box.HasIcon, box?.ToString() ?? RowLabel(info));
            }
            var bad = Ws.Registry.Get(TestPacks.Bad);
            var badBox = Box(rows, TestPacks.Bad);
            Check("H2 ws-test-bad is read-only", badBox != null && !badBox.Enabled && badBox.Checked != true, badBox?.ToString() ?? "no row");
            Check("H2 ws-test-bad shows its reason", bad?.Reason != null && rows.Any(r => r.Kind == "note" && r.Label.Contains(bad.Reason)), bad?.Reason);
            var allow = AllowBox(rows);
            int under = allow == null ? -1 : rows.ToList().IndexOf(allow) + 1;
            Check("H2 the Allow row, unticked, with its icon and its note", allow != null && allow.HasIcon && allow.Checked != true
                && under < rows.Count && rows[under].Label == "Grant test won't load without this. Your answer is remembered on this PC.", allow?.ToString() ?? all);
            var modeBox = Box(rows, TestPacks.Modes);
            var helloBox = Box(rows, TestPacks.Hello);
            Check("H2 pack rows say what they are", modeBox?.Help == "Game modes: Round" && helloBox?.Help == "Runs in any game mode",
                modeBox?.Help + " | " + helloBox?.Help);
            yield return Shot("host-window");

            for (int i = 0; i < 10 && Ws.Draft.Picks.Mode != RoundKey; i++)
            {
                KitProbe.Move(null, "Starting game mode", 1);
                yield return Frames(3);
            }
            Check("H2 the mode row picks the round mode", Ws.Draft.Picks.Mode == RoundKey, Ws.Draft.Picks.Mode);
            var chosen = KitProbe.Rows(null).FirstOrDefault(r => r.Label == "Starting game mode");
            Check("H2 the row shows the mode's name, the help line all of it", chosen != null && chosen.Value == "Round"
                && chosen.Help == "Starts with Round (Rounds).", chosen?.Value + " / " + chosen?.Help);
            Check("H2 picking a mode ticks its pack on screen", Ticked(TestPacks.Modes));
            var before = notedPacks.Split(',').Where(id => id != "" && id != TestPacks.Modes).Concat(new[] { TestPacks.Modes });
            Check("H2 the modes passed on the way leave no pack ticked", Ws.Draft.Picks.Packs.SequenceEqual(before), string.Join(",", Ws.Draft.Picks.Packs));
            KitProbe.Press(null, RowLabel(Ws.Registry.Get(TestPacks.Hello)));
            KitProbe.Press(null, RowLabel(Ws.Registry.Get(TestPacks.Crash)));
            yield return Frames(3);
            Check("H2 hello and crash are ticked", Ticked(TestPacks.Hello) && Ticked(TestPacks.Crash), string.Join(",", Ws.Draft.Picks.Packs));
            yield return Shot("host-window-picked");
            KitProbe.Press(null, RowLabel(Ws.Registry.Get(TestPacks.Grant)));
            KitProbe.Press(null, AllowRow);
            yield return Frames(3);
            Check("H2 the grant pack and its permission are ticked", Ticked(TestPacks.Grant) && Allowed(), string.Join(",", Ws.Draft.Picks.Packs));
            KitProbe.Focus(null, AllowRow);
            yield return Frames(3);
            yield return Shot("host-window-allow");

            if (Full)
            {
                KitProbe.Press(null, RowLabel(Ws.Registry.Get(TestPacks.AdminOne)));
                KitProbe.Press(null, RowLabel(Ws.Registry.Get(TestPacks.AdminTwo)));
                yield return Frames(3);
                Check("H2 the two module packs are ticked", Ticked(TestPacks.AdminOne) && Ticked(TestPacks.AdminTwo),
                    string.Join(",", Ws.Draft.Picks.Packs));
            }

            if (Tagged) yield return TagInWindow();

            KitProbe.ClickClose(null);
            var o = new Outcome();
            yield return Until(() => KitProbe.Window(null) == null, 5f, o);
            Check("H2 the window closes", o.Ok);
            Check("H2 cancel leaves [Host] unchanged", HostEntry("Packs").Value == notedPacks && HostEntry("Mode").Value == notedMode,
                "Packs='" + HostEntry("Packs").Value + "' Mode='" + HostEntry("Mode").Value + "'");
            Check("H2 no custom session after cancel", !ModHostSetup.IsCustomSession);
            Check("H2 cancel approves nothing", !Approved().Value);

            TestPacks.WriteGone(ScriptsRoot);
            yield return OpenHostWindow(open);
            Check("H2 the window reopens", open.Ok);
            if (!open.Ok) yield break;
            var again = KitProbe.Rows(null);
            var picked = again.FirstOrDefault(r => r.Label == "Starting game mode");
            Check("H2 the picks are still there", Ticked(TestPacks.Hello) && Ticked(TestPacks.Crash) && Ticked(TestPacks.Modes)
                && picked != null && picked.Value.Contains("Round"), string.Join(" | ", again.Select(r => r.ToString())));
            Check("H2 the permission's tick is still there", Ticked(TestPacks.Grant) && Allowed());
            KitProbe.Press(null, AllowRow);         // the first game is hosted without it
            yield return Frames(3);
            Check("H2 the permission is unticked", !Allowed());
            reopened.Ok = true;
        }

        private IEnumerator CustomGame(Outcome hosted)
        {
            var gone = Ws.Registry.Get(TestPacks.Gone);
            Check("H3 ws-test-gone is listed", gone != null);
            if (gone != null) KitProbe.Press(null, RowLabel(gone));
            yield return Frames(3);
            Check("H3 ws-test-gone is ticked", Ws.Draft.Picks.Packs.Contains(TestPacks.Gone), string.Join(",", Ws.Draft.Picks.Packs));
            Directory.Delete(Path.Combine(ScriptsRoot, TestPacks.Gone), true);
            reloadedAt = log.Count;
            yield return HostFromWindow("H3", SaveSlot.Value, 2, hosted);
            if (!hosted.Ok) yield break;
            yield return Until(() => DocksLoaded, 30f);
            yield return Wait(SettleSeconds);
            yield return SkipDialogs();
        }

        // The texts of the toolkit's notify feed (no public reader): every line it holds, faded ones included.
        private static List<string> FeedTexts()
        {
            var texts = new List<string>();
            var feature = AccessTools.TypeByName("ModdingToolkit.NotifyFeature");
            var states = (IDictionary)AccessTools.Field(feature, "States").GetValue(null);
            foreach (var state in states.Values)
                foreach (var m in (IEnumerable)AccessTools.Field(state.GetType(), "Feed").GetValue(state))
                    texts.Add((string)AccessTools.Field(m.GetType(), "Text").GetValue(m));
            return texts;
        }

        private IEnumerator HostedWorld()
        {
            Check("H4 the flow sees a custom game", Ws.Flow.Kind == SessionKind.CustomGame && Ws.Flow.RunningAs == SessionKind.CustomGame,
                Ws.Flow.Kind + "/" + Ws.Flow.RunningAs);
            var o = new Outcome();
            yield return Until(() => Logged("packs started after IsLoaded"), 30f, o);
            Check("H4 packs started", o.Ok);
            yield return Until(() => Ws.Registry.Get(TestPacks.Hello).State == PackState.Running && Ws.Registry.Get(TestPacks.Modes).State == PackState.Running, 15f, o);
            Check("H4 the picked packs are Running", o.Ok, State(TestPacks.Hello) + "; " + State(TestPacks.Modes));
            Check("H4 an unpicked pack is Off", Ws.Registry.Get(TestPacks.Big).State == PackState.Off && Ws.Registry.Get(TestPacks.Spin).State == PackState.Off,
                State(TestPacks.Big) + "; " + State(TestPacks.Spin));
            yield return Until(() => Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted, 30f, o);
            Check("H4 the picked crash pack is Faulted once it has crashed", o.Ok, State(TestPacks.Crash));
            CrashReason("H4");
            yield return Until(() => Ws.Scheduler.ActiveMode?.Key == RoundKey, 10f, o);
            Check("H4 the starting mode is on", o.Ok && Ws.ModeSetting.Value == RoundKey,
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", setting " + Ws.ModeSetting.Value);

            var saved = HostEntry("Packs").Value;
            var ids = saved.Split(',').OrderBy(x => x, StringComparer.Ordinal).ToList();
            var picked = new List<string> { TestPacks.Crash, TestPacks.Grant, TestPacks.Hello, TestPacks.Modes };
            if (Full) picked.AddRange(new[] { TestPacks.AdminOne, TestPacks.AdminTwo });
            if (Tagged) picked.AddRange(new[] { TestPacks.TagPack, TestPacks.TagTest });
            var wanted = picked.OrderBy(x => x, StringComparer.Ordinal);
            Check("H4 [Host] holds the picks without ws-test-gone", ids.SequenceEqual(wanted) && HostEntry("Mode").Value == RoundKey,
                "Packs='" + saved + "' Mode='" + HostEntry("Mode").Value + "'");
            const string missing = "ws-test-gone isn't installed; hosting without it";
            Check("H4 the log says ws-test-gone isn't installed", Logged(missing));
            var feed = FeedTexts();
            Check("H4 the feed says ws-test-gone isn't installed", feed.Any(x => x.Contains(missing)), string.Join(" | ", feed));

            var grant = Ws.Registry.Get(TestPacks.Grant);
            Check("H4 the pack without its permission isn't loaded", grant.State == PackState.NotLoaded && grant.Reason == NotOk, State(TestPacks.Grant));
            Check("H4 its module was never called", grantCalls == 0 && made == 0 && nops == 0 && !Logged("grant ran"), grantCalls + ", " + made + ", " + nops);
            yield return Until(() => FeedTexts().Any(x => x.Contains(RefusedLine)), 10f, o);
            Check("H4 the feed says it isn't allowed", o.Ok, string.Join(" | ", FeedTexts()));
            Check("H4 hosting without the tick approves nothing", !Approved().Value);

            yield return Switch("none", () => ModConsole.Execute(this, Net.LocalPlayers[0], "mode none", (t, e) => Info("console: " + t)));
            Check("H4 mode none by console ends the starting mode", Ws.Scheduler.ActiveMode == null);
            if (TagOnly) yield break;
            yield return Wait(1f);
            yield return CycleChecks(10, i => i < 5);
        }

        private IEnumerator JoinThen(Outcome result, Action done)
        {
            yield return JoinLocalPlayer(result);
            done();
        }

        private IEnumerator JoinDuringSwitch()
        {
            var joined = new Outcome();
            bool done = false;
            int from = log.Count;
            var before = LastRound();       // nobody joined since that line
            StartCoroutine(JoinThen(joined, () => done = true));
            for (int i = 0; !done; i++)
            {
                Ws.ModeSetting.Value = i % 2 == 0 ? "none" : RoundKey;
                yield return Frames(3);
            }
            Ws.ModeSetting.Value = RoundKey;
            Check("H5 a second local player joins while the mode switches", joined.Ok);
            Func<List<string>> heard = () => log.Since(from)
                .Where(l => l.Contains("[" + TestPacks.Hello + "] joined ") && l.Contains("host=false local=true")).ToList();
            var o = new Outcome();
            yield return Until(() => heard().Count > 0, 5f, o);
            yield return Wait(2f);
            var lines = heard();
            Check("H5 the join is seen once", lines.Count == 1, lines.Count + ": " + string.Join(" | ", lines));
            // A new round's line carries the pack's own count of the joins it saw, whatever was dropped from the log.
            var mid = LastRound();
            yield return Switch("none", () => Ws.ModeSetting.Value = "none");
            yield return Switch(RoundKey, () => Ws.ModeSetting.Value = RoundKey);
            var after = LastRound();
            Check("H5 the mode sees it at most once", after.Rounds > mid.Rounds && after.Saw - before.Saw <= 1,
                "saw " + before.Saw + " -> " + after.Saw + ", rounds " + mid.Rounds + " -> " + after.Rounds);
            var dropped = new Outcome();
            yield return DropLocalPlayer(dropped);
            Check("H5 the second player leaves", dropped.Ok);
            yield return Wait(1f);
            Check("H5 the round mode is on", Ws.Scheduler.ActiveMode?.Key == RoundKey);
        }

        private static List<Button> Buttons(Component root) => root.GetComponentsInChildren<Button>(false).ToList();

        // Pause menu > Mods > This world > WobblyScript, as a player opens it.
        // look runs before the screenshot; change edits rows after it, and then the window is closed with Apply.
        private IEnumerator WorldPageNote(string note, string shot, Action<UICanvas, List<string>> look = null, Action<UICanvas> change = null)
        {
            var player = Net.LocalPlayers.FirstOrDefault();
            var pc = player == null ? null : ModInterop.As<PlayerController>(player.GameController);
            var pause = UnitySingleton<UIPauseMenuCanvas>.Instance;
            var window = UnityEngine.Object.FindObjectsOfType<UICanvas>(true).FirstOrDefault(c => c && c.name == "Mods window (ModdingToolkit)");
            Check(shot + ": the pause menu and the Mods window exist", pc && pause && window);
            if (!pc || !pause || !window) yield break;
            // Over an open window the pause button only closes it, and Mods then opens without "This world".
            Check(shot + ": no Mods window is open yet", !window.gameObject.activeSelf);
            try { yield return WorldPage(pc, pause, window, note, shot, look, change); }
            finally
            {
                // After an exception too: left open, it's in every later picture.
                if (window && window.gameObject.activeSelf) Buttons(window).FirstOrDefault(b => b.name == "Discard Button")?.onClick.Invoke();
            }
        }

        private IEnumerator WorldPage(PlayerController pc, UIPauseMenuCanvas pause, UICanvas window, string note, string shot,
            Action<UICanvas, List<string>> look, Action<UICanvas> change)
        {
            pause.TogglePauseMenu(pc);
            var o = new Outcome();
            yield return Until(() => pause.IsShowing(), 3f, o);
            Check(shot + ": the pause menu opens", o.Ok);
            yield return Frames(4);
            var mods = Buttons(pause).FirstOrDefault(b => string.Equals(b.GetComponentInChildren<TMP_Text>(true)?.text.Trim(), "Mods", StringComparison.OrdinalIgnoreCase));
            Check(shot + ": the pause menu has Mods", mods != null);
            if (mods == null) { pause.TogglePauseMenu(pc); yield break; }
            mods.onClick.Invoke();
            yield return Until(() => window.gameObject.activeSelf, 3f, o);
            yield return Frames(3);
            var entry = Buttons(window).FirstOrDefault(b => b.name == "Mod: WobblyScript");
            Check(shot + ": This world lists WobblyScript", o.Ok && entry != null, string.Join(" | ", Buttons(window).Select(b => b.name)));
            if (entry != null) entry.onClick.Invoke();
            yield return Frames(5);
            var texts = window.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text).ToList();
            Check(shot + ": the note '" + note + "' shows", texts.Any(t => t.Contains(note)), string.Join(" | ", texts));
            look?.Invoke(window, texts);
            yield return Frames(3);
            yield return Shot(shot);
            change?.Invoke(window);
            yield return Frames(2);
            var close = Buttons(window).FirstOrDefault(b => b.name == (change == null ? "Discard Button" : "Apply Button"));
            if (close != null) close.onClick.Invoke();
            yield return Until(() => !window.gameObject.activeSelf, 3f, o);
            Check(shot + ": the window closes", o.Ok);
        }

        private static List<UIOptionsMenuSettingBase> PageRows(UICanvas window) =>
            window.GetComponentsInChildren<UIOptionsMenuSettingBase>(false).ToList();

        private static UIOptionsMenuSettingSelection PageRow(UICanvas window, string label) =>
            window.GetComponentsInChildren<UIOptionsMenuSettingSelection>(false).FirstOrDefault(r => r.name == "Row: " + label);

        private static void ScrollTo(Component row)
        {
            var scroll = row.GetComponentInParent<ScrollRect>();
            if (!scroll) return;
            Canvas.ForceUpdateCanvases();
            var view = scroll.viewport ? scroll.viewport : ModInterop.As<RectTransform>(scroll.transform);
            float hidden = scroll.content.rect.height - view.rect.height;
            if (hidden <= 0) return;
            // Not RectTransformUtility.CalculateRelativeRectTransformBounds: Game Pass's build doesn't have it.
            var mine = ModInterop.As<RectTransform>(row.transform);
            float middle = scroll.content.InverseTransformPoint(mine.TransformPoint(mine.rect.center)).y;
            float above = scroll.content.rect.yMax - middle - view.rect.height / 2;
            scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(above / hidden);
        }

        // A custom game's page: the picked packs and their permissions, no offline switches.
        private void HostedPage(UICanvas window, List<string> texts)
        {
            var rows = PageRows(window).Select(r => r.name).ToList();
            var hello = RowLabel(Ws.Registry.Get(TestPacks.Hello));
            Check("H6 no offline switch for a pack", !rows.Contains("Row: " + hello), string.Join(" | ", rows));
            Check("H6 the picked packs say their state", texts.Any(t => t.Contains(hello + ": Running")), string.Join(" | ", texts));
            var allow = PageRow(window, AllowRow);
            Check("H6 the Allow row, off", allow && allow.GetCurrentOption() == 0, string.Join(" | ", rows));
            if (allow) ScrollTo(allow);
        }

        private IEnumerator AllowedGame()
        {
            var open = new Outcome();
            yield return OpenHostWindow(open);
            Check("H8b the window opens", open.Ok);
            if (!open.Ok) yield break;
            Check("H8b the grant pack is still ticked, its permission isn't", Ticked(TestPacks.Grant) && !Allowed());
            KitProbe.Press(null, AllowRow);
            yield return Frames(3);
            Check("H8b the permission is ticked", Allowed());
            int refused = FeedTexts().Count(x => x.Contains(RefusedLine));
            var hosted = new Outcome();
            reloadedAt = log.Count;
            yield return HostFromWindow("H8b", SaveSlot.Value, 3, hosted);
            if (!hosted.Ok)
            {
                SafeHost.Leave();
                yield break;
            }
            yield return Until(() => DocksLoaded, 30f);
            yield return Wait(SettleSeconds);
            yield return SkipDialogs();
            var o = new Outcome();
            yield return GrantStarted("H8b");
            Check("H8b its module was called once", grantCalls == 1, grantCalls.ToString());
            Check("H8b the tick is saved", Approved().Value);
            Check("H8b nothing says it isn't allowed", !Logged("needs your OK") && FeedTexts().Count(x => x.Contains(RefusedLine)) <= refused,
                string.Join(" | ", FeedTexts()));

            yield return GrantChange("H8b calls and events work with the permission", true);
            var samples = new List<double>(300);
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                samples.Add(Ws.LastTickMs);
            }
            Num("tick_ms_grant_avg", samples.Average());
            Num("tick_ms_grant_max", samples.Max());
            if (Full) Check("H8b the scripts cost under 0.5 ms a frame on average", samples.Average() < 0.5,
                samples.Average().ToString("0.###") + " ms");

            yield return WorldPageNote("This game's packs were picked", "world-page-allowed", (w, texts) =>
            {
                var row = PageRow(w, AllowRow);
                Check("H8b the Allow row is on", row && row.GetCurrentOption() == 1);
                if (row) ScrollTo(row);
            }, w =>
            {
                var row = PageRow(w, AllowRow);
                if (row) row.OnSelectedIndexMoved(1);       // wraps to off
            });
            Check("H8b the permission is taken back on the world page", !Approved().Value);
            yield return GrantChange("H8b taken back: calls fail and events stop", false);

            yield return WorldPageNote("This game's packs were picked", "world-page-revoked", (w, texts) =>
            {
                var row = PageRow(w, AllowRow);
                Check("H8b the Allow row is off", row && row.GetCurrentOption() == 0);
                if (row) ScrollTo(row);
            }, w =>
            {
                var row = PageRow(w, AllowRow);
                if (row) row.OnSelectedIndexMoved(1);
            });
            Check("H8b the permission is given back on the world page", Approved().Value);
            yield return GrantChange("H8b given back: calls and events work again", true);

            yield return Until(() => Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted, 40f, o);
            Check("H7 the crash pack has crashed before the trip", o.Ok, State(TestPacks.Crash));
            yield return TravelToSpace();
            if (tripped) yield break;

            // Taken back again, so that the window on the main menu has something to show.
            yield return WorldPageNote("This game's packs were picked", "world-page-before-leave", null, w =>
            {
                var row = PageRow(w, AllowRow);
                if (row) row.OnSelectedIndexMoved(1);
            });
            Check("H8b the permission is taken back once more", !Approved().Value);
            if (Full) yield return HostedReload();
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("H8b back on the main menu", o.Ok);
            yield return Wait(3f);
            yield return OpenHostWindow(open);
            Check("H8b the window opens again", open.Ok);
            if (!open.Ok) yield break;
            Check("H8b the window shows the permission as taken back", Ticked(TestPacks.Grant) && !Allowed());
            KitProbe.ClickClose(null);
            yield return Until(() => KitProbe.Window(null) == null, 5f, o);
            Check("H8b the window closes", o.Ok);
        }

        private IEnumerator TravelToSpace()
        {
            var player = Net.LocalPlayers.FirstOrDefault();
            if (player == null || !ModWorld.CanTravel(player, WorldKind.Space))
            {
                Skip("H7 trip to Space", "ModWorld.CanTravel says no on this save; F3 and F9 cover the logic");
                yield break;
            }
            int crashStarts = CountLines("crash pack fresh"), madeBefore = made, undoneBefore = undone;
            var result = ModWorld.Travel(player, WorldKind.Space);
            Info("travel: " + result);
            if (result == ModTravelResult.RequirementsNotMet)
            {
                Skip("H7 trip to Space", "the game's requirement for Space isn't met on this save; F3 and F9 cover the logic");
                yield break;
            }
            Check("H7 the trip starts", result == ModTravelResult.Started, result.ToString());
            if (result != ModTravelResult.Started) yield break;
            // The game asks Yes/No first, as the NPC by the rocket does.
            Func<Button> yes = () => UnityEngine.Object.FindObjectsOfType<UIPlayerBasedPromptBasicPrompt>()
                .SelectMany(p => p.GetComponentsInChildren<Button>()).FirstOrDefault(b => b && b.isActiveAndEnabled && b.interactable);
            var o = new Outcome();
            yield return Until(() => yes() != null, 10f, o);
            var button = yes();
            Check("H7 the game asks first", button != null);
            if (button == null) yield break;
            button.onClick.Invoke();
            yield return Until(() => ModWorld.Kind == WorldKind.Space && LocalPc(0) != null && LocalPc(0).GetPlayerCharacter() != null, 180f, o);
            Check("H7 Space loads", o.Ok, ModWorld.Kind.ToString());
            if (!o.Ok) yield break;
            yield return Wait(10f);
            yield return SkipDialogs();
            Check("H7 the picked packs run again", Ws.Registry.Get(TestPacks.Hello).State == PackState.Running && Ws.Registry.Get(TestPacks.Modes).State == PackState.Running,
                State(TestPacks.Hello) + "; " + State(TestPacks.Modes));
            var back = new Outcome();
            yield return Until(() => made > madeBefore, 30f, back);
            Check("H7 the approved pack runs again, its undo ran once", back.Ok && made == madeBefore + 1 && undone == undoneBefore + 1
                && Ws.Registry.Get(TestPacks.Grant).State == PackState.Running,
                "made " + madeBefore + " -> " + made + ", undone " + undoneBefore + " -> " + undone + ", " + State(TestPacks.Grant));
            Check("H7 the trip starts at mode none", Ws.Scheduler.ActiveMode == null && Ws.ModeSetting.Value == "none",
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", setting " + Ws.ModeSetting.Value);
            Check("H7 the faulted pack stays dropped", Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted && CountLines("crash pack fresh") == crashStarts,
                State(TestPacks.Crash));
            yield return Switch(RoundKey, () => Ws.ModeSetting.Value = RoundKey);
            Check("H7 the round mode starts in Space", Ws.Scheduler.ActiveMode?.Key == RoundKey);
        }

        private IEnumerator LeaveHosted()
        {
            var live = Ws.Scheduler.Packs.Where(p => p.Info.State == PackState.Running).Select(p => p.Info.Id).ToList();
            Check("H8 hello and the modes pack run before leaving, with the round mode on",
                live.Contains(TestPacks.Hello) && live.Contains(TestPacks.Modes) && Ws.Scheduler.ActiveMode?.Key == RoundKey, string.Join(",", live));
            if (Tagged) yield return GreenBeforeLeaving();
            int from = log.Count;
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("H8 the main menu loads", o.Ok);
            yield return Wait(3f);
            var after = log.Since(from);
            foreach (var id in live)
            {
                var last = after.LastOrDefault(l => l.Contains("[" + id + "] "));
                Check("H8 " + id + "'s last line is 'stopped: world unloading'", last != null && last.Contains("stopped: world unloading"), last ?? "no line");
            }
            int round = after.FindIndex(l => l.Contains("round stopped"));
            int stop = after.FindIndex(l => l.Contains("[" + TestPacks.Hello + "] stopped: "));
            Check("H8 round stopped, then the packs stop", round >= 0 && stop > round, "round " + round + ", stopped " + stop);
            var ended = log.Since(0).Where(l => l.Contains("the hosted game ended")).ToList();
            Check("H8 no 'the hosted game ended' line", ended.Count == 0, string.Join(" | ", ended));
            Check("H8 no pack is left", Ws.Scheduler.Packs.Count == 0 && Ws.Scheduler.ActiveMode == null, Ws.Scheduler.Packs.Count.ToString());
        }

        private IEnumerator VanillaHost()
        {
            var before = HawkNetworkManager.DefaultInstance;
            Check("H9 starts from the main menu, no game running", OnMainMenu && !before.IsConnected());
            if (!OnMainMenu || before.IsConnected()) yield break;
            if (!CloseBeforeHosting()) yield break;
            var why = SafeHost.Problem();
            Check("SAFE still closed to others before the plain Host", why == null, why ?? "");
            if (why != null || tripped) yield break;
            reloadedAt = log.Count;
            Edition.SetActiveSlot(() => UnitySingleton<GameInstance>.Instance.Play(true, LoadScene.WobblyIsland, WobblyNetworkFilter.Game), SaveSlot.Value);
            var o = new Outcome();
            yield return UntilInWorld(240f, o);
            var m = HawkNetworkManager.DefaultInstance;
            Check("H9 a vanilla game is hosted", o.Ok && m.IsServer() && !m.IsOffline(), Edition.HostState());
            if (!o.Ok) yield break;
            yield return Until(() => DocksLoaded, 30f);
            yield return Wait(SettleSeconds);
            yield return SkipDialogs();
            Check("H9 no pack starts", Ws.Flow.Kind == SessionKind.Vanilla && !Logged("packs started after IsLoaded") && Ws.Scheduler.Packs.Count == 0,
                Ws.Flow.Kind + ", packs " + Ws.Scheduler.Packs.Count);
            var replies = new List<string>();
            ModConsole.Execute(this, Net.LocalPlayers[0], "mode round", (t, e) => replies.Add(t));
            yield return Wait(1f);
            Check("H9 mode answers with the vanilla text", replies.Any(r => r.Contains("the game's own Host button stays vanilla")), string.Join(" | ", replies));
            yield return WorldPageNote("own Host button", "world-page-vanilla", (w, texts) =>
            {
                Check("H9 the page shows no saved mode and no rows", !texts.Any(t => t.Contains(RoundKey)) && PageRows(w).Count == 0,
                    string.Join(" | ", texts));
            });
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("H9 back on the main menu", o.Ok);
            yield return Wait(3f);
            AllHostingsClosed(3);
        }

        private IEnumerator OfflineAfterTag()
        {
            var world = new Outcome();
            yield return EnterWorld(SaveSlot.Value, world);
            Check("T14 the offline world loads", world.Ok);
            if (!world.Ok) yield break;
            yield return UntintedOffline();
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("T14 the main menu loads", o.Ok);
            unloaded = o.Ok;
            yield return Wait(2f);
        }

        private IEnumerator OfflineWorld()
        {
            reloadedAt = log.Count;
            var world = new Outcome();
            yield return EnterWorld(SaveSlot.Value, world);
            Check("H10 the offline world loads", world.Ok);
            if (!world.Ok) yield break;
            if (Tagged) yield return UntintedOffline();
            var o = new Outcome();
            yield return Until(() => Ws.World.CanEdit, 30f, o);
            Check("H10 it uses its own switches: none of the hosted picks runs", o.Ok && Ws.Flow.Kind == SessionKind.Offline
                && !Ws.Scheduler.Packs.Any(p => p.Info.State == PackState.Running) && !Logged("crash pack fresh"),
                Ws.Flow.Kind + ", " + string.Join(",", Ws.Scheduler.Packs.Select(p => p.Info.Id)));
            if (!o.Ok) yield break;
            // As an offline player does it: pause > Mods > This world, the pack's switch, Apply.
            var helloRow = RowLabel(Ws.Registry.Get(TestPacks.Hello));
            yield return WorldPageNote("Packs switched on here load when this world starts offline", "world-page-offline", (w, texts) =>
            {
                var row = PageRow(w, helloRow);
                Check("H10 the page has the pack's switch, off", row && row.GetCurrentOption() == 0, string.Join(" | ", PageRows(w).Select(r => r.name)));
                if (row) ScrollTo(row);
            }, w =>
            {
                var row = PageRow(w, helloRow);
                if (row) row.OnSelectedIndexMoved(1);
            });
            Check("H10 the switch on the page switches the pack on", Ws.PackSettings[TestPacks.Hello].Value);
            Ws.PackSettings[TestPacks.Hello].Value = true;
            Ws.PackSettings[TestPacks.Crash].Value = true;
            if (Full)
            {
                // On before the world reloads, so that the packs' files are looked at from their start.
                DevEntry().Value = true;
                Ws.PackSettings[TestPacks.Dev].Value = true;
            }
            yield return Frames(3);
            reloadedAt = log.Count;
            var again = new Outcome();
            yield return ReloadWorld(again);
            Check("H10 the world reloads", again.Ok);
            if (!again.Ok) yield break;
            yield return Until(() => Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted, 30f, o);
            Check("H10 crash loads again before it crashes", o.Ok && CountLines("crash pack fresh") == 1,
                CountLines("crash pack fresh") + " starts, " + State(TestPacks.Crash));
            CrashReason("H10");
            Check("H10 hello runs, the round mode's pack is off", Ws.Registry.Get(TestPacks.Hello).State == PackState.Running
                && Ws.Registry.Get(TestPacks.Modes).State == PackState.Off && Ws.Scheduler.ActiveMode == null,
                State(TestPacks.Hello) + "; " + State(TestPacks.Modes));
            if (Full)
            {
                yield return DevReloads();
                Ws.PackSettings[TestPacks.Dev].Value = false;
            }
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("H10 the main menu loads", o.Ok);
            unloaded = o.Ok;
            yield return Wait(2f);
            Check("H10 no pack is left", Ws.Scheduler.Packs.Count == 0 && Ws.Scheduler.ActiveMode == null, Ws.Scheduler.Packs.Count.ToString());
        }
    }
}
