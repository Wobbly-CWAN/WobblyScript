using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Who counts as there: a player, once they have appeared in the world. Player 1 is the host, the others joined.
    internal static partial class GateCases
    {
        private static ArrivalLook Joiner(bool body = true, float input = 0) =>
            new ArrivalLook { Id = 2, HasBody = body, InputAt = input };

        // Who appeared at this look, and by which sign.
        private static string Appeared(Arrivals arrivals, double now, params ArrivalLook[] all) =>
            string.Join(" ", arrivals.Look(all, now).Select(a => a.Id + ":" + a.By));

        // A pack that counts its calls, and moves, dresses down, paints and greets whoever joins.
        private const string Welcomes =
            "players.joined:connect(function(p) print('joined', p.name) p:hide_outfit() p:tint(color.rgb(0, 0, 1)) " +
            "p:teleport(position.new(10, 2, 10)) p:banner('go') end)";

        // A joined player with a body and clothes who is still loading.
        private static void Loads(Rig rig, uint id)
        {
            rig.Host.AddPlayer(id, "P" + id, false);
            rig.Host.Loading.Add(id);
            rig.Host.Looks[id] = new HoldLook(false, false, false);
            rig.Host.NewBody(id);
            rig.Host.Dress(id);
        }

        // What the handler of Welcomes did to a player: calls, outfit, paint, place, banners.
        private static string Welcomed(Rig rig, uint id)
        {
            var h = rig.Host;
            var p = h.PlayerList.Single(x => x.Id == id);
            return Count(rig, "joined P" + id) + " " + h.Outfits[id].Worn + " " + Colour(h.Bodies[id].Now) + " " + p.X + " " +
                h.Banners.Count(b => b.Target == id && b.Text == "go");
        }

        private static string Untouched => "0 True 1,1,1 2 0";
        private static string Greeted => "1 False " + Colour(new Rgb(0, 0, 1)) + " 10 1";

        private static Rig Welcoming(out PackRuntime pack)
        {
            var rig = new Rig();
            rig.Host.TeleportsNow = rig.Host.TeleportsMove = true;
            pack = rig.Load("case", "modes.register{ id = 'm', on_start = function() " + Welcomes + " end }");
            return rig;
        }

        private static void Arrivals12(List<GateCase> list)
        {
            Add(list, "JN1", () =>
            {
                var a = new Arrivals();
                var host = new ArrivalLook { Id = 1, IsPrimary = true, IsLocal = true };
                var second = new ArrivalLook { Id = 2, IsLocal = true };
                Check.Equal("1:host", Appeared(a, 0, host, second), "the host's first player at once");
                Check.That(a.Has(1) && !a.Has(2) && !a.Has(3), "who is there");
                second.HasBody = true;
                Check.Equal("2:body", Appeared(a, 1, host, second), "a second player on the host's PC, with a body");
                return "";
            });

            Add(list, "JN2", () =>
            {
                var a = new Arrivals();
                for (int i = 0; i < 3; i++) Check.Equal("", Appeared(a, i, Joiner()), "a body alone");
                for (int i = 3; i < 6; i++) Check.Equal("", Appeared(a, i, Joiner(input: 5)), "one time, again and again");
                Check.Equal("", Appeared(a, 6, Joiner(input: 0)), "no input read");
                Check.Equal("", Appeared(a, 7, Joiner(input: 5)), "the same time after none");
                Check.Equal("", Appeared(a, 8, Joiner(input: 6)), "one change, as a reset makes");
                Check.Equal("", Appeared(a, 9, Joiner(body: false, input: 7)), "three times and no body");
                Check.Equal("2:input", Appeared(a, 10, Joiner(input: 7)), "three times and a body");
                return "";
            });

            Add(list, "JN3", () =>
            {
                var a = new Arrivals();
                Check.Equal("", Appeared(a, 10, Joiner(body: false)), "first seen");
                Check.Equal("", Appeared(a, 54.9, Joiner(body: false)), "44.9 s later");
                var late = a.Look(new[] { Joiner(body: false) }, 55).Single();
                Check.Equal("2:time:45", late.Id + ":" + late.By + ":" + late.After, "45 s later");
                var unread = Joiner(body: false);
                unread.InputUnknown = true;
                a.Clear();
                Check.Equal("", Appeared(a, 0, unread), "input unknown, no body");
                unread.HasBody = true;
                Check.Equal("2:body", Appeared(a, 1, unread), "input unknown, a body");
                return "";
            });

            Add(list, "JN4", () =>
            {
                var a = new Arrivals();
                var own = Joiner();
                own.IsLocal = true;
                Check.Equal("2:body", Appeared(a, 0, own), "there");
                Check.Equal("", Appeared(a, 1, own), "told once");
                Check.Equal("", Appeared(a, 100, Joiner(body: false)), "body gone");
                Check.That(a.Has(2), "still there");
                Check.Equal("", Appeared(a, 101), "gone");
                Check.That(!a.Has(2), "forgotten");
                Check.Equal("", Appeared(a, 102, Joiner()), "back: judged again, and waited for anew");
                Check.Equal("2:body", Appeared(a, 103, own), "there again");
                a.Clear();
                Check.That(!a.Has(2), "cleared");
                return "";
            });

            Add(list, "JN5", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "players.joined:connect(function(p) print('joined', p.name) end) " +
                    "players.left:connect(function(p) print('left', p.name) end)");
                Loads(rig, 2);
                Play(rig, 1);
                Says(rig, pack, "#players.all(), (players.find('2')), (players.find('P2'))", "1 nil nil");
                rig.Host.RemovePlayer(2);
                Play(rig, 1);
                Check.Equal("1|0|0", Count(rig, "joined Alice") + "|" + Count(rig, "joined P2") + "|" + Count(rig, "left P2"),
                    "never counted");
                return "";
            });

            Add(list, "JN6", () =>
            {
                var rig = Welcoming(out _);
                SwitchTo(rig, "case:m");
                Loads(rig, 2);
                Play(rig, 10);
                Check.Equal(Untouched, Welcomed(rig, 2), "while loading");
                rig.Host.Loading.Remove(2);
                Play(rig, 3);
                Check.Equal(Greeted, Welcomed(rig, 2), "once there");
                return "";
            });

            Add(list, "JN7", () =>
            {
                var rig = Welcoming(out _);
                Loads(rig, 2);
                Loads(rig, 3);
                rig.Host.Loading.Remove(3);
                Play(rig, 1);
                SwitchTo(rig, "case:m");
                Play(rig, 3);
                Check.Equal(Untouched, Welcomed(rig, 2), "while loading");
                Check.Equal(Greeted, Welcomed(rig, 3), "one who was there");
                rig.Host.Loading.Remove(2);
                Play(rig, 10);
                Check.Equal(Greeted, Welcomed(rig, 2), "once there");
                Check.Equal(Greeted, Welcomed(rig, 3), "no second call");
                return "";
            });

            Add(list, "JN8", () =>
            {
                var rig = With(2);
                rig.Load("case", "for _, e in ipairs{'joined', 'left', 'respawned'} do players[e]:connect(function(p) " +
                    "if p.name == 'P2' then print(e) end end) end");
                rig.Host.BodyIds[2] = 1;
                Play(rig, 1);
                rig.Host.States[(2, PlayerState.Dead)] = true;
                rig.Host.BodyIds.Remove(2);
                rig.Host.Looks.Remove(2);
                Play(rig, 60);
                rig.Host.States[(2, PlayerState.Dead)] = false;
                rig.Host.BodyIds[2] = 2;
                Play(rig, 1);
                Check.Equal("1|0|1", Count(rig, "joined") + "|" + Count(rig, "left") + "|" + Count(rig, "respawned"), "one of each");
                return "";
            });

            Add(list, "JN9", () =>
            {
                var rig = new Rig();
                Loads(rig, 2);
                rig.Host.NoToolkit.Add(2);
                rig.Load("case", "players.status('x')");
                Play(rig, 10);
                Check.Equal("", Sent(rig), "while loading");
                rig.Host.Loading.Remove(2);
                Play(rig, 0.9);
                Check.Equal("", Sent(rig), "0.9 s after they appeared");
                Play(rig, 1.1);
                Check.Equal("2:x", Sent(rig), "2 s after");
                Play(rig, 10);
                Check.Equal("2:x", Sent(rig), "one banner");
                return "";
            });

            Add(list, "JN10", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var scope = Open(pack, "area");
                Loads(rig, 2);
                rig.Host.Place(2, 20, 2, 20);
                In(rig, pack, scope, "a = areas.circle(position.new(20, 2, 20), 5) " +
                    "a.entered:connect(function(p) print('in', p.name, p.is_valid) end) " +
                    "players.joined:connect(function(p) print('joined', p.name) end)");
                Play(rig, 5);
                Says(rig, pack, "#a:players()", "0");
                Check.Equal(0, Count(rig, "in P2 true"), "not entered while loading");
                int from = rig.Host.Logs.Count;
                rig.Host.Loading.Remove(2);
                Play(rig, 2);
                Check.Equal("joined P2 in P2 true", Marks(rig, from), "entered after joined");
                return "";
            });

            Add(list, "JN11", () =>
            {
                var rig = new Rig();
                rig.Load("case", "modes.register{ id = 'm', on_start = function() end }");
                foreach (var mode in new[] { "none", "case:m" })
                {
                    SwitchTo(rig, mode);
                    rig.Host.ArrivalCalls.Clear();
                    rig.Diff.Poll(rig.S, rig.Host);
                    Check.Equal("look players", string.Join(" ", rig.Host.ArrivalCalls.Take(2)), "at mode " + mode);
                }
                return "";
            });

            // Another mod's event can name somebody who is still loading.
            Add(list, "JN12", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var scope = Open(pack, "named");
                Loads(rig, 2);
                pack.Script.Globals["who"] = pack.Handles.Get(2);
                In(rig, pack, scope, "kept = who");
                Says(rig, pack, "type(who.name), who.is_valid", "string false");
                return "";
            });

            Add(list, "JN13", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var scope = Open(pack, "named");
                Loads(rig, 2);
                rig.Host.BodyIds[2] = 1;
                pack.Script.Globals["who"] = pack.Handles.Get(2);
                In(rig, pack, scope, "who.left:connect(function() print('own left') end) " +
                    "who.respawned:connect(function() print('own respawned') end)");
                rig.Host.Loading.Remove(2);
                Play(rig, 1);
                rig.Host.BodyIds[2] = 2;
                Play(rig, 1);
                rig.Host.RemovePlayer(2);
                Play(rig, 1);
                Check.Equal("1|1", Count(rig, "own respawned") + "|" + Count(rig, "own left"), "heard; " + rig.LastErrors());
                return "";
            });
        }
    }
}
