#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    // Test t3: vehicles far away (F1 to F6), objects in areas (J9), travel (TR), watching a car on a road (CC).
    public sealed partial class SelfTest
    {
        private static readonly Vector3 Sea = new Vector3(436f, 6.5f, 871f), Shore = new Vector3(524f, 7.2f, 871f), Air = new Vector3(529f, 150f, -258f);

        private void MapLines(string id, int from) =>
            Info(id + " drive lines: " + string.Join(" | ", log.Since(from).Where(l => l.Contains("drive:")).Select(l => l.Trim())));

        private IEnumerator Settle(Outcome o)
        {
            yield return Cleared();
            yield return Until(() => Ws.Host.Objects.Count == 0, 20f, o);
            Check("the test's things and cars are gone", o.Ok, "objects left " + Ws.Host.Objects.Count);
        }

        private IEnumerator FarRows(ModPlayer c)
        {
            var host = P(0);
            var o = new Outcome();
            yield return Settle(o);
            yield return ToFlat("FA", host);
            yield return Place(c, flat + Right * 6f, o);
            yield return Ready(c, o);

            // F1: a flying plane, then a boat about 850 m from the host.
            int mark = log.Count;
            yield return DriveAt(c, "yellow_plane", Air, 0f, o, 20f);
            Check("F1 joined is in the flying plane", o.Ok, o.Detail);
            yield return Wait(2f);
            mark = log.Count;
            Step("F1", "drive boat from=" + (VehicleOf(c) ? Point(VehicleOf(c).transform.position) : "none"));
            yield return DriveAt(c, "speed_boat", Sea, 270f, o, 30f);
            bool seated = o.Ok;
            float took = o.Seconds;
            var detail = o.Detail;
            Step("F1", "drive answered ok=" + seated + " after " + F(took));
            yield return Wait(5f);
            var boat = VehicleOf(c);
            var was = boat ? boat.transform.position : Vector3.zero;
            yield return Wait(2f);
            float far = boat ? Flat(boat.transform.position, was) : 999f;
            bool wet = boat && Physics.OverlapSphere(boat.transform.position, 1f, Physics.AllLayers, QueryTriggerInteraction.Collide).Any(x => x.GetComponentInParent<Water>());
            MapLines("F1", mark);
            Check("F1 far drive: at the wheel within 15 s, boat afloat, under 2 m drift", seated && took <= 15f && wet && far < 2f && Wheel(c),
                detail + "; drift " + F(far) + " m, in water " + wet + ", now " + Ride(c));
            yield return Wait(3f);
            Step("F3", "host boat=" + (VehicleOf(c) ? Point(VehicleOf(c).transform.position) : "none"));
            yield return Order("FA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(4f);

            // F2: the host on foot, a car 860 m away.
            yield return Settle(o);
            yield return Place(c, flat + Right * 6f, o);
            yield return ToFlat("FA", host);
            yield return Wait(15f);
            mark = log.Count;
            yield return DriveAt(host, "sports_car", Shore, 90f, o, 30f);
            detail = o.Detail;
            yield return Wait(5f);
            var car = VehicleOf(host);
            was = car ? car.transform.position : Vector3.zero;
            yield return Wait(2f);
            float fell = car ? Vector3.Distance(car.transform.position, was) : 999f;
            MapLines("F2", mark);
            Check("F2 host on foot drives 860 m: at the wheel, the car stands on the ground", o.Ok && Wheel(host) && fell < 0.5f && car.transform.position.y > 5f,
                detail + "; moved " + F(fell) + " m in 2 s, " + Ride(host));

            // F4: two to one place.
            yield return Settle(o);
            float lane = ClearYaw(flat);
            yield return Place(host, flat - ahead * 9f, o);
            yield return Place(c, flat - ahead * 9f + Right * 6f, o);
            yield return Ready(c, o);
            mark = log.Count;
            yield return St("both " + host.NetworkId + " " + c.NetworkId + " sports_car " + N(flat + ahead * 3f) + " " + F(lane));
            yield return Until(() => Wheel(host) && Wheel(c), 8f, o);
            yield return Wait(2f);
            float apart = o.Ok ? Flat(VehicleOf(host).transform.position, VehicleOf(c).transform.position) : 0f;
            MapLines("F4", mark);
            Check("F4 both drive to one place: 5.5 to 7 m apart", o.Ok && VehicleOf(host) != VehicleOf(c) && apart > 5.5f && apart < 7f,
                StSaid(mark) + "; " + F(apart) + " m; host " + Ride(host) + "; client " + Ride(c));
            yield return Order("FA", "picture", 0, null, 10f, new Outcome());

            // F5: a mode sends all three to the same place.
            yield return Settle(o);
            yield return ThreeToOne("F5", c, lane, o);

            // F6: thirteen cars on the first thirteen places, then the same three.
            yield return Settle(o);
            int[] column = { 0, 1, -1, 2, -2, 3, -3 };
            var one = P(1);
            yield return Place(host, flat - Vector3.forward * 40f, o);
            if (one != null) yield return Place(one, flat - Vector3.forward * 40f + Vector3.right * 4f, o);
            yield return Place(c, flat - Vector3.forward * 40f + Vector3.right * 8f, o);
            mark = log.Count;
            for (int i = 0; i < 13; i++)
            {
                var at = flat + Vector3.right * (column[i % 7] * 6f) - Vector3.forward * (i / 7 * 11f);
                at.y = OnGround(at).y + 0.5f;
                yield return Nw("spawn sports_car " + N(at));
                yield return Wait(0.7f);
            }
            yield return Wait(5f);
            int parked = log.Since(mark).Count(l => l.Contains("spawned sports_car") && l.Contains("true"));
            Check("F6 thirteen cars stand", parked == 13, parked + " spawned");
            yield return ThreeToOne("F6", c, 0f, o);
            yield return Nw("clear");
            yield return Settle(o);
        }

        private IEnumerator ThreeToOne(string id, ModPlayer c, float lane, Outcome o)
        {
            var host = P(0);
            var one = P(1);
            if (one == null) { Check(id + " the host has a second player", false, "none"); yield break; }
            if (id == "F5")
            {
                yield return Place(host, flat - ahead * 14f, o);
                yield return Place(one, flat - ahead * 14f - Right * 6f, o);
                yield return Place(c, flat - ahead * 14f + Right * 6f, o);
            }
            yield return Ready(c, o);
            yield return St("setrace 0 " + N(flat) + " " + N(flat) + " " + F(lane));
            int mark = log.Count;
            Ws.ModeSetting.Value = TestPacks.RaceMode;
            yield return Until(() => Wheel(host) && Wheel(one) && Wheel(c), 15f, o);
            yield return Wait(3f);
            MapLines(id, mark);
            var said = StSaid(mark);
            Check(id + " all three to one place: seated, none blocked", o.Ok && Wheel(host) && Wheel(one) && Wheel(c) && !said.Contains("blocked"),
                said + "; " + Ride(host) + "; " + Ride(one) + "; " + Ride(c));
            yield return Order("FA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return St("stop");
            yield return OnFoot(one);
        }

        // ---------------------------------------------------------------- J9

        private string BoxSaid(int from) =>
            string.Join(",", log.Since(from).Where(l => l.Contains("[" + TestPacks.New + "] box "))
                .Select(l => l.Substring(l.IndexOf("] box ", StringComparison.Ordinal) + 6).Trim()));

        private IEnumerator J9(ModPlayer c)
        {
            var o = new Outcome();
            yield return Settle(o);
            var at = Ground(Feet(c));
            var way = Vector3.right;   // the boxes are not turned, so their sides are x and z
            var things = new List<ModWorldObject>();
            int spawnMark = log.Count;
            yield return Nw("spawn beach_ball " + N(at + way * 1.5f + Vector3.up * 0.5f));
            yield return Wait(4f);
            var ball = Ws.Host.Objects.Arrivals().LastOrDefault(x => x.IsValid);
            if (ball == null) { Check("J9 the ball spawns", false, "none; " + BoxSaid(spawnMark)); yield break; }
            var start = ball.GameObject.transform.position;

            // a: the player stands behind the ball, a box 4 m beyond it on the same line.
            var rest = ball.GameObject.transform.position;
            var line = Vector3.ProjectOnPlane(rest - Body(c), Vector3.up).normalized;
            yield return Place(c, Ground(rest - line * 1.5f), o);
            yield return Ready(c, o);
            start = ball.GameObject.transform.position;
            line = Vector3.ProjectOnPlane(start - Body(c), Vector3.up).normalized;
            var centre = start + line * 4f;
            int mark = log.Count;
            yield return Nw("box " + N(centre - Vector3.up * 3f) + " 4 8 4");
            yield return Wait(0.5f);
            Step("J9", "a push from=" + Point(start) + " box=" + Point(centre));
            var trail = new List<string>();
            float t0 = Time.realtimeSinceStartup;
            yield return Push(c, () => ball.GameObject.transform.position);
            for (int i = 0; i < 16; i++)
            {
                trail.Add(F(Time.realtimeSinceStartup - t0) + " s " + F(ball.GameObject.transform.position));
                yield return Wait(0.25f);
            }
            yield return Wait(4f);
            float moved = ball.IsValid ? Vector3.Distance(ball.GameObject.transform.position, start) : 0f;
            Info("J9a ball " + string.Join("; ", trail) + "; events " + BoxSaid(mark));
            if (moved <= 0.3f) Skip("J9a the pushed ball goes in and out", "not tested: the ball moved " + F(moved) + " m");
            else Check("J9a the pushed ball: in (nil), then out", BoxSaid(mark).Contains("in ") && BoxSaid(mark).Contains("out "),
                "moved " + F(moved) + " m, ends at " + F(ball.GameObject.transform.position) + "; events " + BoxSaid(mark));
            yield return Order("J9", "picture", 0, null, 10f, new Outcome());

            // d: moved over the box and back in.
            yield return Nw("unbox");
            var clear = at + way * 12f + Vector3.up * 1f;
            yield return Nw("box " + N(clear - Vector3.up * 2f) + " 4 4 4");
            yield return Nw("move " + N(clear - way * 6f));
            yield return Wait(1.5f);
            mark = log.Count;
            yield return Nw("move " + N(clear + way * 6f));
            yield return Wait(1.5f);
            var over = BoxSaid(mark);
            yield return Nw("move " + N(clear));
            yield return Wait(1.5f);
            var text = BoxSaid(mark);
            Check("J9d moved over the box: nothing; then into it: one in", over == "" && text.Split(',').Count(s => s.StartsWith("in ")) == 1, "over: " + over + "; all: " + text);

            // b: 25 m/s through a box 0.5 m deep, ten times, well above the ground.
            yield return Nw("unbox");
            var high = at + way * 12f + Vector3.up * 30f;
            yield return Nw("box " + N(high - Vector3.up * 3f) + " 0.5 6 6");
            yield return Wait(1f);
            mark = log.Count;
            var body = ball.GameObject.GetComponentInChildren<Rigidbody>();
            // Without gravity and drag the ball can't drop under the box while the test waits.
            bool hadGravity = body && body.useGravity;
            float hadDrag = body ? body.drag : 0f;
            if (body) { body.useGravity = false; body.drag = 0f; }
            for (int i = 0; i < 10 && body; i++)
            {
                body.position = high - way * 4f;
                body.transform.position = high - way * 4f;
                body.velocity = Vector3.zero;
                yield return Wait(0.6f);
                var from = body.position;
                body.velocity = way * 25f + Vector3.up * 1.5f;
                yield return Wait(0.15f);
                var mid = body.position;
                yield return Wait(0.45f);
                Info("J9b pass " + (i + 1) + " from " + F(from) + ", 0.15 s " + F(mid) + ", 0.6 s " + F(body.position) + "; events so far " + BoxSaid(mark).Split(',').Length);
            }
            if (body) { body.useGravity = hadGravity; body.drag = hadDrag; }
            yield return Wait(1f);
            text = BoxSaid(mark);
            int ins = text.Split(',').Count(s => s.StartsWith("in ")), outs = text.Split(',').Count(s => s.StartsWith("out "));
            Check("J9b 25 m/s through 0.5 m, ten times: ten in, ten out", ins == 10 && outs == 10, ins + " in, " + outs + " out; " + text);
            Skip("J9c the joined player holds a ball into the box", "not tested: the test can't make a joined player grab");
            yield return Nw("unbox");
            yield return Nw("clear");
            yield return Settle(o);
        }

        // ---------------------------------------------------------------- TR

        private IEnumerator Trip(string name, WorldKind to, Outcome o)
        {
            o.Ok = false;
            var player = Net.LocalPlayers.FirstOrDefault();
            if (player == null) { Skip(name, "no local player"); yield break; }
            // The game's last step alone: its vote needs a click from every player, which a player without mods can't get
            // from the test. Loading on the host skips that and the cutscene.
            UnitySingleton<GameInstance>.Instance.Load(to == WorldKind.Space ? LoadScene.Space : LoadScene.WobblyIsland);
            yield return Until(() => ModWorld.Kind == to && LocalPc(0) != null && LocalPc(0).GetPlayerCharacter() != null, 180f, o);
            Check(name + " the world loads", o.Ok, ModWorld.Kind.ToString());
            if (!o.Ok) yield break;
            yield return Wait(12f);
            yield return SkipDialogs();
        }

        private IEnumerator Travel()
        {
            var o = new Outcome();
            yield return Settle(o);
            yield return ToFlat("TR", P(0));
            yield return St("setview 0 " + N(flat + Vector3.up * 9f) + " " + N(flat + ahead * 5f));
            Ws.ModeSetting.Value = TestPacks.ViewMode;
            yield return Wait(3f);
            Info("TR before: mode " + (Ws.Scheduler.ActiveMode?.Key ?? "none"));
            foreach (var leg in new[] { ("TR to Space", WorldKind.Space, "space"), ("TR back to the island", WorldKind.Island, "island") })
            {
                int mark = log.Count;
                Step("TR", leg.Item1);
                yield return Trip(leg.Item1, leg.Item2, o);
                if (!o.Ok) yield break;
                var ran = new Outcome();
                yield return Until(() => Pack(TestPacks.Steps)?.Info.State == PackState.Running && P(0) != null, 40f, ran);
                yield return St("facts");
                yield return Wait(2f);
                var lines = string.Join(" | ", log.Since(mark).Where(l => l.Contains("steps loaded") || l.Contains("steps unloading") || l.Contains("facts ")).Select(l => l.Trim()));
                Check(leg.Item1 + ": the pack starts again and world.map says " + leg.Item3,
                    ran.Ok && lines.Contains("steps loaded " + leg.Item3) && StSaid(mark).Contains("facts " + leg.Item3), lines);
                Check(leg.Item1 + ": no mode starts again by itself", Ws.Scheduler.ActiveMode == null, "mode " + (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", setting " + Ws.ModeSetting.Value);
                var back = new Outcome();
                yield return Until(() => Client() is ModPlayer c && Look(c), 90f, back);
                Check(leg.Item1 + ": the joined player is in", back.Ok, back.Ok ? F(Feet(Client())) : "not in");
                yield return Order("TR", "picture", 0, null, 10f, new Outcome());
                yield return Wait(3f);
            }
            flat = default(Vector3);
        }

        // ---------------------------------------------------------------- CC

        private IEnumerator CarCamera(ModPlayer c)
        {
            var host = P(0);
            var o = new Outcome();
            var road = new Vector3(300f, 33f, -11f);
            yield return Settle(o);
            yield return Place(host, road, o);
            yield return Place(c, road + Vector3.right * 6f, o);
            yield return Ready(c, o);
            yield return DriveAt(host, "sports_car", null, 0f, o, 8f);
            Check("CC the host is in a car on the road", o.Ok, o.Detail);
            int mark = log.Count;
            yield return St("watch " + c.NetworkId + " " + host.NetworkId);
            yield return Wait(5f);
            Step("CC", "watch-car host=" + Point(Body(host)) + " client=" + Point(Body(c)));
            yield return Order("CC", "picture", 0, null, 10f, new Outcome());
            yield return Wait(4f);
            Check("CC watching somebody in a car is accepted (the picture: see sheet)", Ws.Host.HasView(c.NetworkId), StSaid(mark));
            yield return St("own " + c.NetworkId);
            yield return Settle(o);
        }
    }
}
#endif
