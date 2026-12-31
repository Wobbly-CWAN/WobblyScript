// Stage 9 is stage 8 plus Tag (plan "Tag and the core API it needs", sections 8 and 9): its rows in the host window and on the
// world page, the free spots, the reach distances, rounds with two and more local players, what a tag, a death, paint and the
// mode switch do to the colours, and the settings. Every check says what it measured. Timed steps wait for a state.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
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
        private static readonly Color Green = new Color(0.1f, 1f, 0.1f, 1f);

        // What has to go back, newest first. Run at the section's end, and by Restore when the run ends early.
        private readonly List<(string What, Action Undo)> tagUndo = new List<(string, Action)>();

        // From here the roles changed last: a "tag-ready" line after it says the waits are over.
        private int tagMark;
        // The body's height above the feet, measured in T2.
        private float bodyHeight = 1f;
        // Where player 1 stood when the section began (feet), and the free spot farthest from it.
        private Vector3 home, far;
        private string clothesBefore, clothesTwo;
        // What each player's save says they wear, from before Tag; and player 2's clothes themselves, for the undo.
        private string savedOne, savedTwo;
        private PlayerClothesData dataTwo;
        // The log's length before anything could touch an outfit.
        private int outfitMark;

        private static ModPlayer P(int i) => Net.LocalPlayers.Count > i ? Net.LocalPlayers[i] : null;

        private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static string F(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

        private static string F(Color c) => "(" + F(c.r) + ", " + F(c.g) + ", " + F(c.b) + ")";

        private static Vector3 Body(ModPlayer p) => p?.Position ?? new Vector3(float.NaN, float.NaN, float.NaN);

        private Vector3 Feet(ModPlayer p) => Body(p) - Vector3.up * bodyHeight;

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static PlayerController Pc(ModPlayer p) => p == null ? null : ModInterop.As<PlayerController>(p.GameController);

        private static CharacterCustomize Look(ModPlayer p)
        {
            var pc = Pc(p);
            var character = pc ? pc.GetPlayerCharacter() : null;
            var customize = character ? character.GetPlayerCharacterCustomize() : null;
            return customize && customize.GetDefaultMaterial() ? customize : null;
        }

        private static Color DefaultColour(CharacterCustomize c) => c.GetDefaultMaterial().GetColor(CharacterCustomize._TintID);

        // The colour the game was last told: the target at once, while the fade takes a second.
        private static Color Told(ModPlayer p)
        {
            var c = Look(p);
            return c ? c.GetCharacterColor() : Color.clear;
        }

        // The colour on the mesh itself.
        private static Color Shown(ModPlayer p)
        {
            var c = Look(p);
            var mesh = c ? c.GetSkinnedMeshRenderer() : null;
            if (!mesh) return Color.clear;
            var block = new MaterialPropertyBlock();
            mesh.GetPropertyBlock(block);
            // The game puts a colour in the block with the first change; until then it's empty, and the material's own shows.
            var painted = block.GetColor(CharacterCustomize._TintID);
            return painted == Color.clear && mesh.sharedMaterial ? mesh.sharedMaterial.GetColor(CharacterCustomize._TintID) : painted;
        }

        private static bool Near(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) <= 0.02f && Mathf.Abs(a.g - b.g) <= 0.02f && Mathf.Abs(a.b - b.b) <= 0.02f;

        private static bool IsGreen(ModPlayer p) => Near(Told(p), Green);

        private static bool IsDefault(ModPlayer p)
        {
            var c = Look(p);
            return c && Near(c.GetCharacterColor(), DefaultColour(c));
        }

        private static string Colours(ModPlayer p)
        {
            var c = Look(p);
            return c ? "told " + F(c.GetCharacterColor()) + ", mesh " + F(Shown(p)) + ", default " + F(DefaultColour(c)) : "no body";
        }

        // Until, that also keeps the wait's longest frame: a time limit allows two of them, one to act in and one to see it in.
        private float slowFrame;

        private IEnumerator Timed(Func<bool> cond, float timeout, Outcome o)
        {
            slowFrame = Time.unscaledDeltaTime;
            float start = Time.realtimeSinceStartup;
            while (!(o.Ok = cond()) && Time.realtimeSinceStartup - start <= timeout)
            {
                yield return null;
                slowFrame = Mathf.Max(slowFrame, Time.unscaledDeltaTime);
            }
            o.Seconds = Time.realtimeSinceStartup - start;
        }

        private string Within(float seconds, float limit) =>
            F(seconds) + " s, limit " + F(limit) + " s and two frames (longest " + F(slowFrame) + " s)";

        private void Undo(string what, Action a) => tagUndo.Add((what, a));

        private void RestoreTag()
        {
            for (int i = tagUndo.Count - 1; i >= 0; i--)
            {
                try { tagUndo[i].Undo(); }
                catch (Exception e) { Info("NOTE undoing " + tagUndo[i].What + " failed: " + e.GetType().Name + ": " + e.Message); }
            }
            tagUndo.Clear();
        }

        // ---------------------------------------------------------------- settings

        private static ConfigDefinition SettingKey(string key) => new ConfigDefinition("PackSettings", key);

        private static string Stored(string key) =>
            Ws.Config.ContainsKey(SettingKey(key)) ? (string)Ws.Config[SettingKey(key)].BoxedValue : null;

        private static void Store(string key, string value)
        {
            if (Ws.Config.ContainsKey(SettingKey(key))) Ws.Config[SettingKey(key)].BoxedValue = value;
        }

        // In the host window, before it closes: Tag's rows, and one setting changed there.
        private IEnumerator TagInWindow()
        {
            var tag = Ws.Registry.Get(TestPacks.TagPack);
            var test = Ws.Registry.Get(TestPacks.TagTest);
            Check("T1 Tag and its test copy are listed", tag != null && test != null, State(TestPacks.TagPack) + "; " + State(TestPacks.TagTest));
            if (tag == null || test == null) yield break;
            // A press toggles: only a row that is off gets one.
            foreach (var info in new[] { tag, test })
                if (!Ticked(info.Id)) KitProbe.Press(null, RowLabel(info));
            yield return Frames(3);
            Check("T1 both are ticked", Ticked(TestPacks.TagPack) && Ticked(TestPacks.TagTest), string.Join(",", Ws.Draft.Picks.Packs));
            var rows = KitProbe.Rows(null);
            foreach (var setting in tag.Manifest.Settings)
            {
                var row = rows.FirstOrDefault(r => r.Label == setting.Name);
                Check("T1 the host window has '" + setting.Name + "' with its icon", row != null && row.HasIcon, row?.ToString() ?? "no row");
            }
            // The test copy's settings are bound by now; their entries go when the section ends.
            var testKeys = new[] { TestPacks.TagTest + "/minutes", TestPacks.TagTest + "/area", TestPacks.TagTest + "/gather" };
            Undo("the test copy's settings", () => { foreach (var k in testKeys) Ws.Config.Remove(SettingKey(k)); Ws.Config.Save(); });
            const string key = TestPacks.TagPack + "/minutes";
            var before = Stored(key);
            Undo("Tag's round length", () => Store(key, before ?? "3"));
            KitProbe.Focus(null, "Round length");
            yield return Frames(3);
            yield return Shot("host-window-tag");
            KitProbe.Move(null, "Round length", 1);
            yield return Frames(3);
            var after = Stored(key);
            Check("T1 the host window changes Tag's round length", after != null && after != before, "stored " + before + " -> " + after);
        }

        // ---------------------------------------------------------------- the section

        internal IEnumerator TagSection()
        {
            outfitMark = log.Count;
            yield return Guard("T1 world page and settings.get", TagSettings(), 120f);
            if (!tripped) yield return Guard("T1b player 2 joins", TagSetUp(), 120f);
            bool runs = Ws.Registry.Get(TestPacks.TagTest)?.State == PackState.Running;
            // Without it each round below would only wait for its time limit.
            Check("T1b Tag's test copy runs", runs, State(TestPacks.TagTest));
            if (!tripped && runs && P(1) != null && Look(P(0)) && Look(P(1)))
            {
                yield return Guard("T2 free spots", TagSpots(), 180f);
                if (!tripped && !Short) yield return Guard("T3 reach, on foot", TagReach(), 180f);
                if (!tripped && !Short) yield return Guard("T3b reach, passenger seat", TagSeatReach(), 240f);
                if (!tripped) yield return Guard("T4 tags and colours", TagRound(), 600f);
                if (!tripped && Short) yield return Guard("T4 the round ends", StopTag(), 60f);
                if (!tripped && Short) yield return Guard("T4o outfits back", OutfitsBack("T4"), 60f);
                if (!tripped && !Short) yield return Guard("T5 paint", TagPaint(), 120f);
                if (!tripped && !Short) yield return Guard("T6 death while it", TagDeath(), 180f);
                if (!tripped && !Short) yield return Guard("T7 mode off", TagOff(), 120f);
                if (!tripped && !Short) yield return Guard("T8 mode off with a teleport under way", TagMove(), 180f);
                if (!tripped) yield return Guard("T9 a full house", TagFullHouse(), 400f);
                if (!tripped) yield return Guard("T10 a round to its end", TagRoundEnd(), 300f);
                if (!tripped) yield return Guard("T11 long banners", TagBanners(), 180f);
            }
            if (!tripped) yield return Guard("T12 put back", TagPutBack(), 240f);
        }

        // 1.10, at the end of stage 9, which has no Host Tools: Vote Kick is listed nowhere the host picks packs, the line says why,
        // ws list gives the reason, and no feed line comes of it.
        private IEnumerator NoHostTools()
        {
            const string vote = "votekick", note = "Vote Kick needs Host Tools.";
            if (Ws.Scheduler.Modules.Named("hosttools.kick").Any()) { Skip("1.10 Vote Kick without Host Tools", "Host Tools is loaded"); yield break; }
            var info = Ws.Registry.Get(vote);
            Check("1.10 the mod has Vote Kick", info != null && Ws.PackSettings.ContainsKey(vote));
            if (info == null || !Ws.PackSettings.ContainsKey(vote)) yield break;
            var o = new Outcome();
            if (OnMainMenu)
            {
                yield return EnterWorld(SaveSlot.Value, o);
                Check("1.10 an offline world loads", o.Ok);
                if (!o.Ok) yield break;
            }
            // Switched on as a player who had Host Tools may have left it: only a pack that was tried has a reason.
            bool was = Ws.PackSettings[vote].Value;
            int from = log.Count;
            Ws.PackSettings[vote].Value = true;
            try
            {
                yield return ReloadWorld(o);
                Check("1.10 the world reloads", o.Ok);
                if (!o.Ok) yield break;
                yield return Until(() => Ws.Registry.Get(vote).State == PackState.NotLoaded, 30f, o);
                Check("1.10 Vote Kick is not loaded, for want of Host Tools", o.Ok && Ws.Registry.Get(vote).Reason.StartsWith("needs hosttools.", StringComparison.Ordinal)
                    && LoggedSince(from, "[" + vote + "] not loaded: needs hosttools."), State(vote));
                var replies = new List<string>();
                yield return Typed("ws list", replies);
                Check("1.10 ws list gives the reason", replies.Any(r => r.StartsWith(vote + " NotLoaded: needs hosttools.", StringComparison.Ordinal)), Joined(replies));
                const string control = "selftest feed control";
                Ws.Host.Feed(control);
                yield return Until(() => FeedTexts().Any(t => t.Contains(control)), 10f, o);
                Check("1.10 no feed line names Vote Kick", o.Ok && !FeedTexts().Any(t => t.Contains(vote) || t.Contains("Vote Kick")),
                    string.Join(" | ", FeedTexts()));
                yield return WorldPageNote("Packs switched on here load when this world starts offline", "r9-no-hosttools-mods", (w, texts) =>
                {
                    Check("1.10 the Mods page has Tag's switch and none for Vote Kick",
                        PageRow(w, RowLabel(Ws.Registry.Get(TestPacks.TagPack))) && !PageRow(w, RowLabel(info)),
                        string.Join(" | ", PageRows(w).Select(r => r.name)));
                    Check("1.10 the Mods page says why", texts.Any(t => t.Contains(note)), string.Join(" | ", texts));
                });
            }
            finally { Ws.PackSettings[vote].Value = was; }
            LeaveToMainMenu();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("1.10 the main menu loads", o.Ok);
            if (!o.Ok) yield break;
            yield return Wait(3f);
            yield return OpenHostWindow(o);
            Check("1.10 the host window opens", o.Ok);
            if (!o.Ok) yield break;
            var rows = KitProbe.Rows(null);
            Check("1.10 the window has Tag's box and none for Vote Kick", Box(rows, TestPacks.TagPack) != null && Box(rows, vote) == null,
                string.Join(" | ", rows.Select(r => r.ToString())));
            Check("1.10 the window says why", rows.Any(r => r.Kind == "note" && r.Label.Contains(note)));
            yield return Shot("r9-no-hosttools");
            KitProbe.ClickClose(null);
            yield return Until(() => KitProbe.Window(null) == null, 5f, o);
        }

        private IEnumerator TagSetUp()
        {
            var joined = new Outcome();
            yield return JoinLocalPlayer(joined);
            var o = new Outcome();
            yield return Until(() => P(1) != null && Look(P(0)) && Look(P(1)), 30f, o);
            Check("T1b two local players with bodies", joined.Ok && o.Ok, Net.LocalPlayers.Count + " local players");
            if (!o.Ok) yield break;
            home = far = Body(P(0)) - Vector3.up * bodyHeight;
            clothesTwo = Clothes(Look(P(1)));
            dataTwo = Look(P(1)).GetClothesData();
            savedTwo = Saved(P(1));
            Info("T1b player 2's clothes " + clothesTwo);
        }

        private IEnumerator TagSettings()
        {
            DevEntry().Value = true;
            var body = new Outcome();
            yield return Until(() => P(0) != null && Look(P(0)), 30f, body);
            clothesBefore = body.Ok ? Clothes(Look(P(0))) : null;
            savedOne = Saved(P(0));
            Info("T1 player 1's clothes " + clothesBefore + ", colour " + Colours(P(0)));
            yield return WorldPageNote("This game's packs were picked", "world-page-tag", (w, texts) =>
            {
                var rows = PageRows(w).Select(r => r.name).ToList();
                foreach (var setting in Ws.Registry.Get(TestPacks.TagPack).Manifest.Settings)
                    Check("T1 pause > Mods has '" + setting.Name + "'", rows.Contains("Row: " + setting.Name), string.Join(" | ", rows));
                var row = PageRow(w, "Round length");
                if (row) ScrollTo(row);
            });
            var stored = Stored(TestPacks.TagPack + "/minutes");
            var replies = new List<string>();
            int from = log.Count;
            yield return Typed("ws run " + TestPacks.TagPack + " print(\"minutes=\" .. settings.minutes)", replies);
            var o = new Outcome();
            yield return Until(() => LoggedSince(from, "minutes="), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains("minutes=")) ?? Joined(replies);
            Check("T1 settings.get gives the host window's value in the game", o.Ok && line.TrimEnd().EndsWith("minutes=" + stored), "stored " + stored + "; " + line);
            var file = File.ReadAllLines(Ws.Config.ConfigFilePath).FirstOrDefault(l => l.StartsWith(TestPacks.TagPack + "/minutes"));
            Check("T1 the config file holds it", file == TestPacks.TagPack + "/minutes = " + stored, file ?? "no line");
        }

        // ---------------------------------------------------------------- moving players

        // The toolkit's own teleport, to set a scene; feet position. Arrival is judged by where the player then is.
        private IEnumerator Place(ModPlayer p, Vector3 feet, Outcome o = null)
        {
            string status = null;
            var wait = new Outcome();
            float first = Time.realtimeSinceStartup;
            int asks = 0;
            // One move per player at a time: a second one while the first hasn't answered is refused as Busy (two-PC run A,
            // 2026-12-29: the park after a tag came 0.3 s after the tag's own teleport). Asked again until the first is over.
            while (true)
            {
                status = null;
                asks++;
                p.Teleport(this, feet, null, r => status = r.Status.ToString());
                yield return Until(() => status != null, 40f, wait);
                if (status != "Busy" || Time.realtimeSinceStartup - first > 5f) break;
                yield return Wait(0.2f);
            }
            float off = Flat(Body(p), feet);
            bool ok = wait.Ok && off < 2.5f;
            Info("teleport of local " + p.LocalIndex + " to " + F(feet) + ": " + (status ?? "no answer") + " after "
                + F(Time.realtimeSinceStartup - first) + " s" + (asks > 1 ? " (" + asks + " asks)" : "") + ", " + F(off) + " m off sideways");
            if (o != null) { o.Ok = ok; o.Detail = status; }
        }

        // Until neither body moves more than 3 cm between looks a quarter of a second apart, three times running.
        // `each` is called every frame while it waits, for what the looks would miss.
        private static IEnumerator Settle(ModPlayer a, ModPlayer b, Outcome o, Action each = null)
        {
            Vector3 lastA = Body(a), lastB = Body(b);
            float start = Time.realtimeSinceStartup, look = start;
            int still = 0;
            while (still < 3 && Time.realtimeSinceStartup - start < 15f)
            {
                yield return null;
                each?.Invoke();
                if (Time.realtimeSinceStartup - look < 0.25f) continue;
                look = Time.realtimeSinceStartup;
                Vector3 nowA = Body(a), nowB = Body(b);
                still = (nowA - lastA).magnitude < 0.03f && (nowB - lastB).magnitude < 0.03f ? still + 1 : 0;
                lastA = nowA;
                lastB = nowB;
            }
            o.Ok = still >= 3;
            o.Seconds = Time.realtimeSinceStartup - start;
        }

        // The game's own wake-up, forced. A player gets up by pressing jump (RagdollController.Wakeup, called from
        // SimulateButtons); a body nobody steers stays knocked out for good (Game Pass 2026-12-30: "it" fell off a roof
        // it was put on for a picture, lay knocked out for 90 s, and Tag doesn't let a knocked-out "it" tag).
        private static void Wake(ModPlayer p)
        {
            var pc = Pc(p);
            var character = pc ? pc.GetPlayerCharacter() : null;
            var ragdoll = character ? character.GetRagdollController() : null;
            if (ragdoll) ragdoll.Wakeup(true);
        }

        // Knocked out: woken, and a second to stand up in. Does nothing for a player who isn't.
        private IEnumerator GetUp(ModPlayer p, string where)
        {
            if (p == null || p.IsKnockedOut != true) yield break;
            Wake(p);
            var o = new Outcome();
            yield return Until(() => p.IsKnockedOut != true, 5f, o);
            Info(where + ": local " + p.LocalIndex + " was knocked out and was woken: " + (o.Ok ? "up" : "STILL knocked out")
                + " after " + F(o.Seconds) + " s");
            yield return Wait(1f);
        }

        // The body's height above the first thing below it that isn't a player.
        private static float? HeightAboveGround(ModPlayer p)
        {
            var from = Body(p);
            float passed = 0f;
            for (int i = 0; i < 20; i++)
            {
                if (!Physics.Raycast(from + Vector3.down * passed, Vector3.down, out RaycastHit hit, 10f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)) return null;
                if (!hit.collider.GetComponentInParent<PlayerCharacter>()) return passed + hit.distance;
                passed += hit.distance + 0.02f;
            }
            return null;
        }

        // The game's AI cars don't brake for a body, and the test can stand in the middle of a road: none of them while Tag
        // is tested. RestoreTag turns them on again, at T12 or when the run is cut short.
        private void TrafficOff()
        {
            var traffic = UnitySingleton<TrafficManager>.Instance;
            if (!traffic) { Info("T2 no traffic manager here: the cars stay as they are"); return; }
            Info("T2 AI cars before traffic goes off: " + traffic.GetTrafficCount());
            traffic.SetTrafficEnabled(false);
            Undo("traffic on", () =>
            {
                var again = UnitySingleton<TrafficManager>.Instance;
                if (again) again.SetTrafficEnabled(true);
            });
        }

        private IEnumerator TagSpots()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            TrafficOff();
            var height = HeightAboveGround(p1);
            // 0.332 m in the first run: the body is low, and lower still while it lies down.
            Check("T2 the body's height above the ground is between 0.1 and 2 m", height.HasValue && height > 0.1f && height < 2f,
                height.HasValue ? F(height.Value) + " m" : "no ground found");
            if (height.HasValue) bodyHeight = height.Value;
            home = Feet(p1);
            Num("tag_body_height_m", bodyHeight);

            var replies = new List<string>();
            int from = log.Count;
            yield return Typed("ws run " + TestPacks.TagTest + " " + TestPacks.SpotsLine(p2.NetworkId), replies);
            var o = new Outcome();
            yield return Until(() => LoggedSince(from, "spots "), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains("spots "));
            var words = line?.Substring(line.LastIndexOf("spots ", StringComparison.Ordinal)).Trim().Replace(',', '.').Split(' ');
            int count = 0;
            bool parsed = words != null && words.Length == 5 && int.TryParse(words[1], out count);
            Check("T2 free_spots(16) finds room", parsed && count > 0, line ?? Joined(replies));
            if (!parsed) yield break;
            Num("tag_free_spots", count);
            var spot = new Vector3(Parse(words[2]), Parse(words[3]), Parse(words[4]));
            var firstOne = Body(p1);
            yield return Until(() => LoggedSince(from, "moved "), 40f, o);
            var moved = log.Since(from).LastOrDefault(l => l.Contains("moved "));
            float off = Flat(Body(p2), spot);
            Check("T2 p:teleport arrives at the spot (within 1 m sideways)", o.Ok && moved.Contains("moved true") && off <= 1f,
                (moved ?? "no done") + "; " + F(off) + " m off, " + F(o.Seconds) + " s after asking");
            // The body arrives in the air and may bounce: where it comes to rest counts, not where it is a second later.
            var path = new List<string>();
            float start = Time.realtimeSinceStartup, next = start;
            bool dead = false, knocked = false;
            Action look = () =>
            {
                dead |= p2.IsDead == true;
                knocked |= p2.IsKnockedOut == true;
            };
            while (Time.realtimeSinceStartup - start < 2f)
            {
                look();
                if (Time.realtimeSinceStartup >= next)
                {
                    path.Add(F(Flat(Body(p2), spot)) + "/" + F(Body(p2).y - spot.y));
                    next += 0.2f;
                }
                yield return null;
            }
            Info("T2 after arriving, every 0.2 s, metres sideways/up from the spot: " + string.Join(" ", path));
            Info("T2 before settling: player 1 " + F(Body(p1)) + ", player 2 " + F(Body(p2)));
            yield return Settle(p1, p2, o, look);
            look();
            float oneMoved = Vector3.Distance(Body(p1), firstOne);
            Info("T2 after settling: player 1 " + F(Body(p1)) + " (" + F(oneMoved) + " m from where it began), player 2 " + F(Body(p2))
                + (dead ? "; dead" : "") + (knocked ? "; knocked out" : ""));
            var after = Body(p2);
            float up = after.y - spot.y;
            Check("T2 the player comes to rest at the spot, on the ground", o.Ok && !dead && Flat(after, spot) <= 2f && up > -0.3f && up < 1f,
                "rests " + F(Flat(after, spot)) + " m sideways, " + F(up) + " m up, after " + F(2f + o.Seconds) + " s" + (o.Ok ? "" : ", still moving") + (dead ? ", dead" : "")
                + (knocked ? ", knocked out" : "") + ", player 1 moved " + F(oneMoved) + " m");
            far = spot;
            var spots = Ws.Scheduler.Host.Spots(p1.NetworkId, 16);
            if (spots.Count > 0)
            {
                var last = spots.OrderByDescending(s => Flat(new Vector3(s.X, s.Y, s.Z), home)).First();
                far = new Vector3(last.X, last.Y, last.Z);
            }
            Info("T2 all the spots, sideways from player 1: " + string.Join(", ", spots.Select(s => F(Flat(new Vector3(s.X, s.Y, s.Z), home)))) + " m");
            // Only the inner ring is free here: open ground farther off does for the rounds.
            if (Flat(far, home) <= 3.5f && FarSpot(out var open, out _)) far = open;
            Check("T2 a spot more than 3.5 m from player 1 for the rounds", Flat(far, home) > 3.5f, F(Flat(far, home)) + " m");
        }

        private static float Parse(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- the reach

        // Player 2 is put into player 1 from four sides and physics pushes them apart. Tag looks every tick, so what counts is
        // how close they came while together; where they come to rest is only reported.
        private IEnumerator TagReach()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            var measured = new List<float>();
            var closest = new List<float>();
            var sides = new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
            foreach (var side in sides)
            {
                yield return Place(p1, home);
                yield return Place(p2, Feet(p1) + side * 0.2f);
                var o = new Outcome();
                float near = Flat(Body(p1), Body(p2));
                yield return Settle(p1, p2, o, () => near = Mathf.Min(near, Flat(Body(p1), Body(p2))));
                Vector3 a = Body(p1), b = Body(p2);
                float flat = Flat(a, b), height = Mathf.Abs(a.y - b.y);
                closest.Add(near);
                Info("T3 from " + F(side) + ": centres " + F(flat) + " m sideways, " + F(height) + " m up or down, closest "
                    + F(near) + " m, " + (o.Ok ? "settled after " : "still moving after ") + F(o.Seconds) + " s");
                if (flat >= 1.2f) Info("T3 from " + F(side) + ": they came to rest out of reach, " + F(flat) + " m");
                if (o.Ok && height < 0.5f) measured.Add(flat);
            }
            Check("T3 put together, two players are within Tag's 1.2 m reach", closest.Count == 4 && closest.Max() < 1.2f,
                "closest " + string.Join(", ", closest.Select(m => F(m))) + " m; at rest, " + measured.Count + " of 4 sides usable: "
                + string.Join(", ", measured.Select(m => F(m))) + " m");
            if (measured.Count > 0) Num("tag_touch_m", measured.Max());
            if (closest.Count > 0) Num("tag_touch_min_m", closest.Max());
        }

        // The vehicle this player sits in: while seated the game has the player follow it.
        private static ActionEnterExitInteract SeatOf(PlayerController pc)
        {
            var follows = pc ? pc.GetPlayerTransform() : null;
            return follows ? follows.GetComponentInParent<ActionEnterExitInteract>() : null;
        }

        private IEnumerator TagSeatReach()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            var manager = UnitySingleton<VehicleManager>.Instance;
            var all = manager ? Edition.Seq(manager.GetVehicles()).Where(v => v).ToList() : new List<PlayerVehicle>();
            var car = all.Where(v => v.GetComponent<PlayerVehicleRoadMovement>())
                .Select(v => (Vehicle: v, Act: v.GetActionEnterExitInteract()))
                .Where(x => x.Act && x.Act.GetSeatCount() >= 2 && x.Act.GetControllersInVehicleCount() == 0)
                .OrderBy(x => Vector3.Distance(x.Vehicle.transform.position, home)).FirstOrDefault();
            // What this world has parked isn't ours to fail on; without a car the 3.0 m stays unmeasured.
            if (!car.Act)
            {
                Skip("T3b reach, passenger seat", "no empty road vehicle with two seats among " + all.Count + ": Tag's 3.0 m is unmeasured");
                yield break;
            }
            // The first person to get into a parked car makes the game swap it for a copy a moment later and destroy the first
            // one 5 s after that, so the car is always the one its passenger is in.
            var act = car.Act;
            var dynamic = act.GetComponentInParent<WorldDynamicObject>();
            bool swaps = dynamic && dynamic.IsAllowedToBeReplaced();
            var at = car.Vehicle.transform.position;
            Info("T3b car " + car.Vehicle.name + " at " + F(at) + ", " + F(Vector3.Distance(at, home)) + " m from player 1, "
                + act.GetSeatCount() + " seats");
            yield return Place(p1, at + car.Vehicle.transform.right * 3f);
            yield return Place(p2, at - car.Vehicle.transform.right * 3f);
            PlayerController driver = Pc(p1), passenger = Pc(p2);
            Undo("the car's seats", () =>
            {
                foreach (var pc in new[] { Pc(P(0)), Pc(P(1)) })
                {
                    var seat = SeatOf(pc);
                    if (seat) seat.RequestExit(pc);
                }
            });
            var o = new Outcome();
            act.RequestEnter(driver);
            if (swaps) yield return Until(() => SeatOf(driver) && SeatOf(driver) != act, 10f, o);
            Info("T3b the game swaps the car: expected " + swaps + ", seen " + (swaps && o.Ok) + " after " + F(o.Seconds) + " s");
            yield return Until(() => SeatOf(driver) && SeatOf(driver).GetControllersInVehicleCount() == 1, 15f, o);
            Check("T3b player 1 gets in", o.Ok, "seated " + p1.IsSeated);
            if (!o.Ok) yield break;
            act = SeatOf(driver);
            act.RequestEnter(passenger);
            yield return Until(() => act && act.GetControllersInVehicleCount() == 2 && SeatOf(passenger) == act, 15f, o);
            Check("T3b player 2 gets in as passenger", o.Ok && act.GetDriverController() != passenger,
                (act ? act.GetControllersInVehicleCount() + " in the car" : "the car is gone") + ", seated " + p2.IsSeated);
            if (!o.Ok) yield break;
            act.RequestExit(driver);
            yield return Until(() => act.GetControllersInVehicleCount() == 1 && p1.IsSeated == false, 15f, o);
            Check("T3b player 1 gets out, player 2 stays", o.Ok && p2.IsSeated == true,
                act.GetControllersInVehicleCount() + " in the car, seated " + p2.IsSeated + ", now the driver " + (act.GetDriverController() == passenger));
            var measured = new List<float>();
            var car3 = act.transform;
            foreach (var side in new[] { car3.right, -car3.right, car3.forward, -car3.forward })
            {
                var flatSide = new Vector3(side.x, 0f, side.z).normalized;
                yield return Place(p1, Feet(p2) + flatSide * 1.2f);
                yield return Until(() => p1.IsKnockedOut != true, 15f);
                yield return Settle(p1, p2, o);
                Vector3 a = Body(p1), b = Body(p2);
                float flat = Flat(a, b), height = Mathf.Abs(a.y - b.y);
                bool usable = o.Ok && p2.IsSeated == true && p1.IsSeated == false && height <= 1.8f;
                Info("T3b from " + F(flatSide) + ": centres " + F(flat) + " m sideways, " + F(height) + " m up or down"
                    + (usable ? "" : " (not counted: settled " + o.Ok + ", passenger seated " + p2.IsSeated + ")"));
                if (usable) measured.Add(flat);
            }
            Check("T3b beside the car a player gets within 3.0 m of the passenger", measured.Count > 0 && measured.Min() < 3f,
                string.Join(", ", measured.Select(m => F(m))) + " m");
            if (measured.Count > 0)
            {
                Num("tag_seat_m_min", measured.Min());
                Num("tag_seat_m_max", measured.Max());
            }
            act.RequestExit(passenger);
            yield return Until(() => act && act.GetControllersInVehicleCount() == 0 && p2.IsSeated == false, 15f, o);
            Check("T3b the passenger gets out", o.Ok, (act ? act.GetControllersInVehicleCount() + " in the car" : "the car is gone")
                + ", seated " + (p2.IsSeated?.ToString() ?? "unknown"));
            if (act) Info("T3b the car moved " + F(Vector3.Distance(at, act.transform.position)) + " m");
            yield return Place(p1, home);
            yield return Place(p2, far);
        }

        // ---------------------------------------------------------------- rounds

        private IEnumerator StartTag(string minutes, Outcome o)
        {
            var key = TestPacks.TagTest + "/minutes";
            Store(key, minutes);
            tagMark = log.Count;
            yield return Switch(TestPacks.TagTestKey, () => Ws.ModeSetting.Value = TestPacks.TagTestKey);
            yield return Until(() => Net.LocalPlayers.Any(IsGreen), 60f, o);
            Check("Tag: the test round starts and someone is it", o.Ok && Ws.Scheduler.ActiveMode?.Key == TestPacks.TagTestKey,
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", green: " + string.Join(",", Net.LocalPlayers.Where(IsGreen).Select(p => p.LocalIndex))
                + " after " + F(o.Seconds) + " s; " + State(TestPacks.TagTest));
        }

        private IEnumerator StopTag()
        {
            yield return Switch("none", () => Ws.ModeSetting.Value = "none");
        }

        // The runner is put beside "it"; the roles swap. Timed from the first frame of the stretch in reach the swap came in.
        // A body nobody steers lies down after a teleport, and its centre then lands up to 0.5 m from where it was put, the
        // same way every time (TwoPc's Tagging; Game Pass 2026-12-29: 0.8 m asked became 1.229 m, then 1.2 m for one frame).
        // A try that ends out of reach is asked again, aimed back by what the last one missed by. Tag looks every 0.1 s, so
        // a brush shorter than that may pass with no tag; a stretch in reach longer than the limit with no swap fails.
        private IEnumerator TagOnto(ModPlayer runner, ModPlayer it, Outcome o)
        {
            o.Ok = false;
            if (Flat(Body(runner), Body(it)) < 4f)
            {
                yield return Place(it, home);
                yield return Place(runner, far);
            }
            var ready = new Outcome();
            yield return Until(() => LoggedSince(tagMark, "tag-ready"), 40f, ready);
            Check("Tag: the waits after the last change end", ready.Ok, F(ready.Seconds) + " s");
            yield return GetUp(it, "T4 before the ask");
            yield return GetUp(runner, "T4 before the ask");
            // Only a tag from "it" to the runner counts: with the roles already the other way round the swap would show at once.
            bool rolesRight = IsGreen(it) && !IsGreen(runner);
            string status = null;
            int asks = 1, frames = 0, wakes = 0;
            Vector3 back = Vector3.zero;   // how far the runner's centre lands from the point it is put at
            Vector3 aim = Feet(it) + Vector3.right * 0.8f;
            runner.Teleport(this, aim, null, r => status = r.Status.ToString());
            float start = Time.realtimeSinceStartup, lastAsk = start, nextTrace = start, nextWake = start;
            float reachSince = -1f, leftAt = -1f, swapped = -1f, reachFrame = 0f, missed = 0f, closest = float.MaxValue;
            slowFrame = 0f;
            while (Time.realtimeSinceStartup - start < 30f)
            {
                float now = Time.realtimeSinceStartup;
                Vector3 a = Body(runner), b = Body(it);
                float flat = Flat(a, b);
                // A knocked-out "it" can't tag (the pack's rule): not counted as in reach, and woken, at most once a second.
                bool down = it.IsKnockedOut == true;
                if (down && now >= nextWake)
                {
                    nextWake = now + 1f;
                    wakes++;
                    Wake(it);
                }
                bool reach = !down && flat <= 1.2f && Mathf.Abs(a.y - b.y) <= 1.8f;
                bool swap = IsGreen(runner) && IsDefault(it);
                slowFrame = Mathf.Max(slowFrame, Time.unscaledDeltaTime);
                if (!float.IsNaN(flat)) closest = Mathf.Min(closest, flat);
                frames++;
                // Every frame for a second after each ask, then once a second.
                if (now - lastAsk <= 1f || now >= nextTrace)
                {
                    nextTrace = now + 1f;
                    Info("T4 trace " + F(now - start) + " s, frame " + frames + " (" + F(Time.unscaledDeltaTime) + " s), ask " + asks + " "
                        + (status ?? "pending") + ": flat " + flat.ToString("0.00000", CultureInfo.InvariantCulture) + " m, up " + F(a.y - b.y)
                        + " m, reach " + reach + ", swap " + swap + "; runner " + runner.LocalIndex + " " + F(a) + " green " + IsGreen(runner)
                        + " ko " + runner.IsKnockedOut + " dead " + runner.IsDead + "; it " + it.LocalIndex + " " + F(b) + " green " + IsGreen(it)
                        + " ko " + it.IsKnockedOut + " seated " + it.IsSeated + " dead " + it.IsDead);
                }
                if (reach)
                {
                    if (reachSince < 0f)
                    {
                        reachSince = now;
                        reachFrame = Time.unscaledDeltaTime;
                    }
                    leftAt = -1f;
                }
                else if (reachSince >= 0f)
                {
                    if (leftAt < 0f) leftAt = now;
                    // Out of reach again for longer than a swap may take: that stretch ended with no tag.
                    if (now - leftAt > 0.3f + 2f * slowFrame)
                    {
                        missed = Mathf.Max(missed, leftAt - reachSince);
                        reachSince = -1f;
                        leftAt = -1f;
                    }
                }
                if (swap)
                {
                    swapped = now;
                    break;
                }
                // Not in reach 2 s after an answered ask: put there again, aimed back by where the last one came to rest.
                if (!down && reachSince < 0f && status != null && asks < 5 && now - lastAsk >= 2f)
                {
                    if (status == "Done" && !float.IsNaN(flat))
                    {
                        var miss = a - Vector3.up * bodyHeight - aim;
                        miss.y = 0f;
                        if (miss.magnitude <= 0.8f) back = miss;
                    }
                    asks++;
                    lastAsk = now;
                    status = null;
                    aim = Feet(it) + Vector3.right * 0.8f - back;
                    runner.Teleport(this, aim, null, r => status = r.Status.ToString());
                }
                yield return null;
            }
            tagMark = log.Count;
            if (swapped < 0f && reachSince >= 0f)
                missed = Mathf.Max(missed, (leftAt >= 0f ? leftAt : Time.realtimeSinceStartup) - reachSince);
            bool fault = missed > 0.3f + 2f * slowFrame;
            o.Ok = swapped >= 0f && !fault && rolesRight;
            o.Seconds = swapped >= 0f && reachSince >= 0f ? swapped - reachSince : -1f;
            o.Detail = "teleport " + status + (asks > 1 ? " (" + asks + " asks, aimed back " + F(back.magnitude) + " m)" : "")
                + ", closest " + F(closest) + " m, "
                + (swapped >= 0f ? "swap " + F(o.Seconds) + " s after coming into reach (frame " + F(reachFrame) + " s)"
                    : closest > 1.2f ? "never within 1.2 m in 30 s" : "no swap in 30 s")
                + (missed > 0f ? ", " + F(missed) + " s in reach with no swap" + (fault ? " (longer than the limit: Tag missed it)" : " (a brush)") : "")
                + (wakes > 0 ? ", \"it\" was knocked out and woken " + wakes + " times" : "")
                + (rolesRight ? "" : ", NOT SET UP: the runner was green or \"it\" wasn't before the ask")
                + "; runner " + Colours(runner) + "; old it " + Colours(it);
            // Apart again before the old "it" loses its protection.
            yield return Place(it, home);
            yield return Place(runner, far);
        }

        private IEnumerator TagRound()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            yield return Place(p1, home);
            var o = new Outcome();
            yield return StartTag(TestPacks.LongRound, o);
            if (!o.Ok) yield break;
            Check("T4 exactly one of the two is green, the other default", IsGreen(p1) ? IsDefault(p2) : IsDefault(p1),
                "player 1 " + Colours(p1) + "; player 2 " + Colours(p2));
            if (IsGreen(p2))
            {
                yield return TagOnto(p1, p2, o);
                Check("T4 player 1 can be tagged first", o.Ok, o.Detail);
            }
            yield return TagOnto(p2, p1, o);
            Check("T4 player 2 put onto player 1: the roles swap", o.Ok, o.Detail);
            Check("T4 the swap takes at most 0.3 s", o.Ok && o.Seconds >= 0f && o.Seconds <= 0.3f + 2f * slowFrame, Within(o.Seconds, 0.3f));
            if (!IsGreen(p2)) yield break;
            yield return Until(() => Near(Shown(p2), Green), 10f, o);
            Check("T4 the mesh itself is green", o.Ok, Colours(p2) + " after " + F(o.Seconds) + " s");
            yield return Timed(() => Bare(p2), 10f, o);
            Check("T4o player 2, now it, has no outfit within 2 s", o.Ok && o.Seconds <= 2f + 2f * slowFrame,
                Within(o.Seconds, 2f) + "; " + Clothes(Look(p2)));
            Check("T4o player 1, not it, wears what it came with", Clothes(Look(p1)) == clothesBefore,
                clothesBefore + " -> " + Clothes(Look(p1)));
            yield return Shot("green-bare-game-view");
            yield return CloseShot("green-bare-close", p2);
            yield return FarShot("green-bare-15m", p2, true);
            yield return FarShot("green-bare-40m", p2);
            yield return ForcedCostume(p2);
            int gave = Ws.Scheduler.Outfits.GivenBack;
            yield return TagOnto(p1, p2, o);
            var back = new Outcome();
            yield return Timed(() => Clothes(Look(p2)) == clothesTwo, 10f, back);
            Check("T4o player 2 has its saved outfit back within 3 s of passing the role", back.Ok && back.Seconds <= 3f + 2f * slowFrame,
                Within(back.Seconds, 3f) + "; " + clothesTwo + " -> " + Clothes(Look(p2)) + "; " + o.Detail);
            Check("T4o the give-back call ran", Ws.Scheduler.Outfits.GivenBack > gave, gave + " -> " + Ws.Scheduler.Outfits.GivenBack);
            yield return CloseShot("dressed-again-close", p2);
            yield return Wait(2f);
            Check("T4o player 2, no longer it, stays dressed for 2 s", Clothes(Look(p2)) == clothesTwo, clothesTwo + " -> " + Clothes(Look(p2)));
            yield return TagOnto(p2, p1, o);
            yield return Until(() => Bare(p2), 10f, back);
            Check("T4o bare again as \"it\" a second time", o.Ok && back.Ok, o.Detail + "; " + Clothes(Look(p2)));
            Check("T4 player 2 is still it and the round runs", IsGreen(p2) && Ws.Scheduler.ActiveMode?.Key == TestPacks.TagTestKey,
                Ws.Scheduler.ActiveMode?.Key + "; " + Colours(p2));
        }

        // ---------------------------------------------------------------- pictures

        // A camera of our own, so the picture doesn't depend on where the players' cameras look. It has the game camera's lens.
        private IEnumerator CameraShot(string name, Vector3 from, Vector3 at)
        {
            var mine = LocalCameras().FirstOrDefault();
            var game = mine ? mine.GetComponentInChildren<Camera>() : null;
            Check(name + ": a game camera to copy", game);
            if (!game) yield break;
            var go = new GameObject("WobblyScript self-test camera");
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.CopyFrom(game);
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.depth = 90f;
                go.transform.position = from;
                go.transform.LookAt(at);
                yield return Frames(10);
                Info(name + ": camera " + F(from) + " looking at " + F(at) + ", " + F(Vector3.Distance(from, at)) + " m, fov " + F(camera.fieldOfView));
                yield return Shot(name);
            }
            finally { UnityEngine.Object.Destroy(go); }
        }

        // Two pictures, from opposite sides: clothes that cover the back can leave the face free.
        private IEnumerator CloseShot(string name, ModPlayer p)
        {
            var target = Body(p);
            var to = target - Body(P(0));
            to.y = 0f;
            to = to.sqrMagnitude < 0.01f ? Vector3.forward : to.normalized;
            yield return CameraShot(name, target - to * 2.8f + Vector3.up * 0.8f, target);
            target = Body(p);
            yield return CameraShot(name + "-other-side", target + to * 2.8f + Vector3.up * 0.8f, target);
        }

        // Open ground this far from player 1 with nothing in the way of the camera.
        private bool FarSpot(out Vector3 feet, out Vector3 eye, bool chase = false)
        {
            var from = Body(P(0));
            foreach (var distance in chase ? new[] { 15f, 13f, 11f } : new[] { 40f, 35f, 30f, 25f })
                for (int angle = 0; angle < 360; angle += 15)
                {
                    var out_ = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad));
                    eye = from + out_ + Vector3.up * 1.5f;
                    if (!Physics.Raycast(from + out_ * distance + Vector3.up * 15f, Vector3.down, out RaycastHit hit, 40f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.8f) continue;
                    var chest = hit.point + Vector3.up * 1.2f;
                    if (Physics.Linecast(eye, chest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    feet = hit.point + Vector3.up * 0.1f;
                    return true;
                }
            feet = eye = from;
            return false;
        }

        private IEnumerator FarShot(string name, ModPlayer p, bool chase = false)
        {
            bool found = FarSpot(out var feet, out var eye, chase);
            Check(name + ": open ground with a clear view " + (chase ? "11 to 15" : "25 to 40") + " m away", found);
            if (!found) yield break;
            yield return Place(p, feet);
            var o = new Outcome();
            yield return Settle(P(0), p, o);
            yield return Until(() => Near(Shown(p), Green), 10f, o);
            Info(name + ": " + F(Vector3.Distance(eye, Body(p))) + " m away, in water " + p.InWater + ", " + Colours(p));
            yield return CameraShot(name, eye, Body(p));
            yield return Place(p, far);
            yield return GetUp(p, name);
        }

        // ---------------------------------------------------------------- the costume

        private static readonly ClothingSelectionType[] Slots =
            { ClothingSelectionType.Hat, ClothingSelectionType.Top, ClothingSelectionType.Bottom, ClothingSelectionType.Outfit };

        private static ClothingPieceData Slot(PlayerClothesData d, ClothingSelectionType slot) =>
            slot == ClothingSelectionType.Hat ? d.ClothingHat : slot == ClothingSelectionType.Top ? d.ClothingTop
            : slot == ClothingSelectionType.Bottom ? d.ClothingBottom : d.ClothingOutfit;

        private static string Piece(ClothingPieceData d) => d.clothingPrefabGUID.ToString() + " "
            + F(d.clothingPrimaryColor.r) + "/" + F(d.clothingPrimaryColor.g) + "/" + F(d.clothingPrimaryColor.b);

        private const string NoPiece = "00000000-0000-0000-0000-000000000000";

        private const string BareSig = "Hat none; Top none; Bottom none; Outfit none";

        private static string Clothes(CharacterCustomize c) => c ? Sig(c.GetClothesData()) : "no body";

        private static bool Bare(ModPlayer p) => Clothes(Look(p)) == BareSig;

        // What the player's save says they wear, as this PC holds it.
        private static string Saved(ModPlayer p)
        {
            var pc = Pc(p);
            var data = pc ? pc.GetPlayerPersistentData() : null;
            return data == null ? "no data" : Sig(data.CurrentClothes);
        }

        private bool OutfitLog() => !log.Since(outfitMark).Any(l => l.Contains("an outfit failed"));

        // Both players as they were before Tag, after it was switched off.
        private IEnumerator OutfitsBack(string step)
        {
            var o = new Outcome();
            yield return Timed(() => Clothes(Look(P(1))) == clothesTwo && Clothes(Look(P(0))) == clothesBefore, 10f, o);
            Check(step + "o both wear their saved outfit within 3 s of mode off", o.Ok && o.Seconds <= 3f + 2f * slowFrame,
                Within(o.Seconds, 3f) + "; player 1 " + Clothes(Look(P(0))) + "; player 2 " + Clothes(Look(P(1))));
        }

        private static string Sig(PlayerClothesData d)
        {
            return string.Join("; ", Slots.Select(s => s + " " + (Piece(Slot(d, s)).StartsWith(NoPiece) ? "none" : Piece(Slot(d, s)))));
        }

        private static void Wear(CharacterCustomize c, PlayerClothesData wanted)
        {
            var now = c.GetClothesData();
            foreach (var slot in Slots)
            {
                var want = Slot(wanted, slot);
                if (Piece(want) == Piece(Slot(now, slot))) continue;
                if (want.clothingPrefabGUID.ToString() == NoPiece) c.RemoveClothing(slot);
                else c.SetClothesData(want, slot);
            }
        }

        // What a piece covers. A skinned one's own mesh, as its renderer's box follows the bones and is the body's size for all.
        private static float Size(ClothingPiece piece)
        {
            var skinned = piece.GetSkinnedMeshRenderer();
            Vector3 size = Vector3.zero;
            if (skinned && skinned.sharedMesh) size = skinned.sharedMesh.bounds.size;
            else
                foreach (var r in piece.GetComponentsInChildren<Renderer>())
                    size = Vector3.Max(size, r.bounds.size);
            return size.x * size.y * size.z;
        }

        // The game has no whole-body costumes (its outfit list holds "none" and a test piece): players wear a hat, a top and a
        // bottom. Up to 14 of each are tried on, spread over the list; the biggest of each together, then the second biggest, are
        // the most covering clothes. Put on "it", they have to come off again.
        private IEnumerator ForcedCostume(ModPlayer p)
        {
            var customize = Look(p);
            var before = dataTwo;       // "it" wears nothing now
            var clothing = UnitySingleton<ClothingManager>.Instance;
            Undo("player 2's clothes", () => { var c = Look(P(1)); if (c) Wear(c, before); });
            var worn = new[] { ClothingSelectionType.Hat, ClothingSelectionType.Top, ClothingSelectionType.Bottom };
            var best = new Dictionary<ClothingSelectionType, List<(float Size, string Name, ClothingPieceData Data, string Guid)>>();
            foreach (var slot in worn)
            {
                var pieces = Edition.Seq(clothing.GetAllClothingReferences(slot)).Where(r => r != null).ToList();
                var tried = new List<(float Size, string Name, ClothingPieceData Data, string Guid)>();
                float started = Time.realtimeSinceStartup;
                int step = Math.Max(1, (pieces.Count + 13) / 14);
                for (int i = 0; i < pieces.Count && Time.realtimeSinceStartup - started < 40f; i += step)
                {
                    var data = new ClothingPieceData();
                    data.clothingPrefabGUID = pieces[i].clothingGuid;
                    var white = new SerializableColor();
                    white.r = white.g = white.b = white.a = 1f;
                    data.clothingPrimaryColor = white;
                    var guid = pieces[i].clothingGuid.ToString();
                    customize.SetClothesData(data, slot);
                    var o = new Outcome();
                    yield return Until(() => Worn(customize, slot, guid), 5f, o);
                    if (!o.Ok) { Info("T4 " + slot + " " + guid + " didn't load"); continue; }
                    yield return Frames(2);
                    var piece = customize.GetClothingPiece(slot);
                    if (piece) tried.Add((Size(piece), piece.name, data, guid));
                }
                best[slot] = tried.OrderByDescending(t => t.Size).ToList();
                Info("T4 " + slot + ": " + tried.Count + " of " + pieces.Count + " tried in " + F(Time.realtimeSinceStartup - started) + " s; biggest "
                    + string.Join(", ", best[slot].Take(3).Select(t => t.Name + " " + F(t.Size))));
                Check("T4 the game has " + slot + " clothes to put on", tried.Count > 1, tried.Count + " of " + pieces.Count);
            }
            for (int n = 1; n <= 2; n++)
            {
                var set = worn.Where(slot => best[slot].Count >= n).Select(slot => (Slot: slot, Piece: best[slot][n - 1])).ToList();
                var names = string.Join(", ", set.Select(x => x.Piece.Name));
                int took = Ws.Scheduler.Outfits.TakenOff;
                foreach (var x in set) customize.SetClothesData(x.Piece.Data, x.Slot);
                // Not waited for to show: it can be gone in the frame it arrives.
                var o = new Outcome();
                yield return Until(() => Ws.Scheduler.Outfits.TakenOff > took && Bare(p), 12f, o);
                yield return Wait(2f);
                Check("T4o a costume put on \"it\" comes off again (" + n + ": " + names + ")", o.Ok && Bare(p), Clothes(customize));
                Check("T4 green is still set in costume " + n + ": " + names, IsGreen(p), Colours(p));
                if (n == 1) yield return CloseShot("green-forced-costume-after", p);
            }
        }

        private static bool Worn(CharacterCustomize c, ClothingSelectionType slot, string guid)
        {
            var piece = c.GetClothingPiece(slot);
            return piece && piece.GetGuid().ToString() == guid;
        }

        // ---------------------------------------------------------------- paint and death

        private IEnumerator TagPaint()
        {
            var p = P(1);
            var customize = Look(p);
            Check("T5 player 2 is it before the paint", customize && IsGreen(p), Colours(p));
            if (!customize || !IsGreen(p)) yield break;
            // The art studio brush's own call: a colour that goes back to normal after 3 s.
            customize.SetCharacterColor(new Color(1f, 0.05f, 0.05f, DefaultColour(customize).a), false, 3f);
            var painted = Told(p);
            float start = Time.realtimeSinceStartup;
            var o = new Outcome();
            yield return Timed(() => IsGreen(p), 10f, o);
            Check("T5 the paint takes", !Near(painted, Green), F(painted));
            Check("T5 the tint is back within 0.5 s of the paint", o.Ok && o.Seconds <= 0.5f + 2f * slowFrame, Within(o.Seconds, 0.5f));
            int frames = 0, wrong = 0;
            while (Time.realtimeSinceStartup - start < 5f)
            {
                frames++;
                if (!IsGreen(p)) wrong++;
                yield return null;
            }
            yield return Until(() => Near(Shown(p), Green), 10f, o);
            Check("T5 still green 5 s after the paint", wrong == 0 && o.Ok, wrong + " of " + frames + " frames not green; " + Colours(p));
        }

        // The game's own deaths come two ways: with a time (lasers, water, death areas: 1 s and more), when the dead body lies there
        // until the new one comes, and without (falling out of the map), when the new body is there within a frame.
        private IEnumerator TagDeath()
        {
            ModPlayer p1 = P(0), p = P(1);
            var pc = Pc(p);
            var body = pc.GetPlayerCharacter();
            Check("T6 player 2 is it before dying", IsGreen(p), Colours(p));
            if (!IsGreen(p) || !body) yield break;
            var replies = new List<string>();
            int from = log.Count;
            int took = Ws.Scheduler.Outfits.TakenOff;
            body.Kill(2f);
            KitProbe.RunLine("ws run " + TestPacks.TagTest + " " + TestPacks.DeadLine(p.NetworkId), (t, e) => replies.Add(t));
            float died = Time.realtimeSinceStartup;
            var o = new Outcome();
            yield return Until(() => LoggedSince(from, "dead-spots "), 10f, o);
            var line = log.Since(from).LastOrDefault(l => l.Contains("dead-spots "));
            Check("T6 free_spots on a player who just died says dead", o.Ok && line.Contains("dead-spots nil dead ") && line.TrimEnd().EndsWith("dead true"), line ?? Joined(replies));
            yield return Until(() =>
            {
                var now = Pc(p) ? Pc(p).GetPlayerCharacter() : null;
                return now && now != body && p.IsDead == false && Look(p);
            }, 60f, o);
            float born = Time.realtimeSinceStartup;
            float respawn = born - died;
            Num("tag_respawn_s", respawn);
            Check("T6 player 2 respawns, inside the 15 s after which it would lose the role", o.Ok && respawn < 15f, F(respawn) + " s");
            if (!o.Ok) yield break;
            yield return Timed(() => IsGreen(p), 15f, o);
            Check("T6 green again within 1 s of respawning", o.Ok && o.Seconds <= 1f + 2f * slowFrame, Within(o.Seconds, 1f) + "; " + Colours(p));
            if (savedTwo != BareSig)
            {
                yield return Timed(() => Ws.Scheduler.Outfits.TakenOff > took && Bare(p), 10f, o);
                float bare = Time.realtimeSinceStartup - born;
                Num("tag_respawn_bare_s", bare);
                Check("T6o the new body loses its outfit within 3 s", o.Ok && bare <= 3f + 2f * slowFrame, Within(bare, 3f) + "; " + Clothes(Look(p)));
            }
            Check("T6 the round is still on, player 1 not it", Ws.Scheduler.ActiveMode?.Key == TestPacks.TagTestKey && IsDefault(p1),
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + "; player 1 " + Colours(p1));
            var second = Pc(p).GetPlayerCharacter();
            second.Kill(0f);
            died = Time.realtimeSinceStartup;
            yield return Until(() =>
            {
                var now = Pc(p) ? Pc(p).GetPlayerCharacter() : null;
                return now && now != second && Look(p);
            }, 30f, o);
            Num("tag_instant_respawn_s", Time.realtimeSinceStartup - died);
            if (o.Ok) yield return Timed(() => IsGreen(p), 15f, o);
            Check("T6 green again within 1 s of a death without a wait", o.Ok && o.Seconds <= 1f + 2f * slowFrame, Within(o.Seconds, 1f) + "; " + Colours(p));
            tagMark = log.Count;
            yield return Place(p1, home);
            yield return Place(p, far);
        }

        // ---------------------------------------------------------------- the mode off

        private IEnumerator TagOff()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            var scope = Ws.Scheduler.ActiveMode?.Scope;
            Check("T7 a round is on with someone green", scope != null && (IsGreen(p1) || IsGreen(p2)),
                Colours(p1) + "; " + Colours(p2));
            yield return StopTag();
            float off = Time.realtimeSinceStartup;
            Check("T7 both are told their default colour at once", IsDefault(p1) && IsDefault(p2), Colours(p1) + "; " + Colours(p2));
            var o = new Outcome();
            yield return Timed(() => Near(Shown(p1), DefaultColour(Look(p1))) && Near(Shown(p2), DefaultColour(Look(p2))), 10f, o);
            float took = Time.realtimeSinceStartup - off;
            Check("T7 both meshes show the default colour within 1.5 s", o.Ok && took <= 1.5f + 2f * slowFrame, Within(took, 1.5f) + "; " + Colours(p1) + "; " + Colours(p2));
            Check("T7 the mode's scope is ended and empty", scope != null && scope.Ended && scope.Items == 0 && scope.Timers.Count == 0
                && scope.Handlers.Count == 0 && scope.Coroutines.Count + scope.Own.Count == 0 && scope.QueuedBanners == 0, scope?.ToString() ?? "no scope");
            yield return OutfitsBack("T7");
        }

        private int Moving() => Pack(TestPacks.TagTest) is PackRuntime tag ? Ws.Scheduler.Moves.Waiting(tag) : -1;

        private IEnumerator TagMove()
        {
            ModPlayer p1 = P(0), p2 = P(1);
            var o = new Outcome();
            bool found = FarSpot(out var feet, out _);
            yield return Place(p1, home);
            yield return Place(p2, found ? feet : home + Vector3.right * 10f);
            int from = log.Count;
            Ws.ModeSetting.Value = TestPacks.MoveKey;
            yield return Until(() => LoggedSince(from, "move asked ") || LoggedSince(from, "move no spot"), 15f, o);
            int pending = Moving();
            Ws.ModeSetting.Value = "none";
            yield return Until(() => Ws.Scheduler.ActiveMode == null, 10f, o);
            int afterOff = Moving();
            var line = log.Since(from).LastOrDefault(l => l.Contains("move asked ") || l.Contains("move no spot"));
            Check("T8 the mode is switched off with its teleport under way", o.Ok && line != null && line.Contains("move asked true") && pending > 0,
                (line ?? "no line") + "; " + pending + " under way when switched off, " + afterOff + " once it was off");
            if (line == null || !line.Contains(" to ")) yield break;
            var words = line.Substring(line.LastIndexOf(" to ", StringComparison.Ordinal) + 4).Trim().Replace(',', '.').Split(' ');
            var spot = new Vector3(Parse(words[0]), Parse(words[1]), Parse(words[2]));
            yield return Until(() => Moving() == 0 && Flat(Body(p2), spot) < 2f, 40f, o);
            Check("T8 the player still arrives, and the move's slot is free", o.Ok, F(Flat(Body(p2), spot)) + " m off, " + Moving() + " under way");
            Check("T8 the dropped mode's done never runs", !LoggedSince(from, "move done ran"));
            var replies = new List<string>();
            from = log.Count;
            yield return Typed("ws run " + TestPacks.TagTest + " " + TestPacks.AgainLine(p2.NetworkId), replies);
            yield return Until(() => LoggedSince(from, "again "), 10f, o);
            line = log.Since(from).LastOrDefault(l => l.Contains("again "));
            Check("T8 the next teleport isn't busy", o.Ok && line.Contains("again true"), line ?? Joined(replies));
            yield return Until(() => Moving() == 0, 40f, o);
            yield return Place(p2, far);
        }

        // ---------------------------------------------------------------- everyone in

        // .NET's collections by generation, then the game's own (on Game Pass it has a second collector).
        private static int[] Collections() => new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), Edition.GameCollections() };

        private static string PauseText()
        {
#if NET6_0_OR_GREATER
            var last = GC.GetGCMemoryInfo(GCKind.Any);
            return " (.NET gen 0/1/2, game); .NET's last collection: gen " + last.Generation + ", paused " + (last.PauseDurations.Length > 0 ? F(last.PauseDurations[0].TotalMilliseconds) : "?") + " ms";
#else
            return " (gen 0/1/2, -)";
#endif
        }

        private IEnumerator TagFullHouse()
        {
            var o = new Outcome();
            while (Net.LocalPlayers.Count < MaxLocalPlayers)
            {
                int before = Net.LocalPlayers.Count;
                var joined = new Outcome();
                yield return JoinLocalPlayer(joined);
                yield return Until(() => Net.LocalPlayers.Count > before && Net.LocalPlayers.All(p => Look(p)), 20f, o);
                if (!joined.Ok || !o.Ok) break;
            }
            int players = Net.LocalPlayers.Count;
            Check("T9 as many local players as the edition allows", players == MaxLocalPlayers, players + " of " + MaxLocalPlayers);
            yield return Place(P(0), home);
            yield return StartTag(TestPacks.LongRound, o);
            if (!o.Ok) yield break;
            yield return Until(() => LoggedSince(tagMark, "tag-ready"), 40f, o);
            Check("T9 the round is past its head start", o.Ok, F(o.Seconds) + " s");
            var running = Pack(TestPacks.TagTest);
            if (running != null)
            {
                // Loading and the first start, mostly .NET compiling; from here on it's the game being played.
                Info("T9 peak up to here: " + F(running.PeakMs) + " ms, " + running.PeakInstructions + " instructions");
                running.PeakMs = 0;
                running.PeakInstructions = 0;
            }
            var frame = new List<double>(900);
            var tag = new List<double>(300);
            var instructions = new List<double>(300);
            float start = Time.realtimeSinceStartup;
            // At least 300 frames in which the pack ran (it ticks ten times a second): long enough to see whether a slow one repeats.
            var slow = new List<string>();
            var collected = Collections();
            float longest = 0f;
            while (tag.Count < 300 && Time.realtimeSinceStartup - start < 90f)
            {
                yield return null;
                frame.Add(Ws.LastTickMs);
                var now = Collections();
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                if (Ws.LastTickMs > 10)
                {
                    var p = Pack(TestPacks.TagTest);
                    slow.Add(F(Time.realtimeSinceStartup - start) + " s: scheduler " + F(Ws.LastTickMs) + " ms, pack " + F(p?.FrameMs ?? 0) + " ms, "
                        + (p?.FrameInstructions ?? 0) + " instructions, " + F((p?.FrameAlloc ?? 0) / 1048576.0) + " MB, collections since the last frame "
                        + string.Join("/", now.Select((n, i) => n - collected[i])) + PauseText());
                }
                collected = now;
                var pack = Pack(TestPacks.TagTest);
                if (pack == null || pack.FrameMs <= 0) continue;
                tag.Add(pack.FrameMs);
                instructions.Add(pack.FrameInstructions);
            }
            Info("T9 ticks over 10 ms: " + slow.Count + " in " + F(Time.realtimeSinceStartup - start) + " s; longest frame " + F(longest * 1000f) + " ms");
            foreach (var line in slow.Take(20)) Info("T9 slow tick at " + line);
            double average = tag.Count > 0 ? tag.Average() : -1;
            Num("tag_players", players);
            Num("tag_pack_ms_avg", average);
            Num("tag_pack_ms_max", tag.Count > 0 ? tag.Max() : -1);
            double work = instructions.Count > 0 ? instructions.Average() : -1;
            Num("tag_pack_instructions_avg", work);
            Num("tag_scheduler_ms_avg", frame.Count > 0 ? frame.Average() : -1);
            Num("tag_scheduler_ms_max", frame.Count > 0 ? frame.Max() : -1);
            var measured = "pack " + F(average) + " ms a tick on average, " + F(tag.Count > 0 ? tag.Max() : -1) + " at most, over " + tag.Count
                + " ticks with " + players + " players; scheduler " + F(frame.Average()) + " ms a frame";
            // Milliseconds depend on what else the PC is doing (the plan hopes for 0.3 on the desktop); the work doesn't.
            Info("T9 " + measured);
            Check("T9 Tag's work stays under 3000 instructions a tick on average", tag.Count >= 300 && work < 3000, F(work) + " over " + tag.Count + " ticks");
            var replies = new List<string>();
            yield return Typed("ws budget " + TestPacks.TagTest, replies);
            Check("T9 ws budget says what Tag cost", replies.Count == 1 && replies[0].Contains("instructions"), Joined(replies));
            Info("T9 " + Joined(replies));
            Check("T9 the pack is still running with one it", Pack(TestPacks.TagTest)?.Info.State == PackState.Running
                && Net.LocalPlayers.Count(IsGreen) == 1, State(TestPacks.TagTest) + ", green " + Net.LocalPlayers.Count(IsGreen));
            yield return Shot("round-being-played");
            yield return StopTag();
        }

        // ---------------------------------------------------------------- banners

        private static TMP_Text OnScreen(string part) =>
            UnityEngine.Object.FindObjectsOfType<TMP_Text>().FirstOrDefault(t => t && t.isActiveAndEnabled && t.text != null && t.text.Contains(part));

        // Waits for the game's banner with this in it, says how it was laid out, and takes its picture.
        private IEnumerator BannerShot(string name, string part, float limit, Outcome o)
        {
            yield return Until(() => OnScreen(part), limit, o);
            var text = o.Ok ? OnScreen(part) : null;
            Check(name + ": the banner shows", text, "'" + part + "' after " + F(o.Seconds) + " s");
            if (!text) yield break;
            yield return Frames(20);
            // Not GetWorldCorners: on Game Pass it fills a copy of the array.
            var box = text.rectTransform;
            Vector3 low = box.TransformPoint(box.rect.min), high = box.TransformPoint(box.rect.max);
            Check(name + ": the whole text is drawn", !text.isTextOverflowing && !text.isTextTruncated && text.textInfo.lineCount <= 4,
                "'" + text.text + "', " + text.textInfo.lineCount + " line(s), needs " + F(text.preferredWidth) + " wide, has "
                + F(text.rectTransform.rect.width) + ", corners " + F(low) + " to " + F(high) + ", screen " + Screen.width + "x" + Screen.height);
            yield return Shot(name);
        }

        private IEnumerator TagRoundEnd()
        {
            var o = new Outcome();
            yield return Place(P(0), home);
            yield return StartTag(TestPacks.ShortRound, o);
            if (!o.Ok) yield break;
            yield return Until(() => OnScreen(" seconds!"), 120f, o);
            Check("T10 the last seconds banner comes", o.Ok, F(o.Seconds) + " s");
            // The three-name score line, or a tie.
            yield return Until(() => OnScreen(" wins with ") || OnScreen("Tie with "), 40f, o);
            var part = OnScreen(" wins with ") ? " wins with " : "Tie with ";
            yield return BannerShot("score-line-real", part, 10f, o);
            yield return Until(() => Net.LocalPlayers.All(IsDefault), 10f, o);
            Check("T10 the round's end takes the green away", o.Ok, string.Join("; ", Net.LocalPlayers.Select(Colours)));
            yield return StopTag();
        }

        // The longest lines the rules can make (gate TG10 holds them to that); local players can't be renamed, so they are sent as
        // the pack's text would be.
        private IEnumerator TagBanners()
        {
            var o = new Outcome();
            foreach (var (name, text, part) in TestPacks.LongBanners)
            {
                var result = ModNotify.BannerToAll(this, text);
                Info(name + ": " + text.Length + " characters, " + result);
                yield return BannerShot(name, part, 40f, o);
                yield return Until(() => !OnScreen(part), 20f, o);
            }
        }

        // ---------------------------------------------------------------- put back

        private IEnumerator TagPutBack()
        {
            if (Ws.Scheduler.ActiveMode?.Key != null && Ws.Scheduler.ActiveMode.Key.StartsWith(TestPacks.TagTest)) yield return StopTag();
            var p1 = P(0);
            RestoreTag();
            var back = new Outcome();
            if (P(1) != null && clothesTwo != null)
            {
                yield return Until(() => Clothes(Look(P(1))) == clothesTwo && P(1).IsSeated != true && P(0).IsSeated != true, 20f, back);
                Check("T12 player 2 has its own clothes and nobody is seated", back.Ok, clothesTwo + " -> " + Clothes(Look(P(1))));
                Check("T12o saved outfits are unchanged", Saved(P(0)) == savedOne && Saved(P(1)) == savedTwo,
                    "player 1 " + savedOne + " -> " + Saved(P(0)) + "; player 2 " + savedTwo + " -> " + Saved(P(1)));
                Check("T12o no outfit call failed", OutfitLog());
            }
            if (p1 != null) yield return Place(p1, home);
            var o = new Outcome();
            while (Net.LocalPlayers.Count > 1)
            {
                var dropped = new Outcome();
                yield return DropLocalPlayer(dropped);
                Check("T12 an added player leaves", dropped.Ok, Net.LocalPlayers.Count + " local players");
                if (!dropped.Ok) break;
            }
            DevEntry().Value = false;
            yield return Switch(RoundKey, () => Ws.ModeSetting.Value = RoundKey);
            yield return Until(() => Ws.Scheduler.ActiveMode?.Key == RoundKey, 10f, o);
            Check("T12 one local player, the round mode on again, no colour left", o.Ok && Net.LocalPlayers.Count == 1 && IsDefault(p1),
                Net.LocalPlayers.Count + " players, " + (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", " + Colours(p1));
        }

        // Green as the game is left: ws run's scope lasts until the pack stops with the world.
        private IEnumerator GreenBeforeLeaving()
        {
            DevEntry().Value = true;
            yield return Frames(3);
            var replies = new List<string>();
            yield return Typed("ws run " + TestPacks.Hello + " for _, p in ipairs(players.all()) do p:tint(color.rgb(0.1, 1, 0.1)) p:hide_outfit() end", replies);
            var o = new Outcome();
            yield return Until(() => IsGreen(P(0)), 10f, o);
            Check("T13 player 1 is green as the game is left", o.Ok, Colours(P(0)) + " " + Joined(replies));
            DevEntry().Value = false;
        }

        private IEnumerator UntintedOffline()
        {
            var o = new Outcome();
            yield return Until(() => P(0) != null && Look(P(0)), 30f, o);
            if (!o.Ok) { Check("T14 player 1 has a body offline", false); yield break; }
            yield return Until(() => IsDefault(P(0)) && Near(Shown(P(0)), DefaultColour(Look(P(0)))), 10f, o);
            Check("T14 offline, the same character has its default colour", o.Ok, Colours(P(0)));
            yield return Until(() => Clothes(Look(P(0))) == clothesBefore, 15f, o);
            Check("T14 offline, its saved clothes equal those from before", clothesBefore != null && o.Ok,
                "before " + clothesBefore + "; now " + Clothes(Look(P(0))));
        }
    }
}
