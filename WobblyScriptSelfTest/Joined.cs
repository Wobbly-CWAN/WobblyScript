// Stage 15's hosted part (plan "110 launch tests", sections 3.3 and 5, J rows): the session is hosted by direct IP, sections
// W1 to W3 run before anyone joins, the driver's go-file lets the other PC in, and J0 to J8 look at a client without our mods.
// What the client saw is judged afterwards from its log (session110/judge.py), which reads the "TWOPC step" marks logged here.
// Only the test client is ever acted on: it is told by its connection's address, never by a name.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using BepInEx;
using HawkNetworking;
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
        private const float GoWait = 25f * 60f;     // for the driver's go-file
        private const float BackWait = 150f;        // for a client that left to be in again
        private const int Strangers = 4;            // connections let through the tripwire, so that a stranger is sent out, not the run ended

        /// <summary>The driver writes it when the other PC may join.</summary>
        private static string GoFile => Path.Combine(Paths.GameRootPath, "CWAN", "ws-twopc-go");

        // The test client's address. Kept in memory only, never logged.
        private IPAddress testAddress;
        private IPAddress clientIp;             // [SelfTest] NetClientIp: the only address taken as the test client's
        private bool clientGone;                // it left and didn't come back: later rows don't wait for it again
        private HashSet<(string Platform, string Id)> bansBefore;
        private bool readySaid, waitedForFirst, hostTried, hostedOk;
        private int bannerSeq;
        private readonly Dictionary<uint, float> turnedAway = new Dictionary<uint, float>();

        /// <summary>A section after the client's go-file.</summary>
        private sealed class JoinedRow
        {
            public string Id, Name;
            public Func<IEnumerator> Body;
            public float Limit;
        }

        // Slice B5: Votes.cs and Load.cs add V1 to V10 and L1 here, after J8.
        partial void MoreRows(List<JoinedRow> rows);
        // Slice B5: section Z. Leave body null and the hosted game is only put back.
        partial void ZBody(ref IEnumerator body);

        private List<JoinedRow> JoinedRows()
        {
            float first = NetWaitSeconds.Value;
            var rows = new List<JoinedRow>
            {
                new JoinedRow { Id = "J0", Name = "J0 Tag with a joined player, as in 1.0", Body = J0, Limit = first + 720f },
                new JoinedRow { Id = "J1", Name = "J1 a player who joins later sees the things", Body = J1, Limit = first + 300f },
                new JoinedRow { Id = "J2", Name = "J2 spawned, moved and removed", Body = () => WithClient("J2", J2, 180f), Limit = first + 400f },
                new JoinedRow { Id = "J3", Name = "J3 pushing a loose and a fixed thing", Body = () => WithClient("J3", J3, 90f), Limit = first + 300f },
                new JoinedRow { Id = "J4", Name = "J4 a mode's things go", Body = () => WithClient("J4", J4, 150f), Limit = first + 360f },
                new JoinedRow { Id = "J5", Name = "J5 areas and player events", Body = () => WithClient("J5", J5, 260f), Limit = first + 480f },
                new JoinedRow { Id = "J6", Name = "J6 respawn and shake", Body = () => WithClient("J6", J6, 120f), Limit = first + 340f },
                new JoinedRow { Id = "J7", Name = "J7 hour and weather", Body = () => WithClient("J7", J7, 120f), Limit = first + 340f },
                new JoinedRow { Id = "J8", Name = "J8 a banner for the client only", Body = () => WithClient("J8", J8, 60f), Limit = first + 280f },
            };
            MoreRows(rows);
            return rows;
        }

        // ---------------------------------------------------------------- the run

        private IEnumerator Stage15Hosted()
        {
            var rows = JoinedRows();
            var want = rows.Where(r => Asked(r.Id)).ToList();
            var w = new[] { "W1", "W2", "W3" }.Where(Asked).ToList();
            if (want.Count == 0 && w.Count == 0 && !Asked("Z")) yield break;

            var wantedIp = Config.Bind("SelfTest", "NetClientIp", "", "The other PC's address: only a connection from it is taken as the test client. Empty: the first one after TWOPC READY.").Value.Trim();
            bool badIp = wantedIp != "" && !IPAddress.TryParse(wantedIp, out clientIp);
            if (badIp) Check("W [SelfTest] NetClientIp is one address", false, "nobody is taken as the test client");
            else if (clientIp == null) Logger.LogWarning("[selftest] WARNING [SelfTest] NetClientIp is empty: the first connection after TWOPC READY is taken as the test client, whoever it is");
            bansBefore = ReadBans();
            yield return Guard("W packs on disk", Sync(HostedPacks));
            IPAddress lan;
            bool twoPc = IPAddress.TryParse(NetHostIp.Value.Trim(), out lan) && !IPAddress.IsLoopback(lan) && !lan.Equals(IPAddress.Any);
            // Without an address of this PC the socket stays on loopback: the W sections run, nobody can join.
            SafeHost.Lan = twoPc ? lan : null;
            SafeHost.Guests = twoPc ? Strangers : 0;
            var prepared = new Outcome();
            yield return Guard("W prepare hosting", PrepareHosting(prepared));
            if (prepared.Ok)
            {
                StartCoroutine(Tripwire());
                StartCoroutine(WatchStrangers());
            }

            yield return Run("W1", "W1 the host window and the Mods page", prepared.Ok ? W1() : Missing("hosting can't be made safe", false), 600f);
            if (tripped) yield break;
            if (prepared.Ok && !hostTried && !File.Exists(StopFile)) yield return Guard("W host the game", HostGame(false), 600f);
            if (tripped) yield break;
            foreach (var row in new[] { ("W2", "W2 Host Tools' names and emotes", (Func<IEnumerator>)W2), ("W3", "W3 the host's own players can't be voted out", W3) })
            {
                yield return Run(row.Item1, row.Item2, hostedOk ? row.Item3() : Missing("the game isn't hosted", false), 90f);
                if (tripped) yield break;
            }

            if (want.Count > 0)
            {
                string why = !hostedOk ? "the game isn't hosted" : !twoPc ? "[SelfTest] NetHostIp is no address of this PC"
                    : badIp ? "[SelfTest] NetClientIp isn't an address" : null;
                bool skip = false;
                if (why == null)
                {
                    Info("waiting up to " + F(GoWait) + " s for the go-file");
                    var go = new Outcome();
                    yield return Until(() => File.Exists(GoFile) || File.Exists(StopFile), GoWait, go);
                    if (tripped) yield break;
                    if (!File.Exists(GoFile) || File.Exists(StopFile))
                    {
                        why = File.Exists(StopFile) ? "the driver's stop file came before the go-file" : "the go-file never came";
                        skip = true;
                    }
                }
                if (why == null)
                {
                    var on = new Outcome();
                    yield return Guard("J Tag on before the client joins", TagOn(on), 120f);
                    var problem = SafeHost.Problem();
                    var m = HawkNetworkManager.DefaultInstance;
                    bool hosting = !tripped && problem == null && m.IsServer() && !m.IsOffline();
                    Check("J the game is still hosted for the client", hosting, problem ?? Edition.HostState());
                    if (hosting)
                    {
                        readySaid = true;
                        Info(ReadyLine + ": hosting on UDP " + SafeHost.Port + "; waiting up to " + NetWaitSeconds.Value + " s for the client");
                    }
                    else why = "the game is no longer hosted";
                }
                foreach (var row in rows)
                {
                    if (tripped) yield break;
                    yield return Run(row.Id, row.Name, why == null ? row.Body() : Missing(why, skip), why == null ? row.Limit : 30f);
                }
            }
            if (tripped) yield break;

            IEnumerator z = null;
            ZBody(ref z);
            if (z != null) yield return Run("Z", "Z put back", z, 400f);
            else if (hostTried && !OnMainMenu) yield return Guard("W put back", PutBackHosted(), 300f);
        }

        private IEnumerator Missing(string why, bool skip)
        {
            if (skip) Skip("the joined or hosted section", why);
            else Check("the section can run", false, why);
            yield break;
        }

        private IEnumerator PutBackHosted()
        {
            expectGuest = false;
            if (Ws.Scheduler.ActiveMode != null)
            {
                Ws.ModeSetting.Value = "none";
                yield return Wait(3f);
            }
            placed = false;
            yield return TwoPcPutBack();
        }

        // ---------------------------------------------------------------- hosting

        private void HostedPacks()
        {
            PackChecks();       // Tag's test copy among them
            TestPacks.WriteTier1(ScriptsRoot);
            strictMain = TestPacks.WriteStrict(ScriptsRoot);
            TestPacks.WriteBridge(ScriptsRoot);
            var why = TestPacks.WriteVote(ScriptsRoot);
            Check("W the Vote Kick test copy is written", why == null, why ?? "");
            WriteLoadPack();
            Ws.Rescan();
        }

        private string[] HostedIds =>
            new[] { TestPacks.TagTest, "votekick", TestPacks.Vote, TestPacks.Bridge, TestPacks.Tier1, TestPacks.Strict }
                .Concat(loadWritten ? new[] { TestPacks.LoadPack } : new string[0]).ToArray();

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
            notedPacks = HostEntry("Packs").Value;
            notedMode = HostEntry("Mode").Value;
            hostNoted = true;
            Approve(TestPacks.Tier1, TestPacks.Tier1Grants);
            Approve(TestPacks.Strict, "spawn");
            Approve("votekick", "hosttools.kick");
            Approve(TestPacks.Vote, "hosttools.kick");
            if (loadWritten) Approve(TestPacks.LoadPack, "spawn");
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
            yield return HostFromWindow("W", SaveSlot.Value, 2, hosted);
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
            Check("W2 thumbs_up() and thumbs_down() are not nil", given, line ?? "no answer");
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

        // ---------------------------------------------------------------- the client: who it is

        // The address of a remote player's connection, null when it can't be read.
        private static IPAddress AddressOf(ModPlayer p)
        {
            if (p == null || p.IsLocal || !HawkNetworkManager.InstanceExists) return null;
            var connection = HawkNetworkManager.DefaultInstance.GetPlayers()
                .FirstOrDefault(c => c != null && !c.Me && unchecked((uint)c.Id) == p.ConnectionId);
            if (connection == null) return null;
            // LiteConnection.Peer and NetPeer are read by name: the game's references have no LiteNetLib to compile against.
            // It is a game field, which on Game Pass would be a property; this file is Steam only.
            // NetPeer is its own end point in some versions of LiteNetLib and has one in others.
#pragma warning disable CWAN006
            var peer = connection.GetType().GetField("Peer")?.GetValue(connection);
#pragma warning restore CWAN006
            if (peer == null) return null;
            var end = peer as IPEndPoint ?? peer.GetType().GetProperty("EndPoint")?.GetValue(peer) as IPEndPoint;
            return end?.Address;
        }

        /// <summary>The one gate before anything that acts on a joined player: it is on the test client's connection.</summary>
        private bool Allowed(ModPlayer target) =>
            target != null && target.IsValid && !target.IsLocal && testAddress != null && testAddress.Equals(AddressOf(target));

        /// <summary>The client's first player, null while it isn't in.</summary>
        private ModPlayer Client() => Net.Players.Where(Allowed).OrderBy(p => p.NetworkId).FirstOrDefault();

        private static IPAddress Plain(IPAddress a) => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

        // Before TWOPC READY nobody was asked to join. After it the test client is the first to come from NetClientIp (the
        // first at all when that is empty); any connection from another address is sent out. No name or address is logged.
        private IEnumerator WatchStrangers()
        {
            while (!tripped)
            {
                foreach (var p in Net.Players.Where(p => !p.IsLocal && p.IsValid).ToList())
                {
                    var address = AddressOf(p);
                    if (readySaid && testAddress == null && address != null && (clientIp == null || Plain(clientIp).Equals(Plain(address))))
                        testAddress = address;
                    if (readySaid && (address == null || address.Equals(testAddress))) continue;
                    if (turnedAway.TryGetValue(p.ConnectionId, out var when) && Time.realtimeSinceStartup - when < 10f) continue;
                    turnedAway[p.ConnectionId] = Time.realtimeSinceStartup;
                    var result = p.Disconnect(this, null, false);
                    Info("STRANGER a connection that isn't the test client's was sent out: " + result);
                }
                yield return null;
            }
        }

        // The client in, with a body. A FAIL with the reason when it isn't; only the first wait is long for a client that
        // never came.
        private IEnumerator NeedClient(string id, Outcome o)
        {
            bool before = testAddress != null;
            float limit = clientGone ? 5f : before ? BackWait : waitedForFirst ? 5f : NetWaitSeconds.Value;
            yield return Until(() => File.Exists(StopFile) || (Client() is ModPlayer c && Look(c)), limit, o);
            waitedForFirst = true;
            var client = Client();
            o.Ok = !File.Exists(StopFile) && client != null && Look(client);
            clientGone = before && client == null;
            if (o.Ok)
            {
                var still = new Outcome();
                yield return Ready(client, still);
                if (!still.Ok) Info(id + " the client isn't still: " + still.Detail);
                yield break;
            }
            Check(id + " the client is in", false, File.Exists(StopFile) ? "its runner ended or the driver stopped the run"
                : testAddress == null ? "the client never joined" : "the client left and wasn't back in " + F(limit) + " s");
        }

        // A section that needs the client: it gets it, and the client is put back where it stood.
        private IEnumerator WithClient(string id, Func<ModPlayer, IEnumerator> body, float limit)
        {
            var o = new Outcome();
            yield return NeedClient(id, o);
            if (!o.Ok) yield break;
            var client = Client();
            var was = Feet(client);
            yield return Guard(id + " with the client", body(client), limit);
            client = Client();
            if (client == null) { Check(id + " the client stayed in", false, "its player left"); yield break; }
            var seat = SeatOf(Pc(client));
            if (seat)
            {
                seat.RequestExit(Pc(client));
                yield return Until(() => client.IsSeated != true, 10f, o);
            }
            yield return Place(client, was, o);
            Info(id + " the client is put back: " + (o.Ok ? "done" : "NOT: " + o.Detail));
        }

        // Sends a test client out and waits until it is gone.
        private IEnumerator SendOut(string id, Outcome o)
        {
            var client = Client();
            o.Ok = client == null;
            if (client == null) yield break;
            if (!Allowed(client)) { Check(id + " the player to send out is the test client", false); yield break; }
            Info(id + " the client is sent out: " + client.Disconnect(this, null, false));
            yield return Until(() => Client() == null, 30f, o);
        }

        // ---------------------------------------------------------------- the client: orders and marks

        private static void Step(string id, string what) => Mark(id + " " + what);

        /// <summary>A banner to the client's first player that its plugin obeys. With an effect the host can see, the same
        /// seq is sent once more when nothing happens, then to everyone; a new call has a new seq.</summary>
        private IEnumerator Order(string id, string word, int delay, Func<bool> effect, float limit, Outcome o)
        {
            o.Ok = false;
            var client = Client();
            if (client == null) { o.Detail = "the client isn't in"; yield break; }
            var words = "WS2 " + (++bannerSeq) + " " + word + " " + delay;
            Step(id, "order seq=" + bannerSeq + " word=" + word + " delay=" + delay);
            var a = new List<string>();
            foreach (var to in new[] { Id(client), Id(client), "all" })
            {
                if (to == "all") Info(id + " order went to everyone");
                yield return Ask("tell " + to + " " + words, "tell", a);
                if (effect == null)
                {
                    o.Ok = a[0] != null && a[0].EndsWith(" true", StringComparison.Ordinal);
                    o.Detail = "tell " + (a[0] ?? "(nothing)");
                    if (o.Ok) { yield return Wait(delay + 2f); yield break; }
                    continue;
                }
                var seen = new Outcome();
                yield return Until(effect, delay + limit, seen);
                if (seen.Ok) { o.Ok = true; yield break; }
                o.Detail = "no effect of '" + word + "' in " + F(delay + limit) + " s";
            }
        }

        // ---------------------------------------------------------------- things

        private IEnumerator SpawnThing(string key, string kind, Vector3 at, bool fix, List<ModWorldObject> into)
        {
            var before = new HashSet<ModWorldObject>(Ws.Host.Objects.Arrivals());
            yield return Put(key, kind, at, fix, "J a " + kind + " is spawned");
            var made = Ws.Host.Objects.Arrivals().LastOrDefault(x => !before.Contains(x));
            if (made != null && made.IsValid) into.Add(made);
        }

        private static string Point(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);

        private static string Things(IEnumerable<ModWorldObject> list) =>
            string.Join(";", list.Where(t => t.IsValid).Select(t => t.GameObject.name + "@" + Point(t.GameObject.transform.position)));

        private IEnumerator Gone(string check)
        {
            var o = new Outcome();
            yield return Until(() => Ws.Host.Objects.Count == 0, 20f, o);
            Check(check, o.Ok, Ws.Host.Objects.Count + " objects");
        }

        // ---------------------------------------------------------------- J0, J1

        private IEnumerator J0()
        {
            var joined = new Outcome();
            yield return Guard("J0 the client joins", GuestJoins(false, joined), NetWaitSeconds.Value + 120f);
            waitedForFirst = true;
            if (tripped) yield break;
            if (!joined.Ok) { Check("J0 the client is in", false, "the client never joined"); yield break; }
            if (!Allowed(guest)) { Check("J0 the client's connection can be told apart", false, "its address can't be read"); yield break; }
            yield return PartA();
            expectGuest = false;
            if (!tripped && Client() != null && Ws.Scheduler.ActiveMode != null) Info("J0 left the client in");
        }

        // The things are there before the client is back: it sees them when it joins.
        private IEnumerator J1()
        {
            var o = new Outcome();
            // Without J0 the client has to have come once, so that the join below is one of a player who joins later.
            if (testAddress == null) { yield return NeedClient("J1", o); if (!o.Ok) yield break; }
            yield return SendOut("J1", o);
            Check("J1 the client is out before the things are spawned", o.Ok);
            if (!o.Ok) yield break;
            var centre = home + ahead * 5f;
            var things = new List<ModWorldObject>();
            yield return SpawnThing("j1flag", "flag", Ground(centre), true, things);
            yield return SpawnThing("j1ball", "beach_ball", Ground(centre + Right * 2f), true, things);
            yield return SpawnThing("j1cart", "golf_cart", Ground(centre - Right * 4f), true, things);
            Check("J1 the three things are there before the client is", things.Count == 3 && Client() == null,
                things.Count + " things, client " + (Client() == null ? "out" : "already back in"));
            if (things.Count != 3) yield break;
            yield return NeedClient("J1", o);
            if (!o.Ok) yield break;
            var client = Client();
            var was = Feet(client);
            yield return Place(client, Ground(centre + ahead * 5f), o);
            Check("J1 the client is put 5 m from them", o.Ok, F(Feet(client)));
            var still = new Outcome();
            yield return Ready(client, still);
            Step("J1", "placed things=" + Things(things));
            yield return Order("J1", "picture", 0, null, 10f, o);
            Check("J1 the client is told to take a picture", o.Ok, o.Detail);
            yield return Wait(8f);
            Check("J1 the client stayed, the things too", Client() != null && things.All(t => t.IsValid), Things(things));
            if (Client() != null) yield return Place(Client(), was);
        }

        // ---------------------------------------------------------------- J2 to J8

        private IEnumerator J2(ModPlayer c)
        {
            var at = Feet(c) + ahead * 5f;
            Vector3[] places = { Ground(at), Ground(at + Right * 2f), Ground(at - Right * 4f) };
            string[] kinds = { "flag", "beach_ball", "golf_cart" };
            var things = new List<ModWorldObject>();
            // Once without watching: the game's names for the three, which the "absent" mark needs.
            for (int i = 0; i < 3; i++) yield return SpawnThing("j2a" + i, kinds[i], places[i], true, things);
            if (things.Count != 3) { Check("J2 the three things spawn", false, things.Count.ToString()); yield break; }
            var first = Things(things);
            yield return T("clear");
            yield return Gone("J2 nothing there at the start");
            yield return Wait(3f);
            Step("J2", "absent things=" + first);
            yield return Wait(5f);
            things.Clear();
            for (int i = 0; i < 3; i++) yield return SpawnThing("j2b" + i, kinds[i], places[i], true, things);
            if (things.Count != 3) { Check("J2 the three things spawn again", false, things.Count.ToString()); yield break; }
            Step("J2", "there things=" + Things(things));
            yield return Wait(8f);
            var moved = new[] { things[0], things[2] };
            var old = Things(moved);
            var from = moved.Select(t => t.GameObject.transform.position).ToArray();
            var a = new List<string>();
            yield return Ask("move j2b0 " + N(Ground(places[0] + ahead * 10f) + Vector3.up * 0.2f), "move", a);
            yield return Ask("move j2b2 " + N(Ground(places[2] + ahead * 6f) + Vector3.up * 0.5f), "move", a);
            yield return Wait(3f);
            Check("J2 the flag moved 10 m and the cart 6 m on the host", moved.All(t => t.IsValid)
                && Flat(moved[0].GameObject.transform.position, from[0]) > 8f && Flat(moved[1].GameObject.transform.position, from[1]) > 4f,
                "answer " + (a[0] ?? "(nothing)") + ", " + Things(moved));
            Step("J2", "moved things=" + Things(moved) + " old=" + old);
            yield return Wait(8f);
            var last = Things(things);
            yield return T("clear");
            yield return Gone("J2 all removed");
            Step("J2", "gone things=" + last);
            yield return Wait(12f);
        }

        // 4 m/s for 2 s towards a point, on every body part that physics moves here.
        private IEnumerator Push(ModPlayer c, Func<Vector3> towards)
        {
            float began = Time.realtimeSinceStartup;
            int moved = 0;
            while (Time.realtimeSinceStartup - began < 2f)
            {
                var body = c.IsValid && Pc(c) ? Pc(c).GetPlayerCharacter() : null;
                if (!body) break;
                var way = Vector3.ProjectOnPlane(towards() - Body(c), Vector3.up).normalized;
                foreach (var part in body.GetComponentsInChildren<Rigidbody>())
                {
                    if (part.isKinematic) continue;
                    part.velocity = new Vector3(way.x * 4f, part.velocity.y, way.z * 4f);
                    moved++;
                }
                yield return new WaitForFixedUpdate();
            }
            Info("J3 pushed " + moved + " part-frames, the client now at " + F(Body(c)));
        }

        private IEnumerator J3(ModPlayer c)
        {
            var at = Ground(Feet(c));
            var things = new List<ModWorldObject>();
            yield return SpawnThing("j3ball", "beach_ball", Ground(at + ahead * 1.5f), false, things);
            yield return SpawnThing("j3flag", "flag", Ground(at - ahead * 1.5f), true, things);
            if (things.Count != 2) { Check("J3 the ball and the flag spawn", false, things.Count.ToString()); yield break; }
            yield return Wait(4f);
            var ball = things[0];
            var flag = things[1];
            var ballWas = ball.GameObject.transform.position;
            var flagWas = flag.GameObject.transform.position;
            Step("J3", "pushed things=" + Things(things));
            yield return Wait(1f);
            yield return Push(c, () => ball.IsValid ? ball.GameObject.transform.position : ballWas);
            yield return Push(c, () => flagWas);
            yield return Wait(4f);
            if (!ball.IsValid || !flag.IsValid) { Check("J3 the things are still there", false); yield break; }
            float ballMoved = Vector3.Distance(ball.GameObject.transform.position, ballWas);
            float flagMoved = Vector3.Distance(flag.GameObject.transform.position, flagWas);
            Step("J3", "after things=" + Things(things));
            if (ballMoved <= 0.3f) Skip("J3 the fixed flag stays", "the control didn't move: ball " + F(ballMoved) + " m");
            else
            {
                Check("J3 the loose ball moves (control)", true);
                Check("J3 the fixed flag stays", flagMoved < 0.1f, "ball " + F(ballMoved) + " m, flag " + F(flagMoved) + " m");
            }
            yield return Wait(8f);
            yield return T("clear");
        }

        private IEnumerator J4(ModPlayer c)
        {
            yield return T("base " + N(Ground(Feet(c) + ahead * 5f)));
            foreach (var way in new[] { "mode off", "ws reload" })
            {
                var before = new HashSet<ModWorldObject>(Ws.Host.Objects.Arrivals());
                Ws.ModeSetting.Value = TestPacks.Tier1Mode;
                var o = new Outcome();
                yield return Until(() => Ws.Host.Objects.Arrivals().Count(x => !before.Contains(x) && x.IsValid) >= 2, 30f, o);
                var things = Ws.Host.Objects.Arrivals().Where(x => !before.Contains(x) && x.IsValid).ToList();
                Check("J4 " + way + ": the mode's ball and cart are there", o.Ok, things.Count + " things");
                if (!o.Ok) yield break;
                yield return Wait(3f);
                var names = Things(things);
                Step("J4", "there things=" + names);
                yield return Wait(8f);
                if (way == "mode off") Ws.ModeSetting.Value = "none";
                else
                {
                    yield return Reload("J4", TestPacks.Tier1);
                    Ws.ModeSetting.Value = "none";
                }
                yield return Gone("J4 " + way + ": none of ours left");
                Step("J4", "gone things=" + names);
                yield return Wait(12f);
            }
        }

        private IEnumerator J5(ModPlayer c)
        {
            string id = Id(c);
            var hosts = Net.LocalPlayers.Select(Id).ToList();
            int all = log.Count;
            var at = Feet(c);
            var circle = Ground(at + ahead * 15f);
            var box = Ground(at + ahead * 30f);
            Func<string, Func<string, IEnumerator>> marks = name => where => AreaReached(c, name, where);
            yield return OneArea(c, "c", "circle c " + F(circle.x) + " " + F(circle.z) + " 5", circle, Ground(circle + Right * 9f), "J5", marks("c"));
            yield return T("unarea");
            yield return OneArea(c, "b", "box b " + N(box + Vector3.up * 2f) + " 6 4 6 45", box, Ground(box + Right * 9f), "J5", marks("b"));
            yield return T("unarea");

            var o = new Outcome();
            yield return Place(c, at);
            yield return Ready(c, o);
            var body = Pc(c) ? Pc(c).GetPlayerCharacter() : null;
            if (!o.Ok || !body) Check("J5 the client can die", false, o.Detail);
            else
            {
                int from = log.Count;
                body.Kill(2f);
                yield return Until(() => Events(from, "died " + id) > 0 && Events(from, "respawned " + id) > 0, 30f, o);
                yield return Wait(3f);
                Check("J5 a death: one player_died, then one player_respawned, the client's",
                    Events(from, "died " + id) == 1 && Events(from, "respawned " + id) == 1,
                    Events(from, "died " + id) + " died, " + Events(from, "respawned " + id) + " respawned");
            }

            yield return Ready(c, o);
            var carts = new List<ModWorldObject>();
            yield return SpawnThing("j5cart", "golf_cart", Ground(Feet(c) + ahead * 5f), false, carts);
            var cart = carts.FirstOrDefault();
            var act = cart == null ? null : cart.GameObject.GetComponentInChildren<ActionEnterExitInteract>(true);
            Check("J5 a golf cart with seats", act, cart == null ? "no cart" : "");
            if (act)
            {
                yield return Place(c, cart.GameObject.transform.position + cart.GameObject.transform.right * 3f);
                int from = log.Count;
                act.RequestEnter(Pc(c));
                yield return Until(() => c.IsSeated == true && Events(from, "seated " + id) > 0, 20f, o);
                yield return Wait(3f);
                Check("J5 getting in: one player_seated, the client's", Events(from, "seated " + id) == 1,
                    Events(from, "seated " + id) + " seated, is_seated " + c.IsSeated);
                var seat = SeatOf(Pc(c));
                if (seat) seat.RequestExit(Pc(c));
                yield return Until(() => c.IsSeated == false && Events(from, "unseated " + id) > 0, 20f, o);
                yield return Wait(3f);
                Check("J5 getting out: one player_unseated, the client's", Events(from, "unseated " + id) == 1,
                    Events(from, "unseated " + id) + " unseated, is_seated " + c.IsSeated);
            }
            var named = log.Since(all).Where(l => l.Contains("] t1 ") && hosts.Any(h => l.TrimEnd().EndsWith(" " + h, StringComparison.Ordinal))
                && new[] { "entered", "left", "died", "respawned", "seated", "unseated" }.Any(e => l.Contains("] t1 " + e + " "))).ToList();
            Check("J5 no event names a player of the host", named.Count == 0, string.Join(" | ", named));
            yield return T("clear");
        }

        private IEnumerator AreaReached(ModPlayer c, string name, string where)
        {
            Step("J5", where + " pos=" + Point(Body(c)));
            if (where == "inside")
            {
                var a = new List<string>();
                yield return Ask("who " + name, "who " + name, a);
                Check("J5 area " + name + ": area:players() holds the client and no one else", a[0] == Id(c), a[0] ?? "(nothing)");
            }
            yield return Wait(3f);
        }

        private IEnumerator J6(ModPlayer c)
        {
            string id = Id(c);
            var was = Feet(c);
            var place = Ground(was + ahead * 12f);
            Step("J6", "before");
            yield return Wait(3f);
            int from = log.Count;
            var a = new List<string>();
            yield return Ask("respawnat " + N(place) + " " + id, "respawn", a);
            Check("J6 the respawn is accepted", a[0] == "true", a[0] ?? "(nothing)");
            var o = new Outcome();
            yield return Until(() => Said(from, "respawndone") != null, 30f, o);
            yield return Wait(3f);
            Check("J6 done says ok", Said(from, "respawndone") == "true nil", Said(from, "respawndone") ?? "(none)");
            Check("J6 the client is within 3 m of the asked place", Flat(Feet(c), place) < 3f && Flat(Feet(c), was) > 5f,
                F(Flat(Feet(c), place)) + " m from it, " + F(Flat(Feet(c), was)) + " m from where it was");
            Step("J6", "respawned");
            yield return Ready(c, o);
            if (!o.Ok) Info("J6 the client isn't still: " + o.Detail);
            Step("J6", "still");
            yield return Wait(5f);
            Step("J6", "shake");
            yield return Ask("shake 2 0.5 " + id, "shake", a);
            // What the client's camera did is the judge's: a shake that doesn't show there is no FAIL.
            Check("J6 the shake is accepted", a[0] == "true nil", a[0] ?? "(nothing)");
            yield return Wait(5f);
        }

        private IEnumerator J7(ModPlayer c)
        {
            var a = new List<string>();
            double gap = Limit("WorldGapSeconds");
            float pause = double.IsNaN(gap) ? 1.5f : (float)gap + 0.5f;
            yield return Ask("weathers", "weathers", a);
            var ids = (a[0] ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var wet = ids.FirstOrDefault(i => i.IndexOf("storm", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? ids.FirstOrDefault(i => i.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0);
            Check("J7 there is a rain or storm weather", wet != null, a[0] ?? "(nothing)");
            if (wet == null) yield break;
            Info("J7 before: hour " + Ws.Host.Hour() + ", weather " + Ws.Host.Weather() + "; the client's own is in its WORLD lines");
            foreach (var sky in new[] { ("set", 23, wet), ("restore", 12, ids[0]) })
            {
                yield return Wait(pause);
                yield return Ask("set_hour " + sky.Item2, "set_hour", a);
                var hour = a[0];
                yield return Wait(pause);
                yield return Ask("set_weather " + sky.Item3, "set_weather", a);
                var o = new Outcome();
                int index = Array.IndexOf(ids, sky.Item3);
                yield return Until(() => Near(Ws.Host.Hour(), sky.Item2) && Ws.Host.Weather() == index, 15f, o);
                Check("J7 " + sky.Item1 + ": the host reads hour " + sky.Item2 + " and weather " + sky.Item3, o.Ok,
                    "set_hour " + hour + ", set_weather " + a[0] + ", hour " + Ws.Host.Hour() + ", weather " + Ws.Host.Weather());
                if (!o.Ok) yield break;
                Step("J7", sky.Item1 + " hour=" + sky.Item2 + " weather=" + sky.Item3);
                yield return Wait(sky.Item1 == "set" ? 20f : 30f);
            }
        }

        private IEnumerator J8(ModPlayer c)
        {
            const string control = "The host's own control banner", secret = "Only you can read this";
            var a = new List<string>();
            var o = new Outcome();
            yield return Ask("tell " + Id(P(0)) + " " + control, "tell", a);
            yield return Until(() => OnScreen(control), 12f, o);
            Check("J8 the host's screen shows a banner of its own player (control)", o.Ok, "tell " + (a[0] ?? "(nothing)"));
            if (!o.Ok) yield break;
            yield return Wait(5f);
            yield return Ask("tell " + Id(c) + " " + secret, "tell", a);
            Check("J8 the banner to the client is taken", a[0] == Id(c) + " true", a[0] ?? "(nothing)");
            Step("J8", "told");
            yield return Until(() => OnScreen(secret), 10f, o);
            Check("J8 it doesn't show on the host for 10 s", !o.Ok);
            yield return Shot("j8-host");
        }
    }
}
#endif
