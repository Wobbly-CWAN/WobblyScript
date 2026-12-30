// Stage 16: the launch session's Game Pass run (plan "110 launch tests", section 6). Stage 11 first (Stage3.cs), then G1 in a
// friends-only game of its own, G2 to G4 and G6 in an offline world, G5 (T1-8 there, then Host Tools' weather lock, which holds
// only in a hosted custom game) and G7, the log. The sections' code is stage 15's (Stage14.cs, Stage15.cs, Hosted.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator GamePassSections()
        {
            yield return Run("G1", "G1 W1 to W3 in a friends-only game", G1Hosted(), 1400f);
            if (tripped) yield break;
            yield return Guard("back to the main menu after G1", BackToMenu("G1"), 180f);

            var world = new Outcome();
            yield return Guard("G the offline world", GOfflineWorld(world), 600f);
            foreach (var row in new[]
            {
                ("G2", "G2 the body's identity", (Func<IEnumerator>)G2Body, 180f),
                ("G3", "G3 spawn, move, removal", G3Things, 600f),
                ("G4", "G4 errors", Tier1Strict, 90f),
                ("G6", "G6 every id", Tier1Sweep, 900f),
                ("G5", "G5 hour and weather", G5Sky, 1600f),     // last: it leaves the offline world and hosts
            })
            {
                yield return Run(row.Item1, row.Item2, world.Ok ? row.Item3() : NoWorld(), row.Item4);
                if (tripped) yield break;
            }
            yield return Run("G7", "G7 no exception from the three mods", G7Log(), 60f);
        }

        private IEnumerator NoWorld()
        {
            Check("the section can run", false, "the offline world isn't ready");
            yield break;
        }

        private IEnumerator G1Hosted()
        {
            hostTried = hostedOk = false;
            yield return Guard("W packs on disk", Sync(HostedPacks));
            yield return Guard("W1 the host window and the Mods page", W1(), 600f);
            if (tripped) yield break;
            if (hostedOk)
            {
                yield return Guard("W2 Host Tools' names and emotes", W2(), 90f);
                if (tripped) yield break;
                yield return Guard("W3 the host's own players can't be voted out", W3(), 90f);
            }
            else Check("W2 and W3 can run", false, "the game isn't hosted");
            if (!tripped && hostTried && !OnMainMenu) yield return Guard("W put back", PutBackHosted(), 300f);
        }

        // From the main menu to an offline world with the tier1, strict and example packs, and only those, running.
        private IEnumerator GOfflineWorld(Outcome ready)
        {
            ready.Ok = false;
            placed = false;
            far = default(Vector3);
            Ws.ModeSetting.Value = "none";
            Tier1Packs();
            var were = Ws.PackSettings.Where(p => p.Value.Value).Select(p => p.Key).ToList();
            Undo("the packs' switches", () => { foreach (var id in were) Ws.PackSettings[id].Value = true; });
            foreach (var entry in Ws.PackSettings.Values.ToList()) entry.Value = false;
            var world = new Outcome();
            yield return EnterWorld(SaveSlot.Value, world);
            Check("G the offline world loads", world.Ok);
            if (!world.Ok) yield break;
            yield return Tier1SwitchOn(ready);
            if (!ready.Ok) yield break;
            TrafficOff();
            yield return Tier1Places();
        }

        private IEnumerator G2Body()
        {
            yield return Guard("T1-0 the body's identity", Tier1Body(), 60f);
            yield return Guard("T1 where player 1 stands", Tier1Places(), 60f);     // the respawn moved it
            yield return Guard("T1-0c clothes and the body", Tier1Clothes(), 90f);
        }

        private IEnumerator G3Things()
        {
            yield return Guard("T1-1 the table", Sync(Tier1Table), 10f);
            yield return Guard("T1-3 the calls from Lua", Tier1Lua(), 240f);
            yield return Guard("clean after T1-3", Clean(), 90f);
            yield return Guard("T1-5 a mode stop and a reload", Tier1Stops(), 180f);
        }

        private IEnumerator G5Sky()
        {
            yield return Guard("T1-8 hour and weather", Tier1Sky(), 180f);
            yield return Guard("G5 clean before hosting", Clean(), 90f);
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("G5 the main menu loads", o.Ok);
            if (!o.Ok) yield break;
            yield return Wait(3f);
            hostTried = hostedOk = false;
            placed = false;
            yield return Guard("G5 packs on disk", Sync(HostedPacks));
            yield return Guard("G5 host the game", HostGame(false), 600f);
            if (tripped) yield break;
            if (hostedOk) yield return Guard("G5 the weather lock", WeatherLock(), 180f);
            else Check("G5 the weather lock can be tried", false, "the game isn't hosted");
            if (!tripped && hostTried && !OnMainMenu) yield return Guard("G5 put back", PutBackHosted(), 300f);
        }

        // Host Tools' lock on this edition doesn't stop the call: it sets the weather back twice a second.
        private IEnumerator WeatherLock()
        {
            var a = new List<string>();
            yield return Ask("weathers", "weathers", a);
            var ids = (a[0] ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double gap = Limit("WorldGapSeconds");
            Check("G5 there are two weathers", ids.Length > 1, a[0] ?? "(nothing)");
            if (ids.Length < 2 || double.IsNaN(gap)) yield break;
            float pause = (float)gap + 0.5f;

            // The control: with no lock the same call changes the weather, and it stays.
            foreach (var id in new[] { ids[1], ids[0] })
            {
                yield return Wait(pause);
                yield return Ask("set_weather " + id, "set_weather", a);
                var set = a[0];
                yield return Wait(2f);
                Check("G5 with no lock, set_weather " + id + " holds", set == "true" && Ws.Host.Weather() == Array.IndexOf(ids, id),
                    "set " + set + ", weather " + Ws.Host.Weather());
            }

            var p1 = P(0);
            var replies = new List<string>();
            Undo("Host Tools' weather lock", () => ModConsole.Execute(this, P(0), "lock weather off", (t, e) => { }));
            yield return Cmd(p1, "lock weather", replies);
            Check("G5 Host Tools' weather lock is on", replies.Any(r => r.Contains("Weather locked: ")) && Ws.Host.Weather() == 0,
                Joined(replies) + "; weather " + Ws.Host.Weather());

            yield return Wait(pause);
            int from = log.Count;
            float t0 = Time.realtimeSinceStartup;
            bool changed = false;
            ModConsole.Execute(this, p1, "cmd t1 set_weather " + ids[1], (t, e) => { });
            while (Time.realtimeSinceStartup - t0 < 2f && !(Said(from, "set_weather") != null && changed && Ws.Host.Weather() == 0))
            {
                yield return null;
                changed |= Ws.Host.Weather() == 1;
            }
            float took = Time.realtimeSinceStartup - t0;
            Info("G5 the other weather was " + (changed ? "" : "not ") + "seen; " + F(took) + " s");
            // Never seen: the loop watched the whole 2 s.
            Check("G5 set_weather answers true under the lock", Said(from, "set_weather") == "true", Said(from, "set_weather") ?? "(nothing)");
            Check("G5 the locked weather is back within 2 s", Ws.Host.Weather() == 0, "weather " + Ws.Host.Weather() + " after " + F(took) + " s");
            yield return Wait(2f);
            Check("G5 the locked weather stays", Ws.Host.Weather() == 0, "weather " + Ws.Host.Weather());

            yield return Cmd(p1, "lock weather off", replies);
            Check("G5 the weather lock is off again", replies.Any(r => r.Contains("Weather unlocked.")), Joined(replies));
        }

        private static readonly Regex LogEntry = new Regex("^\\[(Fatal|Error|Warning|Message|Info|Debug)\\s*:\\s*([^\\]]*)\\]");
        private static readonly Regex OurMods = new Regex("wobblyscript|host ?tools|moddingtoolkit|modding toolkit", RegexOptions.IgnoreCase);

        // The log file as written, from the game's start; other programs may read it while BepInEx writes.
        private static string ReadGameLog()
        {
            try
            {
                using (var stream = new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            }
            catch (IOException) { return ""; }
        }

        private IEnumerator G7Log()
        {
            string mark = "G7 mark " + DateTime.UtcNow.Ticks;
            Info(mark);
            var o = new Outcome();
            string text = "";
            float next = 0f;
            yield return Until(() =>
            {
                if (Time.realtimeSinceStartup < next) return false;
                next = Time.realtimeSinceStartup + 1f;
                return (text = ReadGameLog()).Contains(mark);
            }, 20f, o);
            var entries = new List<string>();
            foreach (var line in text.Replace("\r", "").Split('\n'))
                if (LogEntry.IsMatch(line) || entries.Count == 0) entries.Add(line);
                else entries[entries.Count - 1] += " / " + line;
            // A log that can't be read, or has none of the mod's lines, would have no exception in it either.
            bool whole = o.Ok && text.Contains("[selftest] RUN stage=16")
                && entries.Any(e => LogEntry.Match(e).Groups[2].Value.Trim() == "WobblyScript");
            Check("G7 this run's log is read, from its start", whole, entries.Count + " entries");
            if (!whole) yield break;

            var notes = new List<string>();
            var bad = new List<string>();
            foreach (var entry in entries)
            {
                if (entry.Contains("[selftest] ")) continue;
                if (entry.Contains("GetTypesFromAssembly") || entry.Contains("ReflectionTypeLoadException")) { notes.Add(entry); continue; }
                if (!entry.Contains("Exception") || !OurMods.IsMatch(entry.Replace("WobblyScriptSelfTest", ""))) continue;
                // The test packs' own errors are on purpose (G4, stage 11's crash pack), unless the game's side shows in them.
                if (entry.Contains("[ws-test-") && !entry.Contains("Il2Cpp")) continue;
                bad.Add(entry);
            }
            Info("G7 type-load notes (" + notes.Count + ")");
            foreach (var note in notes.Distinct().Take(10)) Info("G7 type-load note: " + Short300(note));
            foreach (var entry in bad.Take(10)) Info("G7 exception: " + Short300(entry));
            Check("G7 no exception from the three mods", bad.Count == 0, bad.Count + " found" + (bad.Count == 0 ? "" : ": " + Short300(bad[0])));
        }

        private static string Short300(string s) => s.Length <= 300 ? s : s.Substring(0, 300);
    }
}
