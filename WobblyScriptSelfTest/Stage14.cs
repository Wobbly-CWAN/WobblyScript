// Stage 14: spawned things, in one offline world (plan "Tier 1 calls", 5.3). T1-0 the body's identity, T1-1 the spawn table,
// T1-2 every id through the game side, T1-3 the calls from Lua, T1-4 a thing the game takes away, T1-5 nothing left after a
// mode stop, a reload or a fault, T1-8 the clock and the weather, T1-9 nothing left after the world is loaded again (and the
// clock and the weather the game saved).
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
        private bool Tier1 => stage == 14;

        // Their scripts couldn't be listed from the game's files: the sweep lists them from the spawned object.
        private static readonly string[] Unlisted = { "chess_board", "king_of_the_jungle" };

        // Scripts that give money or an unlock: the same list as gate ST1's.
        private static readonly string[] Rewards =
        {
            "MoneyBag", "RocketCar", "IceCreamScoop", "UnlockWhenEnterActionEnterExitInteract", "UnlockClothesActionInteract",
            "ActionInteractLocalReward", "ActionInteractMissionDialogReward", "MissionCommonComponentReward", "Present",
            "CrabIslandCrab", "GardenGnomeReal", "LabGlobe", "SwordStonePlatform", "PuzzleTempleGoldenBanana", "QuizMasterPrize",
            "RespawnRewardTrigger", "Chicken",
            "FishingRod", "Wardrobe",
        };

        private readonly Dictionary<string, bool> tier1Approvals = new Dictionary<string, bool>();
        private bool tier1On;
        // Where player 1 stood at the start (feet), which way it looked, and the spot 6 m in front.
        private Vector3 start, ahead, spot;

        private void Tier1Packs()
        {
            var cwan = System.IO.Path.GetDirectoryName(ScriptsRoot);
            Info("CWAN/scripts " + (System.IO.Directory.Exists(ScriptsRoot) ? "existed" : "didn't exist") + " before the test (CWAN " + cwan + ")");
            createdScripts = !System.IO.Directory.Exists(ScriptsRoot);
            wrotePacks = true;
            TestPacks.WriteTier1(ScriptsRoot);
            NoteDev();
            Ws.Rescan();
            var info = Ws.Registry.Get(TestPacks.Tier1);
            Check("T1 the tier1 pack is found", info != null && info.State != PackState.Refused, State(TestPacks.Tier1));
        }

        private IEnumerator Tier1Checks()
        {
            var ready = new Outcome();
            yield return Guard("T1 switch on", Tier1SwitchOn(ready));
            if (!ready.Ok) yield break;
            yield return Guard("T1-0 the body's identity", Tier1Body());
            var p1 = Net.LocalPlayers[0];
            TrafficOff();
            var height = HeightAboveGround(p1);
            if (height.HasValue) bodyHeight = height.Value;
            start = Feet(p1);
            ahead = Quaternion.Euler(0f, p1.Yaw ?? 0f, 0f) * Vector3.forward;
            spot = Ground(start + ahead * 6f);
            Info("T1 player at " + F(start) + ", spot " + F(spot));
            yield return Guard("T1-1 the table", Sync(Tier1Table));
            yield return Guard("T1-2 every id", Tier1Sweep(), 1500f);
            yield return Guard("T1-3 the calls from Lua", Tier1Lua(), 180f);
            yield return Guard("T1-3b refused and cancelled", Tier1Refused(), 120f);
            yield return Guard("T1-4 lost", Tier1Lost(), 180f);
            yield return Guard("T1-5 a mode stop and a reload", Tier1Stops(), 180f);
            yield return Guard("T1-8 hour and weather", Tier1Sky(), 540f);
            yield return Guard("T1-9 the world loaded again", Tier1Saves(), 300f);
            yield return Guard("T1-5 a fault", Tier1Fault(), 120f);
        }

        private IEnumerator Tier1SwitchOn(Outcome result)
        {
            var o = new Outcome();
            yield return Until(() => Ws.World.CanEdit, 30f, o);
            Check("T1 the world settings can be edited", o.Ok);
            if (!o.Ok) yield break;
            foreach (var grant in TestPacks.Tier1Grants)
            {
                var approval = Ws.Approval(TestPacks.Tier1, grant);
                tier1Approvals[grant] = approval.Value;
                approval.Value = true;
            }
            DevEntry().Value = true;
            tier1On = true;
            Ws.PackSettings[TestPacks.Tier1].Value = true;
            yield return Frames(3);
            yield return ReloadWorld(result);
            if (result.Ok) yield return Until(() => Pack(TestPacks.Tier1)?.Info.State == PackState.Running, 30f, result);
            Check("T1 the world reloads with the tier1 pack running", result.Ok, State(TestPacks.Tier1));
        }

        private void RestoreTier1()
        {
            if (Ws == null) return;
            foreach (var kv in tier1Approvals) Ws.Approval(TestPacks.Tier1, kv.Key).Value = kv.Value;
            tier1Approvals.Clear();
            if (tier1On && Ws.World.CanEdit) Ws.PackSettings[TestPacks.Tier1].Value = false;
            tier1On = false;
        }

        // The first thing below a point 30 m above it that isn't a player; the point itself when there's none.
        private static Vector3 Ground(Vector3 near)
        {
            var hits = Physics.RaycastAll(near + Vector3.up * 30f, Vector3.down, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits.OrderBy(h => h.distance))
                if (!hit.collider.GetComponentInParent<PlayerCharacter>()) return hit.point + Vector3.up * 0.1f;
            return near;
        }

        // F2: a body that can be read, and a new one after a respawn. player_respawned rests on both.
        private IEnumerator Tier1Body()
        {
            var p1 = Net.LocalPlayers[0];
            var before = Ws.Host.BodyId(p1.NetworkId);
            Check("T1-0 the host reads player 1's body", before.HasValue);
            if (!before.HasValue) yield break;
            string answer = "none";
            Ws.Host.Respawn(p1.NetworkId, null, null, why => answer = why ?? "done");
            var o = new Outcome();
            yield return Until(() => answer != "none" && Ws.Host.BodyId(p1.NetworkId) is int now && now != before.Value, 30f, o);
            Check("T1-0 a respawn gives a new body", o.Ok, "answer " + answer + ", before " + before + ", now " + Ws.Host.BodyId(p1.NetworkId));
            yield return Wait(3f);
        }

        private void Tier1Table()
        {
            var rows = SpawnTable.All;
            Check("T1-1 world objects are available", Ws.Host.ObjectsAvailable);
            Check("T1-1 212 rows: 131 props and 81 vehicles",
                rows.Count == 212 && rows.Count(r => r.Kind == SpawnRow.PropKind) == 131 && rows.Count(r => r.Kind == SpawnRow.VehicleKind) == 81,
                rows.Count + " rows, " + rows.Count(r => r.Kind == SpawnRow.PropKind) + " props");
            var unknown = rows.GroupBy(r => r.Id).Where(g => !g.Any(r => Ws.Host.PrefabKnown(r.Prefab))).Select(g => g.Key).ToList();
            Info("T1-1 ids this game version lacks (" + unknown.Count + "): " + string.Join(" ", unknown));
            Check("T1-1 every id but the two unverified is known", unknown.All(id => Unlisted.Contains(id)), string.Join(" ", unknown));
            Num("t1_known_ids", rows.Select(r => r.Id).Distinct().Count() - unknown.Count);
        }

        // Straight through the game side, so no permission or cap is in the way. A blocked one is tried again: traffic or the
        // thing before may still be there.
        private IEnumerator Tier1Sweep()
        {
            var failed = new List<string>();
            var blocked = new List<string>();
            int ok = 0;
            var ids = SpawnTable.All.GroupBy(r => r.Id).Select(g => g.FirstOrDefault(r => Ws.Host.PrefabKnown(r.Prefab)))
                .Where(r => r.Id != null).ToList();
            foreach (var row in ids)
            {
                string why = null;
                float began = Time.realtimeSinceStartup;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    if (attempt > 0) yield return Wait(2f);
                    why = null;
                    var place = attempt == 0 ? spot : Ground(start + ahead * (6f + 12f * attempt));
                    long key = Ws.Host.SpawnObject(row, place.x, place.y, place.z, 0f, false, w => why = w ?? "ok");
                    var o = new Outcome();
                    yield return Until(() => why != null, 30f, o);
                    if (!o.Ok) why = "timeout";
                    if (why == "ok")
                    {
                        yield return null;
                        var at = Ws.Host.ObjectPosition(key);
                        if (!at.HasValue) why = "gone at once";
                        else if (Flat(new Vector3((float)at.Value.X, (float)at.Value.Y, (float)at.Value.Z), place) > 8f)
                            why = "arrived at " + F(new Vector3((float)at.Value.X, (float)at.Value.Y, (float)at.Value.Z));
                        else if (Unlisted.Contains(row.Id)) ListScripts(row.Id);
                    }
                    var gone = new Outcome();
                    yield return Until(() => Ws.Host.RemoveObject(key), 10f, gone);
                    if (!gone.Ok) why = "not removed";
                    if (why != "blocked") break;
                }
                Info("T1-2 " + row.Id + " " + why + " " + F((Time.realtimeSinceStartup - began) * 1000f) + " ms");
                if (why == "ok") ok++;
                else if (why == "blocked") blocked.Add(row.Id);
                else failed.Add(row.Id + " (" + why + ")");
            }
            yield return Wait(2f);
            Num("t1_sweep_ok", ok);
            Info("T1-2 blocked (" + blocked.Count + "): " + string.Join(" ", blocked));
            Info("T1-2 failed (" + failed.Count + "): " + string.Join(", ", failed));
            Check("T1-2 nothing failed but the two unverified ids", failed.All(f => Unlisted.Any(id => f.StartsWith(id + " ", StringComparison.Ordinal))),
                ok + " of " + ids.Count + " ok, " + blocked.Count + " blocked; failed: " + string.Join(", ", failed));
            Check("T1-2 nothing stayed blocked", blocked.Count == 0, string.Join(" ", blocked));
            Check("T1-2 nothing is left to delete", Ws.Host.Objects.DoomedCount == 0 && Ws.Host.Objects.Count == 0,
                Ws.Host.Objects.DoomedCount + " doomed, " + Ws.Host.Objects.Count + " entries");
        }

        // The object in the hand of the sweep is the only one there is.
        private static void ListScripts(string id)
        {
            var go = Ws.Host.Objects.Arrivals().FirstOrDefault()?.GameObject;
            if (go == null) { Check("T1-2 " + id + "'s scripts can be listed", false, "no object"); return; }
            var names = new List<string>();
            foreach (var script in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null) names.Add(Edition.ScriptName(script));
            Info("T1-2 scripts of " + id + ": " + string.Join(" ", names.Distinct().OrderBy(n => n, StringComparer.Ordinal)));
            Check("T1-2 " + id + " gives no money or unlock", !names.Any(n => Rewards.Contains(n)), string.Join(" ", names.Where(n => Rewards.Contains(n))));
        }

        // ---------------------------------------------------------------- from Lua

        private static string N(Vector3 v) =>
            v.x.ToString("0.###", CultureInfo.InvariantCulture) + " " + v.y.ToString("0.###", CultureInfo.InvariantCulture) + " "
            + v.z.ToString("0.###", CultureInfo.InvariantCulture);

        private IEnumerator T(string words)
        {
            var replies = new List<string>();
            yield return Cmd(Net.LocalPlayers[0], "cmd t1 " + words, replies);
        }

        // The words after "t1 <what> " in the last such log line since from; null when there's none.
        private string Said(int from, string what)
        {
            var key = "] t1 " + what + " ";
            var line = log.Since(from).LastOrDefault(l => l.Contains(key));
            return line?.Substring(line.LastIndexOf(key, StringComparison.Ordinal) + key.Length).Trim();
        }

        private IEnumerator Expect(int from, string what, string wanted, string check)
        {
            var o = new Outcome();
            yield return Until(() => Said(from, what) != null, 15f, o);
            var said = Said(from, what);
            Check(check, said == wanted, "t1 " + what + " " + (said ?? "(nothing)"));
        }

        // Spawns through the command and waits for done; true when it reported ok.
        private IEnumerator Put(string name, string id, Vector3 at, bool fixedInPlace, string check)
        {
            int from = log.Count;
            yield return T("spawn " + name + " " + id + " " + N(at) + (fixedInPlace ? " fixed" : ""));
            yield return Expect(from, "done " + name, "true nil", check);
        }

        private Vector3? Where(int from, string name)
        {
            var words = Said(from, "state " + name)?.Replace(',', '.').Split(' ');
            if (words == null || words.Length != 4 || words[0] != "true") return null;
            var v = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(words[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            return new Vector3(v[0], v[1], v[2]);
        }

        private Vector3 Beside(float side, float further = 0f) =>
            Ground(spot + Vector3.Cross(Vector3.up, ahead) * side + ahead * further);

        private IEnumerator Tier1Lua()
        {
            yield return Put("ball", "beach_ball", Beside(-3f), false, "T1-3 a loose beach ball is put down");
            yield return Put("flag", "flag", Beside(0f), true, "T1-3 a fixed flag is put down");
            yield return Put("cart", "golf_cart", Beside(5f), false, "T1-3 a golf cart is put down");

            var to = Beside(0f, 10f);
            int from = log.Count;
            yield return T("move flag " + N(to));
            yield return Expect(from, "move flag", "true", "T1-3 the flag moves");
            yield return T("state flag");
            var at = Where(from, "flag");
            Check("T1-3 the flag is at its new place", at.HasValue && Flat(at.Value, to) < 1.5f,
                at.HasValue ? F(at.Value) + ", wanted " + F(to) : Said(from, "state flag"));

            foreach (var (words, wanted) in new[]
            {
                ("fix ball", "true"), ("loosen ball", "true"), ("loosen flag", "true"), ("fix flag", "true"),
                ("fix cart", "false not for vehicles"),
            })
            {
                from = log.Count;
                yield return T(words);
                yield return Expect(from, words, wanted, "T1-3 " + words);
            }
            from = log.Count;
            yield return T("move cart " + N(Beside(5f, 6f)));
            yield return Expect(from, "move cart", "true", "T1-3 the golf cart moves");

            int known = SpawnTable.All.Where(r => Ws.Host.PrefabKnown(r.Prefab)).Select(r => r.Id).Distinct().Count();
            from = log.Count;
            yield return T("count");
            yield return Expect(from, "count", "3 " + known, "T1-3 world.objects and world.spawnables count");

            foreach (var name in new[] { "ball", "flag", "cart" })
            {
                from = log.Count;
                yield return T("remove " + name);
                yield return Expect(from, "remove " + name, "true", "T1-3 the " + name + " is removed");
                yield return Expect(from, "gone", (name == "ball" ? "beach_ball" : name == "cart" ? "golf_cart" : "flag") + " removed", "T1-3 object_gone for the " + name);
            }

            // Eight vehicles at once: the ninth is one too many. Eight props at once: the ninth is too soon.
            yield return Wait(5f);
            from = log.Count;
            yield return T("many golf_cart 9 " + N(Beside(-16f, 8f)));
            yield return Expect(from, "many golf_cart", "8 too many", "T1-3 the ninth vehicle is refused");
            yield return Wait(10f);
            var carts = Kept();
            yield return T("clear");
            yield return NothingLeft("T1-3 the golf carts of the cap test are gone", carts);
            yield return Wait(5f);
            from = log.Count;
            yield return T("many beach_ball 9 " + N(Beside(-16f, 4f)));
            yield return Expect(from, "many beach_ball", "8 too fast", "T1-3 the ninth spawn at once is refused");
            yield return Wait(5f);
            var balls = Kept();
            from = log.Count;
            yield return T("clear");
            yield return Expect(from, "cleared", "0", "T1-3 all are cleared");
            yield return NothingLeft("T1-3 the balls of the rate test are gone", balls);
        }

        // done says failed without a loaded square and blocked on a player; a spawn removed on its way never shows up.
        private IEnumerator Tier1Refused()
        {
            var away = new Vector3(-start.x, 0f, -start.z);
            away = away.magnitude < 1f ? Vector3.right : away.normalized;
            int from = log.Count;
            yield return T("spawn nowhere beach_ball " + N(start + away * 600f));
            yield return Expect(from, "done nowhere", "false failed", "T1-3b no loaded square: done says failed");

            from = log.Count;
            yield return T("spawn onme golf_cart " + N(Feet(Net.LocalPlayers[0])));
            yield return Expect(from, "done onme", "false blocked", "T1-3b on a player: done says blocked");

            foreach (var id in new[] { "beach_ball", "golf_cart" })
            {
                int near = NamesNear(spot).Count;
                from = log.Count;
                yield return T("at_once x " + id + " " + N(Beside(-3f)));
                yield return Expect(from, "at_once x", "true", "T1-3b a " + id + " removed in the call that spawned it");
                yield return Wait(5f);
                Check("T1-3b the removed " + id + " never arrives", Said(from, "done x") == null && NamesNear(spot).Count == near,
                    "done: " + (Said(from, "done x") ?? "none") + "; near " + NamesNear(spot).Count + ", was " + near);
            }
            var game = Ws.Host.Objects;
            Check("T1-3b nothing is left", game.Count == 0 && game.DoomedCount == 0 && Ws.Scheduler.Objects.Count == 0 && Ws.Scheduler.Objects.LeavingCount == 0,
                game.Count + " entries, " + game.DoomedCount + " doomed, " + Ws.Scheduler.Objects.Count + " live, " + Ws.Scheduler.Objects.LeavingCount + " leaving");
        }

        private IEnumerator Tier1Lost()
        {
            var p1 = Net.LocalPlayers[0];
            yield return Put("far", "beach_ball", Beside(0f), false, "T1-4 a ball to leave behind");
            var away = new Vector3(-start.x, 0f, -start.z);
            away = away.magnitude < 1f ? Vector3.right : away.normalized;
            yield return Put("farflag", "flag", Beside(2f), true, "T1-4 a fixed flag to leave behind");
            int from = log.Count;
            yield return T("state far");
            yield return Until(() => Said(from, "state far") != null, 15f, new Outcome());
            Check("T1-4 the ball is still there before the player leaves", Where(from, "far").HasValue, Said(from, "state far"));
            bool Lost(string id) => log.Since(from).Any(l => l.Contains("] t1 gone " + id + " lost"));
            yield return Place(p1, start + away * 600f + Vector3.up * 5f);
            var o = new Outcome();
            yield return Until(() => Lost("beach_ball") && Lost("flag"), 30f, o);
            Check("T1-4 the loose ball left 600 m behind is lost", Lost("beach_ball"), Said(from, "gone") ?? "nothing in 30 s");
            Check("T1-4 the fixed flag left 600 m behind is lost", Lost("flag"), Said(from, "gone") ?? "nothing in 30 s");
            yield return Place(p1, start);
            yield return Wait(5f);
        }

        // ---------------------------------------------------------------- nothing left

        private static List<ModWorldObject> Kept() => Ws.Host.Objects.Arrivals();

        private IEnumerator NothingLeft(string check, List<ModWorldObject> kept)
        {
            yield return Wait(2f);
            var objects = Ws.Scheduler.Objects;
            var game = Ws.Host.Objects;
            int alive = kept.Count(k => k.IsValid);
            Check(check, kept.Count > 0 && alive == 0 && objects.Count == 0 && objects.LeavingCount == 0 && game.Count == 0 && game.DoomedCount == 0,
                kept.Count + " were there, " + alive + " still valid, " + objects.Count + " live, " + objects.LeavingCount + " leaving, "
                + game.Count + " entries, " + game.DoomedCount + " doomed");
        }

        private IEnumerator TwoThings(string prefix, string check)
        {
            yield return Put(prefix + "ball", "beach_ball", Beside(-3f), false, check + ": the ball");
            yield return Put(prefix + "cart", "golf_cart", Beside(5f), false, check + ": the golf cart");
        }

        private IEnumerator Tier1Stops()
        {
            yield return T("base " + N(Beside(-3f)));
            int from = log.Count;
            Ws.ModeSetting.Value = TestPacks.Tier1Mode;
            yield return Expect(from, "done modeball", "true nil", "T1-5 the mode's ball");
            yield return Expect(from, "done modecart", "true nil", "T1-5 the mode's golf cart");
            var kept = Kept();
            Ws.ModeSetting.Value = "none";
            yield return NothingLeft("T1-5 a mode stop leaves nothing", kept);

            yield return TwoThings("r", "T1-5 before ws reload");
            kept = Kept();
            var replies = new List<string>();
            yield return Typed("ws reload", replies);
            yield return NothingLeft("T1-5 ws reload leaves nothing", kept);
            var o = new Outcome();
            yield return Until(() => Pack(TestPacks.Tier1)?.Info.State == PackState.Running, 10f, o);
            Check("T1-5 the pack runs again after ws reload", o.Ok, State(TestPacks.Tier1));
        }

        private static List<string> NamesNear(Vector3 at) =>
            UnityEngine.Object.FindObjectsOfType<WorldDynamicObject>().Where(w => w != null && (w.transform.position - at).magnitude < 20f)
                .Select(w => w.gameObject.name).ToList();

        // Sends a command and returns the words of its answer; null when none came.
        private IEnumerator Ask(string words, string what, List<string> answer)
        {
            answer.Clear();
            int from = log.Count;
            yield return T(words);
            var o = new Outcome();
            yield return Until(() => Said(from, what) != null, 15f, o);
            answer.Add(Said(from, what));
        }

        private static double? Number(string words) =>
            double.TryParse(words?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        private static bool Near(double? a, double? b) =>
            a.HasValue && b.HasValue && Math.Min(Math.Abs(a.Value - b.Value), 24 - Math.Abs(a.Value - b.Value)) <= 0.25;

        // The game's own clock and weather through the calls: read, set, read back, the limit on new days (the day number is read
        // from the game), every weather, and both put back when a mode that asked for it ends. The pack may change each once in
        // 10 s. The world is left two days on.
        private IEnumerator Tier1Sky()
        {
            var a = new List<string>();
            yield return Ask("hour", "hour", a);
            var before = Number(a[0]);
            Check("T1-8 the hour reads", before >= 0 && before < 24, a[0] ?? "(nothing)");
            yield return Ask("weathers", "weathers", a);
            var ids = (a[0] ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Info("T1-8 weather ids: " + string.Join(" ", ids));
            Check("T1-8 there are weathers", ids.Length > 1, ids.Length.ToString());
            yield return Ask("weather", "weather", a);
            var weather = a[0];
            Check("T1-8 the weather reads", ids.Contains(weather), weather ?? "(nothing)");
            if (!before.HasValue || ids.Length < 2) yield break;

            int Today() => DayNightCycle.Instance.GetDayNum();
            var world = Ws.Scheduler.World;
            world.DayAt = double.NegativeInfinity;
            int day0 = Today();
            yield return Ask("set_hour 11", "set_hour", a);
            Check("T1-8 the hour is set", a[0] == "true", a[0] ?? "(nothing)");

            yield return Wait(10.5f);
            yield return Ask("set_hour 10", "set_hour", a);
            Check("T1-8 the hour is turned back", a[0] == "true", a[0] ?? "(nothing)");
            yield return Ask("hour", "hour", a);
            Check("T1-8 the hour reads back", Near(Number(a[0]), 10), a[0] ?? "(nothing)");
            yield return Wait(1f);
            Check("T1-8 turning the clock back starts no day", Today() == day0, "day " + day0 + ", now " + Today());

            yield return Wait(10.5f);
            yield return Ask("set_hour 1", "set_hour", a);
            Check("T1-8 the hour is set past midnight", a[0] == "true", a[0] ?? "(nothing)");
            yield return Wait(1f);
            Check("T1-8 past midnight is one day, not two", Today() == day0 + 1, "day " + day0 + ", now " + Today());

            yield return Wait(10.5f);
            yield return Ask("set_hour 23.9", "set_hour", a);
            var late = a[0];
            yield return Ask("set_hour 13", "set_hour", a);
            var noon = a[0];
            yield return Ask("set_hour 7", "set_hour", a);
            Check("T1-8 no way back to the evening inside the 10 minutes", late == "false too soon" && noon == "false too soon",
                (late ?? "(nothing)") + ", " + (noon ?? "(nothing)"));
            Check("T1-8 the morning is still allowed", a[0] == "true", a[0] ?? "(nothing)");
            yield return Wait(1f);
            Check("T1-8 the refused calls started no day", Today() == day0 + 1, "day " + day0 + ", now " + Today());

            world.DayAt = double.NegativeInfinity;
            yield return Wait(10.5f);
            yield return Ask("set_hour 23.97", "set_hour", a);
            Check("T1-8 the hour is set just before midnight", a[0] == "true", a[0] ?? "(nothing)");
            yield return Wait(6f);
            double seen = Time.unscaledTimeAsDouble - world.DayAt;
            Check("T1-8 the game's own midnight is seen", Today() == day0 + 2 && seen < 7,
                "day " + day0 + ", now " + Today() + ", seen " + seen + " s ago");
            yield return Wait(5f);
            yield return Ask("set_hour 23.9", "set_hour", a);
            Check("T1-8 the evening is refused after that midnight", a[0] == "false too soon", a[0] ?? "(nothing)");
            yield return Ask("set_hour 0.5", "set_hour", a);
            Check("T1-8 an hour past midnight is allowed", a[0] == "true", a[0] ?? "(nothing)");

            yield return Wait(10.5f);
            yield return Ask("hour", "hour", a);
            var kept = Number(a[0]);
            if (!kept.HasValue) yield break;
            var other = ids.First(i => i != weather);
            yield return Ask("sky " + ((kept.Value + 1) % 24).ToString("0.###", CultureInfo.InvariantCulture) + " " + other, "sky", a);
            int from = log.Count;
            Ws.ModeSetting.Value = TestPacks.Tier1 + ":sky";
            yield return Expect(from, "skyhour", "true", "T1-8 the mode sets the hour");
            yield return Expect(from, "skyweather", "true", "T1-8 the mode sets the weather");
            yield return Wait(2f);
            from = log.Count;
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            yield return Ask("hour", "hour", a);
            var after = Number(a[0]);
            Check("T1-8 the mode's end puts the hour back", Near(after, kept), "was " + kept + ", now " + a[0]);
            yield return Ask("weather", "weather", a);
            Check("T1-8 the mode's end puts the weather back", a[0] == weather, "was " + weather + ", now " + a[0]);
            Check("T1-8 the restore started no day", Today() == day0 + 2, "day " + day0 + ", now " + Today());

            foreach (var id in ids)
            {
                yield return Wait(10.5f);
                yield return Ask("set_weather " + id, "set_weather", a);
                var set = a[0];
                yield return Wait(1f);
                yield return Ask("weather", "weather", a);
                Check("T1-8 weather " + id, set == "true" && a[0] == id, "set " + set + ", reads " + a[0]);
            }
        }

        // Nothing spawned is in a save: the world loaded again has only what it had before.
        private IEnumerator Tier1Saves()
        {
            yield return Wait(2f);
            var before = NamesNear(spot);
            yield return TwoThings("s", "T1-9 before the reload");
            var kept = Kept();
            var names = kept.Where(k => k.IsValid).Select(k => k.GameObject.name).ToList();
            var during = NamesNear(spot);
            var a = new List<string>();
            yield return Ask("hour", "hour", a);
            var hour = a[0];
            yield return Ask("weather", "weather", a);
            var weather = a[0];
            var o = new Outcome();
            yield return ReloadWorld(o);
            if (o.Ok) yield return Until(() => Pack(TestPacks.Tier1)?.Info.State == PackState.Running, 30f, o);
            Check("T1-9 the world is loaded again", o.Ok, State(TestPacks.Tier1));
            if (!o.Ok) yield break;
            yield return Place(Net.LocalPlayers[0], start);
            yield return Wait(10f);
            // The game saves both in the world's slot itself; the clock has run on since.
            yield return Ask("hour", "hour", a);
            Info("T1-9 hour before the reload " + hour + ", after " + a[0]);
            yield return Ask("weather", "weather", a);
            Info("T1-9 weather before the reload " + weather + ", after " + a[0]);
            Check("T1-9 the weather is the saved one", weather != null && a[0] == weather, weather + " then " + a[0]);
            yield return NothingLeft("T1-9 no handle is left after the reload", kept);
            Check("T1-9 no entry is left", Ws.Host.Objects.Count == 0, Ws.Host.Objects.Count.ToString());
            var after = NamesNear(spot);
            var more = names.Distinct().Where(n => after.Count(a => a == n) > before.Count(b => b == n)).ToList();
            Check("T1-9 nothing spawned is back in the world",
                names.Count == 2 && names.All(n => during.Count(d => d == n) > before.Count(b => b == n)) && more.Count == 0,
                "spawned " + string.Join(", ", names) + "; seen while there: " + string.Join(", ", during) + "; more than before: " + string.Join(", ", more));
        }

        private IEnumerator Tier1Fault()
        {
            yield return TwoThings("f", "T1-5 before the fault");
            var kept = Kept();
            yield return T("fault");
            var o = new Outcome();
            yield return Until(() => Ws.Registry.Get(TestPacks.Tier1).State == PackState.Faulted, 15f, o);
            Check("T1-5 five errors fault the pack", o.Ok, State(TestPacks.Tier1));
            yield return NothingLeft("T1-5 a fault leaves nothing", kept);
        }
    }
}
