using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // 1.2: YW positions without a direction, BP player.body_position, BQ a full banner queue makes room.
    internal static partial class GateCases
    {
        // Sends each text in one chunk and logs the answers.
        private static string Banners(Rig rig, PackRuntime pack, string texts, string send = "players.banner(t)")
        {
            int at = rig.Host.Logs.Count;
            Keep(rig, pack, "local out = {} for _, t in ipairs{ " + texts + " } do local ok, why = " + send +
                " out[#out + 1] = why or tostring(ok) end " + (pack.Old ? "log.info" : "print") + "('answers', table.concat(out, ', '))");
            var line = rig.Host.Logs.Skip(at).FirstOrDefault(l => l.Contains("] answers ")) ?? "";
            return line.Substring(line.IndexOf("] answers ", StringComparison.Ordinal) + 10);
        }

        // The banners to one target, each with the whole seconds since the first one.
        private static string Shown(Rig rig, uint? target)
        {
            var sent = rig.Host.Banners.Where(b => b.Target == target).ToList();
            return string.Join(" | ", sent.Select(b => (int)Math.Round(b.At - sent[0].At) + " " + b.Text));
        }

        private static string Shots(Rig rig) => string.Join("|", rig.Host.Banners.Select(b => b.Text));

        private static void Counted(Rig rig, params PackRuntime[] packs)
        {
            foreach (var pack in packs)
                foreach (var scope in pack.Scopes)
                    Check.Equal(rig.S.Banners.Count(scope), scope.QueuedBanners, "count of " + pack.Info.Id);
        }

        private const string Scores = "'0 : 1', '0 : 2', '0 : 3', '0 : 4', '0 : 5', 'Blue wins!'";
        private const string AllTaken = "true, true, true, true, true, true";

        private static void Direction12(List<GateCase> list)
        {
            Add(list, "YW1", () =>
            {
                var (rig, pack) = Kept12();
                Says(rig, pack, "local a, b = position.new(1, 2, 3), position.new(1, 2, 3, 0) return tostring(a.yaw) .. ' ' .. " +
                    "b.yaw .. ' ' .. a:facing(90).yaw .. ' ' .. tostring(a:offset(1, 0, 0).yaw) .. ' ' .. b:offset(1, 0, 0).yaw",
                    "nil 0 90 nil 0", "yaw");
                return "";
            });

            Add(list, "YW2", () =>
            {
                var (rig, pack) = Kept12();
                Says(rig, pack, "return tostring(position.new(1, 2, 3) == position.new(1, 2, 3, 0)) .. ' ' .. " +
                    "tostring(position.new(1, 2, 3) == position.new(1, 2, 3))", "false true", "==");
                return "";
            });

            Add(list, "YW3", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.TeleportsNow = true;
                Keep(rig, pack, "p:teleport(position.new(1, 2, 3)) p:teleport(position.new(1, 2, 3, 90))");
                Check.Equal("1:1,2,3, 1:1,2,3,90", Moved(rig), "what the host got");
                return "";
            });

            Add(list, "YW4", () =>
            {
                var (rig, pack) = Field(3);
                var other = new Rig();
                other.Approved.Add("case/players.control");
                var control = other.Load12("case", "", Permits("players.control"));
                Keep(other, control, "players.all()[1]:respawn(position.new(1, 2, 3))");
                Check.Equal((float?)null, other.Host.Respawns.Single().Yaw, "respawn");

                var (kept, holder) = Kept12();
                Keep(kept, holder, "o:teleport(position.new(1, 2, 3))");
                Check.Equal((float?)null, kept.Host.ObjectMoves.Single().Yaw, "object:teleport");

                rig.Host.NearSpots.Add(new Vec3 { X = 7 });
                rig.Host.NearSpots.Add(new Vec3 { X = 8 });
                Returns(rig, pack, "players.teleport({position.new(1, 2, 3)})", "true");
                Check.Equal("1:1,2,3, 2:7,0,0, 3:8,0,0,", Moved(rig), "players.teleport");
                return "";
            });

            Add(list, "YW5", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.TeleportsNow = true;
                rig.Host.AddPlayer(2, "P2", false);
                rig.Host.NearSpots.Add(new Vec3 { X = 7 });
                rig.Host.Objects.Values.Single().Yaw = 180;
                Keep(rig, pack, "players.teleport({o})");
                Check.Equal("180 180", string.Join(" ", rig.Host.Teleports.Select(t => t.Yaw)), "both face as the thing does");
                return "";
            });

            Add(list, "YW6", () =>
            {
                var (rig, pack) = Kept12();
                Keep(rig, pack, "local at = position.new(1, 2, 3) world.spawn('flag', at) areas.box(at, 2, 2, 2)");
                Check.Equal(0f, rig.Host.Objects.Values.Last().Yaw, "spawned");
                Check.Equal(2, rig.Host.Objects.Count, "spawns; " + rig.LastErrors());
                Says(rig, pack, "return tostring(areas.box(position.new(1, 2, 3), 2, 2, 2).is_valid)", "true", "box");
                return "";
            });

            Add(list, "YW7", () =>
            {
                var rig = With();
                rig.Host.TeleportsNow = true;
                rig.Host.FreeSpots.Add(new Vec3 { X = 4, Y = 5, Z = 6 });
                var pack = rig.Load("case", "");
                Keep(rig, pack, "local p = players.all()[1] p:teleport(1, 2, 3) local s = p:free_spots(1)[1] " +
                    "log.info('spot', s.x, s.y, s.z, s.yaw)");
                Check.Equal("1:1,2,3,", Moved(rig), "teleport");
                Check.That(rig.Host.Logs.Contains("Info [case] spot 4 5 6 nil"), string.Join(" | ", rig.Host.Logs));
                return "";
            });

            Add(list, "BP1", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.Place(1, 5, 2, 3);
                rig.Host.FeetAt[1] = new ScriptPosition(5, 1, 3, 90);
                Says(rig, pack, "local b = p.body_position return b.x .. ' ' .. b.y .. ' ' .. b.z .. ' ' .. tostring(b.yaw) " +
                    ".. ' ' .. p.position.y", "5 2 3 nil 1", "body and feet");
                Refuses(rig, pack, "p:body_position()", "player.body_position is a field, no brackets");
                return "";
            });

            Add(list, "BP2", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.Place(1, 5, 2, 3, false);
                Says(rig, pack, "return tostring(p.body_position)", "nil", "no body");
                rig.Host.Place(1, 5, 2, 3);
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "return tostring(p.body_position)", "nil", "left");
                return "";
            });

            Add(list, "BP3", () =>
            {
                bool Tags(float bodies, float feet)
                {
                    var g = new TagGame(2);
                    g.Play();
                    uint it = g.It(), runner = g.Runner();
                    g.Put(it, 0);
                    g.Host.FeetAt[it] = new ScriptPosition(0, 0, 0, 0);
                    g.Host.FeetAt[runner] = new ScriptPosition(feet, 0, 0, 0);
                    g.Put(runner, bodies);
                    g.Run(1);
                    g.Clean();
                    return g.It() == runner;
                }
                Check.That(Tags(1.1f, 1.9f), "bodies 1.1 m apart: no tag");
                Check.That(!Tags(1.9f, 1.1f), "bodies 1.9 m apart: tagged");
                return "";
            });

            Add(list, "BQ1", () =>
            {
                var rig = With();
                var pack = rig.Load12("case", "modes.register{ id = 'm', on_start = function() local out = {} " +
                    "for _, t in ipairs{ " + Scores + " } do out[#out + 1] = tostring(players.banner(t)) end " +
                    "print('answers', table.concat(out, ', ')) modes.stop() end }");
                SwitchTo(rig, "case:m");
                Play(rig, 16);
                Check.That(rig.Host.Logs.Contains("Info [case] answers " + AllTaken), string.Join(" | ", rig.Host.Logs));
                Check.Equal("0 0 : 1 | 4 0 : 4 | 8 0 : 5 | 12 Blue wins!", Shown(rig, null), "shown");
                return "";
            });

            Add(list, "BQ2", () =>
            {
                var (rig, pack) = Two12();
                Check.Equal(AllTaken, Banners(rig, pack, Scores), "everyone");
                Check.Equal(AllTaken, Banners(rig, pack, Scores, "players.find('2'):banner(t)"), "player 2");
                Play(rig, 16);
                const string wanted = "0 0 : 1 | 4 0 : 4 | 8 0 : 5 | 12 Blue wins!";
                Check.Equal(wanted, Shown(rig, null), "everyone");
                Check.Equal(wanted, Shown(rig, 2), "player 2");
                return "";
            });

            Add(list, "BQ3", () =>
            {
                var (rig, pack) = Two12();
                Banners(rig, pack, "'a', 'b', 'c', 'd', 'e'");
                Check.Equal("true, that banner was just shown", Banners(rig, pack, "'b', 'a'"), "pushed out, then shown");
                Play(rig, 16);
                Check.Equal("a|d|e|b", Shots(rig), "shown");
                return "";
            });

            Add(list, "BQ4", () =>
            {
                var rig = With(2);
                var a = rig.Load12("a", "");
                var b = rig.Load12("b", "");
                Banners(rig, a, "'a0', 'a1', 'a2', 'a3'");
                Check.Equal("true", Banners(rig, b, "'b1'"), "B's");
                Check.Equal("true", Banners(rig, a, "'a4'"), "A's");
                Play(rig, 16);
                Check.Equal("a0|a3|b1|a4", Shots(rig), "shown");

                // an old pack's can make room for one of 1.2
                rig = With(2);
                var old = rig.Load("old", "");
                var newer = rig.Load12("b", "");
                Keep(rig, old, "for i = 0, 3 do notify.banner(nil, 'o' .. i) end");
                Check.Equal("true", Banners(rig, newer, "'b1'"), "full");
                Check.Equal("true", Banners(rig, newer, "'b2'"), "its own goes, though another has two");
                Play(rig, 16);
                Check.Equal("o0|o2|o3|b2", Shots(rig), "shown");
                return "";
            });

            Add(list, "BQ5", () =>
            {
                var rig = With(2);
                var packs = new[] { "a", "b", "c", "d" }.Select(id => rig.Load12(id, "")).ToList();
                Banners(rig, packs[0], "'shown', 'a'");
                Banners(rig, packs[1], "'b'");
                Banners(rig, packs[2], "'c'");
                Check.Equal("too many banners are waiting", Banners(rig, packs[3], "'d'"), "D's");
                Play(rig, 16);
                Check.Equal("shown|a|b|c", Shots(rig), "shown");
                return "";
            });

            Add(list, "BQ6", () =>
            {
                var rig = With(2);
                var pack = rig.Load("case", "");
                Check.Equal("true, true, true, true, queue full",
                    Banners(rig, pack, "'a', 'b', 'c', 'd', 'e'", "notify.banner(nil, t)"), "five at once");
                return "";
            });

            Add(list, "BQ7", () =>
            {
                var (rig, pack) = Two12();
                Banners(rig, pack, "'a0'");
                Banners(rig, pack, "'old'", "players.banner(t, { replace = 'k' })");
                Banners(rig, pack, "'a2', 'a3'");
                Check.Equal("true", Banners(rig, pack, "'new'", "players.banner(t, { replace = 'k' })"), "replaced");
                Play(rig, 16);
                Check.Equal("a0|new|a2|a3", Shots(rig), "shown");
                return "";
            });

            Add(list, "BQ8", () =>
            {
                var rig = With(2);
                var a = rig.Load12("a", "");
                var b = rig.Load12("b", "");
                Banners(rig, a, Scores);
                Counted(rig, a, b);
                Banners(rig, b, "'b1'");
                Counted(rig, a, b);
                Banners(rig, a, "'a4'");
                Counted(rig, a, b);
                return "";
            });
        }
    }
}
