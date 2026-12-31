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
        private IEnumerator HoldCommand(string words)
        {
            var replies = new List<string>();
            yield return Cmd(Net.LocalPlayers[0], "cmd hold " + words, replies);
        }

        private static PlayerCharacter CharacterOf(ModPlayer p) => p != null && p.IsValid && Pc(p) ? Pc(p).GetPlayerCharacter() : null;

        private static Vector3 FeetOnHost(ModPlayer p)
        {
            var c = CharacterOf(p);
            return c ? c.GetPlayerCharacterMovement().GetCenterFeetPosition() : new Vector3(float.NaN, float.NaN, float.NaN);
        }

        private static float YawOf(ModPlayer p) => CharacterOf(p).GetPlayerTransform().rotation.eulerAngles.y;

        // The host's own Teleport, then a look from 0.3 s after done for a second: awake, hips up, feet on the ground.
        private IEnumerator Landed(ModPlayer p, Vector3 ground, float within, Action<bool, string> verdict)
        {
            string status = null;
            bool answered = false;
            Ws.Host.Teleport(p.NetworkId, ground.x, ground.y, ground.z, null, s => { status = s; answered = true; });
            var o = new Outcome();
            yield return Until(() => answered, 30f, o);
            if (!o.Ok || status != null) { verdict(false, o.Ok ? "teleport: " + status : "no answer"); yield break; }
            yield return Wait(0.3f);
            bool awake = true;
            float hips = float.MaxValue, low = float.MaxValue, high = float.MinValue;
            float began = Time.realtimeSinceStartup;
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
            verdict(awake && hips >= 0.35f && low >= -0.05f && high <= 0.15f && off <= within,
                "awake " + awake + ", hips " + F(hips) + ", feet " + F(low) + " to " + F(high) + " over the ground, " + F(off) + " m off");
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
                yield return Landed(p, spot + Right * (2f * i), 0.3f, (ok, text) => { if (ok) good++; seen.Add(text); });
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

        // Held at the place with its keys pressed: the farthest it gets in 5 s, from 0.5 s after it first gets there.
        private IEnumerator Anchored(ModPlayer c, Vector3 at, string from)
        {
            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            Step("LH", "anchored from " + from);
            yield return HoldCommand("anchor " + c.NetworkId + " " + N(at) + " 90");
            var there = new Outcome();
            yield return Until(() => Flat(FeetOnHost(c), at) < 1f, 15f, there);
            yield return Wait(0.5f);
            float far = 0f, began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 5f)
            {
                far = Math.Max(far, Flat(FeetOnHost(c), at));
                yield return null;
            }
            Check("LH anchor, " + from + ": they stay at the place with keys pressed", there.Ok && far < 0.3f,
                there.Ok ? "at most " + F(far) + " m from it" : "never got there");
            yield return HoldCommand("release " + c.NetworkId);
            var was = FeetOnHost(c);
            yield return Wait(3f);
            Check("LH release after " + from + ": they walk", Flat(FeetOnHost(c), was) > 2f, F(Flat(FeetOnHost(c), was)) + " m in 3 s");
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());
        }

        private IEnumerator LandAndHold(ModPlayer c)
        {
            var host = P(0);
            var at = Ground(Feet(c) + ahead * 6f) - Vector3.up * 0.1f;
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
            yield return Landed(c, at, 1f, (ok, text) => Check("LH running, then teleport: within 1 m", ok, text));
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());

            yield return Ready(c, o);
            float yaw = YawOf(c);
            yield return Landed(c, at + Right * 3f, 0.3f, (ok, text) => { });
            float turned = Math.Abs(Mathf.DeltaAngle(yaw, YawOf(c)));
            Check("LH a position without a direction: they keep theirs", turned <= 10f, F(turned) + " degrees");

            CharacterOf(c).GetRagdollController().Ragdoll();
            yield return Wait(1.5f);
            yield return Anchored(c, at, "lying");
            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            yield return Wait(1f);
            yield return Anchored(c, at, "running");
            yield return InACart(c, at - Right * 6f, o);
            if (!o.Ok) Check("LH anchor, out of a car: the client sits in a cart", false);
            else yield return Anchored(c, at, "a car");
            yield return T("clear");

            yield return HoldCommand("anchor " + c.NetworkId + " " + N(at) + " 90");
            yield return Wait(2f);
            var body = CharacterOf(c);
            body.Kill(2f);
            yield return Until(() => CharacterOf(c) && CharacterOf(c) != body, 30f, o);
            var back = new Outcome();
            yield return Until(() => Flat(FeetOnHost(c), at) < 0.5f, 3f, back);
            Check("LH a held player who died is held at the place again within 3 s", o.Ok && back.Ok,
                o.Ok ? F(Flat(FeetOnHost(c), at)) + " m from it" : "no new body");
            yield return HoldCommand("release " + c.NetworkId);

            Ws.ModeSetting.Value = TestPacks.HoldMode;
            yield return Wait(3f);
            yield return Order("LH", "walk", 0, null, 10f, new Outcome());
            yield return HoldCommand("stop");
            var was = FeetOnHost(c);
            yield return Wait(3f);
            var look = Ws.Host.Look(host.NetworkId);
            Check("LH modes.stop with two held: both are free", Flat(FeetOnHost(c), was) > 2f && look.HasValue && look.Value.KeysOn,
                "client walked " + F(Flat(FeetOnHost(c), was)) + " m, host keys on " + (look.HasValue ? look.Value.KeysOn.ToString() : "?"));
            yield return Order("LH", "halt", 0, null, 10f, new Outcome());

            yield return Ready(c, o);
            yield return HoldCommand("twice " + c.NetworkId + " " + N(at) + " " + N(at + Right * 8f));
            yield return Wait(8f);
            Check("LH two teleports in one frame end at the second place", Flat(FeetOnHost(c), at + Right * 8f) < 1f,
                F(Flat(FeetOnHost(c), at + Right * 8f)) + " m from it");

            CharacterOf(c).GetRagdollController().Ragdoll();
            yield return Wait(2f);
            int from = log.Count;
            yield return HoldCommand("body " + c.NetworkId);
            yield return Wait(1f);
            var line = log.Since(from).LastOrDefault(l => l.Contains("] body "));
            var apart = line == null ? null : Number(line.Substring(line.LastIndexOf(' ') + 1));
            Check("LH body_position of somebody lying is near position, not equal", apart > 0.05 && apart <= 1.2, line ?? "(nothing)");

            yield return Ready(c, o);
            Ws.ModeSetting.Value = TestPacks.HoldMode;
            yield return Wait(3f);
            Step("LH", "six banners, the client is to see 'Hold banner 6'");
            yield return HoldCommand("banners");
            var last = new Outcome();
            yield return Until(() => UnityEngine.Object.FindObjectsOfType<TMP_Text>()
                .Any(t => t.isActiveAndEnabled && t.text.Contains("Hold banner 6")), 25f, last);
            Check("LH six banners, then modes.stop: the last one is shown (the client's: see its log)", last.Ok);
        }
    }
}
#endif
