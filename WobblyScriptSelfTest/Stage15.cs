// Stage 15: the launch session's host run (plan "110 launch tests", section 3): stage 14's sections in an offline world,
// then the hosted part. Here too: the sections stage 14 didn't have (T1-0c, T1-6, T1-7, T1-10 to T1-13).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    // The packs TestPacks.cs writes for T1-11 and T1-13. Without its half a section finds no pack and FAILs.
    internal static partial class TestPacks
    {
        public const string Strict = "ws-test-strict", Example = "ws-test-example";

        static partial void StrictPack(string root, ref string main);
        static partial void ExamplePack(string root, string heading, ref Vector3 at);

        /// <summary>Writes ws-test-strict; its server/main.lua, or null when it isn't written.</summary>
        public static string WriteStrict(string root)
        {
            string main = null;
            StrictPack(root, ref main);
            return main;
        }

        /// <summary>Writes ws-test-example with one example of the manual ("" for one that does nothing).</summary>
        /// <param name="at">In: a free spot near player 1. Out: where the written example acts.</param>
        public static void WriteExample(string root, string heading, ref Vector3 at) => ExamplePack(root, heading, ref at);
    }

    public partial class SelfTest
    {
        private string strictMain;

        private IEnumerator Stage15()
        {
            yield return Wait(3f);
            yield return CloseEarlyAccessNotice();
            var signIn = new Outcome();
            yield return WaitForSignIn(signIn);
            if (!signIn.Ok) { Finish(); yield break; }
            yield return WaitForSaveList(300f);
            log = new LogCapture(true);
            yield return Guard("T1 packs on disk", Sync(Tier1Packs));
            var world = new Outcome();
            yield return EnterWorld(SaveSlot.Value, world);
            if (world.Ok)
            {
                yield return Tier1Checks();
                yield return Guard("T1 leave the offline world", Tier1Leave(), 200f);
            }
            if (OnMainMenu) yield return Stage15Hosted();
#if !NET6_0_OR_GREATER
            if (tripped) yield break;       // the tripwire has finished the run
#endif
            if (OnMainMenu) yield return OfflineRows();
            AskedRan();
            Finish();
        }

        private IEnumerator Tier1Leave()
        {
            // The fault section leaves ws-test-tier1 faulted for the session; a reload forgets it, so that the hosted part can
            // tick it again.
            DevEntry().Value = true;
            yield return Frames(3);
            var replies = new List<string>();
            yield return Typed("ws reload", replies);
            var o = new Outcome();
            yield return Until(() => Pack(TestPacks.Tier1)?.Info.State == PackState.Running, 15f, o);
            Check("T1 leave: the tier1 pack's fault is forgotten", o.Ok, State(TestPacks.Tier1));
            RestoreTier1();
            DevEntry().Value = notedDev;    // the hosted part notes it again
            yield return Frames(3);
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("T1 leave: the main menu loads", o.Ok);
            yield return Wait(3f);
        }

#if NET6_0_OR_GREATER
        // The hosted part is Joined.cs, Steam only; Game Pass has its own stage.
        private IEnumerator Stage15Hosted()
        {
            yield return null;
            Check("stage 15's hosted part is for Steam", false, "this is the Game Pass build");
        }
#endif

        // ---------------------------------------------------------------- helpers

        private IEnumerator Reload(string at, params string[] packs)
        {
            var replies = new List<string>();
            yield return Typed("ws reload", replies);
            var o = new Outcome();
            yield return Until(() => packs.All(id => Pack(id)?.Info.State == PackState.Running), 15f, o);
            Check(at + ": the packs run again after ws reload", o.Ok,
                Joined(replies) + "; " + string.Join("; ", packs.Select(id => id + " " + State(id))));
        }

        // How many of the tier1 pack's log lines since from end with "t1 <line>".
        private int Events(int from, string line) =>
            log.Since(from).Count(l => l.TrimEnd().EndsWith("] t1 " + line, StringComparison.Ordinal));

        private static string Id(ModPlayer p) => p.NetworkId.ToString(CultureInfo.InvariantCulture);

        private Vector3 Right => Vector3.Cross(Vector3.up, ahead);

        private static Vector3? ObjectAt(ModWorldObject o) => o != null && o.IsValid ? o.GameObject.transform.position : (Vector3?)null;

        // ---------------------------------------------------------------- T1-0c

        private IEnumerator Tier1Clothes()
        {
            var p1 = Net.LocalPlayers[0];
            var look = Look(p1);
            int? body = Ws.Host.BodyId(p1.NetworkId);
            Check("T1-0c player 1 has a body and clothes to read", look && body.HasValue);
            if (!look || !body.HasValue) yield break;
            var before = look.GetClothesData();
            var sig = Clothes(look);
            Undo("player 1's clothes", () => { var c = Look(P(0)); if (c) Wear(c, before); });
            var worn = Slots.Where(s => Slot(before, s).clothingPrefabGUID.ToString() != NoPiece).Select(s => (ClothingSelectionType?)s).FirstOrDefault();
            if (worn.HasValue) look.RemoveClothing(worn.Value);
            else
            {
                var piece = Edition.Seq(UnitySingleton<ClothingManager>.Instance.GetAllClothingReferences(ClothingSelectionType.Top))
                    .FirstOrDefault(r => r != null && r.clothingGuid.ToString() != NoPiece);
                if (piece != null)
                {
                    var data = new ClothingPieceData();
                    data.clothingPrefabGUID = piece.clothingGuid;
                    var white = new SerializableColor();
                    white.r = white.g = white.b = white.a = 1f;
                    data.clothingPrimaryColor = white;
                    look.SetClothesData(data, ClothingSelectionType.Top);
                }
            }
            var o = new Outcome();
            yield return Until(() => Clothes(Look(p1)) != sig, 15f, o);
            if (!o.Ok) { Skip("T1-0c the body after a change of clothes", "the clothes didn't change: " + sig); yield break; }
            yield return Wait(5f);
            Check("T1-0c a change of clothes keeps the body's id", Ws.Host.BodyId(p1.NetworkId) == body,
                body + " -> " + Ws.Host.BodyId(p1.NetworkId) + "; " + Clothes(Look(p1)));
            Wear(Look(p1), before);
            yield return Until(() => Clothes(Look(p1)) == sig, 15f, o);
            Check("T1-0c the clothes are put back", o.Ok, sig + " -> " + Clothes(Look(p1)));
            yield return Wait(5f);
            Check("T1-0c putting them back keeps the body's id", Ws.Host.BodyId(p1.NetworkId) == body,
                body + " -> " + Ws.Host.BodyId(p1.NetworkId));
        }

        // ---------------------------------------------------------------- T1-6

        private IEnumerator Tier1Areas()
        {
            var p1 = Net.LocalPlayers[0];
            var ready = new Outcome();
            yield return Ready(p1, ready);
            if (!ready.Ok) { Skip("T1-6 areas", "player 1 isn't ready: " + ready.Detail); yield break; }
            var circle = Ground(start + ahead * 15f);
            var box = Ground(start + ahead * 30f);
            yield return OneArea(p1, "c", "circle c " + F(circle.x) + " " + F(circle.z) + " 5", circle, Ground(circle + Right * 9f));
            yield return T("unarea");
            yield return OneArea(p1, "b", "box b " + N(box + Vector3.up * 2f) + " 6 4 6 45", box, Ground(box + Right * 9f));
            yield return T("unarea");

            double cap = Limit("MaxAreas");
            var a = new List<string>();
            if (!double.IsNaN(cap))
            {
                yield return Ask("areafill " + F(cap + 1), "areafill", a);
                Check("T1-6 one area over the cap is refused", a[0] == F(cap) + " too many at once", a[0] ?? "(nothing)");
                yield return T("unarea");
            }

            double burst = Limit("SpotsBurst"), rate = Limit("SpotsPerSecond");
            if (double.IsNaN(burst) || double.IsNaN(rate)) yield break;
            yield return Place(p1, start);
            yield return Ready(p1, ready);
            if (!ready.Ok) { Skip("T1-6 free_spots", "player 1 isn't ready: " + ready.Detail); yield break; }
            yield return Wait((float)(burst / rate) + 1f);
            yield return Ask("spots " + F(burst + 1), "spots", a);
            Check("T1-6 free_spots answers a burst and refuses one more", a[0] == F(burst) + " too soon", a[0] ?? "(nothing)");
            yield return Wait((float)(1 / rate) + 0.2f);
            yield return Ask("spots 1", "spots", a);
            Check("T1-6 free_spots answers again after its gap", a[0] == "1 nil", a[0] ?? "(nothing)");
        }

        // reached is run where the player has been put: "outside", "inside" (after the event) and "out".
        private IEnumerator OneArea(ModPlayer p1, string name, string make, Vector3 inside, Vector3 outside, string tag = "T1-6",
            Func<string, IEnumerator> reached = null)
        {
            string at = tag + " area " + name, entered = "entered " + name + " " + Id(p1), left = "left " + name + " " + Id(p1);
            var o = new Outcome();
            yield return Place(p1, outside, o);
            Check(at + ": player 1 is put outside", o.Ok, F(Feet(p1)));
            if (!o.Ok) yield break;
            int from = log.Count;
            var a = new List<string>();
            yield return Ask("area " + make, "area " + name, a);
            Check(at + " is made", a[0] == "true", a[0] ?? "(nothing)");
            if (a[0] != "true") yield break;
            if (reached != null) yield return reached("outside");
            yield return Wait(3f);
            yield return Ask("inside " + name, "inside " + name, a);
            Check(at + ": outside for 3 s: no event, nobody inside", a[0] == "0" && Events(from, entered) == 0 && Events(from, left) == 0,
                "inside " + a[0] + ", " + Events(from, entered) + " entered, " + Events(from, left) + " left");
            yield return Place(p1, inside, o);
            yield return Until(() => Events(from, entered) > 0, 10f, o);
            yield return Wait(2f);
            yield return Ask("inside " + name, "inside " + name, a);
            Check(at + ": in: entered once, one inside", a[0] == "1" && Events(from, entered) == 1 && Events(from, left) == 0,
                "inside " + a[0] + ", " + Events(from, entered) + " entered, " + Events(from, left) + " left, at " + F(Feet(p1)));
            if (reached != null) yield return reached("inside");
            yield return Place(p1, outside);
            yield return Until(() => Events(from, left) > 0, 10f, o);
            yield return Wait(2f);
            yield return Ask("inside " + name, "inside " + name, a);
            Check(at + ": out: left once, nobody inside", a[0] == "0" && Events(from, entered) == 1 && Events(from, left) == 1,
                "inside " + a[0] + ", " + Events(from, entered) + " entered, " + Events(from, left) + " left");
        }

        // ---------------------------------------------------------------- T1-7

        private IEnumerator Tier1Events()
        {
            var p1 = Net.LocalPlayers[0];
            var ready = new Outcome();
            yield return Ready(p1, ready);
            if (!ready.Ok) { Skip("T1-7 player events", "player 1 isn't ready: " + ready.Detail); yield break; }
            string respawned = "respawned " + Id(p1), died = "died " + Id(p1), seated = "seated " + Id(p1), unseated = "unseated " + Id(p1);
            var o = new Outcome();
            var a = new List<string>();

            int from = log.Count;
            yield return Ask("respawn", "respawn", a);
            Check("T1-7 respawn() is accepted", a[0] == "true", a[0] ?? "(nothing)");
            yield return Until(() => Said(from, "respawndone") != null && Events(from, respawned) > 0, 30f, o);
            yield return Wait(3f);
            Check("T1-7 respawn(): done says ok and one player_respawned", Said(from, "respawndone") == "true nil" && Events(from, respawned) == 1,
                "done " + (Said(from, "respawndone") ?? "(none)") + ", " + Events(from, respawned) + " events");

            yield return Ready(p1, ready);
            if (!ready.Ok) { Skip("T1-7 respawn at a place", "player 1 isn't ready: " + ready.Detail); yield break; }
            var was = Feet(p1);
            var place = Ground(was + Right * 10f);
            from = log.Count;
            yield return Ask("respawnat " + N(place), "respawn", a);
            Check("T1-7 respawn at a place is accepted", a[0] == "true", a[0] ?? "(nothing)");
            yield return Until(() => Said(from, "respawndone") != null && Events(from, respawned) > 0, 30f, o);
            yield return Wait(3f);
            Check("T1-7 respawn at a place: done says ok and one player_respawned",
                Said(from, "respawndone") == "true nil" && Events(from, respawned) == 1,
                "done " + (Said(from, "respawndone") ?? "(none)") + ", " + Events(from, respawned) + " events");
            Check("T1-7 it ends at the asked place", Flat(Feet(p1), place) < 3f && Flat(Feet(p1), was) > 5f,
                F(Flat(Feet(p1), place)) + " m from it, " + F(Flat(Feet(p1), was)) + " m from the start");

            yield return Ready(p1, ready);
            var body = Pc(p1) ? Pc(p1).GetPlayerCharacter() : null;
            if (!ready.Ok || !body) { Skip("T1-7 death", "player 1 isn't ready: " + ready.Detail); yield break; }
            from = log.Count;
            body.Kill(2f);
            yield return Until(() => Events(from, died) > 0 && Events(from, respawned) > 0, 30f, o);
            yield return Wait(3f);
            Check("T1-7 a death: one player_died, then one player_respawned", Events(from, died) == 1 && Events(from, respawned) == 1
                && log.Since(from).FindIndex(l => l.TrimEnd().EndsWith(died, StringComparison.Ordinal))
                < log.Since(from).FindIndex(l => l.TrimEnd().EndsWith("] t1 " + respawned, StringComparison.Ordinal)),
                Events(from, died) + " died, " + Events(from, respawned) + " respawned");

            yield return Ready(p1, ready);
            if (!ready.Ok) { Skip("T1-7 seat events", "player 1 isn't ready: " + ready.Detail); yield break; }
            int known = Ws.Host.Objects.Arrivals().Count;
            yield return Put("seat", "golf_cart", Beside(5f), false, "T1-7 a golf cart to sit in");
            var cart = Ws.Host.Objects.Arrivals().LastOrDefault();
            var act = cart != null && cart.IsValid ? cart.GameObject.GetComponentInChildren<ActionEnterExitInteract>(true) : null;
            Check("T1-7 the golf cart has seats", Ws.Host.Objects.Arrivals().Count > known && act, act ? "" : "no ActionEnterExitInteract");
            if (!act) yield break;
            yield return Place(p1, cart.GameObject.transform.position + cart.GameObject.transform.right * 3f);
            var pc = Pc(p1);
            from = log.Count;
            act.RequestEnter(pc);
            yield return Until(() => p1.IsSeated == true && Events(from, seated) > 0, 20f, o);
            if (p1.IsSeated != true && Events(from, seated) == 0) { Skip("T1-7 seat events", "no seat after 20 s; J5 covers them"); yield break; }
            yield return Wait(3f);
            Check("T1-7 getting in: one player_seated", Events(from, seated) == 1 && Events(from, unseated) == 0,
                Events(from, seated) + " seated, " + Events(from, unseated) + " unseated, is_seated " + p1.IsSeated);
            var seat = SeatOf(pc);
            if (seat) seat.RequestExit(pc);
            yield return Until(() => p1.IsSeated == false && Events(from, unseated) > 0, 20f, o);
            yield return Wait(3f);
            Check("T1-7 getting out: one player_unseated", Events(from, unseated) == 1 && Events(from, seated) == 1,
                Events(from, seated) + " seated, " + Events(from, unseated) + " unseated, is_seated " + p1.IsSeated);
        }

        // ---------------------------------------------------------------- T1-10

        private static Transform CameraOf(ModPlayer p)
        {
            var pc = Pc(p);
            var gameplay = pc ? pc.GetGameplayCamera() : null;
            var camera = gameplay ? gameplay.GetComponentInChildren<Camera>() : null;
            return camera ? camera.transform : null;
        }

        // The camera's turn from each frame to the next, with when it was seen. It is read just before the camera draws: the
        // game adds a shake in OnPreCull and takes it off again after the picture, so between frames it never shows.
        private static IEnumerator Turns(Transform camera, float seconds, List<(float At, float Angle)> into)
        {
            float t0 = Time.realtimeSinceStartup;
            Quaternion? last = null;
            var stop = Edition.BeforeRender(drawing =>
            {
                if (!camera || drawing.transform != camera) return;
                var turned = camera.rotation;
                if (last.HasValue) into.Add((Time.realtimeSinceStartup, Quaternion.Angle(last.Value, turned)));
                last = turned;
            });
            try
            {
                while (camera && Time.realtimeSinceStartup - t0 < seconds) yield return null;
            }
            finally { stop(); }
        }

        // The mean turn a frame in the busiest half second.
        private static float Busiest(List<(float At, float Angle)> turns) =>
            turns.Count == 0 ? 0f : turns.Max(t => turns.Where(u => u.At >= t.At && u.At < t.At + 0.5f).Average(u => u.Angle));

        private void CheckShake(string check, List<(float At, float Angle)> still, List<(float At, float Angle)> shaken)
        {
            float before = Busiest(still), during = Busiest(shaken);
            Check(check, still.Count > 10 && shaken.Count > 10 && during > 0.03f && during >= 3f * before,
                "degrees a frame: still " + F(before) + " (" + still.Count + " frames), shaking " + F(during) + " (" + shaken.Count + ")");
        }

        private IEnumerator Tier1Shake()
        {
            var p1 = Net.LocalPlayers[0];
            var ready = new Outcome();
            yield return Ready(p1, ready);
            var camera = CameraOf(p1);
            if (!ready.Ok || !camera) { Skip("T1-10 shake", "player 1 isn't ready or has no camera: " + ready.Detail); yield break; }
            var still = new List<(float, float)>();
            yield return Turns(camera, 2f, still);
            int from = log.Count;
            ModConsole.Execute(this, p1, "cmd t1 shake2 2 0.5", (t, e) => { });
            var shaken = new List<(float, float)>();
            yield return Turns(camera, 2f, shaken);
            Check("T1-10 two shakes in one call are both taken", Said(from, "shake2") == "true nil true nil", Said(from, "shake2") ?? "(nothing)");
            CheckShake("T1-10 the camera shakes", still, shaken);
        }

        // ---------------------------------------------------------------- T1-11

        private static int LineOf(string text, string mark)
        {
            var lines = text.Split('\n');
            var at = Enumerable.Range(0, lines.Length).Where(i => lines[i].Contains(mark)).ToList();
            return at.Count == 1 ? at[0] + 1 : -1;
        }

        private IEnumerator StrictError(int from, string check, int line, string says)
        {
            var at = new Regex("server/main\\.lua:\\(?" + line + "(?![0-9])");
            var o = new Outcome();
            Func<bool> seen = () => log.Since(from).Any(l => l.Contains("[" + TestPacks.Strict + "]") && at.IsMatch(l) && l.Contains(says));
            yield return Until(seen, 10f, o);
            Check(check, line > 0 && o.Ok, "line " + line + "; " + (log.Since(from)
                .LastOrDefault(l => l.Contains("[" + TestPacks.Strict + "]") && l.Contains("main.lua")) ?? "no error line"));
        }

        private IEnumerator Tier1Strict()
        {
            var p1 = Net.LocalPlayers[0];
            Check("T1-11 ws-test-strict runs", strictMain != null && Pack(TestPacks.Strict)?.Info.State == PackState.Running, State(TestPacks.Strict));
            if (strictMain == null || Pack(TestPacks.Strict)?.Info.State != PackState.Running) yield break;
            int from = log.Count;
            yield return Reload("T1-11", TestPacks.Strict);
            yield return StrictError(from, "T1-11 an error in a timer names its line", LineOf(strictMain, "-- in timer"), "has no member");
            Ws.Host.Respawn(p1.NetworkId, null, null, why => Info("T1-11 respawn " + (why ?? "done")));
            yield return StrictError(from, "T1-11 an error in an event handler names its line", LineOf(strictMain, "-- in handler"), "has no member");
            var replies = new List<string>();
            yield return Cmd(p1, "cmd tstrict " + N(Beside(-3f)), replies);
            yield return StrictError(from, "T1-11 a call with '.' says how to call it", LineOf(strictMain, "-- in command"),
                "call it with ':' like object:teleport(position)");
            Func<int> ticks = () => log.Since(from).Count(l => l.Contains("] strict tick"));
            int seen = ticks();
            yield return Wait(3f);
            Check("T1-11 the pack ticks on and is Running", ticks() > seen && Pack(TestPacks.Strict)?.Info.State == PackState.Running,
                seen + " -> " + ticks() + " ticks; " + State(TestPacks.Strict));
            yield return Reload("T1-11 the ball goes", TestPacks.Strict);
        }

        // ---------------------------------------------------------------- T1-12

        // One call that needs the permission; answer gets true when it went through, false when it was "not allowed".
        private IEnumerator Granted(string grant, string name, List<bool?> answer)
        {
            answer.Clear();
            int from = log.Count;
            string yes, no, what;
            if (grant == "world.spawn")
            {
                yield return T("spawn " + name + " beach_ball " + N(Beside(-3f)));
                yield return Until(() => Said(from, "done " + name) != null || Said(from, "refused " + name) != null, 30f);
                answer.Add(Said(from, "done " + name) == "true nil" ? true : Said(from, "refused " + name) == "not allowed" ? false : (bool?)null);
                yield return T("clear");
                yield break;
            }
            if (grant == "players.control") { what = "shake"; yes = "true"; no = "false not allowed"; yield return T("shake 0.5 0.1"); }
            else
            {
                double gap = Limit("WorldGapSeconds");
                yield return Wait(double.IsNaN(gap) ? 1.5f : (float)gap + 0.5f);
                what = "set_hour"; yes = "true"; no = "false not allowed";
                yield return T("set_hour 12");
            }
            yield return Until(() => Said(from, what) != null, 15f);
            answer.Add(Said(from, what) == yes ? true : Said(from, what) == no ? false : (bool?)null);
        }

        private IEnumerator Tier1Grants()
        {
            var answer = new List<bool?>();
            foreach (var grant in TestPacks.Tier1Grants)
            {
                var approval = Ws.Approval(TestPacks.Tier1, grant);
                yield return Granted(grant, "g1", answer);
                Check("T1-12 " + grant + " ticked: the call works", answer[0] == true, "answer " + answer[0]);
                if (answer[0] != true) continue;
                approval.Value = false;
                try
                {
                    int from = log.Count;
                    yield return Granted(grant, "g2", answer);
                    Check("T1-12 " + grant + " unticked: not allowed", answer[0] == false, "answer " + answer[0]);
                    var named = "needs \"" + grant + "\": the host hasn't allowed \"" + grant + "\"";
                    Check("T1-12 " + grant + " unticked: the log names what's missing", log.Since(from).Any(l => l.Contains(named)), named);
                }
                finally { approval.Value = true; }
                yield return Granted(grant, "g3", answer);
                Check("T1-12 " + grant + " ticked again: the call works", answer[0] == true, "answer " + answer[0]);
            }
        }

        // ---------------------------------------------------------------- T1-13

        private static readonly string[] Examples =
        {
            "world.spawn", "areas.circle", "object:move", "player:shake", "player:respawn", "world.set_hour", "world.set_weather",
            "task.spawn",
        };

        private IEnumerator Tier1Examples()
        {
            var at = spot;
            Check("T1-13 ws-test-example runs", Pack(TestPacks.Example)?.Info.State == PackState.Running, State(TestPacks.Example));
            if (Pack(TestPacks.Example)?.Info.State != PackState.Running) yield break;
            try
            {
                foreach (var heading in Examples)
                    yield return Guard("T1-13 " + heading, OneExample(heading), 60f);
            }
            finally { TestPacks.WriteExample(ScriptsRoot, "", ref at); }
            yield return Reload("T1-13 the last example goes", TestPacks.Example);
        }

        private IEnumerator OneExample(string heading)
        {
            string check = "T1-13 " + heading;
            var p1 = Net.LocalPlayers[0];
            var o = new Outcome();
            var a = new List<string>();
            // The example before may have left things, and asked for the hour or the weather back.
            var idle = spot;
            TestPacks.WriteExample(ScriptsRoot, "", ref idle);
            yield return Reload(check + " (before)", TestPacks.Example);
            double gap = Limit("WorldGapSeconds");
            float pause = double.IsNaN(gap) ? 1.5f : (float)gap + 0.5f;
            if (heading == "world.set_hour")
            {
                yield return Wait(pause);
                yield return Ask("set_hour 9", "set_hour", a);
                Check(check + ": the hour is another one first", a[0] == "true" && Near(Ws.Host.Hour(), 9), "set " + a[0] + ", hour " + Ws.Host.Hour());
            }
            if (heading == "world.set_weather")
            {
                yield return Ask("weathers", "weathers", a);
                var first = (a[0] ?? "").Split(' ')[0];
                yield return Wait(pause);
                yield return Ask("set_weather " + first, "set_weather", a);
                Check(check + ": the weather is another one first", a[0] == "true" && Ws.Host.Weather() == 0, "set " + a[0] + ", weather " + Ws.Host.Weather());
            }

            var at = spot;
            yield return Place(p1, Ground(at + Right * (heading == "areas.circle" ? 15f : 2f)));
            yield return Ready(p1, o);
            if (!o.Ok) { Skip(check, "player 1 isn't ready: " + o.Detail); yield break; }
            var camera = CameraOf(p1);
            var still = new List<(float, float)>();
            if (heading == "player:shake")
            {
                if (!camera) { Skip(check, "no camera"); yield break; }
                yield return Turns(camera, 2f, still);
            }
            int? body = Ws.Host.BodyId(p1.NetworkId);
            Check(check + ": nothing spawned before it", Ws.Host.Objects.Count == 0, Ws.Host.Objects.Count.ToString());
            // Writing the file makes the mod reload by itself: that run is the one looked at, and nothing asks for a second one.
            int from = log.Count;
            TestPacks.WriteExample(ScriptsRoot, heading, ref at);
            yield return Until(() => log.Since(from).Any(l => l.Contains("reloading the script packs: files changed"))
                && Pack(TestPacks.Example)?.Info.State == PackState.Running, 15f, o);
            Check(check + ": the new file is loaded", o.Ok, State(TestPacks.Example));
            if (!o.Ok) yield break;
            Func<string, bool> said = part => log.Since(from).Any(l => l.Contains("[" + TestPacks.Example + "]") && l.Contains(part));
            if (heading == "task.spawn")
            {
                var times = new float[3];
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 15f && times.Any(t => t == 0))
                {
                    for (int i = 0; i < 3; i++)
                        if (times[i] == 0 && said("ex banner " + (3 - i))) times[i] = Time.realtimeSinceStartup;
                    yield return null;
                }
                Check(check + ": 3, 2, 1 a second apart", times.All(t => t > 0)
                    && times[1] - times[0] >= 0.8f && times[1] - times[0] <= 1.5f && times[2] - times[1] >= 0.8f && times[2] - times[1] <= 1.5f,
                    "gaps " + F(times[1] - times[0]) + " s and " + F(times[2] - times[1]) + " s");
            }
            else if (heading == "player:shake")
            {
                var shaken = new List<(float, float)>();
                yield return Turns(camera, 4f, shaken);
                CheckShake(check + ": the camera shakes", still, shaken);
            }
            else if (heading == "world.spawn")
            {
                Func<bool> near = () => Ws.Host.Objects.Arrivals().Any(x => ObjectAt(x) is Vector3 v && Flat(v, Feet(p1)) < 4f);
                yield return Until(near, 15f, o);
                Check(check + ": the thing is within 4 m of player 1", o.Ok, Ws.Host.Objects.Arrivals().Count + " arrived");
            }
            else if (heading == "object:move")
            {
                yield return Until(() => Ws.Host.Objects.Arrivals().Count > 0, 15f, o);
                var thing = Ws.Host.Objects.Arrivals().FirstOrDefault();
                var was = ObjectAt(thing);
                Check(check + ": the thing arrives", was.HasValue);
                if (was.HasValue)
                {
                    yield return Until(() => ObjectAt(thing) is Vector3 v && Flat(v, was.Value) > 2f, 15f, o);
                    Check(check + ": the thing moves over 2 m", o.Ok, F(was.Value) + " -> " + (ObjectAt(thing) is Vector3 n ? F(n) : "gone"));
                }
            }
            else if (heading == "areas.circle")
            {
                Func<int> entered = () => log.Since(from).Count(l => l.Contains("[" + TestPacks.Example + "]") && l.Contains("ex entered"));
                yield return Until(() => said("players inside: 1") && entered() == 1, 15f, o);
                Check(check + ": the circle is made round player 1, who has entered", o.Ok, entered() + " entered");
                var centre = Feet(p1);
                yield return Place(p1, Ground(centre + Right * 15f));
                yield return Wait(3f);
                yield return Place(p1, centre);
                yield return Until(() => entered() == 2, 10f, o);
                Check(check + ": area_entered again after a step out and back", o.Ok, entered() + " entered, at " + F(Feet(p1)));
            }
            else if (heading == "player:respawn")
            {
                yield return Until(() => Ws.Host.BodyId(p1.NetworkId) is int now && now != body, 30f, o);
                Check(check + ": player 1 has a new body", body.HasValue && o.Ok, body + " -> " + Ws.Host.BodyId(p1.NetworkId));
            }
            else if (heading == "world.set_hour")
            {
                yield return Until(() => Near(Ws.Host.Hour(), 12), 15f, o);
                Check(check + ": the hour reads 12", o.Ok, "hour " + Ws.Host.Hour());
            }
            else
            {
                int last = Ws.Host.Weathers().Count - 1;
                yield return Until(() => Ws.Host.Weather() == last, 15f, o);
                Check(check + ": the weather reads the last one", last > 0 && o.Ok, "weather " + Ws.Host.Weather() + " of " + (last + 1));
            }
            yield return Wait(1f);
            Check(check + ": the pack runs and nothing warned", Pack(TestPacks.Example)?.Info.State == PackState.Running
                && !log.Since(from).Any(l => l.StartsWith("[Warning", StringComparison.Ordinal) && l.Contains("[" + TestPacks.Example + "]")),
                State(TestPacks.Example) + "; " + (log.Since(from).FirstOrDefault(l => l.StartsWith("[Warning", StringComparison.Ordinal)
                    && l.Contains("[" + TestPacks.Example + "]")) ?? "no warning"));
            if (heading == "world.spawn") yield return Shot("t1-example-ball");
        }
    }
}
