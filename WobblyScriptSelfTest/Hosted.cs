// The hosted part that stage 15 (Joined.cs, Steam) and stage 16 (Il2Cpp/Stage16.cs, Game Pass) share: the packs, the hosted
// game with two local players, sections W1 to W3 (plan "110 launch tests", section 3.3), and the way back to the main menu.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModdingToolkit;
using ModdingToolkit.Testing;
using TMPro;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private bool hostTried, hostedOk;
        private bool loadWritten = false;   // set by Load.cs, Steam only

        // Load.cs's pack, and TwoPc.cs's watch for the other PC's player; neither is in the Game Pass build.
        partial void LoadPackToo();
        partial void GuestGone();

        private IEnumerator Missing(string why, bool skip)
        {
            if (skip) Skip("the joined or hosted section", why);
            else Check("the section can run", false, why);
            yield break;
        }

        private IEnumerator PutBackHosted()
        {
            GuestGone();
            if (Ws.Scheduler.ActiveMode != null)
            {
                Ws.ModeSetting.Value = "none";
                yield return Wait(3f);
            }
            placed = false;
            yield return TwoPcPutBack();
        }

        // ---------------------------------------------------------------- hosting

        // The test copy of Vote Kick, the bridge pack and the Vote Kick rows are 1.1: they wait for Host Tools 0.4.0.
        private static readonly bool HostToolsBack = false;

        private void HostedPacks()
        {
            PackChecks();       // Tag's test copy among them
            TestPacks.WriteTier1(ScriptsRoot);
            strictMain = TestPacks.WriteStrict(ScriptsRoot);
            TestPacks.WriteHold(ScriptsRoot);
            if (HostToolsBack)
            {
                TestPacks.WriteBridge(ScriptsRoot);
                var why = TestPacks.WriteVote(ScriptsRoot);
                Check("W the Vote Kick test copy is written", why == null, why ?? "");
            }
            else Info("skipped: Vote Kick and Host Tools' calls come back with Host Tools 0.4.0");
            TestPacks.WriteNew(ScriptsRoot);
            TestPacks.WriteGrant(ScriptsRoot);
            TestPacks.WriteSteps(ScriptsRoot);
            LoadPackToo();
            if (Asked("PO")) WritePodium();
            Ws.Rescan();
        }

        private void WritePodium()
        {
            var dir = Path.Combine(ScriptsRoot, "podium");
            Directory.CreateDirectory(Path.Combine(dir, "server"));
            foreach (var file in new[] { "wobblyscript.json", "server/main.lua" })
                using (var stream = typeof(SelfTest).Assembly.GetManifestResourceStream("examples/podium/" + file))
                using (var to = File.Create(Path.Combine(dir, file)))
                    stream.CopyTo(to);
        }

        private string[] HostedIds =>
            new[] { TestPacks.TagTest, "votekick", TestPacks.Vote, TestPacks.Bridge, TestPacks.Tier1, TestPacks.Strict, TestPacks.Hold, TestPacks.New, TestPacks.Grant, TestPacks.Steps }
                .Concat(loadWritten ? new[] { TestPacks.LoadPack } : new string[0])
                .Concat(Asked("PO") ? new[] { "podium" } : new string[0])
                .Where(id => HostToolsBack || id != TestPacks.Vote && id != TestPacks.Bridge).ToArray();

        private void Approve(string pack, params string[] grants)
        {
            foreach (var grant in grants)
            {
                var approval = Ws.Approval(pack, grant);
                if (!tier1Approvals.ContainsKey((pack, grant))) tier1Approvals[(pack, grant)] = approval.Value;
                approval.Value = true;
            }
        }

        // From the main menu to a hosted world with two local players and the packs running.
        private IEnumerator HostGame(bool checkWindow)
        {
            hostTried = true;
            placed = false;     // the offline world's places mean nothing here
            if (!hostNoted)     // stage 16 comes here with [Host] already noted, and hosts twice
            {
                notedPacks = HostEntry("Packs").Value;
                notedMode = HostEntry("Mode").Value;
                hostNoted = true;
            }
            Approve(TestPacks.Tier1, TestPacks.Tier1Grants);
            Approve(TestPacks.Strict, "world.spawn");
            Approve(TestPacks.Hold, "players.control");
            Approve(TestPacks.New, "players.control", "world.spawn", "world.weather");
            Approve(TestPacks.Grant, GrantName);
            Approve(TestPacks.Steps, "players.control", "world.spawn");
            Approve("votekick", "hosttools.kick");
            Approve(TestPacks.Vote, "hosttools.kick");
            if (loadWritten) Approve(TestPacks.LoadPack, "world.spawn");
            if (Asked("PO")) Approve("podium", "players.control", "world.spawn");
            // The test copy of Vote Kick has the shipped pack's name, so its row can't be told from the other by its label:
            // the picks are loaded, not pressed, and the copy joins them after the window has been looked at.
            Ws.Draft.Load(string.Join(",", HostedIds.Where(id => id != TestPacks.Vote)), "none");
            var open = new Outcome();
            yield return OpenHostWindow(open);
            Check("W the host window opens", open.Ok);
            if (!open.Ok) yield break;
            var keys = new[] { TestPacks.TagTest + "/minutes", TestPacks.TagTest + "/area", TestPacks.TagTest + "/gather" };
            Undo("the test copy's settings", () => { foreach (var k in keys) Ws.Config.Remove(SettingKey(k)); Ws.Config.Save(); });
            Store(TestPacks.TagTest + "/area", "80");
            yield return Frames(3);
            if (checkWindow) yield return W1Window();
            Ws.Draft.Load(string.Join(",", HostedIds), "none");
            var hosted = new Outcome();
            yield return HostFromWindow("W", SaveSlot.Value, 2 + rehosts, hosted);
            if (!hosted.Ok) yield break;
            var o = new Outcome();
            yield return Until(() => HostedIds.All(id => Pack(id)?.Info.State == PackState.Running), 30f, o);
            Check("W the ticked packs run", o.Ok, string.Join("; ", HostedIds.Select(id => id + " " + State(id))));
            yield return Until(() => P(0) != null && Look(P(0)), 60f, o);
            var second = new Outcome();
            yield return JoinLocalPlayer(second);
            yield return Until(() => P(1) != null && Look(P(1)), 60f, o);
            Check("W two local players with bodies", second.Ok && o.Ok, Net.LocalPlayers.Count + " local players");
            if (!o.Ok) yield break;
            var p1 = P(0);
            TrafficOff();
            var height = HeightAboveGround(p1);
            if (height > 0.1f && height < 2f) bodyHeight = height.Value;
            home = start = Feet(p1);
            var camera = CameraOf(p1);
            var forward = camera ? Vector3.ProjectOnPlane(camera.forward, Vector3.up) : Vector3.zero;
            ahead = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            spot = Ground(start + ahead * 6f);
            far = Park(p1, 1);
            placed = true;
            yield return Place(P(1), far);
            DevEntry().Value = true;    // ws reload; RestoreDev puts it back
            yield return Frames(3);
            Info("W body height " + F(bodyHeight) + " m, player 1 at " + F(home));
            hostedOk = true;
        }

        // ---------------------------------------------------------------- W1 to W3

        private static List<string> AllowRows(string pack)
        {
            var info = Ws.Registry.Get(pack);
            return info?.Manifest == null ? new List<string>()
                : Grants.Asked(info.Manifest, Ws.Scheduler.Modules).Select(g => "Allow " + info.Manifest.Name + ": " + g.Item2).ToList();
        }

        private const string KickRow = "Allow Vote Kick: Kick joined players (they can come back)";

        private void NotCut(string check, IEnumerable<string> labels)
        {
            var texts = UnityEngine.Object.FindObjectsOfType<TMP_Text>().Where(t => t && t.isActiveAndEnabled && t.text != null).ToList();
            var missing = new List<string>();
            var cut = new List<string>();
            foreach (var label in labels)
            {
                var drawn = texts.Where(t => t.text.Contains(label)).ToList();
                if (drawn.Count == 0) missing.Add(label);
                else if (drawn.Any(t => t.isTextTruncated)) cut.Add(label);
            }
            Check(check + ": every label is drawn whole", missing.Count == 0 && cut.Count == 0,
                "not drawn: " + string.Join(" | ", missing) + "; cut: " + string.Join(" | ", cut));
        }

        private IEnumerator W1()
        {
            yield return HostGame(true);
            if (!hostedOk) { Check("W1 the Mods page can be looked at", false, "the game isn't hosted"); yield break; }
            var wanted = AllowRows(TestPacks.Tier1).Concat(new[] { KickRow }).ToList();
            yield return WorldPageNote("Vote Kick", "w1-mods-page", (window, texts) =>
            {
                var missing = wanted.Where(label => !texts.Any(t => t.Contains(label))).ToList();
                Check("W1 the Mods page has the permission rows", missing.Count == 0, "missing: " + string.Join(" | ", missing));
                NotCut("W1 Mods page", wanted);
            });
        }

        private IEnumerator W1Window()
        {
            var rows = KitProbe.Rows(null);
            var all = string.Join(" | ", rows.Select(r => r.ToString()));
            Info("window rows: " + all);
            var three = AllowRows(TestPacks.Tier1);
            var missing = three.Where(label => !rows.Any(r => r.Kind == "checkbox" && r.Label == label)).ToList();
            Check("W1 three permission boxes with their labels", three.Count == 3 && missing.Count == 0,
                three.Count + " asked, missing: " + string.Join(" | ", missing));
            var info = Ws.Registry.Get("votekick");
            Check("W1 Vote Kick is listed", info != null && Box(rows, "votekick") != null, info == null ? "not registered" : RowLabel(info));
            int at = rows.ToList().FindIndex(r => r.Kind == "checkbox" && r.Label == KickRow);
            Check("W1 Vote Kick's permission box, with 'won't load without this' under it",
                at >= 0 && at + 1 < rows.Count && rows[at + 1].Label.Contains("won't load without this"),
                at < 0 ? "no box '" + KickRow + "'" : at + 1 < rows.Count ? rows[at + 1].Label : "nothing under it");
            var settings = info?.Manifest == null ? new List<string>() : info.Manifest.Settings.Select(s => s.Name).ToList();
            var gone = settings.Where(s => !rows.Any(r => r.Label == s)).ToList();
            Check("W1 Vote Kick's five settings", settings.Count == 5 && gone.Count == 0, settings.Count + " settings, missing: " + string.Join(" | ", gone));
            foreach (var view in new[] { ("w1-grants", three.FirstOrDefault()), ("w1-votekick", KickRow) })
            {
                Check("W1 " + view.Item1 + ": the row is scrolled to", view.Item2 != null && KitProbe.Focus(null, view.Item2), view.Item2 ?? "none");
                yield return Frames(5);
                yield return Shot(view.Item1);
            }
            // The number setting of the step 4 pack.
            Check("W1 the number setting has a slider row", rows.Any(r => r.Label == "Test laps"), all.Contains("Test laps") ? "" : "no row 'Test laps'");
            Check("W1 the slider is scrolled to", KitProbe.Focus(null, "Test laps"), "Test laps");
            yield return Frames(5);
            yield return Shot("w1-slider");
            NotCut("W1 window", three.Concat(new[] { KickRow }).Concat(settings));
        }

        private IEnumerator W2()
        {
            string text;
            using (var stream = typeof(SelfTest).Assembly.GetManifestResourceStream("hosttools-contract.txt"))
            using (var reader = new StreamReader(stream)) text = reader.ReadToEnd();
            var wanted = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var has = Ws.Scheduler.Modules.All.Where(d => d.Name.StartsWith("hosttools.", StringComparison.Ordinal))
                .SelectMany(d => d.Functions.Keys.Select(f => d.Name + "." + f).Concat(d.Events.Select(e => "event " + d.Name + "." + e))).ToList();
            var missing = wanted.Except(has).ToList();
            Info("W2 Host Tools' names beyond the contract: " + string.Join(", ", has.Except(wanted)));
            Check("W2 the real modules have every name of the contract", wanted.Count > 0 && missing.Count == 0, wanted.Count + " names, missing: " + string.Join(", ", missing));

            if (!HostToolsBack) yield break;

            var p1 = P(0);
            var replies = new List<string>();
            int from = log.Count;
            yield return Cmd(p1, "cmd b thumbs", replies);
            var o = new Outcome();
            const string mark = "b thumbs ";
            yield return Until(() => LoggedSince(from, mark), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains(mark));
            var keys = line == null ? new string[0] : line.Substring(line.IndexOf(mark, StringComparison.Ordinal) + mark.Length)
                .Split('/').Select(k => k.Trim()).ToArray();
            bool given = keys.Length == 2 && keys.All(k => k != "" && k != "nil");
            // Nobody has compared Game Pass's emotes with Steam's: an answer without the keys is written down there.
            if (!given && line != null && Edition.MayLack) Skip("W2 thumbs_up() and thumbs_down() are not nil", "not in this game version: " + line);
            else Check("W2 thumbs_up() and thumbs_down() are not nil", given, line ?? "no answer");
            if (!given) yield break;
            foreach (var key in keys)
            {
                var heard = "b emote " + Id(p1) + " " + key;
                from = log.Count;
                for (int i = 0; i < 2 && !LoggedSince(from, heard); i++)
                {
                    var body = Pc(p1) ? Pc(p1).GetPlayerCharacter() : null;
                    if (body) body.PlayEmote(key);
                    yield return Until(() => LoggedSince(from, heard), 10f, o);
                }
                Check("W2 player 1's '" + key + "' is heard with its id", LoggedSince(from, heard), "'" + heard + "'");
            }
        }

        private IEnumerator W3()
        {
            const string refusal = "You can't vote out the host's players.";
            var replies = new List<string>();
            int from = log.Count;
            yield return Cmd(P(0), "cmd votekick " + P(1).Name, replies);
            var o = new Outcome();
            yield return Until(() => LoggedSince(from, refusal), 10f, o);
            foreach (var line in log.Since(from).Where(l => l.Contains("[votekick]"))) Info("W3 came: " + line);
            Check("W3 player 1 is told the host's players can't be voted out", o.Ok, o.Ok ? "" : "not in 10 s: " + string.Join(" | ", replies));
            yield return Until(() => OnScreen(refusal), 8f, o);
            Check("W3 the refusal is on screen", o.Ok);
            yield return Shot("w3-refusal");
            yield return Until(() => OnScreen("Vote: kick"), 5f, o);
            var after = log.Count;
            yield return Cmd(P(0), "cmd votecancel", replies);
            yield return Until(() => LoggedSince(after, "No vote is running."), 10f, o);
            Check("W3 no vote runs", o.Ok && !OnScreen("Vote: kick"), string.Join(" | ", log.Since(after).Where(l => l.Contains("[votekick]"))));
        }

        // ---------------------------------------------------------------- places and the way back

        private static bool GroundBeside(Vector3 centre, float distance, int angle, out Vector3 feet)
        {
            var out_ = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad));
            feet = centre + out_ * distance;
            if (!Physics.Raycast(feet + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < 0.8f || hit.collider.GetComponentInParent<PlayerCharacter>() || hit.collider.GetComponentInParent<PlayerVehicle>()) return false;
            feet = hit.point + Vector3.up * 0.1f;
            return true;
        }

        // Somewhere well out of reach of this player, a different one for each side.
        private Vector3 Park(ModPlayer away, int side)
        {
            foreach (var distance in new[] { 9f, 7f, 5f, 12f })
                for (int i = 0; i < 12; i++)
                    if (GroundBeside(Feet(away), distance, side * 180 + i * 30, out var feet)) return feet;
            return home;
        }

        private IEnumerator TwoPcPutBack()
        {
            var p1 = P(0);
            if (p1 != null && home != Vector3.zero) yield return Place(p1, home);
            RestoreTag();
            while (Net.LocalPlayers.Count > 1)
            {
                var dropped = new Outcome();
                yield return DropLocalPlayer(dropped, LocalPcs().Last());
                Check("2P the added player leaves", dropped.Ok, Net.LocalPlayers.Count + " local players");
                if (!dropped.Ok) break;
            }
            Check("2P no mode and nobody green before leaving", Ws.Scheduler.ActiveMode == null && !Net.Players.Any(IsGreen),
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", " + string.Join("; ", Net.Players.Select(Colours)));
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("2P back on the main menu", o.Ok);
        }
    }
}
