// The launch session's section runner (plan "110 launch tests", section 2): [Test] Only, the SECTION lines, the clean-up
// between sections, the ready wait, and the limits read from the mod that is loaded.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        /// <summary>Every section id of the session, built or not: what [Test] Only may name.</summary>
        private static readonly string[] SectionIds =
        {
            "T1-0", "T1-0c", "T1-1", "T1-2", "T1-3", "T1-3b", "T1-4", "T1-5", "T1-5f", "T1-6", "T1-7", "T1-8", "T1-9",
            "T1-10", "T1-11", "T1-12", "T1-13",
            "W1", "W2", "W3", "J0", "J1", "J2", "J3", "J4", "J5", "J6", "J7", "J8", "LH", "NA", "NS", "NT", "NM", "DR", "CA", "SV", "FA", "J9", "TR", "CC", "PO",
            "V1", "V2", "V2b", "V3", "V4", "V5", "V6", "V7", "V8", "V9", "V10", "L1", "Z",
            "G1", "G2", "G3", "G4", "G5", "G6", "G7",
        };

        private readonly HashSet<string> only = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> ran = new HashSet<string>(StringComparer.Ordinal);
        private bool stopSeen;

        private void BindOnly(string value)
        {
            foreach (var id in value.Split(',').Select(s => s.Trim()).Where(s => s != "")) only.Add(id);
        }

        private bool Asked(string id) => only.Count == 0 || only.Contains(id);

        /// <summary>False, with a FAIL, when Only names an id that is none: nothing may load then.</summary>
        private bool OnlyIsKnown()
        {
            var unknown = only.Where(id => !SectionIds.Contains(id)).ToList();
            if (unknown.Count > 0) Check("[Test] Only names sections", false, "unknown: " + string.Join(",", unknown));
            return unknown.Count == 0;
        }

        /// <summary>At the end of the run: a section that was asked for and never started is a FAIL.</summary>
        private void AskedRan()
        {
            foreach (var id in only.Where(id => !ran.Contains(id)).OrderBy(id => id, StringComparer.Ordinal))
                Check("SECTION " + id + " was asked and ran", false, "it never started in this run");
        }

        private static string DriverStop => Path.Combine(Paths.GameRootPath, "CWAN", "ws-twopc-stop");

        private IEnumerator Run(string id, string name, IEnumerator body, float limit)
        {
            if (!Asked(id)) { Info("SECTION " + id + " not asked"); yield break; }
            ran.Add(id);
            stopSeen = stopSeen || File.Exists(DriverStop);
            if (stopSeen && id != "Z") { Check("SECTION " + id + " ran", false, "the driver's stop file"); yield break; }
            int pass = Passed, fail = Failed, skip = Skipped;
            float began = Time.realtimeSinceStartup;
            Info("SECTION " + id + " start utc=" + DateTime.UtcNow.ToString("HHmmss.fff", CultureInfo.InvariantCulture));
            yield return Guard(name, body, limit);
            if (Passed == pass && Failed == fail && Skipped == skip) Check(id + " checked something", false, "nothing was checked");
            yield return Guard("clean after " + id, Clean(), 90f);
            Info("SECTION " + id + " end pass=" + (Passed - pass) + " fail=" + (Failed - fail) + " skip=" + (Skipped - skip)
                + " s=" + (Time.realtimeSinceStartup - began).ToString("0", CultureInfo.InvariantCulture));
        }

        // Never checks: what it can't clean is logged, and the next section's own ready wait decides.
        private IEnumerator Clean()
        {
            if (Ws == null || OnMainMenu) yield break;
            Ws.ModeSetting.Value = "none";
            if (Pack(TestPacks.Tier1)?.Info.State == PackState.Running)
            {
                yield return T("unarea");
                yield return T("clear");
            }
            var replies = new List<string>();
            var p1 = Net.LocalPlayers.FirstOrDefault();
            if (p1 == null) yield break;
            if (Pack("votekick")?.Info.State == PackState.Running) yield return Cmd(p1, "cmd votecancel", replies);
            if (Pack("ws-test-vote")?.Info.State == PackState.Running) yield return Cmd(p1, "cmd tvotecancel", replies);
            var o = new Outcome();
            yield return Until(() => Ws.Host.Objects.Count == 0, 10f, o);
            if (!o.Ok) Info("CLEAN " + Ws.Host.Objects.Count + " objects are left");
            foreach (var p in Net.LocalPlayers.ToList())
            {
                var pc = Pc(p);
                var seat = SeatOf(pc);
                if (seat) seat.RequestExit(pc);
                yield return GetUp(p, "CLEAN");
            }
            yield return Until(() => Net.LocalPlayers.All(p => p.IsSeated != true), 10f, o);
            if (!o.Ok) Info("CLEAN a player is still seated");
            if (!placed) yield break;
            if (Flat(Feet(p1), start) > 1f) yield return Place(p1, start);
            var p2 = P(1);
            if (p2 != null && far != default(Vector3)) yield return Place(p2, far);
        }

        /// <summary>A body, not dead, seated or knocked out, and under 0.3 m moved in a second, two seconds in a row.</summary>
        private IEnumerator Ready(ModPlayer p, Outcome o)
        {
            float t0 = Time.realtimeSinceStartup;
            int good = 0;
            while (good < 2 && Time.realtimeSinceStartup - t0 < 20f)
            {
                yield return GetUp(p, "ready wait");
                var from = Body(p);
                float second = Time.realtimeSinceStartup;
                bool ok = true;
                while (Time.realtimeSinceStartup - second < 1f)
                {
                    ok &= Pc(p) && Pc(p).GetPlayerCharacter() && p.IsDead == false && p.IsSeated == false && p.IsKnockedOut == false
                        && (Body(p) - from).magnitude < 0.3f;
                    yield return null;
                }
                good = ok ? good + 1 : 0;
            }
            o.Ok = good >= 2;
            o.Detail = "dead " + p.IsDead + ", seated " + p.IsSeated + ", knocked out " + p.IsKnockedOut + ", at " + F(Body(p));
        }

        // A number of WobblyScript.Core.Limits, read from the mod that is loaded: a const named in this code would be the one of
        // the build this test was compiled against. NaN, and a FAIL, when the mod has no such field.
        private static double Limit(string field)
        {
            var f = typeof(Limits).GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) { Check("LIMIT " + field + " is in Limits", false, "the loaded mod has no such limit"); return double.NaN; }
            double value = Convert.ToDouble(f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null), CultureInfo.InvariantCulture);
            Info("LIMIT " + field + "=" + F(value));
            return value;
        }
    }
}
