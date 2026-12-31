// Sections NA (teleport to a list, fast crossings, what a player without mods sees, a module's permission), NS (hour and
// weather a mode changes often), NT (a whole short Tag round) and NM (the main menu during a mode). NM runs last: the client
// is out after it.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        private void NewRows(List<JoinedRow> rows, float first)
        {
            rows.Add(new JoinedRow { Id = "NA", Name = "NA list, crossings, sight", Body = () => WithClient("NA", NewAreas, 300f), Limit = first + 500f });
            rows.Add(new JoinedRow { Id = "NS", Name = "NS hour and weather changed often", Body = () => WithClient("NS", NewSky, 90f), Limit = first + 300f });
            rows.Add(new JoinedRow { Id = "NT", Name = "NT a short Tag round", Body = () => WithClient("NT", NewTag, 240f), Limit = first + 440f });
            rows.Add(new JoinedRow { Id = "FA", Name = "FA vehicles far and many", Body = () => WithClient("FA", FarRows, 420f), Limit = first + 700f });
            rows.Add(new JoinedRow { Id = "PO", Name = "PO the podium example", Body = () => OnFlatRow("PO", Podium), Limit = first + 400f });
            rows.Add(new JoinedRow { Id = "J9", Name = "J9 objects in areas", Body = () => OnFlatRow("J9", J9), Limit = first + 400f });
            rows.Add(new JoinedRow { Id = "TR", Name = "TR Space and back", Body = () => WithClient("TR", c => Travel(), 500f), Limit = first + 700f });
            rows.Add(new JoinedRow { Id = "CC", Name = "CC watching a car", Body = () => WithClient("CC", CarCamera, 120f), Limit = first + 340f });
            rows.Add(new JoinedRow { Id = "DR", Name = "DR vehicles", Body = () => WithClient("DR", Drives, 600f), Limit = first + 900f });
            rows.Add(new JoinedRow { Id = "CA", Name = "CA camera", Body = () => WithClient("CA", CameraRows, 240f), Limit = first + 440f });
            rows.Add(new JoinedRow { Id = "SV", Name = "SV saving", Body = SavingRow, Limit = first + 600f });
            rows.Add(new JoinedRow { Id = "NM", Name = "NM the menu during a mode", Body = NewMenu, Limit = 400f });
        }

        private IEnumerator OnFlatRow(string id, Func<ModPlayer, IEnumerator> body) => WithClient(id, c => OnFlat(id, c, body), 200f);

        private IEnumerator Nw(string words) => HoldCommand(words, "nw");

        private int NwLines(int from, string what) => log.Since(from).Count(l => l.TrimEnd().EndsWith("[" + TestPacks.New + "] " + what, StringComparison.Ordinal));

        private string NwSaid(int from, string what) =>
            string.Join(" | ", log.Since(from).Where(l => l.Contains("[" + TestPacks.New + "] " + what))
                .Select(l => l.Substring(l.IndexOf("[" + TestPacks.New + "]", StringComparison.Ordinal) + TestPacks.New.Length + 3).Trim()));

        private IEnumerator NewAreas(ModPlayer c)
        {
            var host = P(0);
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            var o = new Outcome();
            yield return Ready(c, o);
            var at = OnGround(Feet(c) + ahead * 6f);

            // A list of places, the host and the joined player in one call.
            var one = OnGround(at + Right * 4f);
            var two = OnGround(at - Right * 4f);
            float cWas = Math.Min(Flat(FeetOnHost(c), one), Flat(FeetOnHost(c), two));
            float hWas = Math.Min(Flat(FeetOnHost(host), one), Flat(FeetOnHost(host), two));
            int from = log.Count;
            yield return Nw("list " + N(one) + " " + N(two) + " " + Id(host) + " " + Id(c));
            yield return Wait(4f);
            float c1 = Flat(FeetOnHost(c), one), c2 = Flat(FeetOnHost(c), two), h1 = Flat(FeetOnHost(host), one), h2 = Flat(FeetOnHost(host), two);
            Check("NA players.teleport with two places: host and joined player each arrive at one of their own",
                cWas > 1.5f && hWas > 1.5f && (c1 < 1f && h2 < 1f || c2 < 1f && h1 < 1f),
                NwSaid(from, "list") + "; client " + F(c1) + "/" + F(c2) + " m, host " + F(h1) + "/" + F(h2) + " m; before " + F(cWas) + ", " + F(hWas));
            Step("NA", "list client=" + Point(Body(c)));
            yield return Wait(2f);

            // On foot, a script's teleport over an area isn't a way through it.
            var middle = OnGround(at + ahead * 8f);
            var near = OnGround(middle - ahead * 6f);
            var beyond = OnGround(middle + ahead * 6f);
            yield return Nw("go " + Id(c) + " " + N(near));
            yield return Wait(3f);
            yield return Nw("area " + F(middle.x) + " " + F(middle.z) + " 2");
            yield return Wait(1f);
            from = log.Count;
            bool started = Flat(FeetOnHost(c), near) < 1.5f;
            yield return Nw("go " + Id(c) + " " + N(beyond));
            yield return Wait(3f);
            bool arrived = Flat(FeetOnHost(c), beyond) < 1.5f;
            int inOver = NwLines(from, "entered " + Id(c)), outOver = NwLines(from, "left " + Id(c));
            from = log.Count;
            yield return Nw("go " + Id(c) + " " + N(middle));
            yield return Wait(3f);
            yield return Nw("go " + Id(c) + " " + N(near));
            yield return Wait(3f);
            int inCtl = NwLines(from, "entered " + Id(c)), outCtl = NwLines(from, "left " + Id(c));
            Check("NA control: a teleport into the area and out again gives entered and left once", inCtl == 1 && outCtl == 1, inCtl + " entered, " + outCtl + " left");
            Check("NA a script's teleport across an area gives no entered and no left", started && arrived && inCtl == 1 && inOver == 0 && outOver == 0,
                "from before it " + started + ", arrived beyond " + arrived + "; " + inOver + " entered, " + outOver + " left");
            yield return Nw("unarea");

            // A car at 40 m/s: 4 m between two looks, the area is 1 m across.
            for (int pass = 1; pass <= 2; pass++)
            {
                yield return InACart(c, at - Right * 6f, o);
                var pc = CharacterOf(c);
                var seat = o.Ok ? SeatOf(Pc(c)) : null;
                var cart = seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
                if (!cart || !pc) { Check("NA car pass " + pass + ": the client sits in a cart", false); yield return T("clear"); continue; }
                var dir = new Vector3(ahead.x, 0f, ahead.z).normalized;
                var bodies = cart.GetComponentsInChildren<Rigidbody>().Concat(pc.GetComponentsInChildren<Rigidbody>()).Distinct().ToList();
                foreach (var b in bodies) b.position += Vector3.up * 4f;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                var begin = Body(c);
                var centre = begin + dir * 12f;
                yield return Nw("area " + F(centre.x) + " " + F(centre.z) + " 0.5");
                // The command took a while and the cart fell: put it up again where it is.
                foreach (var b in bodies) b.position += Vector3.up * Math.Max(0f, begin.y - Body(c).y);
                Physics.SyncTransforms();
                from = log.Count;
                float began = Time.realtimeSinceStartup, progress = 0f, side = float.NaN, maxStep = 0f;
                var last = Body(c);
                while (progress < 12f + 8f && Time.realtimeSinceStartup - began < 3f)
                {
                    // Moved by its position, 40 m/s: a velocity alone was braked after a few metres (run 1).
                    foreach (var b in bodies) if (b) { b.position += dir * 40f * Time.fixedDeltaTime; if (!b.isKinematic) b.velocity = Vector3.zero; }
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    var now = Body(c);
                    float was = progress;
                    progress = Vector3.Dot(now - begin, dir);
                    maxStep = Math.Max(maxStep, progress - was);
                    if (was < 12f && progress >= 12f)
                    {
                        var d = Vector3.Lerp(last, now, (12f - was) / Math.Max(0.001f, progress - was)) - centre;
                        side = new Vector2(d.x, d.z).magnitude;
                    }
                    last = now;
                }
                float took = Time.realtimeSinceStartup - began;
                foreach (var b in bodies) if (b && !b.isKinematic) b.velocity = Vector3.zero;
                bool seated = c.IsSeated == true;
                yield return Wait(2f);
                int ins = NwLines(from, "entered " + Id(c)), outs = NwLines(from, "left " + Id(c));
                Check("NA car pass " + pass + " at speed over a small area: entered once and left once",
                    progress >= 14f && side < 0.5f && progress / took > 15f && ins == 1 && outs == 1,
                    ins + " entered, " + outs + " left; " + F(progress) + " m in " + F(took) + " s, " + F(side) + " m beside the centre, largest step " + F(maxStep) + " m, seated " + seated);
                yield return Nw("unarea");
                var s = SeatOf(Pc(c));
                if (s) s.RequestExit(Pc(c));
                yield return Wait(1f);
                yield return T("clear");
            }

            yield return NewSight(c, at);
            yield return NewGrant();
        }

        // Does a player without mods see what a script places?
        private IEnumerator NewSight(ModPlayer c, Vector3 at)
        {
            var o = new Outcome();
            yield return Place(c, at);
            yield return Ready(c, o);
            var middle = Feet(c) + ahead * 6f;
            int from = log.Count, before = Ws.Host.Objects.Count;
            string[] kinds = { "flag", "beach_ball", "golf_cart" };
            for (int i = 0; i < 3; i++) yield return Nw("spawn " + kinds[i] + " " + N(OnGround(middle + Right * (3f * (i - 1))) + Vector3.up * 0.3f));
            yield return Wait(6f);
            var placedThings = Ws.Host.Objects.Arrivals().Where(x => x.IsValid).ToList();
            var drawn = placedThings.Select(x => x.GameObject.name + "@" + Point(x.GameObject.transform.position) + " drawn "
                + x.GameObject.GetComponentsInChildren<Renderer>().Count(r => r.enabled)).ToList();
            Check("NA a script places a flag, a ball and a cart (host)", Ws.Host.Objects.Count - before == 3, NwSaid(from, "spawned") + "; " + string.Join("; ", drawn));
            Step("NA", "sight placed client=" + Point(Body(c)));
            yield return Order("NA", "picture", 0, null, 10f, new Outcome());
            yield return CameraShot("na-sight-host", Body(c) - ahead * 2f + Vector3.up * 2.5f, middle + Vector3.up * 0.5f);
            yield return Wait(3f);
            from = log.Count;
            yield return Nw("clear");
            var gone = new Outcome();
            yield return Until(() => Ws.Host.Objects.Count == before, 10f, gone);
            Check("NA object:remove takes all three away (host)", gone.Ok, NwSaid(from, "removed") + "; " + Ws.Host.Objects.Count + " objects");
            yield return Wait(2f);
            Step("NA", "sight removed");
            yield return Order("NA", "picture", 0, null, 10f, new Outcome());
            yield return Wait(3f);
        }

        // A call another mod adds: it works with the host's permission and stops without it.
        private IEnumerator NewGrant()
        {
            yield return GrantStarted("NA module");
            yield return GrantChange("NA module call with the permission", true);
            Approved().Value = false;
            yield return GrantChange("NA module call after the host takes the permission back", false);
            Approved().Value = true;
            yield return GrantChange("NA module call after the permission is given again", true);
        }

        private IEnumerator NewSky(ModPlayer c)
        {
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            yield return Nw("sky 12");
            yield return Wait(3f);
            double hour = Ws.Host.Hour() ?? -1;
            var weather = Ws.Host.Weather();
            bool start = hour > 11 && hour < 15;
            Step("NS", "before hour=" + F((float)hour) + " weather=" + weather);
            int from = log.Count, nights = 0, mornings = 0, changes = 0;
            Ws.ModeSetting.Value = TestPacks.SkyMode;
            var lastWeather = weather;
            float began = Time.realtimeSinceStartup;
            bool night = false;
            while (Time.realtimeSinceStartup - began < 12f)
            {
                double h = Ws.Host.Hour() ?? -1;
                if (h >= 22.5 && !night) { nights++; night = true; }
                if (h >= 0.5 && h < 2 && night) { mornings++; night = false; }
                if (Ws.Host.Weather() != lastWeather) { changes++; lastWeather = Ws.Host.Weather(); }
                yield return null;
            }
            bool changed = nights >= 3 && changes >= 3;
            Check("NS a mode changes hour and weather often (host)", start && changed,
                nights + " times 23, " + mornings + " times 1, " + changes + " weather changes; " + NwSaid(from, "sky ").Split('|')[0]);
            Step("NS", "ending");
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            double after = Ws.Host.Hour() ?? -1;
            Check("NS the mode ends: hour and weather are back (host)", changed && after > 11 && after < 16 && Ws.Host.Weather() == weather,
                "hour " + F((float)hour) + " -> " + F((float)after) + ", weather " + weather + " -> " + Ws.Host.Weather());
            Step("NS", "after hour=" + F((float)after) + " weather=" + Ws.Host.Weather());
            yield return Wait(5f);
        }

        // A runner 2.2 m away stays free; at 0.8 m "it" passes on.
        private IEnumerator TagTouch(string check, ModPlayer it, ModPlayer victim)
        {
            var third = new[] { P(0), P(1), Client() }.First(p => p.NetworkId != it.NetworkId && p.NetworkId != victim.NetworkId);
            var o = new Outcome();
            yield return Place(third, OnGround(start - ahead * 20f));
            yield return Ready(victim, o);
            var dir = new Vector3(Right.x, 0f, Right.z).normalized;
            yield return Place(it, OnGround(Feet(victim) + dir * 2.3f), o);
            float began = Time.realtimeSinceStartup, closest = float.MaxValue;
            while (Time.realtimeSinceStartup - began < 4f)
            {
                closest = Math.Min(closest, Flat(Body(it), Body(victim)));
                yield return null;
            }
            bool still = IsGreen(it) && !IsGreen(victim);
            Check(check + ": nothing at more than the reach", closest > 1.3f && closest < 3f && still,
                "closest " + F(closest) + " m, still the same it " + still);
            float tagged = float.NaN;
            for (int i = 0; i < 3 && !IsGreen(victim); i++)
            {
                yield return Place(it, OnGround(Feet(victim) + dir * (0.8f - 0.15f * i)), o);
                began = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - began < 2.5f && !IsGreen(victim))
                {
                    tagged = Flat(Body(it), Body(victim));
                    yield return null;
                }
            }
            yield return Wait(1f);
            Check(check + ": touch passes it on", still && IsGreen(victim) && !IsGreen(it),
                "last " + F(tagged) + " m apart, victim green " + IsGreen(victim) + ", old it green " + IsGreen(it));
            // Side by side the new it would tag straight back once its wait is over.
            yield return Place(it, OnGround(Feet(victim) - dir * 8f), o);
            Step("NT", check + " done");
        }

        private IEnumerator NewTag(ModPlayer c)
        {
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            var host = P(0);
            var o = new Outcome();
            Store(TestPacks.TagTest + "/area", "off");
            Store(TestPacks.TagTest + "/minutes", TestPacks.OneMinute);
            tagMark = log.Count;
            float began = Time.realtimeSinceStartup;
            string cWore = Clothes(Look(c)), hWore = Clothes(Look(host));
            yield return Switch(TestPacks.TagTestKey, () => Ws.ModeSetting.Value = TestPacks.TagTestKey);
            yield return Until(() => Green2().Count == 1, 40f, o);
            Check("NT the round starts with one green player of three", o.Ok && Net.Players.Count() == 3, Net.Players.Count() + " players, green " + Green2().Count);
            if (!o.Ok) yield break;
            Step("NT", "started");
            yield return Wait(10f);
            var it = Green2()[0];
            bool clientIt = it.NetworkId == c.NetworkId;
            var victim = clientIt ? host : c;
            yield return TagTouch(clientIt ? "NT the joined player tags the host" : "NT the host tags the joined player", it, victim);
            if (IsGreen(victim))
            {
                // The new it waits 3 s and the old one is safe for 5.
                yield return Wait(5f);
                yield return TagTouch(clientIt ? "NT the host tags the joined player" : "NT the joined player tags the host", victim, clientIt ? c : host);
            }
            Func<string> banner = () => new[] { "wins with", "Tie with" }.FirstOrDefault(t => OnScreen(t));
            var end = new Outcome();
            yield return Until(() => banner() != null, 90f, end);
            Check("NT the round ends by itself with the scores on the host's screen", end.Ok,
                (banner() ?? "no banner") + " after " + F(Time.realtimeSinceStartup - began) + " s");
            Step("NT", "ended");
            yield return Wait(3f);
            Check("NT after the end nobody is green and everybody wears what they wore", end.Ok && Green2().Count == 0 && Clothes(Look(c)) == cWore && Clothes(Look(host)) == hWore,
                "green " + Green2().Count + ", client " + cWore + " -> " + Clothes(Look(c)) + " | host " + hWore + " -> " + Clothes(Look(host)));
            yield return Wait(3f);
            Ws.ModeSetting.Value = "none";
            yield return Wait(5f);
        }

        // Exit to the main menu during a mode, then load again: the save keeps the values from before it.
        private IEnumerator NewMenu()
        {
            Ws.ModeSetting.Value = "none";
            yield return Wait(3f);
            yield return Nw("sky 12");
            yield return Wait(3f);
            double hour = Ws.Host.Hour() ?? -1;
            var weather = Ws.Host.Weather();
            Ws.ModeSetting.Value = TestPacks.SkyMode;
            yield return Wait(1.2f);
            var o = new Outcome();
            yield return Until(() => (Ws.Host.Hour() ?? 12) is double h && (h > 22.5 || h < 2), 8f, o);
            bool night = o.Ok;
            int saves = 0;
            Action saved = () => saves++;
            SaveGameManager.onPreSave += saved;
            yield return ReloadWorld(o);
            SaveGameManager.onPreSave -= saved;
            Check("NM the world is left during the mode and loaded again, and the game saved", night && o.Ok && saves > 0,
                "night before " + night + ", loaded " + o.Ok + ", saves " + saves);
            yield return Wait(10f);
            double after = Ws.Host.Hour() ?? -1;
            var now = Ws.Host.Weather();
            Check("NM the loaded world has the hour and weather from before the mode",
                night && o.Ok && saves > 0 && hour > 11 && hour < 15 && after > 11 && after < 18 && now == weather,
                "hour " + F((float)hour) + " -> " + F((float)after) + ", weather " + weather + " -> " + now + ", mode now " + (Ws.Scheduler.ActiveMode?.Key ?? "none"));
        }
    }
}
#endif
