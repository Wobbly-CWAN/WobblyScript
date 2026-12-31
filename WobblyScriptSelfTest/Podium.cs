#if !IL2CPP
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModdingToolkit;
using UnityEngine;

namespace WobblyScriptSelfTest
{
    // Row PO: docs/examples/podium as published, with the host, a second local player and the joined player.
    public sealed partial class SelfTest
    {
        private const string PodiumMode = "podium:podium";

        // What a number board holds and draws, as this PC has it.
        private static string BoardSays(GameObject go)
        {
            var machine = go.GetComponentInChildren<ObservatoryMachine>();
            if (!machine) return "";
#pragma warning disable CWAN006
            var fields = machine.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType.IsPrimitive).Select(f => f.Name + "=" + f.GetValue(machine));
#pragma warning restore CWAN006
            var texts = go.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text);
            return " {" + string.Join(" ", fields) + "; text " + string.Join("/", texts) + "}";
        }

        private string PodiumFacts(IEnumerable<ModPlayer> players) => string.Join(" | ", players.Select((p, i) =>
            "p" + i + (p.IsLocal ? " local" : " joined") + " at " + Point(FeetOnHost(p)) + " keys " + KeysOn(p) + " view " + Ws.Host.HasView(p.NetworkId)));

        private IEnumerator Podium(ModPlayer c)
        {
            var o = new Outcome();
            yield return Settle(o);
            var second = P(1);
            Check("PO a second local player is there", second != null);
            if (second == null) yield break;
            yield return Place(second, flat - Right * 4f, o);
            yield return Ready(second, o);
            var all = new[] { P(0), second, c };
            Info("PO before: flat " + Point(flat) + "; " + PodiumFacts(all));
            Ws.ModeSetting.Value = PodiumMode;
            var on = new Outcome();
            yield return Until(() => Ws.Scheduler.ActiveMode?.Key == PodiumMode, 10f, on);
            Check("PO the mode runs", on.Ok, Ws.Scheduler.ActiveMode?.Key ?? "none");
            yield return Wait(5f);
            var things = Ws.Host.Objects.Arrivals().Where(t => t.IsValid).ToList();
            Info("PO things: " + string.Join("; ", things.Select(t => t.GameObject.name + "@" + Point(t.GameObject.transform.position) + BoardSays(t.GameObject))));
            Info("PO scene: " + PodiumFacts(all));
            Check("PO three blocks and three boards", things.Count == 6, things.Count.ToString());
            Check("PO everybody is held and looks through the script's camera", all.All(p => KeysOn(p) == false && Ws.Host.HasView(p.NetworkId)), PodiumFacts(all));
            var were = all.Select(FeetOnHost).ToArray();
            yield return Order("PO", "walk", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return Order("PO", "halt", 0, null, 10f, new Outcome());
            var far = all.Select((p, i) => Flat(FeetOnHost(p), were[i])).ToArray();
            Check("PO nobody left their place, the joined player pressing forward", far.All(d => d < 0.5f), string.Join(", ", far.Select(d => F(d) + " m")));
            yield return Order("PO", "picture", 0, null, 10f, o);
            Check("PO the client is told to take a picture", o.Ok, o.Detail);
            var gone = new Outcome();
            yield return Until(() => Ws.Host.Objects.Count == 0 && all.All(p => KeysOn(p) == true && !Ws.Host.HasView(p.NetworkId)), 30f, gone);
            Check("PO afterwards: no object left, everybody has their keys and own camera", gone.Ok, "objects " + Ws.Host.Objects.Count + "; " + PodiumFacts(all));
            yield return Wait(3f);
            var from = FeetOnHost(c);
            yield return Order("PO", "walk", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return Order("PO", "halt", 0, null, 10f, new Outcome());
            yield return Wait(1f);
            Check("PO afterwards: the joined player walks", Flat(FeetOnHost(c), from) > 2f, F(Flat(FeetOnHost(c), from)) + " m");
            yield return Order("PO", "picture", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            Ws.ModeSetting.Value = "none";
            yield return Wait(2f);
        }
    }
}
#endif
