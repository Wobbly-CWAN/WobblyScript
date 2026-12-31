#if !IL2CPP
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using WobblyScript;

namespace WobblyScriptSelfTest
{
    // Row PO: docs/examples/podium as published, with the host, a second local player and the joined player.
    public sealed partial class SelfTest
    {
        private const string PodiumMode = "podium:podium";

        // What a number board draws, as this PC has it; "" for anything else.
        private static string BoardText(GameObject go) => go.GetComponentInChildren<ObservatoryMachine>()
            ? string.Join("/", go.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text)) : "";

        // HasView is true for a player without a view, so "afterwards" asks the game.
        private static bool OwnCamera(ModPlayer p)
        {
            var now = Pc(p).GetCurrentCameraFocus();
            var own = CharacterOf(p) ? CharacterOf(p).GetCameraFocus() : null;
            return now && own && now.gameObject == own.gameObject;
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
            var all = new[] { P(0), second, c };
            var points = new List<int>();
            yield return PodiumScene("PO1", all, false, points);
            yield return PodiumScene("PO2", all, true, points);
            Check("PO one of the boards showed 10 or more", points.Any(n => n >= 10), string.Join(", ", points));
        }

        // One run of the example. With `parked`, a golf cart stands where the middle block goes.
        private IEnumerator PodiumScene(string id, ModPlayer[] all, bool parked, List<int> points)
        {
            var o = new Outcome();
            var host = all[0];
            var c = all[2];
            yield return Place(host, flat, o);
            yield return Ready(host, o);
            yield return Place(all[1], flat - Right * 4f, o);
            yield return Ready(all[1], o);
            var ground = FeetOnHost(host);
            float yaw = YawOf(host);
            var ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            ModWorldObject cart = null;
            if (parked)
            {
                var row = SpawnTable.All.First(r => r.Id == "golf_cart");
                string answer = null;
                ModWorldObjects.SpawnStanding(row.Prefab, ground - ahead * 1.4f + Vector3.up * 0.3f, Quaternion.Euler(0f, yaw + 90f, 0f),
                    new ModStandingOptions { Works = true, Drives = true }, (r, thing) => { answer = r.ToString(); cart = thing; });
                yield return Until(() => answer != null, 20f, o);
                yield return Wait(3f);
                Check(id + " a golf cart is parked behind the host", cart != null && cart.IsValid,
                    (answer ?? "no answer") + (cart != null && cart.IsValid ? " at " + Point(cart.GameObject.transform.position) : ""));
            }
            Info(id + " before: ground " + Point(ground) + " yaw " + F(yaw) + "; " + PodiumFacts(all));
            int from = log.Count;
            float began = Time.realtimeSinceStartup;
            Ws.ModeSetting.Value = PodiumMode;
            var on = new Outcome();
            yield return Until(() => Ws.Scheduler.ActiveMode?.Key == PodiumMode, 10f, on);
            Check(id + " the mode runs", on.Ok, Ws.Scheduler.ActiveMode?.Key ?? "none");
            yield return Wait(1f);
            Info(id + " before the pieces: things " + Ws.Host.Objects.Arrivals().Count(t => t.IsValid) + "; " + PodiumFacts(all));
            yield return Shot(id.ToLowerInvariant() + "-before-pieces");
            yield return Wait(Math.Max(0f, began + 6f - Time.realtimeSinceStartup));

            var things = Ws.Host.Objects.Arrivals().Where(t => t.IsValid).ToList();
            var boards = things.Where(t => BoardText(t.GameObject) != "").ToList();
            Info(id + " things: " + string.Join("; ", things.Select(t => t.GameObject.name + "@" + Point(t.GameObject.transform.position) +
                " " + BoardText(t.GameObject))));
            Info(id + " scene: " + PodiumFacts(all));
            yield return Shot(id.ToLowerInvariant() + "-scene");
            if (parked && cart != null && cart.IsValid)
            {
                // The joined PC's own list (NEAR lines) and a picture, at the same moment as the host's.
                Step(id, "cart at " + Point(cart.GameObject.transform.position));
                yield return Order(id, "picture", 0, null, 10f, new Outcome());
                yield return Shot(id.ToLowerInvariant() + "-cart");
                Step(id, "cart at " + Point(cart.GameObject.transform.position) + " after the pictures");
            }

            // Who has which place shows in the height; with the cart the middle player, place 2, stays on the ground.
            var heights = all.Select(p => FeetOnHost(p).y - ground.y).ToArray();
            var order = Enumerable.Range(0, 3).OrderByDescending(i => heights[i]).ToArray();
            var wanted = parked ? new[] { 2f, 0.67f, 0f } : new[] { 2f, 1.33f, 0.67f };
            Func<bool> standing = () => order.Select((p, i) => Math.Abs(FeetOnHost(all[p]).y - ground.y - wanted[i])).All(d => d < 0.25f);
            Func<string> feet = () => string.Join(", ", all.Select((p, i) => "p" + i + " " + F(FeetOnHost(p).y - ground.y) + " m"));
            if (parked)
            {
                Check(id + " two blocks, two or three boards", things.Count - boards.Count == 2 && boards.Count >= 2,
                    (things.Count - boards.Count) + " blocks, " + boards.Count + " boards");
                var waits = ground + ahead * 3f;
                Check(id + " the player without a block stands 3 m in front", Flat(FeetOnHost(all[order[2]]), waits) < 1f,
                    "p" + order[2] + " " + F(Flat(FeetOnHost(all[order[2]]), waits)) + " m from there");
            }
            else
            {
                Check(id + " three blocks and three boards", things.Count == 6 && boards.Count == 3, things.Count + ", boards " + boards.Count);
                Check(id + " nothing was refused", !log.Since(from).Any(l => l.Contains("can't come back")), "");
            }
            Check(id + " feet at the places' heights at 6 s", standing(), feet());

            // A board stands 2.9 m behind its place, 3.4 m apart: each shows the points of the player in front of it.
            var shown = new List<string>();
            int last = int.MaxValue;
            bool ordered = true;
            foreach (var p in order)
            {
                if (parked && p == order[2]) continue;
                var at = FeetOnHost(all[p]) - ahead * 2.9f;
                var board = boards.OrderBy(t => Flat(t.GameObject.transform.position, at)).FirstOrDefault();
                int n = -1;
                if (board != null && int.TryParse(BoardText(board.GameObject), out n)) points.Add(n);
                ordered &= n >= 0 && n <= last;
                last = n;
                shown.Add("p" + p + " " + n);
            }
            Check(id + " the boards' numbers go down with the places", ordered, "winner first: " + string.Join(", ", shown));

            var seen = new List<string>();
            bool views = true;
            for (int i = 0; i < 6; i++)
            {
                views &= all.All(p => KeysOn(p) == false && Ws.Host.HasView(p.NetworkId) && !OwnCamera(p));
                seen.Add(Pc(all[0]).GetCurrentCameraFocus().GetInstanceID() + "/" + Pc(all[1]).GetCurrentCameraFocus().GetInstanceID());
                yield return Wait(0.6f);
            }
            Check(id + " everybody is held and looks through the script's camera, 6 reads", views, PodiumFacts(all));
            Check(id + " the host PC's two camera points stay the same", seen.Distinct().Count() == 1, string.Join(" ", seen));

            var were = all.Select(FeetOnHost).ToArray();
            yield return Order(id, "walk", 0, null, 10f, new Outcome());
            yield return Wait(Math.Max(0f, began + 12f - Time.realtimeSinceStartup));
            Check(id + " feet at the places' heights at 12 s", standing(), feet());
            yield return Order(id, "halt", 0, null, 10f, new Outcome());
            var far = all.Select((p, i) => Flat(FeetOnHost(p), were[i])).ToArray();
            Check(id + " nobody left their place, the joined player pressing forward", far.All(d => d < 0.5f), string.Join(", ", far.Select(d => F(d) + " m")));
            var moves = log.Since(from).Where(l => l.Contains("[players] cwan.wobblyscript teleported ")).ToList();
            Check(id + " the script's teleports: two a player" + (parked ? ", one for the player without a block" : ""),
                moves.Count == (parked ? 5 : 6), moves.Count + " lines");
            yield return Order(id, "picture", 0, null, 10f, o);
            Check(id + " the client is told to take a picture", o.Ok, o.Detail);

            var gone = new Outcome();
            yield return Until(() => Ws.Host.Objects.Count == 0 && all.All(p => KeysOn(p) == true && OwnCamera(p)), 30f, gone);
            Check(id + " afterwards: no object left, everybody has their keys and own camera", gone.Ok, "objects " + Ws.Host.Objects.Count +
                "; own camera " + string.Join(", ", all.Select(OwnCamera)) + "; " + PodiumFacts(all));
            yield return Wait(3f);
            var start = FeetOnHost(c);
            yield return Order(id, "walk", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            yield return Order(id, "halt", 0, null, 10f, new Outcome());
            yield return Wait(1f);
            Check(id + " afterwards: the joined player walks", Flat(FeetOnHost(c), start) > 2f, F(Flat(FeetOnHost(c), start)) + " m");
            yield return Order(id, "picture", 0, null, 10f, new Outcome());
            yield return Wait(2f);
            Ws.ModeSetting.Value = "none";
            if (cart != null && cart.IsValid) Check(id + " the cart is removed", cart.Delete(), "");
            yield return Wait(2f);
        }
    }
}
#endif
