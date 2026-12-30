// The two-PC run: this PC hosts a custom game over direct IP and another joins it. Stage 12 is launch A, stage 13 launch B
// (the joined player's cmd). Launch A's other PC has no toolkit and no WobblyScript, so every check of A is made here and its
// screen is only photographed (WobblyScriptShots). Launch B's other PC runs this same test and answers over one channel.
// Green and default are read from the body colour alone; clothes matter to the "o" checks only. Steam only.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using BepInEx;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private const string Wire = "cwan.wobblyscript.selftest/2pc";
        private const string CmdLog = "[" + TestPacks.TwoPcCmd + "] ";

        private ModChannel wire;
        // What came over the channel, oldest first.
        private readonly Queue<(ModPeer From, string Text)> inbox = new Queue<(ModPeer, string)>();
        // While true, the other PC's player leaving ends the run.
        private bool expectGuest;
        private ModPlayer guest;
        private int orderSeq;
        // The free spots round the host's player 1 before the mode started: what the pack gathers to.
        private List<Vector3> startSpots = new List<Vector3>();
        // The client's clock minus this PC's, in ms.
        private double clockOffset;

        /// <summary>launch-twopc.sh writes this file when the other PC's runner has ended.</summary>
        private static string StopFile => Path.Combine(Paths.GameRootPath, "CWAN", "ws-twopc-stop");

        private static double Utc => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;

        private static void Mark(string step) =>
            Info("TWOPC step " + step + " utc=" + DateTime.UtcNow.ToString("HHmmss.fff", CultureInfo.InvariantCulture));

        // A state held long enough for the other PC to photograph it (a picture every 1.5 s).
        private IEnumerator Hold(string what, float seconds)
        {
            Mark(what + " hold " + F(seconds) + " s");
            yield return Wait(seconds);
        }

        private void OpenWire()
        {
            wire = Net.Channel(this, Wire);
            wire.Received += (from, bytes) => inbox.Enqueue((from, Encoding.UTF8.GetString(bytes)));
        }

        // ================================================================== host: the run

        private IEnumerator TwoPcHost()
        {
            bool b = stage == 13;
            yield return Wait(3f);
            yield return CloseEarlyAccessNotice();
            var signIn = new Outcome();
            yield return WaitForSignIn(signIn);
            if (!signIn.Ok) { Finish(); yield break; }
            yield return WaitForSaveList(300f);
            if (File.Exists(StopFile)) File.Delete(StopFile);
            log = new LogCapture(true);
            yield return Guard("M6 packs on disk", Sync(PackChecks));
            if (b) TestPacks.WriteTwoPc(ScriptsRoot);
            Ws.Rescan();
            if (b) OpenWire();

            IPAddress lan = null;
            bool address = IPAddress.TryParse(NetHostIp.Value.Trim(), out lan) && !IPAddress.IsLoopback(lan) && !lan.Equals(IPAddress.Any);
            // The address itself stays out of the log.
            Check("2P0 [SelfTest] NetHostIp is one address of this PC", address);
            if (!address) { Finish(); yield break; }
            SafeHost.Lan = lan;
            SafeHost.Guests = 1;
            var ready = new Outcome();
            yield return Guard("H0 prepare", PrepareHosting(ready));
            if (!ready.Ok) { Finish(); yield break; }
            StartCoroutine(Tripwire());

            var hosted = new Outcome();
            yield return Guard("2P1 host a custom game", TwoPcHosting(b, hosted), 600f);
            if (tripped) yield break;
            var set = new Outcome();
            if (hosted.Ok) yield return Guard("2P2 Tag on before the other PC joins", BeforeJoin(b, set), 240f);
            if (tripped) yield break;
            if (!set.Ok) { yield return TwoPcEnd(); yield break; }

            Info(ReadyLine + ": hosting on UDP " + SafeHost.Port + "; waiting up to " + NetWaitSeconds.Value + " s for the client");
            var joined = new Outcome();
            yield return Guard("2P3 the other PC joins", GuestJoins(b, joined), NetWaitSeconds.Value + 120f);
            if (tripped) yield break;
            if (joined.Ok)
            {
                StartCoroutine(WatchGuest());
                if (b) yield return PartB();
                else yield return PartA();
            }
            if (tripped) yield break;
            yield return TwoPcEnd();
        }

        private IEnumerator TwoPcEnd()
        {
            expectGuest = false;
            if (Ws.Scheduler.ActiveMode != null) yield return Guard("2P mode off", StopTag(), 60f);
            yield return Guard("2P put back", TwoPcPutBack(), 240f);
            if (tripped) yield break;
            Finish();
        }

        // The other PC gone or its runner over: nothing here can go on without it.
        private IEnumerator WatchGuest()
        {
            while (!tripped)
            {
                if (expectGuest && (RemotePlayer == null || File.Exists(StopFile)))
                {
                    tripped = true;
                    Check("2P the other PC stays until it is let go", false,
                        RemotePlayer == null ? "its player left" : "its runner ended (launch-twopc.sh's stop file)");
                    SafeHost.Leave();
                    Finish();
                    yield break;
                }
                yield return null;
            }
        }

        private IEnumerator TwoPcHosting(bool b, Outcome hosted)
        {
            notedPacks = HostEntry("Packs").Value;
            notedMode = HostEntry("Mode").Value;
            hostNoted = true;
            Ws.Draft.Load("", "none");
            var open = new Outcome();
            yield return OpenHostWindow(open);
            Check("2P1 the host window opens", open.Ok);
            if (!open.Ok) yield break;
            var wanted = new List<string> { TestPacks.TagTest };
            if (b) wanted.Add(TestPacks.TwoPcCmd);
            foreach (var info in Ws.Registry.Packs.ToList())
            {
                var row = Box(KitProbe.Rows(null), info.Id);
                if (row != null && row.Checked == true != wanted.Contains(info.Id)) KitProbe.Press(null, RowLabel(info));
            }
            yield return Frames(3);
            Check("2P1 only the test packs are ticked", wanted.All(Ticked) && !Ticked(TestPacks.TagPack), string.Join(",", Ws.Draft.Picks.Packs));
            // The test copy's settings are bound now; their entries go when the run ends.
            var keys = new[] { TestPacks.TagTest + "/minutes", TestPacks.TagTest + "/area", TestPacks.TagTest + "/gather" };
            Undo("the test copy's settings", () => { foreach (var k in keys) Ws.Config.Remove(SettingKey(k)); Ws.Config.Save(); });
            // A play area moves a joiner to a start spot; launch A looks at that.
            Store(TestPacks.TagTest + "/area", b ? "off" : "80");
            yield return HostFromWindow("2P1", SaveSlot.Value, 2, hosted);
            if (!hosted.Ok) yield break;
            var o = new Outcome();
            yield return Until(() => Ws.Registry.Get(TestPacks.TagTest)?.State == PackState.Running, 30f, o);
            Check("2P1 Tag's test copy runs", o.Ok, State(TestPacks.TagTest));
            hosted.Ok = o.Ok;
        }

        private IEnumerator BeforeJoin(bool b, Outcome set)
        {
            var body = new Outcome();
            yield return Until(() => P(0) != null && Look(P(0)), 60f, body);
            var second = new Outcome();
            yield return JoinLocalPlayer(second);
            var o = new Outcome();
            yield return Until(() => P(1) != null && Look(P(1)), 60f, o);
            Check("2P2 two local players with bodies", body.Ok && second.Ok && o.Ok, Net.LocalPlayers.Count + " local players");
            if (!o.Ok) yield break;
            var height = HeightAboveGround(P(0));
            if (height > 0.1f && height < 2f) bodyHeight = height.Value;
            home = far = Feet(P(0));
            Info("2P2 body height " + F(bodyHeight) + " m, player 1 at " + F(home) + ", clothes " + Clothes(Look(P(0))));
            yield return TagOn(set);
        }

        private IEnumerator TagOn(Outcome set)
        {
            startSpots = Spots();
            Info("2P2 free spots: " + startSpots.Count);
            savedOne = Saved(P(0));
            savedTwo = Saved(P(1));
            outfitMark = log.Count;
            var o = new Outcome();
            yield return TagStarts("2P2", o);
            set.Ok = o.Ok;
        }

        private static List<ModPlayer> Green2() => Net.Players.Where(IsGreen).ToList();

        private static string Who(ModPlayer p) => p == null ? "nobody" : p.IsLocal ? "host's player " + (p.LocalIndex + 1) : "the other PC's player";

        // StartTag of Stage 9 only looks at this PC's players.
        private IEnumerator TagStarts(string at, Outcome o)
        {
            Store(TestPacks.TagTest + "/minutes", TestPacks.TwoPcRound);
            tagMark = log.Count;
            yield return Switch(TestPacks.TagTestKey, () => Ws.ModeSetting.Value = TestPacks.TagTestKey);
            yield return Until(() => Green2().Count > 0, 60f, o);
            Check(at + " the round starts and one player is green", o.Ok && Green2().Count == 1,
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", green: " + string.Join(",", Green2().Select(Who)) + " after " + F(o.Seconds) + " s");
        }

        private IEnumerator GuestJoins(bool b, Outcome joined)
        {
            var o = new Outcome();
            float t0 = Time.realtimeSinceStartup;
            int wait = NetWaitSeconds.Value;
            Func<ModPlayer> joiner = () => stage == 15 ? Client() : RemotePlayer;
            yield return Until(() => File.Exists(StopFile) || joiner() != null, wait, o);
            guest = joiner();
            if (!o.Ok || guest == null || File.Exists(StopFile))
            {
                Check("2P3 the other PC's player joins", false, F(o.Seconds) + " s" + (File.Exists(StopFile) ? ", its runner ended" : ""));
                yield break;
            }
            Mark("joined");
            // Where the pack sends a joiner, watched from the moment the player exists: it may move before its body is drawn.
            float appeared = Time.realtimeSinceStartup, body = -1f, movedAt = -1f;
            var last = Body(guest);
            var first = last;
            while (Time.realtimeSinceStartup - appeared < 180f && (body < 0f || Time.realtimeSinceStartup - appeared < body + 15f) && !tripped)
            {
                yield return null;
                if (!guest.IsValid) break;
                var now = Body(guest);
                if (float.IsNaN(first.x)) first = now;
                if ((now - last).magnitude > 1.5f) movedAt = Time.realtimeSinceStartup - appeared;
                last = now;
                if (body < 0f && Look(guest)) body = Time.realtimeSinceStartup - appeared;
            }
            joined.Ok = body >= 0f && guest.IsValid;
            Check("2P3 the other PC's player joins and has a body", joined.Ok, F(o.Seconds) + " s after the ready line, body " + F(body) + " s later");
            if (!joined.Ok) yield break;
            expectGuest = true;
            Info("2P3 the joiner appeared at " + F(first) + ", " + (movedAt < 0f ? "no jump seen" : "last jump " + F(movedAt) + " s after appearing")
                + ", now at " + F(Body(guest)) + ", " + F(Flat(Body(guest), home)) + " m from player 1; in water " + guest.InWater);
            if (!b) Check("2P3 the joiner is at a start spot (play area on)", NearestSpot(Feet(guest)) <= 2f,
                F(NearestSpot(Feet(guest))) + " m from the nearest free spot" + (movedAt < 0f ? "" : ", moved " + F(movedAt) + " s after appearing"));
            if (b)
            {
                yield return Until(() => inbox.Any(m => m.Text == "hello"), 120f, o);
                Check("2P3 the other PC's test says hello", o.Ok, F(o.Seconds) + " s");
                joined.Ok = o.Ok;
                Info("2P3 " + F(Time.realtimeSinceStartup - t0) + " s from the ready line");
            }
        }

        private static List<Vector3> Spots() => Ws.Scheduler.Host.Spots(P(0).NetworkId, 16).Select(s => new Vector3(s.X, s.Y, s.Z)).ToList();

        private float NearestSpot(Vector3 feet) => startSpots.Count == 0 ? float.NaN : startSpots.Min(s => Flat(s, feet));

        // ================================================================== host: moving people

        // Ground beside a point, this far and at this angle, with nothing between.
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

        // Both host players out of everyone's reach.
        private IEnumerator ParkHosts()
        {
            yield return Place(P(0), Park(guest, 0));
            yield return Place(P(1), Park(guest, 1));
        }

        // The waits after a role change end with "tag-ready"; where nothing changed there's no new line, and 12 s covers any wait.
        private IEnumerator Ready()
        {
            var o = new Outcome();
            yield return Until(() => LoggedSince(tagMark, "tag-ready"), 12f, o);
            Info("waited " + F(o.Seconds) + " s for the waits to end (" + (o.Ok ? "tag-ready" : "no new line") + ")");
        }

        // mover is put beside target; newIt turns green and oldIt goes back.
        // A body nobody steers lies down after a teleport, and its centre then rests up to 0.5 m from where it was put, the same
        // way every time (two-PC run A, 2026-12-29: 0.47 m, so 0.8 m asked became 1.379 m). The second try aims back by that.
        private IEnumerator Tagging(string at, ModPlayer mover, ModPlayer target, ModPlayer newIt, ModPlayer oldIt, float beside, Outcome o)
        {
            yield return Ready();
            float reach = beside <= 1.2f ? 1.2f : 3.0f;   // rules.touches: on foot, against a seated runner
            // Sides with level ground: beside a car, some sides are the car itself. Tag wants less than 1.8 m of height between them.
            var sides = new List<Vector3>();
            foreach (int angle in new[] { 0, 90, 180, 270, 30, 60, 120, 150, 210, 240, 300, 330 })
                if (GroundBeside(Feet(target), beside, angle, out var spot) && Mathf.Abs(spot.y - Feet(target).y) < 1.2f) sides.Add(spot - Feet(target));
            if (sides.Count == 0) sides.Add(Vector3.right * beside);
            float start = Time.realtimeSinceStartup, closest = float.MaxValue, inReach = 0f, firstReach = -1f, swapped = -1f;
            string status = null;
            int tries = 0;
            int open = 0;   // teleports asked and not answered yet
            var back = Vector3.zero;   // how far the mover's centre rests from the point it is put at
            Mark(at + " teleport");
            for (int i = 0; i < sides.Count && swapped < 0f && Time.realtimeSinceStartup - start < 30f; i++)
                for (int pass = 0; pass < 2 && swapped < 0f && Time.realtimeSinceStartup - start < 30f; pass++)
                {
                    var aim = Feet(target) + sides[i] - back;
                    string answer = null;
                    tries++;
                    open++;
                    mover.Teleport(this, aim, null, r => { answer = r.Status.ToString(); open--; });
                    float asked = Time.realtimeSinceStartup;
                    bool measured = false, again = false;
                    while (Time.realtimeSinceStartup - asked < 3f)
                    {
                        Vector3 a = Body(mover), b = Body(target);
                        float flat = Flat(a, b);
                        if (!float.IsNaN(flat))
                        {
                            closest = Mathf.Min(closest, flat);
                            if (flat <= reach && Mathf.Abs(a.y - b.y) <= 1.8f)
                            {
                                inReach += Time.unscaledDeltaTime;
                                if (firstReach < 0f) firstReach = Time.realtimeSinceStartup;
                            }
                        }
                        if (IsGreen(newIt) && IsDefault(oldIt)) { swapped = Time.realtimeSinceStartup; break; }
                        if (!measured && answer != null && Time.realtimeSinceStartup - asked >= 0.5f)
                        {
                            measured = true;
                            var off = a - aim;
                            off.y = 0f;
                            Info(at + " try " + tries + ": " + answer + ", centre " + F(off.magnitude) + " m from where it was put, "
                                + F(flat) + " m from the other player");
                            if (pass == 0 && answer == "Done" && flat > reach - 0.2f && off.magnitude <= 0.8f) { back = off; again = true; }
                        }
                        if (again) break;
                        yield return null;
                    }
                    status = answer ?? status;
                }
            o.Ok = swapped >= 0f;
            o.Seconds = (o.Ok ? swapped : Time.realtimeSinceStartup) - start;
            tagMark = log.Count;
            Mark(at + " swap");
            Check(at + " the mover came within Tag's reach", closest <= reach,
                "closest " + F(closest) + " m, reach " + F(reach) + " m, " + tries + " teleports, last " + (status ?? "no answer"));
            Check(at + " " + Who(newIt) + " turns green, " + Who(oldIt) + " goes back", o.Ok,
                (o.Ok && firstReach >= 0f ? F(swapped - firstReach) + " s after coming into reach" : F(inReach) + " s within reach")
                + ", " + F(o.Seconds) + " s after the first teleport, " + F(Flat(Body(mover), Body(target))) + " m apart; new "
                + Colours(newIt) + "; old " + Colours(oldIt));
            // The swap usually comes before the teleport's answer, and the mover takes no other move until it has answered.
            float left = Time.realtimeSinceStartup;
            while (open > 0 && Time.realtimeSinceStartup - left < 5f) yield return null;
        }

        private IEnumerator TwoPcShot(string name)
        {
            var target = Body(guest);
            yield return CameraShot(name, target + new Vector3(3.5f, 2.5f, -3.5f), target);
        }

        // ================================================================== launch A

        // In stage 15 nothing ends the run when the client leaves: launch A stops there with a FAIL.
        private bool PartAStops()
        {
            if (tripped) return true;
            if (stage != 15 || (guest != null && guest.IsValid)) return false;
            Check("J0 the client stays through launch A's checks", false, "its player left");
            return true;
        }

        private IEnumerator PartA()
        {
            string clothes = null;
            yield return Guard("A1 a late joiner sees the colour", LateJoiner(c => clothes = c), 240f);
            if (PartAStops()) yield break;
            yield return Guard("A3o the host dresses the client", DressGuest(), 60f);
            if (PartAStops()) yield break;
            yield return Guard("A3 the client is tagged", ClientTagged(), 180f);
            if (PartAStops()) yield break;
            yield return Guard("A4a the client dies while it", ClientDies(), 180f);
            if (PartAStops()) yield break;
            yield return Guard("A5 mode off", ModeOffA(clothes), 120f);
            if (PartAStops()) yield break;
            // The play area ends here: the nearest car can be outside it, and Tag sends back who stays out for 8 s.
            Store(TestPacks.TagTest + "/area", "off");
            yield return Guard("A2 the client is gathered", Gathered(), 180f);
            if (PartAStops()) yield break;
            yield return Guard("A4b a seated client is tagged", ClientSeated(), 300f);
            if (PartAStops()) yield break;
            yield return Guard("A6 the client leaves as it", LeavesAsIt(), 240f);
            if (PartAStops()) yield break;
            Check("Ao saved outfits of the host's players are unchanged", Saved(P(0)) == savedOne && Saved(P(1)) == savedTwo,
                "player 1 " + savedOne + " -> " + Saved(P(0)) + "; player 2 " + savedTwo + " -> " + Saved(P(1)));
            Check("Ao no outfit call failed", OutfitLog());
        }

        // An unsaved costume on the client's body, like one a mission puts on: the host player 2's saved outfit.
        private IEnumerator DressGuest()
        {
            var data = Pc(P(1)).GetPlayerPersistentData();
            var sig = Saved(P(1));
            if (data == null || sig == BareSig)
            {
                Info("A3o the host's player 2 has no saved outfit to dress the client in: " + sig);
                yield break;
            }
            Look(guest).SetClothesData(data.CurrentClothes);
            var o = new Outcome();
            yield return Until(() => Clothes(Look(guest)) == sig, 15f, o);
            Check("A3o the host can dress the client's body", o.Ok, sig + " -> " + Clothes(Look(guest)));
            yield return Hold("A3o the client dressed by the host", 6f);
            yield return TwoPcShot("a3o-client-dressed");
        }

        private IEnumerator LateJoiner(Action<string> clothes)
        {
            var it = Green2().FirstOrDefault();
            Check("A1 the host still has its green player, not the joiner", it != null && it.IsLocal && IsDefault(guest),
                Who(it) + "; joiner " + Colours(guest));
            if (it == null || !it.IsLocal) yield break;
            // The other host player would be tagged by the green one on its way round.
            yield return Place(Net.LocalPlayers.First(p => p.NetworkId != it.NetworkId), Park(guest, 1));
            // The other PC may still be on its loading screen.
            yield return Hold("A1 settle", 15f);
            Check("A1o the green host player has no outfit", Bare(it), Clothes(Look(it)));
            Info("A1 the client's clothes " + Clothes(Look(guest)));
            clothes(Clothes(Look(guest)));
            // Its camera's direction isn't known here: the green player stands on four sides, 3 m away (out of reach).
            int seen = 0;
            for (int angle = 0; angle < 360; angle += 90)
            {
                if (!GroundBeside(Feet(guest), 3f, angle, out var feet)) { Info("A1 no ground at angle " + angle); continue; }
                var o = new Outcome();
                yield return Place(it, feet, o);
                if (!o.Ok) continue;
                seen++;
                yield return Hold("A1 green beside the client, angle " + angle, 6f);
                if (seen == 1) yield return TwoPcShot("a1-green-beside-client");
            }
            Check("A1 the green player stood beside the client", seen > 0 && IsGreen(it) && IsDefault(guest),
                seen + " of 4 sides; " + Colours(it) + "; client " + Colours(guest));
        }

        private IEnumerator ClientTagged()
        {
            var it = Green2().FirstOrDefault(p => p.IsLocal);
            Check("A3 a host player is it", it != null, Who(Green2().FirstOrDefault()));
            if (it == null) yield break;
            var o = new Outcome();
            yield return Tagging("A3", it, guest, guest, it, 0.8f, o);
            if (!o.Ok) yield break;
            yield return Until(() => Near(Shown(guest), Green), 10f, o);
            Check("A3 the client's mesh is green on the host", o.Ok, Colours(guest));
            yield return Timed(() => Bare(guest), 10f, o);
            Check("A3o the client, now it, has no outfit on the host within 2 s", o.Ok && o.Seconds <= 2f + 2f * slowFrame,
                Within(o.Seconds, 2f) + "; " + Clothes(Look(guest)));
            yield return Until(() => Clothes(Look(it)) == Saved(it), 10f, o);
            Check("A3o the host player that was it wears its saved outfit again", o.Ok, Saved(it) + " -> " + Clothes(Look(it)));
            Info("A3 banner on the host: " + (OnScreen(" is it!")?.text ?? "none showing"));
            yield return ParkHosts();
            yield return Hold("A3 the client's own body green", 8f);
            yield return TwoPcShot("a3-client-green");
        }

        private IEnumerator ClientDies()
        {
            Check("A4a the client is it before dying", IsGreen(guest), Colours(guest));
            var body = Pc(guest).GetPlayerCharacter();
            if (!IsGreen(guest) || !body) yield break;
            Mark("A4a kill");
            body.Kill(2f);
            float died = Time.realtimeSinceStartup;
            var o = new Outcome();
            yield return Until(() =>
            {
                var now = Pc(guest) ? Pc(guest).GetPlayerCharacter() : null;
                return now && now != body && guest.IsDead == false && Look(guest);
            }, 60f, o);
            Check("A4a the client respawns, inside the 15 s after which it would lose the role", o.Ok && Time.realtimeSinceStartup - died < 15f,
                F(Time.realtimeSinceStartup - died) + " s");
            if (!o.Ok) yield break;
            yield return Timed(() => IsGreen(guest), 15f, o);
            Check("A4a green again after respawning", o.Ok, Within(o.Seconds, 1f) + "; " + Colours(guest));
            tagMark = log.Count;
            // The game respawns it elsewhere and Tag brings it back (play area on). Parking the hosts beside it before that
            // would take them out of the area.
            yield return Until(() => NearestSpot(Feet(guest)) <= 2.5f, 20f, o);
            Check("A4a Tag brings it back to a start spot (play area on)", o.Ok, F(o.Seconds) + " s; " + F(NearestSpot(Feet(guest))) + " m from the nearest spot");
            if (!o.Ok) yield return Place(guest, home);
            yield return ParkHosts();
            yield return Hold("A4a respawned and green again", 8f);
        }

        private IEnumerator ClientSeated()
        {
            // First a host player takes the role back, so the client is a runner again.
            var runner = P(0);
            var o = new Outcome();
            if (IsGreen(guest))
            {
                yield return Tagging("A4b back", runner, guest, runner, guest, 0.8f, o);
                if (!o.Ok) yield break;
            }
            var it = Green2().FirstOrDefault(p => p.IsLocal);
            if (it == null) { Check("A4b a host player is it", false, Who(Green2().FirstOrDefault())); yield break; }
            yield return ParkHosts();
            var manager = UnitySingleton<VehicleManager>.Instance;
            var car = (manager ? Edition.Seq(manager.GetVehicles()) : Enumerable.Empty<PlayerVehicle>())
                .Where(v => v && v.GetComponent<PlayerVehicleRoadMovement>())
                .Select(v => (Vehicle: v, Act: v.GetActionEnterExitInteract()))
                .Where(x => x.Act && x.Act.GetSeatCount() >= 1 && x.Act.GetControllersInVehicleCount() == 0)
                .OrderBy(x => Vector3.Distance(x.Vehicle.transform.position, home)).FirstOrDefault();
            if (!car.Act) { Skip("A4b a seated client is tagged", "no empty road vehicle in this world"); yield break; }
            Info("A4b car " + car.Vehicle.name + ", " + F(Vector3.Distance(car.Vehicle.transform.position, home)) + " m from the start");
            yield return Place(guest, car.Vehicle.transform.position + car.Vehicle.transform.right * 3f);
            var pc = Pc(guest);
            Undo("the client's seat", () => { var seat = guest.IsValid ? SeatOf(Pc(guest)) : null; if (seat) seat.RequestExit(Pc(guest)); });
            car.Act.RequestEnter(pc);
            yield return Until(() => guest.IsSeated == true, 20f, o);
            // The game swaps a parked car for a copy at the first seat: wait that out.
            yield return Wait(7f);
            if (!o.Ok || guest.IsSeated != true)
            {
                Skip("A4b a seated client is tagged", "the host couldn't seat it: seated " + guest.IsSeated + " after " + F(o.Seconds) + " s");
                yield break;
            }
            yield return Tagging("A4b seated", it, guest, guest, it, 2.5f, o);
            Check("A4b still seated when tagged", guest.IsSeated == true, "seated " + guest.IsSeated);
            yield return ParkHosts();
            yield return Hold("A4b seated and green", 8f);
            yield return TwoPcShot("a4-client-seated-green");
            var act = SeatOf(Pc(guest));
            if (act) act.RequestExit(Pc(guest));
            yield return Until(() => guest.IsSeated == false, 20f, o);
            Check("A4b the client gets out, still green", o.Ok && IsGreen(guest), "seated " + guest.IsSeated + "; " + Colours(guest));
        }

        private IEnumerator ModeOffA(string clothes)
        {
            Check("A5 a round is on with someone green", Ws.Scheduler.ActiveMode != null && Green2().Count > 0, Who(Green2().FirstOrDefault()));
            yield return ParkHosts();
            Mark("A5 mode off");
            yield return StopTag();
            Check("A5 everyone is told their default colour at once", Net.Players.All(IsDefault), string.Join("; ", Net.Players.Select(Colours)));
            var o = new Outcome();
            yield return Until(() => Net.Players.All(p => Near(Shown(p), DefaultColour(Look(p)))), 10f, o);
            Check("A5 every mesh shows its default colour", o.Ok, string.Join("; ", Net.Players.Select(Colours)));
            yield return Until(() => Clothes(Look(guest)) == clothes, 15f, o);
            Check("A5 the client wears what it came with", clothes != null && o.Ok, "came with " + clothes + "; now " + Clothes(Look(guest)));
            yield return Until(() => Net.LocalPlayers.All(p => Clothes(Look(p)) == Saved(p)), 10f, o);
            Check("A5o every host player wears its saved outfit", o.Ok,
                string.Join("; ", Net.LocalPlayers.Select(p => Saved(p) + " -> " + Clothes(Look(p)))));
            yield return Hold("A5 colours back", 10f);
        }

        // The mode starts again with the client in: it's gathered with everyone, the host's player 1 standing where it began.
        private IEnumerator Gathered()
        {
            yield return Place(P(0), home);
            yield return Place(guest, Park(P(0), 0));
            var o = new Outcome();
            yield return Settle(P(0), guest, o);
            startSpots = Spots();
            var before = Body(guest);
            Check("A2 there are free spots and the client stands away from them", startSpots.Count > 0 && NearestSpot(Feet(guest)) > 2.5f,
                startSpots.Count + " spots, client " + F(NearestSpot(Feet(guest))) + " m from the nearest");
            if (startSpots.Count == 0) yield break;
            Mark("A2 mode on");
            tagMark = log.Count;
            float start = Time.realtimeSinceStartup;
            Store(TestPacks.TagTest + "/minutes", TestPacks.TwoPcRound);
            Ws.ModeSetting.Value = TestPacks.TagTestKey;
            yield return Until(() => (Body(guest) - before).magnitude > 1f && NearestSpot(Feet(guest)) <= 2f, 30f, o);
            float took = Time.realtimeSinceStartup - start;
            Check("A2 the client arrives at a start spot", o.Ok, F(took) + " s after the mode was switched on, at " + F(Body(guest)) + ", "
                + F(NearestSpot(Feet(guest))) + " m from a spot, " + F(Flat(Body(guest), home)) + " m from player 1");
            yield return Until(() => Green2().Count == 1, 40f, o);
            Check("A2 the round starts after gathering", o.Ok, "green: " + string.Join(",", Green2().Select(Who)) + " after " + F(o.Seconds) + " s");
            yield return Hold("A2 gathered", 8f);
        }

        private IEnumerator LeavesAsIt()
        {
            var o = new Outcome();
            if (!IsGreen(guest))
            {
                var it = Green2().FirstOrDefault(p => p.IsLocal);
                if (it == null) { Check("A6 a host player is it", false); yield break; }
                yield return Tagging("A6", it, guest, guest, it, 0.8f, o);
                if (!o.Ok) yield break;
            }
            yield return ParkHosts();
            yield return Hold("A6 the client is it", 8f);
            expectGuest = false;
            if (stage == 15)
            {
                if (!Allowed(guest)) { Check("A6 the player to send out is the test client", false); yield break; }
                Step("J0", "sentout");
            }
            Mark("A6 the client is sent out");
            var result = guest.Disconnect(this, null, false);
            yield return Until(() => RemotePlayer == null, 30f, o);
            Check("A6 the client is gone", o.Ok, result + ", " + F(o.Seconds) + " s");
            yield return Timed(() => Net.LocalPlayers.Count(IsGreen) == 1, 15f, o);
            Check("A6 one of the host's players takes over as it", o.Ok,
                F(o.Seconds) + " s; " + string.Join("; ", Net.LocalPlayers.Select(p => Who(p) + " " + Colours(p))));
            yield return TwoPcShotHost("a6-takeover");
        }

        private IEnumerator TwoPcShotHost(string name)
        {
            var it = Green2().FirstOrDefault();
            if (it != null) yield return CameraShot(name, Body(it) + new Vector3(3.5f, 2.5f, -3.5f), Body(it));
        }

        // ================================================================== launch B, host

        private sealed class Answer2
        {
            public bool Ok;
            public readonly StringBuilder Data = new StringBuilder();
            public string Text => Data.ToString();
        }

        // Messages: host to client "do|seq|verb|arg"; client to host "data|seq|number|text", any number, then "done|seq|ok or
        // fail|how many". The game's transport delivers all of them but in any order, so the parts are put in order here.
        private IEnumerator Order(string verb, string arg, Answer2 a, float timeout = 60f)
        {
            int seq = ++orderSeq;
            var peer = RemotePlayer?.Peer;
            if (peer == null) { Check("the other PC takes '" + verb + "'", false, "no toolkit peer"); yield break; }
            wire.SendTo(peer, Encoding.UTF8.GetBytes("do|" + seq + "|" + verb + "|" + arg));
            float start = Time.realtimeSinceStartup;
            var data = new SortedDictionary<int, string>();
            int expected = -1;
            while (Time.realtimeSinceStartup - start < timeout && !tripped)
            {
                while (inbox.Count > 0)
                {
                    var parts = inbox.Dequeue().Text.Split(new[] { '|' }, 4);
                    if (parts.Length < 4 || parts[1] != seq.ToString()) continue;
                    if (parts[0] == "data") data[int.Parse(parts[2])] = parts[3];
                    else
                    {
                        a.Ok = parts[2] == "ok";
                        expected = int.Parse(parts[3]);
                    }
                }
                if (expected >= 0 && data.Count >= expected)
                {
                    foreach (var text in data.Values) a.Data.Append(text);
                    if (!a.Ok) Check("the other PC does '" + verb + "'", false, a.Text);
                    yield break;
                }
                yield return null;
            }
            a.Ok = false;
            Check("the other PC answers '" + verb + "'", false, data.Count + " of " + (expected < 0 ? "?" : expected.ToString()) + " parts in " + F(timeout) + " s");
        }

        private IEnumerator PartB()
        {
            yield return Guard("B0 clocks", Clocks(), 60f);
            if (tripped) yield break;
            yield return Guard("B1 the buffered colour", Buffered(), 120f);
            if (tripped) yield break;
            yield return Guard("B4 a guest's own packs, ws and mode", GuestLimits(), 180f);
            if (tripped) yield break;
            yield return Guard("B2 cmd from the other PC", RemoteCmd(), 240f);
            if (tripped) yield break;
            yield return Guard("B3 failing commands shut the player out", ShutOutCmd(), 180f);
            if (tripped) yield break;
            yield return Guard("B5 lag during a tag", Lag(), 240f);
            if (tripped) yield break;
            yield return Guard("B6 mode off and leave", OffAndLeave(), 180f);
        }

        private IEnumerator Clocks()
        {
            double best = double.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                var a = new Answer2();
                double t0 = Utc;
                yield return Order("clock", "", a, 10f);
                double t1 = Utc;
                if (!a.Ok || t1 - t0 >= best) continue;
                best = t1 - t0;
                clockOffset = double.Parse(a.Text, CultureInfo.InvariantCulture) - (t0 + t1) / 2;
            }
            Check("B0 the two clocks are compared", best < 2000, "round trip " + F(best) + " ms, the other clock " + F(clockOffset) + " ms ahead");
        }

        // "id:green", "id:default" or "id:other" for every player the other PC sees.
        private static string Seen() => string.Join(",", Net.Players.OrderBy(p => p.NetworkId)
            .Select(p => p.NetworkId + ":" + (IsGreen(p) ? "green" : IsDefault(p) ? "default" : "other")));

        private IEnumerator Buffered()
        {
            var here = Seen();
            var a = new Answer2();
            yield return Order("colours", here, a, 40f);
            Check("B1 the joiner sees the same colours as the host (set before it joined)", a.Ok && a.Text == here, "host " + here + "; client " + a.Text);
            a = new Answer2();
            yield return Order("shot", "b1-as-joined", a);
            yield return Hold("B1 as joined", 3f);
        }

        private IEnumerator Typed2(string line, Answer2 a)
        {
            yield return Order("type", line, a, 30f);
            Info("the client typed '" + line + "': " + a.Text);
        }

        private IEnumerator GuestLimits()
        {
            var a = new Answer2();
            yield return Order("state", "", a);
            Info("B4 the client's state: " + a.Text);
            Check("B4 the guest's own packs don't run", a.Ok && a.Text.Contains("flow=Vanilla started=False") && a.Text.Contains("running=none;"), a.Text);
            var mode = Ws.Scheduler.ActiveMode?.Key;
            a = new Answer2();
            yield return Typed2("ws list", a);
            Check("B4 ws is refused to the guest", a.Ok && a.Text.Length > 0 && !a.Text.Contains("active mode:") && !a.Text.Contains(TestPacks.Hello), a.Text);
            a = new Answer2();
            yield return Typed2("mode none", a);
            yield return Wait(1f);
            Check("B4 mode is refused to the guest", a.Ok && !a.Text.Contains("game mode: ") && Ws.Scheduler.ActiveMode?.Key == mode,
                a.Text + "; host mode " + (Ws.Scheduler.ActiveMode?.Key ?? "none"));
        }

        private string LastLine(int from, string part) => log.Since(from).LastOrDefault(l => l.Contains(part)) ?? "no line";

        private IEnumerator RemoteCmd()
        {
            var a = new Answer2();
            yield return Typed2("cmd", a);
            Check("B2 cmd lists the commands for a guest, not the host's", a.Ok && a.Text.Contains("who") && !a.Text.Contains("hostonly"), a.Text);
            int from = log.Count;
            a = new Answer2();
            yield return Typed2("cmd who one", a);
            yield return Wait(1f);
            var line = LastLine(from, CmdLog + "who ");
            Check("B2 the reply comes back to the client", a.Ok && a.Text.Contains("sent to " + TestPacks.TwoPcCmd), a.Text);
            Check("B2 the command sees the client's player, not the host's", line.Contains("who id=" + guest.NetworkId + " host=false local=false words=one"),
                "client " + guest.NetworkId + "; " + line);
            from = log.Count;
            a = new Answer2();
            yield return Typed2("cmd hostonly", a);
            yield return Wait(1f);
            Check("B2 a host-only command is refused", a.Text.Contains("only the host can use hostonly") && !LoggedSince(from, CmdLog + "hostonly ran"),
                a.Text + "; " + LastLine(from, CmdLog));

            a = new Answer2();
            yield return Order("join", "", a, 120f);
            var ids = a.Text.Split(',');
            Check("B2 the client has a second player", a.Ok && ids.Length == 2, a.Text);
            if (!a.Ok || ids.Length != 2) yield break;
            yield return Wait(3f);
            from = log.Count;
            a = new Answer2();
            yield return Typed2("cmd who two p2", a);
            yield return Wait(1f);
            line = LastLine(from, CmdLog + "who ");
            Check("B2 a line ending in p2 acts for the client's player 2, not the host's",
                line.Contains("who id=" + ids[1] + " host=false local=false words=two"),
                "client's second " + ids[1] + ", host's second " + P(1).NetworkId + "; " + line);
            a = new Answer2();
            yield return Order("drop", "", a, 120f);
            Check("B2 the client's second player leaves", a.Ok, a.Text);
        }

        private IEnumerator ShutOutCmd()
        {
            var a = new Answer2();
            for (int i = 0; i < 3; i++)
            {
                a = new Answer2();
                yield return Typed2("cmd boom", a);
                yield return Wait(1f);
            }
            float shut = Time.realtimeSinceStartup;
            int from = log.Count;
            a = new Answer2();
            yield return Typed2("cmd who shut", a);
            yield return Wait(1f);
            Check("B3 after three failures the player is refused", a.Text.Contains("refuses your commands for a while") && !LoggedSince(from, CmdLog + "who "), a.Text);
            Check("B3 the pack keeps running", Ws.Registry.Get(TestPacks.TwoPcCmd).State == PackState.Running, State(TestPacks.TwoPcCmd));
            var replies = new List<string>();
            yield return Cmd(P(0), "cmd who host", replies);
            Check("B3 the host's own command still runs", LoggedSince(from, CmdLog + "who id=" + P(0).NetworkId), Joined(replies));
            while (Time.realtimeSinceStartup - shut < Limits.RemoteShutOutSeconds + 2f && !tripped) yield return null;
            from = log.Count;
            a = new Answer2();
            yield return Typed2("cmd who again", a);
            yield return Wait(1f);
            Check("B3 the player is let back in after a minute", LoggedSince(from, CmdLog + "who id=" + guest.NetworkId), a.Text);
        }

        // ---------------------------------------------------------------- lag

        // One sample: ms since 1970 on that PC's clock, the client's body, "it" body, and whether the client's body is green.
        private static string Sample(ModPlayer client, ModPlayer it)
        {
            Vector3 c = Body(client), i = Body(it);
            return Utc.ToString("F0", CultureInfo.InvariantCulture) + " " + F(c.x) + " " + F(c.z) + " " + F(i.x) + " " + F(i.z) + " " + (IsGreen(client) ? 1 : 0);
        }

        private static List<double[]> Samples(string text) => text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split(' ').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray())
            .Where(s => s.Length == 6).ToList();

        private IEnumerator Lag()
        {
            var it = Green2().FirstOrDefault(p => p.IsLocal);
            if (it == null)
            {
                var back = new Outcome();
                yield return Tagging("B5 back", P(0), guest, P(0), guest, 0.8f, back);
                if (!back.Ok) yield break;
                it = P(0);
            }
            yield return Place(it, home);
            var parked = Park(it, 0);
            yield return Place(guest, parked);
            yield return Place(Net.LocalPlayers.First(p => p.NetworkId != it.NetworkId), Park(it, 1));
            var o = new Outcome();
            yield return Settle(it, guest, o);
            yield return Ready();
            var a = new Answer2();
            yield return Order("watch", it.NetworkId + " 12", a, 10f);
            if (!a.Ok) yield break;
            var mine = new List<string>();
            float start = Time.realtimeSinceStartup, next = 0f;
            var rest = Body(guest) - parked;
            rest.y = 0f;
            if (float.IsNaN(rest.x) || rest.magnitude > 0.8f) rest = Vector3.zero;
            Info("B5 the client's centre rests " + F(rest.magnitude) + " m from where it is put");
            var target = Feet(it) + Vector3.right * 0.8f;
            bool asked = false;
            double askedAt = 0;
            while (Time.realtimeSinceStartup - start < 13f && !tripped)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    mine.Add(Sample(guest, it));
                    next = Time.realtimeSinceStartup + 0.02f;
                }
                if (!asked && Time.realtimeSinceStartup - start > 2f)
                {
                    asked = true;
                    askedAt = Utc;
                    Mark("B5 remote teleport");
                    guest.Teleport(this, target - rest, null, r => Info("B5 teleport: " + r.Status));
                }
                yield return null;
            }
            tagMark = log.Count;
            a = new Answer2();
            yield return Order("report", "", a, 60f);
            var here = Samples(string.Join(";", mine.ToArray()));
            var there = Samples(a.Text);
            Func<double[], bool> arrived = s => Flat(new Vector3((float)s[1], 0f, (float)s[2]), target) < 1.5f;
            var h = here.FirstOrDefault(s => s[0] > askedAt && arrived(s));
            var c = there.FirstOrDefault(s => s[0] - clockOffset > askedAt && arrived(s));
            var hg = here.FirstOrDefault(s => s[0] > askedAt && s[5] > 0);
            var cg = there.FirstOrDefault(s => s[0] - clockOffset > askedAt && s[5] > 0);
            Check("B5 both PCs saw the teleport and the colour", h != null && c != null && hg != null && cg != null,
                here.Count + " samples here, " + there.Count + " there; moved " + (h != null) + "/" + (c != null) + ", green " + (hg != null) + "/" + (cg != null));
            if (h == null || c == null || hg == null || cg == null) yield break;
            double moveLag = c[0] - clockOffset - h[0], colourLag = cg[0] - clockOffset - hg[0];
            Num("twopc_move_lag_ms", moveLag);
            Num("twopc_colour_lag_ms", colourLag);
            Func<double[], double> apart = s => Flat(new Vector3((float)s[1], 0f, (float)s[2]), new Vector3((float)s[3], 0f, (float)s[4]));
            Info("B5 asked for the teleport; seen here after " + F(h[0] - askedAt) + " ms, there after " + F(c[0] - clockOffset - askedAt)
                + " ms; green here after " + F(hg[0] - askedAt) + " ms, there after " + F(cg[0] - clockOffset - askedAt) + " ms; apart when green: here "
                + F(apart(hg)) + " m, there " + F(apart(cg)) + " m");
            // The numbers are the result. The bound only catches a broken connection: a slow frame or a busy Wi-Fi can pass 1 s.
            if (moveLag >= 1000 || colourLag >= 1000) Info("NOTE B5 more than 1 s behind");
            Check("B5 the other PC is less than 3 s behind", moveLag < 3000 && colourLag < 3000, "movement " + F(moveLag) + " ms, colour " + F(colourLag) + " ms");
            a = new Answer2();
            yield return Order("shot", "b5-after-tag", a);
        }

        private IEnumerator OffAndLeave()
        {
            yield return StopTag();
            yield return Wait(2f);
            var a = new Answer2();
            yield return Order("colours", Seen(), a, 40f);
            Check("B6 the client sees everyone's default colour after mode off", a.Ok && a.Text.Length > 0 && a.Text == Seen() && !a.Text.Contains("green") && !a.Text.Contains("other"),
                "host " + Seen() + "; client " + a.Text);
            expectGuest = false;
            a = new Answer2();
            yield return Order("leave", "", a, 30f);
            var o = new Outcome();
            yield return Until(() => RemotePlayer == null, 90f, o);
            Check("B6 the client leaves", o.Ok, F(o.Seconds) + " s");
        }

        // ================================================================== host: put back

        private IEnumerator TwoPcPutBack()
        {
            var p1 = P(0);
            if (p1 != null && home != Vector3.zero) yield return Place(p1, home);
            RestoreTag();
            while (Net.LocalPlayers.Count > 1)
            {
                var dropped = new Outcome();
                yield return DropLocalPlayer(dropped);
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

        // ================================================================== the other PC (launch B)

        private void Send(string text) => wire.SendToHost(Encoding.UTF8.GetBytes(text));

        private IEnumerator TwoPcClient()
        {
            yield return Wait(3f);
            yield return CloseEarlyAccessNotice();
            var signIn = new Outcome();
            yield return WaitForSignIn(signIn);
            if (!signIn.Ok) { Finish(); yield break; }
            yield return WaitForSaveList(300f);
            log = new LogCapture(true);
            // A pack of this PC's own, switched on: it must not run while it is a guest.
            createdScripts = !Directory.Exists(ScriptsRoot);
            wrotePacks = true;
            TestPacks.Write(ScriptsRoot);
            Ws.Rescan();
            var sw = Ws.PackSettings[TestPacks.Hello];
            bool was = sw.Value;
            sw.Value = true;
            Undo("the client's pack switch", () => sw.Value = was);
            OpenWire();
            // The connect command refuses while the menu is still loading (two-PC run B, 2026-12-29: typed a moment after the
            // menu came up), and gives up by itself with a prompt after 20 s without an answer. Tried again for 2 minutes in all.
            string line = "connect " + NetHostIp.Value + ":" + NetPort.Value + " " + SaveSlot.Value;
            var o = new Outcome();
            float joinFrom = Time.realtimeSinceStartup;
            int tries = 0;
            string last = "not tried";
            while (!o.Ok && tries < 8 && Time.realtimeSinceStartup - joinFrom < 120f)
            {
                var menu = new Outcome();
                yield return Until(() => OnMainMenu && KitProbe.DirectIp("settled").Length == 0 && KitProbe.DirectIp("busy").Length == 0, 30f, menu);
                if (!menu.Ok) Info("the menu isn't settled after 30 s: '" + KitProbe.DirectIp("settled") + "' '" + KitProbe.DirectIp("busy") + "'; trying anyway");
                tries++;
                bool refused = false;
                Info("joining with the connect command, try " + tries);
                KitProbe.RunLine(line, (t, e) => { Info("connect: " + (e ? "refused: " : "") + t); if (e) { refused = true; last = t; } });
                yield return Frames(2);
                if (refused) { yield return Wait(2f); continue; }
                yield return UntilInWorld(Mathf.Max(30f, 120f - (Time.realtimeSinceStartup - joinFrom)), o);
                if (o.Ok) break;
                last = o.Detail ?? "no reason";
                Info("connect try " + tries + " ended: " + last);
                if (ClickMenuPrompt(0)) yield return Wait(1f);
            }
            Check("client: joins the host and the island and a local character load", o.Ok && Net.IsOnlineClient,
                F(Time.realtimeSinceStartup - joinFrom) + " s, " + tries + " tries" + (o.Ok ? "" : ", last: " + last));
            if (!o.Ok || !Net.IsOnlineClient) { Finish(); yield break; }
            yield return SkipDialogs();
            yield return Guard("client: the host's orders", Orders(), 1200f);
            if (Net.IsOnlineClient)
            {
                LeaveToMainMenu();
                yield return Until(() => OnMainMenu, 120f, o);
                Check("client: back on the main menu", o.Ok, F(o.Seconds) + " s");
            }
            RestoreTag();
            Finish();
        }

        private IEnumerator Orders()
        {
            float lastOrder = Time.realtimeSinceStartup, hello = -10f;
            bool ordered = false;
            var samples = new List<string>();
            while (true)
            {
                if (!Net.IsOnlineClient) { Check("client: still connected to the host", false); yield break; }
                if (Time.realtimeSinceStartup - lastOrder > 300f) { Check("client: the host keeps sending orders", false, "nothing for 300 s"); yield break; }
                if (!ordered && Time.realtimeSinceStartup - hello > 3f)
                {
                    hello = Time.realtimeSinceStartup;
                    Send("hello");
                }
                if (inbox.Count == 0) { yield return null; continue; }
                var parts = inbox.Dequeue().Text.Split(new[] { '|' }, 4);
                if (parts.Length < 4 || parts[0] != "do") continue;
                ordered = true;
                lastOrder = Time.realtimeSinceStartup;
                string seq = parts[1], verb = parts[2], arg = parts[3], data = "";
                bool ok = true;
                int sent = 0;
                Info("order " + verb + " " + arg);
                if (verb == "clock") data = Utc.ToString("F0", CultureInfo.InvariantCulture);
                else if (verb == "state") data = ClientState();
                else if (verb == "colours")
                {
                    var o = new Outcome();
                    yield return Until(() => Seen() == arg, 30f, o);
                    data = Seen();
                    Info("colours here " + data + ", the host's " + arg + ": " + string.Join("; ", Net.Players.Select(Colours)));
                }
                else if (verb == "shot") yield return Shot(arg);
                else if (verb == "type")
                {
                    var said = new List<string>();
                    var o = new Outcome();
                    if (arg.StartsWith("cmd")) yield return Until(() => KitProbe.HostCatalog().Contains("cmd"), 15f, o);
                    KitProbe.RunLine(arg, (t, e) => said.Add(t));
                    yield return Wait(0.5f);
                    yield return Until(() => KitProbe.CommandPending() == 0, 10f, o);
                    yield return Wait(0.5f);
                    data = string.Join(" / ", said.Select(s => s.Replace("\n", " / ")).ToArray());
                }
                else if (verb == "join")
                {
                    var joined = new Outcome();
                    yield return JoinLocalPlayer(joined);
                    var o = new Outcome();
                    yield return Until(() => P(1) != null && Look(P(1)), 60f, o);
                    ok = joined.Ok && o.Ok;
                    data = string.Join(",", Net.LocalPlayers.Select(p => p.NetworkId.ToString()).ToArray());
                }
                else if (verb == "drop")
                {
                    var dropped = new Outcome();
                    yield return DropLocalPlayer(dropped);
                    ok = dropped.Ok;
                }
                else if (verb == "watch")
                {
                    var words = arg.Split(' ');
                    var it = Net.PlayerById(uint.Parse(words[0]));
                    ok = it != null && P(0) != null;
                    samples.Clear();
                    if (ok) StartCoroutine(Watch(P(0), it, float.Parse(words[1], CultureInfo.InvariantCulture), samples));
                }
                else if (verb == "report")
                {
                    var all = string.Join(";", samples.ToArray()) + ";";
                    for (int i = 0; i < all.Length; i += 600)
                    {
                        Send("data|" + seq + "|" + sent++ + "|" + all.Substring(i, Math.Min(600, all.Length - i)));
                        yield return Wait(0.05f);
                    }
                }
                else if (verb != "leave") ok = false;
                for (int i = 0; i < data.Length; i += 600) Send("data|" + seq + "|" + sent++ + "|" + data.Substring(i, Math.Min(600, data.Length - i)));
                Send("done|" + seq + "|" + (ok ? "ok" : "fail") + "|" + sent);
                if (verb == "leave")
                {
                    yield return Wait(1f);      // let the answer out before the connection goes
                    yield break;
                }
            }
        }

        private IEnumerator Watch(ModPlayer me, ModPlayer it, float seconds, List<string> samples)
        {
            float start = Time.realtimeSinceStartup, next = 0f;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    samples.Add(Sample(me, it));
                    next = Time.realtimeSinceStartup + 0.02f;
                }
                yield return null;
            }
        }

        private string ClientState()
        {
            var running = Ws.Registry.Packs.Where(p => p.State == PackState.Running).Select(p => p.Id).ToArray();
            return "flow=" + Ws.Flow.Kind + " started=" + Ws.Flow.Started + " running=" + (running.Length == 0 ? "none" : string.Join(",", running))
                + "; mode=" + (Ws.Scheduler.ActiveMode?.Key ?? "none") + " switched-on=" + Ws.PackSettings[TestPacks.Hello].Value;
        }
    }

    internal static partial class TestPacks
    {
        public const string TwoPcCmd = "ws-test-twopc";

        private const string TwoPcMain = @"commands.register{ name = ""who"", who = ""everyone"", run = function(player, args)
  log.info(""who id="" .. player.id .. "" host="" .. tostring(player.is_host) .. "" local="" .. tostring(player.is_local) .. "" words="" .. table.concat(args, "" ""))
end }
commands.register{ name = ""hostonly"", run = function() log.info(""hostonly ran"") end }
commands.register{ name = ""boom"", who = ""everyone"", run = function() error(""two-pc boom"") end }
";

        public static void WriteTwoPc(string root) => Pack(root, TwoPcCmd, Manifest(TwoPcCmd, "Two PC commands"), ("server/main.lua", TwoPcMain));
    }
}
#endif
