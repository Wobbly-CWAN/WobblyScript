// Section LH, "land and hold" (plan-120-step3.md section 7): the host and one joined player without mods. The landing rows
// call the host's Teleport; the holding rows go through ws-test-hold, as a script would. Keys on the other PC are pressed
// by its "walk" order, and its log says whether its controls were on.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using TMPro;
using UnityEngine;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator HoldCommand(string words, string command = "hold")
        {
            var replies = new List<string>();
            yield return Cmd(Net.LocalPlayers[0], ("cmd " + command + " " + words).TrimEnd(), replies);
        }

        // What the pack logged for a hold command since from: "true", "false dead"; null when it didn't run.
        private string HoldSaid(int from, string what)
        {
            var key = "[" + TestPacks.Hold + "] " + what + " ";
            var line = log.Since(from).LastOrDefault(l => l.Contains(key));
            return line?.Substring(line.LastIndexOf(key, StringComparison.Ordinal) + key.Length).Trim();
        }

        private static bool? KeysOn(ModPlayer p) => p == null ? null : Ws.Host.Look(p.NetworkId)?.KeysOn;

        private static string Keys(ModPlayer p) => "keys " + (KeysOn(p) is bool on ? on ? "on" : "off" : "unknown");

        private static bool Lying(ModPlayer p) => CharacterOf(p) && !CharacterOf(p).GetRagdollController().IsActiveRagdoll();

        // The ground itself: Ground is 0.1 m over it.
        private static Vector3 OnGround(Vector3 near) => Ground(near) - Vector3.up * 0.1f;

        private static PlayerCharacter CharacterOf(ModPlayer p) => p != null && p.IsValid && Pc(p) ? Pc(p).GetPlayerCharacter() : null;

        private static Vector3 FeetOnHost(ModPlayer p)
        {
            var c = CharacterOf(p);
            return c ? c.GetPlayerCharacterMovement().GetCenterFeetPosition() : new Vector3(float.NaN, float.NaN, float.NaN);
        }

        private static float YawOf(ModPlayer p) => CharacterOf(p).GetPlayerTransform().rotation.eulerAngles.y;

        // The host's own Teleport, then a look from 0.3 s after done for a second: awake, hips up, feet on the ground. Somebody
        // who walks on is judged by where they are when the answer comes.
        private IEnumerator Landed(ModPlayer p, Vector3 ground, float within, Action<bool, string> verdict, bool walking = false)
        {
            string status = null;
            bool answered = false;
            var first = Vector3.zero;
            Ws.Host.Teleport(p.NetworkId, ground.x, ground.y, ground.z, null, s =>
            {
                status = s;
                first = FeetOnHost(p);
                answered = true;
            });
            var o = new Outcome();
            yield return Until(() => answered, 30f, o);
            if (!o.Ok || status != null) { verdict(false, o.Ok ? "teleport: " + status : "no answer"); yield break; }
            yield return Wait(0.3f);
            bool awake = true;
            float hips = float.MaxValue, low = float.MaxValue, high = float.MinValue;
            float began = Time.realtimeSinceStartup, soon = Flat(FeetOnHost(p), ground);
            while (Time.realtimeSinceStartup - began < 1f)
            {
                var c = CharacterOf(p);
                if (!c) { verdict(false, "no body"); yield break; }
                var feet = FeetOnHost(p);
                awake &= c.GetRagdollController().IsActiveRagdoll();
                hips = Math.Min(hips, c.GetHipRigidbody().position.y - feet.y);
                low = Math.Min(low, feet.y - ground.y);
                high = Math.Max(high, feet.y - ground.y);
                yield return null;
            }
            float off = Flat(FeetOnHost(p), ground);
            bool stands = hips >= 0.35f && low >= -0.05f && high <= 0.15f && off <= within;
            verdict(awake && (walking ? Flat(first, ground) <= within : stands),
                "awake " + awake + ", hips " + F(hips) + ", feet " + F(low) + " to " + F(high) + " over the ground (first " + F(first.y - ground.y)
                + "), " + F(Flat(first, ground)) + " m off at the answer, " + F(soon) + " after 0.3 s, " + F(off) + " at the end");
        }

        private IEnumerator LandsFromFloor(ModPlayer p, string who, bool knockOut, Vector3 spot)
        {
            int good = 0;
            var seen = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var o = new Outcome();
                yield return Ready(p, o);
                var c = CharacterOf(p);
                if (!c) { seen.Add("no body"); continue; }
                if (knockOut) c.GetRagdollController().Knockout();
                else c.GetRagdollController().Ragdoll();
                yield return Wait(1.5f);
                yield return Landed(p, OnGround(spot + Right * (2f * i)), 0.3f, (ok, text) => { if (ok) good++; seen.Add(text); });
            }
            Check("LH " + (knockOut ? "knocked out" : "limp") + ", " + who + ": teleport stands them up", good == 3, string.Join(" | ", seen));
        }

        // The player in the driver's seat of a fresh golf cart.
        private IEnumerator InACart(ModPlayer p, Vector3 at, Outcome seated)
        {
            var carts = new List<ModWorldObject>();
            yield return SpawnThing("lhcart" + (++lhCarts), "golf_cart", Ground(at), false, carts);
            var act = carts.Count == 0 ? null : carts[0].GameObject.GetComponentInChildren<ActionEnterExitInteract>(true);
            seated.Ok = false;
            if (!act) yield break;
            yield return Place(p, carts[0].GameObject.transform.position + carts[0].GameObject.transform.right * 3f);
            act.RequestEnter(Pc(p));
            yield return Until(() => p.IsSeated == true, 20f, seated);
            yield return Wait(1f);
        }

        private int lhCarts;

        // Held at the place with its keys pressed: the farthest it gets in 5 s, from 0.5 s after it first gets there. before
        // brings them into the state the row is about, with the keys already pressed.
        private IEnumerator Anchored(ModPlayer c, Vector3 at, string from, Func<bool> state, Action before = null)
        {
            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            if (before != null)
            {
                before();
                yield return Wait(0.3f);
            }
            Step("LH", "anchored from " + from);
            bool right = state();
            int mark = log.Count;
            yield return HoldCommand("anchor " + c.NetworkId + " " + N(at) + " 90");
            var there = new Outcome();
            yield return Until(() => Flat(FeetOnHost(c), at) < 1f, 15f, there);
            yield return Wait(0.5f);
            var said = HoldSaid(mark, "anchor");
            float far = 0f, began = Time.realtimeSinceStartup;
            bool off = true, awake = true;
            while (Time.realtimeSinceStartup - began < 5f)
            {
                far = Math.Max(far, Flat(FeetOnHost(c), at));
                off &= KeysOn(c) == false;
                awake &= !Lying(c);
                yield return null;
            }
            bool held = said == "true" && off;
            Check("LH anchor, " + from + ": they stay at the place with keys pressed", right && held && awake && there.Ok && far < 0.3f,
                "anchor " + (said ?? "didn't run") + ", " + from + " before " + right + ", keys off " + off + ", awake " + awake + ", "
                + (there.Ok ? "at most " + F(far) + " m from it" : "never got there"));
            mark = log.Count;
            yield return HoldCommand("release " + c.NetworkId);
            var was = FeetOnHost(c);
            yield return Wait(3f);
            float walked = Flat(FeetOnHost(c), was);
            Check("LH release after " + from + ": they walk", held && HoldSaid(mark, "release") == "true" && KeysOn(c) == true && walked > 2f,
                (held ? "" : "NOT held before, ") + "release " + (HoldSaid(mark, "release") ?? "didn't run") + ", " + Keys(c) + ", " + F(walked) + " m in 3 s");
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());
        }

        // The mode holds both where they stand; ok when it runs and both have their keys off.
        private IEnumerator HeldByMode(ModPlayer host, ModPlayer c, Outcome o)
        {
            Ws.ModeSetting.Value = TestPacks.HoldMode;
            yield return Until(() => Ws.Scheduler.ActiveMode?.Key == TestPacks.HoldMode && KeysOn(host) == false && KeysOn(c) == false, 10f, o);
            o.Detail = "mode " + (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", host " + Keys(host) + ", client " + Keys(c);
            yield return Wait(1f);
        }

        private IEnumerator LandAndHold(ModPlayer c)
        {
            var host = P(0);
            var at = OnGround(Feet(c) + ahead * 6f);
            var mine = at + ahead * 5f;
            var o = new Outcome();
            // Tag still runs when this section is asked for alone.
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);

            foreach (bool knockOut in new[] { false, true })
            {
                yield return LandsFromFloor(c, "joined", knockOut, at);
                yield return LandsFromFloor(host, "host", knockOut, mine);
            }

            yield return InACart(c, at - Right * 6f, o);
            if (!o.Ok) Check("LH seated: the client sits in a cart", false);
            else yield return Landed(c, at, 0.3f, (ok, text) => Check("LH seated, then teleport: they stand there", ok, text));
            yield return T("clear");

            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return Landed(c, at, 1f, (ok, text) => Check("LH running, then teleport: within 1 m", ok, text), true);
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());

            yield return Ready(c, o);
            float yaw = YawOf(c);
            yield return Landed(c, OnGround(at + Right * 3f), 0.3f, (ok, text) => { });
            float turned = Math.Abs(Mathf.DeltaAngle(yaw, YawOf(c)));
            Check("LH a position without a direction: they keep theirs", turned <= 10f, F(turned) + " degrees");

            yield return Anchored(c, at, "lying", () => Lying(c), () => CharacterOf(c)?.GetRagdollController().Ragdoll());
            yield return Ready(c, o);
            yield return Anchored(c, at, "running", () => !Lying(c) && KeysOn(c) == true);
            yield return InACart(c, at - Right * 6f, o);
            if (!o.Ok) Check("LH anchor, a car: the client sits in a cart", false);
            else yield return Anchored(c, at, "a car", () => c.IsSeated == true);
            yield return T("clear");

            int mark = log.Count;
            yield return HoldCommand("anchor " + c.NetworkId + " " + N(at) + " 90");
            yield return Wait(2f);
            bool held = HoldSaid(mark, "anchor") == "true" && KeysOn(c) == false;
            var body = CharacterOf(c);
            if (body) body.Kill(2f);
            yield return Until(() => CharacterOf(c) && CharacterOf(c) != body, 30f, o);
            var back = new Outcome();
            yield return Until(() => Flat(FeetOnHost(c), at) < 0.5f && KeysOn(c) == false, 3f, back);
            Check("LH a held player who died is held at the place again within 3 s", held && o.Ok && back.Ok,
                "held before " + held + ", " + (o.Ok ? F(Flat(FeetOnHost(c), at)) + " m from it after " + F(back.Seconds) + " s, " + Keys(c) : "no new body"));
            yield return HoldCommand("release " + c.NetworkId);

            yield return Ready(c, o);
            var both = new Outcome();
            yield return HeldByMode(host, c, both);
            var stood = FeetOnHost(c);
            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            float moved = Flat(FeetOnHost(c), stood);
            both.Ok &= moved < 0.3f && KeysOn(host) == false && KeysOn(c) == false;
            Check("LH the mode holds both where they stand, keys pressed", both.Ok, both.Detail + "; the client moved " + F(moved) + " m");
            yield return HoldCommand("stop");
            var was = FeetOnHost(c);
            yield return Wait(3f);
            Check("LH modes.stop with two held: both are free", both.Ok && Ws.Scheduler.ActiveMode == null && Flat(FeetOnHost(c), was) > 2f
                    && KeysOn(host) == true && KeysOn(c) == true,
                (both.Ok ? "" : "NOT held before, ") + "client walked " + F(Flat(FeetOnHost(c), was)) + " m, " + Keys(c) + ", host " + Keys(host));
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());

            yield return Ready(c, o);
            var second = OnGround(at + Right * 8f);
            float before = Flat(FeetOnHost(c), second);
            yield return HoldCommand("twice " + c.NetworkId + " " + N(at) + " " + N(second));
            yield return Wait(8f);
            Check("LH two teleports in one frame end at the second place", before > 2f && Flat(FeetOnHost(c), second) < 1f,
                F(Flat(FeetOnHost(c), second)) + " m from it, " + F(before) + " before");

            CharacterOf(c)?.GetRagdollController().Ragdoll();
            yield return Wait(0.5f);
            bool lay = Lying(c);
            int from = log.Count;
            yield return HoldCommand("body " + c.NetworkId);
            lay &= Lying(c);
            var said = HoldSaid(from, "body");
            var apart = said == null ? null : Number(said);
            Check("LH body_position of somebody lying is near position, not equal", lay && apart > 0.05 && apart <= 1.2,
                "lying " + lay + ", " + (said ?? "(nothing)"));

            yield return Ready(c, o);
            yield return HeldByMode(host, c, both);
            Check("LH the mode runs a second time and holds both", both.Ok, both.Detail);
            Step("LH", "six banners, the client is to see 'Hold banner 6'");
            yield return HoldCommand("", "holdbanners");
            var last = new Outcome();
            yield return Until(() => UnityEngine.Object.FindObjectsOfType<TMP_Text>()
                .Any(t => t.isActiveAndEnabled && t.text.Contains("Hold banner 6")), 25f, last);
            Check("LH six banners, then modes.stop: the last one is shown (the client's: see its log)", last.Ok);
        }
    }
}
#endif
