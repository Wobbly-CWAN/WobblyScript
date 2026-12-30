// L1 (plan "110 launch tests", section 5.1): as many things as the settings say are spawned with the client watching. It fails
// on a disconnect, a script fault, or a thing not placed or not gone; the client's counts are judge.py's. Frame times are only
// printed. The client takes no periodic pictures from "quiet" to "resume", so that they don't cost it frames.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private int loadVehicles, loadProps;

        partial void LoadPackToo() => WriteLoadPack();

        // Before the game is hosted: the pack's counts are in its text.
        private void WriteLoadPack()
        {
            loadVehicles = Config.Bind("Test", "LoadVehicles", 32, "L1: how many vehicles are spawned.").Value;
            loadProps = Config.Bind("Test", "LoadProps", 118, "L1: how many props beside them. Vehicles count among a pack's things too.").Value;
            foreach (var field in new[] { "MaxVehicles", "MaxVehiclesAll", "MaxObjects", "MaxObjectsAll", "SpawnBurst", "SpawnsPerSecond" }) Limit(field);
            var why = TestPacks.WriteLoad(ScriptsRoot, loadVehicles, loadProps);
            Check("L1 the load pack is written for " + loadVehicles + " vehicles and " + loadProps + " props", why == null, why ?? "");
            loadWritten = why == null;
        }

        private static void WorldCount(Vector3 at, out int props, out int vehicles)
        {
            props = UnityEngine.Object.FindObjectsOfType<WorldDynamicObject>().Count(x => x && (x.transform.position - at).magnitude < 80f);
            vehicles = UnityEngine.Object.FindObjectsOfType<PlayerVehicle>().Count(x => x && (x.transform.position - at).magnitude < 80f);
        }

        // Every frame's time until done() or the limit.
        private static IEnumerator Watch(List<float> ms, Func<bool> done, float limit)
        {
            float began = Time.realtimeSinceStartup;
            do
            {
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000f);
            }
            while (!done() && Time.realtimeSinceStartup - began < limit);
        }

        private static void FrameNumbers(string window, List<float> ms)
        {
            if (ms.Count == 0) { Info("NUM l1_host_" + window + " no frames"); return; }
            var sorted = ms.OrderByDescending(x => x).ToList();
            Info("NUM l1_host_" + window + "_median_ms " + F(sorted[sorted.Count / 2]) + " loaded");
            Info("NUM l1_host_" + window + "_worst1_ms " + F(sorted.Take((sorted.Count + 99) / 100).Average()) + " loaded");
        }

        // The flattest of the places around home for a grid that size: its corner, at the height of its highest ground.
        private Vector3 GridGround(float width, float depth)
        {
            var best = home + ahead * 20f;
            float bestSpread = float.MaxValue;
            foreach (var far in new[] { 30f, 45f, 60f, 80f })
                for (int turn = 0; turn < 8; turn++)
                {
                    var centre = home + Quaternion.Euler(0f, turn * 45f, 0f) * ahead * far;
                    float low = float.MaxValue, high = float.MinValue;
                    for (int x = 0; x <= 6; x++)
                        for (int z = 0; z <= 5; z++)
                        {
                            float y = Ground(new Vector3(centre.x + width * (x / 6f - 0.5f), home.y, centre.z + depth * (z / 5f - 0.5f))).y;
                            low = Mathf.Min(low, y);
                            high = Mathf.Max(high, y);
                        }
                    if (high - low >= bestSpread) continue;
                    bestSpread = high - low;
                    best = new Vector3(centre.x - width / 2f, high + 0.5f, centre.z - depth / 2f);
                }
            Info("L1 grid " + F(width) + " x " + F(depth) + " m at " + F(best) + ", ground differs by " + F(bestSpread) + " m");
            return best;
        }

        private IEnumerator L1()
        {
            if (!loadWritten) { Check("L1 the load pack is there", false, "it wasn't written"); yield break; }
            var o = new Outcome();
            yield return NeedClient("L1", o);
            if (!o.Ok) yield break;
            var c = Client();
            Check("L1 the load pack runs", Pack(TestPacks.LoadPack)?.Info.State == PackState.Running, State(TestPacks.LoadPack));
            if (Pack(TestPacks.LoadPack)?.Info.State != PackState.Running) yield break;

            // The pack's own grid: vehicles 8 wide and 6 m apart, then balls 29 wide and 1.5 m apart.
            float width = 42f, depth = 6f * ((loadVehicles + 7) / 8) + 1.5f * Mathf.Max(0, (loadProps + 28) / 29 - 1);
            var corner = GridGround(width, depth);
            var centre = corner + new Vector3(width / 2f, 0f, depth / 2f);
            Vector3 sideA = Ground(new Vector3(centre.x, corner.y, corner.z - 12f)), sideB = Ground(new Vector3(corner.x - 12f, corner.y, centre.z));
            var mine = Ground(new Vector3(corner.x + width + 12f, corner.y, centre.z));
            TrafficOff();
            yield return Place(P(0), mine);
            yield return Place(P(1), Ground(mine + new Vector3(0f, 0f, 2f)));
            yield return Place(c, sideA, o);
            Check("L1 the client is 12 m from the grid", o.Ok, F(Feet(c)));
            yield return Ready(c, o);
            yield return Say(P(0), "load base " + N(corner));

            yield return Order("L1", "quiet", 0, null, 10f, o);
            Check("L1 the client is told to stop its pictures", o.Ok, o.Detail);
            yield return Order("L1", "picture", 0, null, 10f, o);
            Check("L1 the client is told to take the picture before", o.Ok, o.Detail);
            yield return Wait(3f);
            int props, vehicles;
            WorldCount(centre, out props, out vehicles);
            Info("L1 before: " + props + " props and " + vehicles + " vehicles within 80 m");
            var before = new List<float>();
            var during = new List<float>();
            var after = new List<float>();
            Step("L1", "before");
            yield return Watch(before, () => false, 10f);

            int from = log.Count, asked = loadVehicles + loadProps;
            const string placedMark = "load placed ";
            Func<bool> connected = () => c.IsValid;
            Step("L1", "start");
            float started = Time.realtimeSinceStartup;
            Ws.ModeSetting.Value = TestPacks.LoadKey;
            yield return Watch(during, () => !connected() || LoggedSince(from, placedMark), 10f);
            if (connected() && !LoggedSince(from, placedMark))
            {
                yield return Place(c, sideB);
                yield return Watch(during, () => !connected() || LoggedSince(from, placedMark), 180f);
            }
            else if (connected())
            {
                yield return Watch(during, () => !connected(), 10f - (Time.realtimeSinceStartup - started));
                yield return Place(c, sideB);
            }
            var line = log.Since(from).LastOrDefault(l => l.Contains(placedMark));
            var counts = line?.Substring(line.IndexOf(placedMark, StringComparison.Ordinal) + placedMark.Length).Trim().Split(' ');
            int gotV = 0, gotP = 0;
            bool said = counts != null && counts.Length == 2 && int.TryParse(counts[0], out gotV) && int.TryParse(counts[1], out gotP);
            Check("L1 every asked thing is placed", said && gotV == loadVehicles && gotP == loadProps,
                said ? gotV + " of " + loadVehicles + " vehicles, " + gotP + " of " + loadProps + " props"
                    : "no 'load placed' line; " + Ws.Host.Objects.Count + " of " + asked + " objects");
            if (said) Step("L1", "placed vehicles=" + gotV + " props=" + gotP);
            if (connected())
            {
                yield return Watch(during, () => !connected(), 5f);
                yield return Order("L1", "picture", 0, null, 10f, o);
                Check("L1 the client is told to take the picture of all", o.Ok, o.Detail);
                yield return Shot("l1-full");
                // The picture's own frame isn't the load's.
                yield return Wait(1f);
                yield return Watch(during, () => !connected(), 12f);
            }
            // Back where the count before was taken: the client counts what is around it, scenery included.
            if (connected()) yield return Place(c, sideA);
            if (connected()) yield return Watch(during, () => !connected(), 2f);
            Check("L1 the client stays connected", connected(), "gone with " + Ws.Host.Objects.Count + " objects there");
            Check("L1 no script fault: the pack runs", Pack(TestPacks.LoadPack)?.Info.State == PackState.Running, State(TestPacks.LoadPack));

            Step("L1", "stop");
            float stopped = Time.realtimeSinceStartup;
            Ws.ModeSetting.Value = "none";
            int nowProps = 0, nowVehicles = 0;
            float look = 0f;
            yield return Until(() =>
            {
                if (Ws.Host.Objects.Count != 0 || Ws.Scheduler.Objects.LeavingCount != 0 || Ws.Host.Objects.DoomedCount != 0) return false;
                if (Time.realtimeSinceStartup < look) return false;
                look = Time.realtimeSinceStartup + 0.5f;
                WorldCount(centre, out nowProps, out nowVehicles);
                return nowProps <= props && nowVehicles <= vehicles;
            }, 60f, o);
            Check("L1 back to the count before within 60 s", o.Ok,
                Ws.Host.Objects.Count + " objects, " + Ws.Scheduler.Objects.LeavingCount + " leaving, " + Ws.Host.Objects.DoomedCount
                + " doomed; " + nowProps + " props and " + nowVehicles + " vehicles within 80 m, before " + props + " and " + vehicles);
            Info("NUM l1_gone_host_s " + F(Time.realtimeSinceStartup - stopped) + " loaded");
            Step("L1", "after");
            yield return Watch(after, () => false, 10f);
            if (connected())
            {
                yield return Order("L1", "picture", 0, null, 10f, o);
                Check("L1 the client is told to take the picture after", o.Ok, o.Detail);
                yield return Wait(2f);
            }
            Step("L1", "end");
            FrameNumbers("before", before);
            FrameNumbers("during", during);
            FrameNumbers("after", after);
            if (connected())
            {
                yield return Order("L1", "resume", 0, null, 10f, o);
                Check("L1 the client is told to go on with its pictures", o.Ok, o.Detail);
            }
        }
    }
}
#endif
