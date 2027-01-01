// Sections DR (player:drive and holding in vehicles, plan-120-step5.md section 9), CA (player:set_camera) and SV (storage and
// player.data, plan-120-step4.md section 8). The host and one joined player without mods; its log says what it sees.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private Vector3 flat;

        // Flat, open ground near the start, the lowest there is: the game's own start spot can be on top of something.
        private Vector3 FlatSpot(Vector3 near)
        {
            Vector3? best = null;
            for (float r = 0f; r <= 40f; r += 5f)
                for (int a = 0; a < 360; a += 30)
                {
                    var p = OnGround(near + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r);
                    bool level = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right }
                        .All(d => Math.Abs(OnGround(new Vector3(p.x, near.y, p.z) + d * 5f).y - p.y) < 0.4f);
                    if (level && !Physics.CheckSphere(p + Vector3.up * 2f, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && (best == null || p.y < best.Value.y - 0.5f)) best = p;
                }
            Info("flat spot " + (best == null ? "not found" : F(best.Value)) + ", start " + F(near));
            return best ?? near;
        }

        private IEnumerator ToFlat(string id, ModPlayer p)
        {
            if (flat == default(Vector3)) flat = FlatSpot(home);
            var o = new Outcome();
            yield return Place(p, flat, o);
            Check(id + " the host's player is on flat ground", o.Ok, F(Feet(p)));
        }

        private IEnumerator OnFlat(string id, ModPlayer c, Func<ModPlayer, IEnumerator> body)
        {
            yield return ToFlat(id, P(0));
            var o = new Outcome();
            yield return Place(c, flat + Right * 4f, o);
            Check(id + " the client is on flat ground", o.Ok, F(Feet(c)));
            yield return Ready(c, o);
            yield return body(c);
        }

        // The direction with the longest clear way for a car from here: nothing in a 50 m sweep and no step in the ground.
        private float ClearYaw(Vector3 from)
        {
            float best = 0f, longest = -1f;
            for (int a = 0; a < 360; a += 15)
            {
                var way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                float free = 0f;
                for (float d = 4f; d <= 50f; d += 4f)
                {
                    if (Math.Abs(OnGround(new Vector3(from.x, from.y, from.z) + way * d).y - from.y) > 1.2f) break;
                    free = d;
                }
                if (Physics.SphereCast(from + Vector3.up * 2f - way * 2f, 1.5f, way, out var hit, 52f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    free = Math.Min(free, hit.distance - 2f);
                if (free > longest) { longest = free; best = a; }
            }
            Info("clear way from " + F(from) + ": yaw " + F(best) + ", " + F(longest) + " m");
            return best;
        }

        // ---------------------------------------------------------------- DR

        private IEnumerator St(string words) => HoldCommand(words, "st");

        private static PlayerVehicle VehicleOf(ModPlayer p)
        {
            var seat = p != null && p.IsValid ? SeatOf(Pc(p)) : null;
            return seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
        }

        private static bool Wheel(ModPlayer p)
        {
            var v = VehicleOf(p);
            return v && v.GetDriverPlayerController() == Pc(p);
        }

        private string Ride(ModPlayer p)
        {
            var v = VehicleOf(p);
            return v ? v.name.Replace("(Clone)", "") + " at " + F(v.transform.position) + (Wheel(p) ? " at the wheel" : " passenger") : "on foot at " + F(Feet(p));
        }

        private string StSaid(int from) =>
            string.Join(" | ", log.Since(from).Where(l => l.Contains("[" + TestPacks.Steps + "] "))
                .Select(l => l.Substring(l.IndexOf("[" + TestPacks.Steps + "]", StringComparison.Ordinal) + TestPacks.Steps.Length + 3).Trim()));

        private int Events(int from, string what, ModPlayer p) =>
            log.Since(from).Count(l => l.TrimEnd().EndsWith("[" + TestPacks.Steps + "] " + what + " " + p.NetworkId, StringComparison.Ordinal));

        private IEnumerator OnFoot(ModPlayer p)
        {
            var seat = SeatOf(Pc(p));
            var o = new Outcome();
            if (seat) { seat.RequestExit(Pc(p)); yield return Until(() => p.IsSeated != true, 10f, o); }
            yield return Wait(1f);
        }

        private IEnumerator Cleared()
        {
            Ws.ModeSetting.Value = "none";
            foreach (var p in new[] { P(0), Client() }) if (p != null) yield return OnFoot(p);
            yield return St("stop");
            yield return Wait(3f);
        }

        private IEnumerator DriveAt(ModPlayer p, string kind, Vector3? at, float yaw, Outcome o, float limit = 3f)
        {
            var old = VehicleOf(p);
            int from = log.Count;
            yield return St("drive " + p.NetworkId + " " + kind + (at == null ? "" : " " + N(at.Value) + " " + F(yaw)));
            yield return Until(() => Wheel(p) && VehicleOf(p) != old, limit, o);
            o.Detail = StSaid(from).Replace("\n", " ") + "; " + Ride(p) + " after " + F(o.Seconds) + " s";
        }

        private IEnumerator Gas(bool down)
        {
            yield return Order("DR", down ? "gas" : "gasoff", 0, null, 10f, new Outcome());
        }

        private IEnumerator Drives(ModPlayer c)
        {
            var host = P(0);
            var o = new Outcome();
            yield return Cleared();
            yield return ToFlat("DR", host);
            var at = flat + Right * 8f;
            yield return Place(c, at, o);
            yield return Ready(c, o);

            foreach (var who in new[] { (c, "joined"), (host, "host") })
            {
                var p = who.Item1;
                int from = log.Count;
                Step("DR", "drive " + who.Item2);
                yield return DriveAt(p, "sports_car", null, 0f, o);
                var detail = o.Detail;
                bool ok = o.Ok;
                yield return Wait(2f);
                Check("DR " + who.Item2 + " on foot, drive: at the wheel within 3 s, one seated", ok && Events(from, "seated", p) == 1,
                    detail + "; seated events " + Events(from, "seated", p) + ", unseated " + Events(from, "unseated", p));
                Step("DR", "seated " + who.Item2);
                yield return Order("DR", "picture", 0, null, 10f, new Outcome());
            }

            Check("DR PlayerController.ServerInformPlayerTransform is found",
                ModInterop.Method(typeof(PlayerController), "ServerInformPlayerTransform") != null);

            // Held with the pedal down, then let go.
            float lane = ClearYaw(flat);
            yield return Place(host, flat - Quaternion.Euler(0f, lane, 0f) * Vector3.forward * 10f, o);
            yield return DriveAt(c, "sports_car", flat, lane, o, 6f);
            yield return Wait(3f);
            var car = VehicleOf(c);
            if (car)
            {
                int from = log.Count;
                yield return St("anchor " + c.NetworkId);
                yield return Wait(1f);
                var was = car.transform.position;
                yield return Gas(true);
                yield return Wait(3f);
                float moved = Flat(car.transform.position, was);
                Check("DR joined anchored in a car, pedal down 3 s: under 0.1 m", moved < 0.1f && Wheel(c), StSaid(from) + "; moved " + F(moved) + " m, locked " + car.IsLockedMovement());
                yield return St("release " + c.NetworkId);
                was = car.transform.position;
                yield return Wait(2f);
                moved = Flat(car.transform.position, was);
                Check("DR joined released: over 10 m in 2 s", moved > 10f, F(moved) + " m, pedal " + F(moved / 2f) + " m/s");

                // Into a flying plane while driving, the pedal let go.
                var speed = car.GetComponent<Rigidbody>() ? car.GetComponent<Rigidbody>().velocity.magnitude : -1f;
                yield return Gas(false);
                var high = flat + Vector3.up * 150f;
                float yaw = Mathf.Repeat(car.transform.eulerAngles.y + 180f, 360f);
                from = log.Count;
                Step("DR", "car to plane, yaw " + F(yaw));
                yield return DriveAt(c, "yellow_plane", high, yaw, o);
                var plane = VehicleOf(c);
                bool seated = o.Ok && plane;
                var detail = o.Detail;
                was = seated ? plane.transform.position : Vector3.zero;
                yield return Wait(3f);
                bool oldGone = !car || !car.gameObject.activeInHierarchy;
                var oldText = !car ? "destroyed" : (car.gameObject.activeInHierarchy ? "active" : "switched off") + " at " + F(car.transform.position)
                    + ", driver " + (car.GetDriverPlayerController() ? "yes" : "none");
                float far = seated && plane ? Vector3.Distance(plane.transform.position, was) : 0f;
                float off = seated && plane ? Mathf.Abs(Mathf.DeltaAngle(yaw, Quaternion.LookRotation(plane.transform.position - was).eulerAngles.y)) : 999f;
                Check("DR car to plane, no pedal: over 100 m in 3 s within 15 degrees, seated, awake, no unseated",
                    seated && far > 100f && off < 15f && Wheel(c) && c.IsKnockedOut == false && Events(from, "unseated", c) == 0,
                    detail + "; car had " + F(speed) + " m/s; flew " + F(far) + " m, " + F(off) + " degrees off, unseated " + Events(from, "unseated", c) + ", knocked out " + c.IsKnockedOut);
                Check("DR the old car is gone after the swap", oldGone, oldText);
                yield return Order("DR", "picture", 0, null, 10f, new Outcome());

                // The same, held at once.
                from = log.Count;
                yield return St("driveanchor " + c.NetworkId + " yellow_plane " + N(high) + " " + F(yaw));
                yield return Until(() => Wheel(c) && VehicleOf(c) != plane, 3f, o);
                plane = VehicleOf(c);
                yield return Wait(1f);
                was = plane ? plane.transform.position : Vector3.zero;
                yield return Wait(5f);
                far = plane ? Vector3.Distance(plane.transform.position, was) : 999f;
                Check("DR plane anchored at once: same place for 5 s", o.Ok && far < 0.1f && Wheel(c), StSaid(from) + "; moved " + F(far) + " m at " + (plane ? F(plane.transform.position) : "nothing"));
                yield return St("release " + c.NetworkId);
                was = plane ? plane.transform.position : Vector3.zero;
                yield return Wait(3f);
                far = plane ? Vector3.Distance(plane.transform.position, was) : 0f;
                Check("DR held plane released: over 100 m in 3 s", far > 100f && Wheel(c), F(far) + " m, " + Ride(c));

                // Out of the flying plane into a boat on the water, then back ashore.
                var sea = new Vector3(436f, 6.5f, 871f);
                yield return OnFoot(c);
                yield return St("stop");
                yield return Place(host, new Vector3(524f, 9f, 866f), o);
                yield return Place(c, new Vector3(524f, 9f, 876f), o);
                yield return Wait(8f);
                yield return DriveAt(c, "yellow_plane", new Vector3(470f, 150f, 871f), 270f, o, 6f);
                Info("DR plane over the shore: " + o.Detail);
                Step("DR", "plane to boat");
                yield return DriveAt(c, "speed_boat", sea, 270f, o, 6f);
                seated = o.Ok;
                detail = o.Detail;
                yield return Wait(4f);
                var boat = VehicleOf(c);
                was = boat ? boat.transform.position : Vector3.zero;
                yield return Wait(2f);
                far = boat ? Flat(boat.transform.position, was) : 999f;
                bool wet = boat && Physics.OverlapSphere(boat.transform.position, 1f, Physics.AllLayers, QueryTriggerInteraction.Collide).Any(x => x.GetComponentInParent<Water>());
                Check("DR plane to boat: seated, afloat, under 2 m in 2 s without the pedal", seated && wet && far < 2f,
                    detail + "; drifted " + F(far) + " m, in water " + wet);
                yield return Order("DR", "picture", 0, null, 10f, new Outcome());
                Step("DR", "boat to car");
                yield return DriveAt(c, "sports_car", OnGround(new Vector3(524f, 7f, 871f)), 90f, o, 6f);
                Check("DR boat to car: at the wheel", o.Ok && Wheel(c), o.Detail);
            }
            else Check("DR joined has a car for the rows that follow", false, Ride(c));

            // Host drives, joined rides along; the host changes car to car, then to a one-seater.
            yield return Cleared();
            yield return Place(host, flat, o);
            yield return Place(c, flat + Right * 6f, o);
            yield return DriveAt(host, "sports_car", null, 0f, o);
            var hostCar = VehicleOf(host);
            var seat = hostCar ? hostCar.GetComponentInChildren<ActionEnterExitInteract>(true) : null;
            if (seat) seat.RequestEnter(Pc(c));
            var riding = new Outcome();
            yield return Until(() => VehicleOf(c) == hostCar && hostCar, 8f, riding);
            yield return Wait(2f);
            Check("DR joined rides along in the host's car", riding.Ok, "host " + Ride(host) + "; client " + Ride(c));
            if (riding.Ok)
            {
                int from = log.Count;
                yield return DriveAt(host, "muscle_car", null, 0f, o);
                yield return Wait(2f);
                Check("DR host changes car to car: the passenger comes along, no events",
                    o.Ok && VehicleOf(c) == VehicleOf(host) && !Wheel(c) && Events(from, "seated", c) + Events(from, "unseated", c) + Events(from, "seated", host) + Events(from, "unseated", host) == 0,
                    o.Detail + "; client " + Ride(c) + "; events seated " + Events(from, "seated", c) + "/" + Events(from, "seated", host) + ", unseated " + Events(from, "unseated", c) + "/" + Events(from, "unseated", host));
                from = log.Count;
                yield return DriveAt(host, "go_kart", null, 0f, o);
                yield return Wait(3f);
                Check("DR to a one-seater: joined is on foot, awake, one unseated", o.Ok && c.IsSeated == false && !Lying(c) && Events(from, "unseated", c) == 1,
                    o.Detail + "; client " + Ride(c) + ", lying " + Lying(c) + ", unseated " + Events(from, "unseated", c));

                // A passenger gets a car of their own.
                yield return DriveAt(host, "sports_car", null, 0f, o);
                hostCar = VehicleOf(host);
                seat = hostCar ? hostCar.GetComponentInChildren<ActionEnterExitInteract>(true) : null;
                yield return Wait(1f);
                if (seat) seat.RequestEnter(Pc(c));
                yield return Until(() => VehicleOf(c) == hostCar && hostCar, 8f, riding);
                yield return DriveAt(c, "sports_car", flat + Right * 10f, 0f, o);
                Check("DR a passenger who gets drive has their own car, the host's stays", riding.Ok && o.Ok && VehicleOf(host) == hostCar && hostCar && Wheel(host),
                    "rode along " + riding.Ok + "; " + o.Detail + "; host " + Ride(host));
            }

            // Killed, then drive while dead.
            yield return Cleared();
            yield return Place(c, flat + Right * 6f, o);
            yield return Ready(c, o);
            var body = CharacterOf(c);
            if (body) body.Kill(3f);
            yield return Wait(0.5f);
            bool dead = c.IsDead == true || !CharacterOf(c) || CharacterOf(c) != body;
            int mark = log.Count;
            yield return St("drive " + c.NetworkId + " sports_car " + N(flat + Right * 6f) + " 0");
            yield return Until(() => CharacterOf(c) && CharacterOf(c) != body, 30f, o);
            var back = new Outcome();
            yield return Until(() => Wheel(c), 6f, back);
            Check("DR drive while dead: in a car within 3 s of the new body", dead && o.Ok && back.Ok && back.Seconds <= 3f,
                "dead " + dead + "; " + StSaid(mark) + "; new body " + o.Ok + ", " + Ride(c) + " " + F(back.Seconds) + " s after it");

            // Both to one place in one frame.
            yield return Cleared();
            yield return Place(host, flat - ahead * 9f, o);
            yield return Place(c, flat - ahead * 9f + Right * 6f, o);
            mark = log.Count;
            yield return St("both " + host.NetworkId + " " + c.NetworkId + " sports_car " + N(flat + ahead * 3f) + " " + F(lane));
            yield return Until(() => Wheel(host) && Wheel(c), 5f, o);
            yield return Wait(2f);
            float apart = o.Ok ? Flat(VehicleOf(host).transform.position, VehicleOf(c).transform.position) : 0f;
            Check("DR both drive to one place: two cars, about 4 m apart", o.Ok && VehicleOf(host) != VehicleOf(c) && apart > 3f && apart < 6f,
                StSaid(mark) + "; " + F(apart) + " m apart; host " + Ride(host) + "; client " + Ride(c));
            yield return Order("DR", "picture", 0, null, 10f, new Outcome());

            // The mode ends with both held in cars.
            yield return Cleared();
            yield return Place(host, flat, o);
            yield return Place(c, flat + Right * 6f, o);
            yield return St("setrace 0 " + N(flat) + " " + N(flat + Quaternion.Euler(0f, lane + 90f, 0f) * Vector3.forward * 7f) + " " + F(lane));
            mark = log.Count;
            Ws.ModeSetting.Value = TestPacks.RaceMode;
            yield return Until(() => Wheel(host) && Wheel(c), 8f, o);
            yield return Wait(2f);
            car = VehicleOf(c);
            var stood = car ? car.transform.position : Vector3.zero;
            yield return Gas(true);
            yield return Wait(2f);
            bool held = o.Ok && car && Flat(car.transform.position, stood) < 0.1f;
            var said = StSaid(mark) + "; held " + held + ", locked " + (car && car.IsLockedMovement());
            yield return St("stop");
            yield return Wait(1f);
            bool free = car && !car.IsLockedMovement();
            stood = car ? car.transform.position : Vector3.zero;
            yield return Wait(2f);
            float went = car ? Flat(car.transform.position, stood) : 0f;
            yield return Gas(false);
            Check("DR mode end while held in a car: free within 1 s, stays seated", held && free && went > 3f && Wheel(c) && Wheel(host),
                said + "; after the stop free " + free + ", drove " + F(went) + " m in 2 s, " + Ride(c));
            int ours = Ws.Host.Objects.Count;
            yield return OnFoot(host);
            yield return OnFoot(c);
            yield return Until(() => Ws.Host.Objects.Count == 0, 10f, o);
            Check("DR after the mode, the cars go once they're empty", ours > 0 && o.Ok, ours + " objects while seated, " + Ws.Host.Objects.Count + " after getting out");

            // A drive that hasn't started when the mode ends.
            Ws.ModeSetting.Value = TestPacks.RaceMode;
            yield return null;
            yield return St("stop");
            yield return Wait(5f);
            Check("DR mode stopped at once: no leftover cars once empty", (host.IsSeated == true || c.IsSeated == true) ? true : Ws.Host.Objects.Count == 0,
                "host " + Ride(host) + ", client " + Ride(c) + ", objects " + Ws.Host.Objects.Count);
            yield return Cleared();
        }

        // ---------------------------------------------------------------- CA

        // How far the host's camera of this player is from the asked view, in metres and degrees.
        private string ViewOff(ModPlayer p, Vector3 from, Vector3 to, out bool there)
        {
            var camera = CameraOf(p);
            there = false;
            if (!camera) return "no camera";
            float m = Vector3.Distance(camera.position, from), deg = Vector3.Angle(camera.forward, to - from);
            there = m < 0.05f && deg < 0.5f;
            return F(m) + " m, " + F(deg) + " degrees off";
        }

        private string Cam(ModPlayer p)
        {
            var camera = CameraOf(p);
            return camera ? F(Vector3.Distance(camera.position, Body(p))) + " m from the body" : "no camera";
        }

        private IEnumerator CameraRows(ModPlayer c)
        {
            var host = P(0);
            var o = new Outcome();
            yield return Cleared();
            yield return ToFlat("CA", host);
            yield return Place(c, flat + Right * 5f, o);
            yield return Ready(c, o);
            var from = flat + Vector3.up * 9f - ahead * 14f;
            var to = flat + Right * 2.5f + Vector3.up;
            bool h, j;
            int mark = log.Count;
            yield return St("cam " + host.NetworkId + " " + N(from) + " " + N(to));
            yield return St("cam " + c.NetworkId + " " + N(from) + " " + N(to));
            yield return Wait(3f);
            Step("CA", "fixed from=" + Point(from) + " at=" + Point(to));
            var text = ViewOff(host, from, to, out h);
            Check("CA fixed view, host", h && Ws.Host.HasView(host.NetworkId), StSaid(mark) + "; " + text);
            Check("CA fixed view, joined: the host's record (the picture: see its CAM lines)", Ws.Host.HasView(c.NetworkId), "HasView " + Ws.Host.HasView(c.NetworkId) + ", " + ViewOff(c, from, to, out j));
            yield return Order("CA", "picture", 0, null, 10f, new Outcome());
            var body = CharacterOf(c);
            Step("CA", "respawn");
            Ws.Host.Respawn(c.NetworkId, null, null, why => Info("CA respawn: " + (why ?? "done")));
            yield return Until(() => CharacterOf(c) && CharacterOf(c) != body, 30f, o);
            yield return Wait(2f);
            Step("CA", "respawned");
            Check("CA after a respawn the view is set", o.Ok && Ws.Host.HasView(c.NetworkId), "new body " + o.Ok);
            yield return Wait(3f);
            mark = log.Count;
            yield return St("own " + host.NetworkId);
            yield return St("own " + c.NetworkId);
            yield return Wait(3f);
            Step("CA", "own client=" + Point(Body(c)));
            ViewOff(host, from, to, out h);
            Check("CA back to their own camera, host", !h && Vector3.Distance(CameraOf(host).position, Body(host)) < 12f, StSaid(mark) + "; " + Cam(host));
            yield return Wait(3f);

            // Watching the host, on foot and in a car.
            yield return Place(host, flat + ahead * 20f, o);
            mark = log.Count;
            yield return St("watch " + c.NetworkId + " " + host.NetworkId);
            yield return Wait(3f);
            Step("CA", "watch host=" + Point(Body(host)) + " client=" + Point(Body(c)));
            yield return Order("CA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return DriveAt(host, "sports_car", null, 0f, o);
            yield return Wait(3f);
            Step("CA", "watch-car host=" + Point(Body(host)) + " client=" + Point(Body(c)));
            Check("CA watch the host on foot and in a car (the picture: see its CAM lines)", o.Ok, StSaid(mark));
            yield return Order("CA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return St("own " + c.NetworkId);
            yield return Wait(3f);
            Step("CA", "own2 client=" + Point(Body(c)));
            yield return Wait(2f);
            yield return Cleared();

            // A mode's view goes with the mode.
            yield return Place(host, flat, o);
            yield return Place(c, flat + Right * 5f, o);
            yield return St("setview 0 " + N(from) + " " + N(to));
            mark = log.Count;
            Ws.ModeSetting.Value = TestPacks.ViewMode;
            yield return Wait(3f);
            Step("CA", "mode from=" + Point(from) + " at=" + Point(to));
            ViewOff(host, from, to, out h);
            bool had = h && Ws.Host.HasView(c.NetworkId);
            yield return Wait(3f);
            yield return St("stop");
            yield return Wait(2f);
            Step("CA", "mode-end client=" + Point(Body(c)));
            text = ViewOff(host, from, to, out h);
            Check("CA mode end gives the camera back", had && !h && Vector3.Distance(CameraOf(host).position, Body(host)) < 12f,
                StSaid(mark) + "; had it " + had + "; " + Cam(host));
            yield return Order("CA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(3f);
        }

        // ---------------------------------------------------------------- SV

        private IEnumerator ReadBoth(string check, ModPlayer p, string world, string person)
        {
            int from = log.Count;
            yield return St("read " + p.NetworkId);
            yield return Wait(1f);
            var text = StSaid(from);
            Info(check + ": " + text);
            Check(check, (world == null || text.Contains("read world " + world)) && (person == null || text.Contains("read person " + person)), text);
        }

        // Not through WithClient: the client is out after the world is loaded again.
        private IEnumerator SavingRow()
        {
            var o = new Outcome();
            yield return NeedClient("SV", o);
            if (o.Ok) yield return Saving(Client());
        }

        private IEnumerator Saving(ModPlayer c)
        {
            var host = P(0);
            var o = new Outcome();
            yield return Cleared();
            int from = log.Count;
            yield return St("facts");
            yield return Wait(1f);
            Check("SV world.map is island, the number setting reads as a number", StSaid(from).Contains("facts island laps 3 number"), StSaid(from));
            yield return St("save " + host.NetworkId + " 10");
            yield return St("save " + c.NetworkId + " 20");
            yield return Wait(1f);
            // The second save sets the world's values again: 20.
            yield return ReadBoth("SV host reads what was saved, is_saved true", host, "20", "11");
            yield return ReadBoth("SV joined (by IP) reads its values", c, "20", "21");
            yield return SendOut("SV", o);
            yield return NeedClient("SV", o);
            if (o.Ok) yield return ReadBoth("SV joined leaves and comes back (no account by IP: recorded, not judged)", Client(), "20", null);
            int saves = 0;
            Action saved = () => saves++;
            SaveGameManager.onPreSave += saved;
            yield return SendOut("SV", o);
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            yield return Wait(3f);
            SaveGameManager.onPreSave -= saved;
            Check("SV the world is closed", o.Ok && saves > 0, "menu " + o.Ok + ", saves " + saves);
            if (!o.Ok) yield break;
            hostedOk = false;
            flat = default(Vector3);
            rehosts++;
            yield return HostGame(false);
            Check("SV the same world is hosted again with the packs", hostedOk, "rehost");
            if (!hostedOk) yield break;
            var ready = new Outcome();
            yield return Until(() => Pack(TestPacks.Steps)?.Info.State == WobblyScript.Core.PackState.Running && P(0) != null, 40f, ready);
            yield return Wait(8f);
            Info("SV after the load: pack " + State(TestPacks.Steps) + ", players " + Net.Players.Count);
            yield return ReadBoth("SV after closing and loading the world the host's values are the same", P(0), "20", "11");
            yield return NeedClient("SV", o);
            if (o.Ok) yield return ReadBoth("SV after the load the joined player (by IP: recorded)", Client(), "20", null);
        }
    }
}
#endif
