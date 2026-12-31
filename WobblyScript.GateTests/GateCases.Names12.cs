using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The names that 1.2 adds to what a pack sees.
    internal static partial class GateCases
    {
        private static void Names12(List<GateCase> list)
        {
            Add(list, "AP1", () =>
            {
                var w = new ThingWorld();
                var rig = w.Rig;
                var thing = w.Module.Thing<Item>("thing", i => i.Alive);
                var area = w.Module.Part<Lamp>("area");
                area.Event("entered");
                thing.Add(area, i => i.Lamp);
                w.Module.Function("get", c => c.Return(ScriptValue.Of(thing, w.Items[c.Args.Text(0)])));
                var item = w.Put("a", "A");
                var pack = Holding(w, "a");
                Keep(rig, pack, "a.area.entered:connect(function() log.info('say own') end) " +
                    "lib.area.entered:connect(function(t) log.info('say all', t == a, t.is_valid) end)");
                thing.Raise(item, "area.entered");
                rig.Idle();
                Check.Equal("own, all true true", Said(rig), "heard; " + rig.LastErrors());
                Says(rig, pack, "local c = areas.circle(position.new(0, 0, 0), 5) return tostring(c) .. ' ' .. tostring(c.is_valid)",
                    "area#1 true", "core's area");
                return "";
            });

            Add(list, "BA1", () =>
            {
                var (rig, pack) = Two12();
                Says(rig, pack, "return select('#', players.banner('a')) .. tostring(players.banner('b'))", "1true", "answer");
                Check.Equal("all:a", Sent(rig), "one banner to everyone");
                return "";
            });

            Add(list, "BA2", () =>
            {
                var (rig, pack) = Two12();
                Says(rig, pack, "return tostring(players.find('2'):banner('a'))", "true", "answer");
                Check.Equal("2:a", Sent(rig), "that player only");
                return "";
            });

            Add(list, "BA3", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "p = players.find('2')");
                rig.Host.RemovePlayer(2);
                Says(rig, pack, "local ok, why = p:banner('a') return tostring(ok) .. ' ' .. why", "false player left", "after they left");
                return "";
            });

            Add(list, "BA4", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "p = players.find('2')");
                Refuses(rig, pack, "players.banner(p, 'a')", "players.banner(text) is for everyone, use player:banner(text) for one");
                Refuses(rig, pack, "p.banner('a')", "call it with ':' like player:banner(text)");
                Check.Equal("", Sent(rig), "banners");
                return "";
            });

            Add(list, "BA5", () =>
            {
                var (rig, pack) = Two12();
                const string say = "local out = {} for _, t in ipairs{ %s } do local ok, why = players.banner(t) out[#out + 1] = " +
                    "why or tostring(ok) end return table.concat(out, ', ')";
                Says(rig, pack, say.Replace("%s", "'a', 'b', 'c', 'd', 'e'"), "true, true, true, true, too many banners are waiting",
                    "five at once");
                Says(rig, pack, say.Replace("%s", "'a'"), "that banner was just shown", "the same text");
                return "";
            });

            Add(list, "BA6", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "players.banner('first') players.banner('old', { replace = 'k' }) players.banner('new', { replace = 'k' })");
                Play(rig, 30);
                Check.Equal("all:first all:new", Sent(rig), "the second replaced the first");
                Refuses(rig, pack, "players.banner('a', { replce = 'k' })", "players.banner: unknown option replce");
                return "";
            });

            Add(list, "PT1", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "print('a', 1, nil, true)");
                Check.That(rig.Host.Logs.Contains("Info [case] a 1 nil true"), string.Join(" | ", rig.Host.Logs));
                return "";
            });

            Add(list, "PT2", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "print(position.new(1, 2, 3), color.red, players.all()[1])");
                Check.That(rig.Host.Logs.Contains("Info [case] (1.0, 2.0, 3.0) #e53935 player#1"), string.Join(" | ", rig.Host.Logs));
                return "";
            });

            Add(list, "PT3", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "warn('a') warn(string.rep('x', 5000))");
                Check.That(rig.Host.Logs.Contains("Warning [case] a"), rig.LastErrors());
                var line = rig.Host.Logs.Single(l => l.Contains("xxxx"));
                Check.Equal(Limits.LogLineChars, line.Length - "Warning ".Length, "a long line");
                return "";
            });

            Add(list, "TI1", () =>
            {
                var (rig, pack) = Two12();
                Keep(rig, pack, "t = time.now()");
                Play(rig, 30);
                Says(rig, pack, "local d = time.now() - t return d >= 30 and d < 31", "true", "30 seconds later");
                Refuses(rig, pack, "time.now(1)", "time.now takes no arguments, got 1");
                return "";
            });

            Add(list, "PN1", () =>
            {
                var (rig, pack) = Two12();
                rig.Host.AddPlayer(3, "<b>Sam</b>\n", false);
                rig.Host.AddPlayer(4, "<>", false);
                Says(rig, pack, "return players.find('3').name .. ',' .. players.find('4').name", "bSam/b,Player", "names");
                return "";
            });

            Add(list, "PN2", () =>
            {
                var (rig, pack) = Two12();
                rig.Host.AddPlayer(3, "<Sam>", false);
                rig.Host.AddPlayer(4, "2", false);
                rig.Host.AddPlayer(5, "Kim", false);
                rig.Host.AddPlayer(6, "kim", false);
                const string find = "local p, why = players.find(%s) return p and p.id or why";
                foreach (var (key, wanted, what) in new[]
                {
                    ("'3'", "3", "by id"), ("'sam'", "3", "the name as read"), ("'<SAM>'", "3", "the name as it is"),
                    ("'<Bo>'", "no player called Bo", "nobody"), ("'KIM'", "2 players are called KIM", "two"),
                    ("'2'", "2", "an id wins over a name"),
                })
                    Says(rig, pack, find.Replace("%s", key), wanted, what);
                return "";
            });

            Add(list, "PN3", () =>
            {
                var (rig, pack) = Two12();
                Says(rig, pack, "local p = players.find('1') return tostring(p.is_on_host_pc) .. tostring(players.find('2').is_on_host_pc) " +
                    ".. tostring(p:has_permission('a.b'))", "truefalsefalse", "as is_local and has_perm");
                Says(rig, pack, "local p = players.find('2') return tostring(p:hide_outfit()) .. tostring(p:show_outfit())", "truetrue", "outfit");
                Refuses(rig, pack, "players.find('2'):hide_outfit(false)", "player.hide_outfit takes no arguments, got 1");
                Refuses(rig, pack, "players.find('2'):has_permission(1)",
                    "bad argument #1 to 'has_permission' (1 to 64 characters of a-z, 0-9, '_', '.' and '-')");
                return "";
            });

            Add(list, "US1", () =>
            {
                var rig = new Rig();
                rig.Module("test.lib").Function("go", c => { });
                rig.Module("test.paint", grant: "test.paint", label: "paint");
                var pack = rig.Load12("case", "", ", \"optional\": { \"test.lib\": 1, \"test.gone\": 1, \"test.paint\": 1 }");
                const string use = "local lib, why = use('%s') return why or tostring(lib)";
                Says(rig, pack, use.Replace("%s", "test.lib"), "test.lib", "by name alone");
                Says(rig, pack, use.Replace("%s", "test.gone"), "test.gone isn't installed", "optional and missing");
                Says(rig, pack, use.Replace("%s", "test.paint"), "test.paint needs the permission test.paint in permissions", "not listed");
                Refuses(rig, pack, "use('test.other')", "test.other isn't in this pack's \"uses\"");
                Refuses(rig, pack, "use('players')", "players is there already, use(...) is for other mods");
                Refuses(rig, pack, "use('color')", "color is there already, use(...) is for other mods");
                Refuses(rig, pack, "use('test.lib', 1)", "use takes only the name: the number stands in wobblyscript.json");
                return "";
            });

            Add(list, "SET1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "", ", \"settings\": [" +
                    "{ \"id\": \"quiet\", \"name\": \"Quiet\", \"type\": \"toggle\", \"default\": false }, " +
                    "{ \"id\": \"minutes\", \"name\": \"Minutes\", \"type\": \"choice\", \"values\": [\"5\", \"10\"], \"default\": \"5\" }]");
                const string read = "return tostring(settings.quiet) .. ' ' .. type(settings.quiet) .. ' ' .. settings.minutes";
                Says(rig, pack, read, "false boolean 5", "the defaults");
                rig.Host.Settings["case/quiet"] = "true";
                rig.Host.Settings["case/minutes"] = "10";
                Says(rig, pack, read, "true boolean 10", "changed by the host while running");
                Refuses(rig, pack, "local _ = settings.minuts", "this pack has no setting 'minuts', did you mean 'minutes'?");
                Refuses(rig, pack, "local _ = settings.zzzzzzzz", "this pack has no setting 'zzzzzzzz'");
                Refuses(rig, pack, "settings.minutes = '10'", "settings can't be changed");
                return "";
            });

            Add(list, "RS1", () =>
            {
                foreach (var (api, spawn, busy, gone, vehicle, stopped, failed) in new[]
                {
                    ("1.2", "world.spawn('%s', position.new(0, 0, 0)", "still busy, try again in a moment", "it's gone",
                        "vehicles can't be anchored", "not available right now", "the game didn't do it"),
                    ("1.1", "world.spawn('%s', 0, 0, 0", "busy", "gone", "not for vehicles", "unavailable", "failed"),
                })
                {
                    var rig = new Rig();
                    rig.Approved.Add("case/world.spawn");
                    var pack = rig.Start(Rig.Dir12("case", "", Asks(api == "1.1" ? "spawn" : "world.spawn"), api));
                    string Spawn(string kind, string options = "") => spawn.Replace("%s", kind) + options + ")";
                    const string fix = "local ok, why = o:%s() return tostring(why)";
                    var anchor = fix.Replace("%s", api == "1.1" ? "fix" : "anchor");

                    rig.Host.HoldSpawns = true;
                    Keep(rig, pack, "o = " + Spawn("flag"));
                    Says(rig, pack, anchor, busy, api + " not there yet");
                    rig.Host.AnswerSpawns();
                    rig.Host.HoldSpawns = false;
                    Says(rig, pack, "o:remove() " + fix.Replace("%s", api == "1.1" ? "loosen" : "release"), gone, api + " removed");
                    Keep(rig, pack, "o = " + Spawn("taxi"));
                    Says(rig, pack, anchor, vehicle, api + " a vehicle");
                    rig.Host.SpawnAnswers.Enqueue("failed");
                    Keep(rig, pack, Spawn("flag", ", { done = function(o, ok, why) said = why end }"));
                    Says(rig, pack, "return said", failed, api + " done");
                    rig.Host.Available = false;
                    Says(rig, pack, "local o, why = " + Spawn("flag") + " return why", stopped, api + " no objects");
                }
                return "";
            });

            Add(list, "WO1", () =>
            {
                var (rig, pack) = Two12();
                const string read = "return world.hour .. ' ' .. world.weather";
                Says(rig, pack, read, rig.Host.HourNow + " " + rig.Host.Weathers()[rig.Host.Weather()], "now");
                rig.Host.HourNow = 7;
                Says(rig, pack, "return world.hour", "7", "read at each access");
                Refuses(rig, pack, "local _ = world.wether", "world has no member 'wether', did you mean 'weather'?");
                Refuses(rig, pack, "world.hour()", "attempt to call a number value");
                Refuses(rig, pack, "world.hour = 3", "world.hour can't be set");
                return "";
            });

            Add(list, "WO2", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Load12("case", "", Asks("world.spawn"));
                rig.Host.KnownPrefabs = new HashSet<string> { "f1" };
                const string spawn = "local o, why = world.spawn('%s', position.new(0, 0, 0)) return why or o.kind";
                Says(rig, pack, "local k = world.kinds() return #k .. ' ' .. k[1].kind", "1 flag", "kinds of this version");
                Says(rig, pack, "return #world.kinds('zz')", "0", "filtered");
                Says(rig, pack, spawn.Replace("%s", "flag"), "flag", "known");
                Says(rig, pack, spawn.Replace("%s", "taxi"), "not in this game version", "other version");
                Refuses(rig, pack, "world.spawn('flagg', position.new(0, 0, 0))", "no kind 'flagg', did you mean 'flag'?");
                return "";
            });

            Add(list, "OA1", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Load12("case", "", Asks("world.spawn"));
                Keep(rig, pack, "o = world.spawn('flag', position.new(0, 0, 0)) v = world.spawn('taxi', position.new(5, 0, 0))");
                Says(rig, pack, "return tostring(o:anchor()) .. tostring(o:release())", "truetrue", "a prop");
                Says(rig, pack, "local ok, why = v:anchor() return why", "vehicles can't be anchored", "a vehicle");
                Says(rig, pack, "return select('#', o:remove())", "0", "remove gives nothing");
                Says(rig, pack, "local ok, why = o:anchor() return why", "it's gone", "gone");
                return "";
            });

            Add(list, "PM1", () =>
            {
                const string spawn = "local o, why = world.spawn('flag', position.new(0, 0, 0)) return why or o.kind";
                foreach (var (listed, ticked, wanted, log) in new[]
                {
                    (true, true, "flag", null),
                    (true, false, "not allowed", "the host hasn't allowed \"world.spawn\""),
                    (false, true, "not allowed", "needs \"world.spawn\" in the manifest's \"permissions\""),
                })
                {
                    var rig = new Rig();
                    if (ticked) rig.Approved.Add("case/world.spawn");
                    var pack = rig.Load12("case", "", listed ? Asks("world.spawn") : "");
                    Says(rig, pack, spawn, wanted, wanted);
                    if (log != null) rig.Expect(log);
                }
                return "";
            });

            Add(list, "CH1", () =>
            {
                var (rig, pack) = Two12();
                Says(rig, pack, "return tostring(world.is_cheats_on)", "false", "off");
                rig.Host.CheatsOn = true;
                Says(rig, pack, "return tostring(world.is_cheats_on)", "true", "on");
                return "";
            });
        }

        // A 1.2 pack with Alice and Bob there.
        private static (Rig, PackRuntime) Two12()
        {
            var rig = With(2);
            return (rig, rig.Load12("case", ""));
        }

        // The banners so far, as target and text.
        private static string Sent(Rig rig) =>
            string.Join(" ", rig.Host.Banners.Select(b => (b.Target?.ToString() ?? "all") + ":" + b.Text));
    }
}
