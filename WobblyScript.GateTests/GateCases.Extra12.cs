using System.Collections.Generic;
using System.Linq;
using System.Text;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // More arguments than a call of a 1.2 pack takes, and what the options of its calls really do.
    internal static partial class GateCases
    {
        private const string YawHint = ": yaw is part of the position, use spot:facing(90) for a position called spot, or position.new(x, y, z, 90)";

        private static void Extra12(List<GateCase> list)
        {
            Add(list, "EX2", () =>
            {
                var (rig, pack) = Kept12();
                const string at = "position.new(1, 2, 3)";
                var calls = new[]
                {
                    ("p:teleport(" + at + ", {}, 5)", "player.teleport takes 2 arguments, got 3"),
                    ("p:respawn(" + at + ", {}, 5)", "player.respawn takes 2 arguments, got 3"),
                    ("p:free_spots(1, 2)", "player.free_spots takes 1 argument, got 2"),
                    ("p:tint(color.red, 1)", "player.tint takes 1 argument, got 2"),
                    ("p:tint(color.from_string('mauve'))", "player.tint takes 1 argument, got 2; the extra one is \"not a color name or #rrggbb\""),
                    ("p:hide_outfit(false)", "player.hide_outfit takes no arguments, got 1"),
                    ("p:shake(1, 1, 1)", "player.shake takes 2 arguments, got 3"),
                    ("p:has_permission('a.b', 1)", "player.has_permission takes 1 argument, got 2"),
                    ("p:distance_to(o, 1)", "player.distance_to takes 1 argument, got 2"),
                    ("a:contains(p, o)", "area.contains takes 1 argument, got 2"),
                    ("a:players(1)", "area.players takes no arguments, got 1"),
                    ("a:remove(1)", "area.remove takes no arguments, got 1"),
                    ("o:teleport(" + at + ", 90)", "object.teleport takes 1 argument, got 2"),
                    ("o:teleport(" + at + ", { yaw = 90 })", "object.teleport" + YawHint),
                    ("o:anchor(1)", "object.anchor takes no arguments, got 1"), ("o:release(1)", "object.release takes no arguments, got 1"),
                    ("o:remove(1)", "object.remove takes no arguments, got 1"),
                    ("o:distance_to(p, 1)", "object.distance_to takes 1 argument, got 2"),
                    (at + ":offset(1, 2, 3, 4)", "position.offset takes 3 arguments, got 4"),
                    (at + ":facing(1, 2)", "position.facing takes 1 argument, got 2"),
                    (at + ":distance_to(p, 1)", "position.distance_to takes 1 argument, got 2"),
                    ("areas.circle(" + at + ", 5, {}, 1)", "areas.circle takes 3 arguments, got 4"),
                    ("areas.box(" + at + ", 4, 4, 4, 90)", "areas.box takes 4 arguments, got 5"),
                    ("areas.box(" + at + ", 4, 4, 4, { yaw = 90 })", "areas.box" + YawHint),
                    ("world.spawn('flag', " + at + ", {}, 1)", "world.spawn takes 3 arguments, got 4"),
                    // Only in New, which the walk below doesn't reach.
                    ("task.delay(1, function() end, 1)", "task.delay takes 2 arguments, got 3"),
                    ("task.every(1, function() end, 1)", "task.every takes 2 arguments, got 3"),
                    ("task.wait(1, 2)", "task.wait takes 1 argument, got 2"),
                };
                foreach (var (call, text) in calls) Refuses(rig, pack, "local _ = " + call, text);
                NothingDone(rig, "extra arguments");
                Check.Equal(0, rig.Host.Respawns.Count, "respawns");
                Says(rig, pack, "return tostring(a.is_valid) .. tostring(o.is_valid)", "truetrue", "still there");
                Says(rig, pack, "return tostring(p:teleport(" + at + ", nil, nil, nil))", "true", "nils at the end");

                // Every other function of core: one more than its Max.
                int plain = 0;
                foreach (var def in rig.S.Modules.All.Where(d => d.Owner == ModuleRegistry.CoreOwner && !GoneIn12(d.Name) && d.Name != "wait").Concat(CoreApi.NewLibraries))
                    foreach (var pair in In12(def))
                    {
                        var name = def.Name == pair.Key ? pair.Key : def.Name + "." + pair.Key;
                        int max = (CoreApi.New.TryGetValue(def.Name + "." + pair.Key, out var newer) ? newer : pair.Value).Max;
                        Check.That(max != ModuleFn.Unset, name + " doesn't say how many arguments it takes");
                        if (max < 0) continue;
                        Refuses(rig, pack, name + "(" + string.Join(", ", Enumerable.Repeat("1", max + 1)) + ")", ", got " + (max + 1));
                        plain++;
                    }
                Check.That(plain >= 19, "only " + plain + " functions");
                // A 1.1 pack may go on passing more. It never waits for a move, so the game answers the one under way first.
                rig.Host.Moves.ForEach(move => move(null));
                rig.Host.AddPlayer(2, "Bob", false);
                var older = rig.Start(Rig.Dir12("older", "", runtime: "1.1"));
                Says(rig, older, "return #players.all(1, 2) .. ' ' .. tostring(players.all()[1].teleport(1, 2, 3, nil, 5))", "2 true", "1.1");
                return calls.Length + " calls, " + plain + " functions";
            });

            Add(list, "EX3", () =>
            {
                var rig = new Rig();
                rig.Host.TeleportsNow = true;
                rig.Approved.Add("opts/" + CorePermissions.PlayersControl);
                rig.Approved.Add("opts/world.spawn");
                var pack = rig.Load12("opts", "p = players.all()[1] task.spawn(function() " +
                    "p:teleport(position.new(1, 2, 3), { done = function(who, ok) log.info('moved', who == p, ok) end }) " +
                    "made = world.spawn('flag', position.new(1, 2, 3), { done = function(o, ok) log.info('made', o == made, ok) end }) end)",
                    Permits("world.spawn", CorePermissions.PlayersControl));
                rig.Run(60);
                Check.Equal(1, rig.Host.LogCount("moved true true"), "teleport's done: " + rig.LastErrors());
                Check.Equal(1, rig.Host.LogCount("made true true"), "spawn's done: " + rig.LastErrors());
                Refuses(rig, pack, "p:teleport(position.new(1, 2, 3), { speed = 1 })", "player.teleport: unknown option speed");
                Refuses(rig, pack, "p:teleport(position.new(1, 2, 3), { yaw = 90 })", "player.teleport" + YawHint);
                Refuses(rig, pack, "p:respawn({ speed = 1 })", "player.respawn: unknown option speed");
                Refuses(rig, pack, "p:respawn({ yaw = 90 })", "player.respawn" + YawHint);
                Refuses(rig, pack, "p:respawn({ yaw = 90, x = 1, y = 2, z = 3 })", "player:respawn: use player:respawn(position.new(x, y, z, yaw))");
                foreach (var bad in new[] { "0/0, 0, 0", "0, 1e9, 0", "0, 0, 1/0", "0, 0, 0, 1e300" })
                    Says(rig, pack, "local ok, why = p:respawn(position.new(" + bad + ")) return tostring(ok) .. ' ' .. why",
                        "false position out of range", bad);
                Check.Equal(0, rig.Host.Respawns.Count, "respawned at the usual place");
                return "";
            });

            Add(list, "PO13", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("tall", "box = areas.box(position.new(0, 0, 0), 4000, 4000, 4000)");
                foreach (var (y, inside) in new[] { (-1.0, "false"), (1, "true"), (1900, "true") })
                    Check.Equal(inside, Holds(rig, pack, 0, y, 0), "y " + y);
                Says(rig, pack, "local who = box:players() return #who .. ' ' .. tostring(who[1] == players.all()[1])", "1 true", "players");
                foreach (var from in new[] { "position.new(0/0, 0, 0)", "position.new(1e308, 0, 0)" })
                    Says(rig, pack, "return tostring(" + from + ":distance_to(position.new(-1e308, 0, 0)) == math.huge)", "true", from);
                return "";
            });

            Add(list, "CO9", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                string Sent(string code)
                {
                    rig.Host.Banners.Clear();
                    rig.Host.Time += 60;
                    Says(rig, pack, "return tostring(notify.banner(nil, " + code + "))", "true", code);
                    rig.Idle();
                    return rig.Host.Banners.Single().Text;
                }
                // 41 letters, each in its own colour, are 984 bytes; 16 more letters make exactly 1,000.
                const string colored = "string.rep(color.text(color.red, 'a'), 41)";
                Check.Equal(1000, Encoding.UTF8.GetByteCount(Sent(colored + " .. string.rep('a', 16)")), "1,000 bytes");
                // An accented letter is one character and two bytes.
                var accented = Sent(colored + " .. string.rep('\u00e9', 8)");
                Check.Equal(992, accented.Length, "accented, characters");
                Check.Equal(1000, Encoding.UTF8.GetByteCount(accented), "accented, bytes");
                Check.Equal(200, Sent("string.rep('a', 5000)").Length, "long and plain is cut, no error");
                // To one player the tags stay whole too.
                rig.Host.Banners.Clear();
                rig.Host.Time += 60;
                Says(rig, pack, "return tostring(notify.banner(players.all()[1], color.text(color.red, string.rep('a', 300))))", "true", "to one");
                rig.Idle();
                Check.That(rig.Host.Banners.Single().Text.EndsWith("a\u2026</color>", System.StringComparison.Ordinal), rig.Host.Banners[0].Text);
                rig.Host.Banners.Clear();
                rig.Host.Time += 60;
                foreach (var (code, bytes) in new[]
                {
                    (colored + " .. string.rep('a', 17)", "1,001"),
                    (colored + " .. string.rep('\u00e9', 8) .. 'a'", "1,001"),
                    ("string.rep(color.text(color.red, 'a'), 42)", "1,008"),
                    ("string.rep('<color=a>', 100000) .. 'x'", "900,001"),
                    ("string.rep('</color>', 126)", "1,008"),
                })
                    Refuses(rig, pack, "notify.banner(nil, " + code + ")", "notify.banner: that banner is too long to send: " + bytes +
                        " bytes with its colour tags, at most 1,000. Shorten it or use fewer colours");
                Check.Equal(0, rig.Host.Banners.Count, "banners");
                return "";
            });
        }
    }
}
