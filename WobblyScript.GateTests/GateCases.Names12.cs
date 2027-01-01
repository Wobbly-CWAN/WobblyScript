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
                Keep(rig, pack, "a.area.entered:connect(function() print('say own') end) " +
                    "lib.area.entered:connect(function(t) print('say all', t == a, t.is_valid) end)");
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
                Says(rig, pack, say.Replace("%s", "'a', 'b', 'c', 'd', 'e'"), "true, true, true, true, true",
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

            // The toolkit's word for a banner it didn't send is for the log; a script gets one of its own reasons.
            Add(list, "BA7", () =>
            {
                var (rig, pack) = Two12();
                int text = 0;
                foreach (var (word, reason) in new[]
                {
                    ("NoPeer", "player left"), ("NotAuthority", "not the host"), ("Failed", "the game didn't do it"),
                    ("NoSession", "not available right now"), ("SomethingNew", "not available right now"),
                })
                {
                    rig.Host.BannerRefusal = word;
                    for (int i = 0; i < 2; i++)
                        Says(rig, pack, "local ok, why = players.banner('" + ++text + "') return tostring(ok) .. ', ' .. why",
                            "false, " + reason, word);
                    Check.Equal(1, rig.Host.LogCount("a banner wasn't sent: " + word), word + " in the log");
                }

                // A banner that waited has nobody to answer.
                rig.Host.BannerRefusal = null;
                Keep(rig, pack, "players.banner('first') players.banner('second')");
                rig.Host.BannerRefusal = "Busy";
                Play(rig, 10);
                Check.Equal(1, rig.Host.LogCount("a banner wasn't sent: Busy"), "a waiting one");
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
                var pack = rig.Load("case", "", ", \"optional\": { \"test.lib\": 1, \"test.gone\": 1, \"test.paint\": 1 }");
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
                var pack = rig.Load("case", "", ", \"settings\": [" +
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
                var rig = new Rig();
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Start(Rig.Dir("case", "", Permits("world.spawn")));
                string Spawn(string kind, string options = "") => "world.spawn('" + kind + "', position.new(0, 0, 0)" + options + ")";
                const string fix = "local ok, why = o:%s() return tostring(why)";
                var anchor = fix.Replace("%s", "anchor");

                rig.Host.HoldSpawns = true;
                Keep(rig, pack, "o = " + Spawn("flag"));
                Says(rig, pack, anchor, "still busy, try again in a moment", "not there yet");
                rig.Host.AnswerSpawns();
                rig.Host.HoldSpawns = false;
                Says(rig, pack, "o:remove() " + fix.Replace("%s", "release"), "it's gone", "removed");
                Keep(rig, pack, "o = " + Spawn("taxi"));
                Says(rig, pack, anchor, "vehicles can't be anchored", "a vehicle");
                rig.Host.SpawnAnswers.Enqueue("failed");
                Keep(rig, pack, Spawn("flag", ", { done = function(o, ok, why) said = why end }"));
                Says(rig, pack, "return said", "the game didn't do it", "done");
                rig.Host.Available = false;
                Says(rig, pack, "local o, why = " + Spawn("flag") + " return why", "not available right now", "no objects");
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
                var pack = rig.Load("case", "", Permits("world.spawn"));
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
                var pack = rig.Load("case", "", Permits("world.spawn"));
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
                    var pack = rig.Load("case", "", listed ? Permits("world.spawn") : "");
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

            Add(list, "MP3", () =>
            {
                foreach (var (map, name) in new[]
                {
                    (MapKind.Island, "island"), (MapKind.Space, "space"), (MapKind.ArcadeLobby, "arcade_lobby"),
                    (MapKind.Arcade, "arcade"), (MapKind.Other, "other"),
                })
                {
                    var rig = new Rig();
                    rig.Host.Map = map;
                    var pack = rig.Load("case", "warn('at load ' .. world.map)");
                    rig.Expect("at load " + name);
                    Says(rig, pack, "return world.map", name, name);
                }
                return "";
            });

            Add(list, "MP2", () =>
            {
                var rig = new Rig();
                const string main = "warn('on ' .. world.map)";
                rig.Load("case", main);
                rig.Expect("on island");
                rig.S.StopAll("world unloading", true);
                rig.S.Packs.Clear();
                rig.Host.Map = MapKind.Space;
                rig.Load("case", main);
                rig.Expect("on space");
                return "";
            });

            Add(list, "MR1", () =>
            {
                const string start = "on_start = function() end }";
                var (hill, race) = (Declares("hill"), Declares("hill", "race"));
                foreach (var (main, modes, why) in new[]
                {
                    ("modes.register{ " + start, hill, null),
                    ("modes.register{ id = 'hill', " + start, hill, null),
                    ("modes.register{ id = 'hil', " + start, hill, "wobblyscript.json has no mode 'hil', did you mean 'hill'?"),
                    ("modes.register{ " + start, race,
                        "modes.register: this pack has 2 modes, say which: id = \"hill\" or id = \"race\""),
                    ("modes.register{ name = 'Hill', " + start, hill, "the name stands in wobblyscript.json, not here"),
                    ("modes.register{ onstop = 1, " + start, hill, "modes.register: unknown option onstop"),
                    ("modes.register{ " + start, "", "wobblyscript.json lists no modes"),
                })
                {
                    var rig = new Rig();
                    rig.Start(Rig.Dir("case", main, modes));
                    rig.Idle();
                    var reason = rig.Last.Reason;
                    Check.That(why == null ? reason == null : reason != null && reason.EndsWith(why), main + ": " + reason);
                }
                return "";
            });

            Add(list, "MR2", () =>
            {
                var rig = new Rig();
                rig.Load("case", "modes.register{ id = 'hill', on_start = function() end } task.wait(0.1)", Declares("hill", "race"));
                Play(rig, 1);
                Check.Equal(1, rig.Host.LogCount("[case] wobblyscript.json lists the mode 'race', but no modes.register is for it"), "warnings");
                Check.Equal(1, rig.Host.LogCount("no modes.register"), "for one mode");
                return "";
            });

            Add(list, "MSP1", () =>
            {
                var (rig, pack) = Hill(Makes + "task.wait(0.5) players.joined:connect(function(p) p:tint(color.red) " +
                    "print(modes.stop('Red wins')) print('went on') end)");
                rig.Host.NewBody(1);
                Play(rig, 1);
                Ended(rig, pack);
                var said = rig.Host.Logs.Where(l => l.Contains("[case] ")).Select(l => l.Substring(l.IndexOf("[case] ") + 7)).ToList();
                Check.That(string.Join("|", said).Contains("true|went on|stopped true|Hill ended: Red wins"), string.Join("|", said));
                Check.Equal("Hill ended: Red wins", string.Join("|", rig.Host.Feeds), "feed");
                Check.Equal(" (Red wins)", rig.S.ModeNote("case:hill"), "note");
                Check.Equal(new Rgb(1, 1, 1), rig.Host.Bodies[1].Now, "tint back");
                return "";
            });

            Add(list, "MSP2", () =>
            {
                const string end = "commands.register{ id = 'end', run = function() modes.stop('cmd') end } ";
                foreach (var (onStart, feed) in new[]
                {
                    ("modes.stop('early') print('went on')", "Hill ended: early"),
                    ("modes.stop('waits') task.wait(5) print('never')", "Hill ended: waits"),
                    ("task.wait(0.2) modes.stop('late')", "Hill ended: late"),
                    ("task.every(0.2, function() modes.stop('every') end)", "Hill ended: every"),
                    ("", "Hill ended: cmd"),
                    ("modes.stop('first') print(modes.stop('second'))", "Hill ended: first"),
                    ("modes.stop()", "Hill ended"),
                })
                {
                    var (rig, pack) = Hill(Makes + onStart, end);
                    if (onStart == "") Cmd(rig, 1, "end", isHost: true);
                    Play(rig, 6);
                    Ended(rig, pack);
                    Check.Equal(1, Stops12(rig), "on_stop, " + feed);
                    Check.Equal(feed, string.Join("|", rig.Host.Feeds), "feed");
                    Check.That(!rig.Host.Logged("never"), "went on past the wait");
                }
                return "";
            });

            Add(list, "MSP3", () =>
            {
                const string stop = "local ok, why = modes.stop() return tostring(ok) .. ' ' .. tostring(why)";
                const string refused = "false no game mode of this pack is running";
                var rig = new Rig();
                var pack = rig.Load("case", "modes.register{ id = 'hill', on_start = function() end, " +
                    "on_stop = function() print(modes.stop('x')) end }", Declares("hill"));
                var other = rig.Load("other", "");
                Says(rig, pack, stop, refused, "no mode");
                Refuses(rig, pack, "modes.stop(1)", "bad argument #1 to 'modes.stop' (string expected)");
                SwitchTo(rig, "case:hill");
                Says(rig, other, stop, refused, "another pack's mode");
                Check.That(rig.S.ActiveMode != null, "ended");
                SwitchTo(rig, "none");
                Check.Equal(1, rig.Host.LogCount("[case] " + refused), "inside on_stop");
                Check.Equal(0, rig.Host.Feeds.Count, "feed");
                return "";
            });

            Add(list, "MSP4", () =>
            {
                foreach (var then in new[] { "error('boom')", "while true do end" })
                {
                    var (rig, pack) = Hill(Makes + "modes.stop('x') " + then);
                    Play(rig, 1);
                    Ended(rig, pack);
                    Check.Equal(1, Stops12(rig), "on_stop, " + then);
                    Check.Equal("Hill ended: x", string.Join("|", rig.Host.Feeds), then);
                }
                return "";
            });

            Add(list, "MSP5", () =>
            {
                var rig = new Rig();
                rig.Module("test.host").Function("pick", c => rig.S.RequestMode("case:race"));
                var pack = rig.Load("case", "local host = use('test.host') " +
                    "modes.register{ id = 'hill', on_start = function() modes.stop('a') host.pick() end, " +
                    "on_stop = function() print('stopped') end } modes.register{ id = 'race', on_start = function() end }",
                    Declares("hill", "race") + ", \"uses\": { \"test.host\": 1 }");
                SwitchTo(rig, "case:hill");
                Play(rig, 1);
                Check.Equal(1, rig.Host.LogCount("[case] stopped"), "on_stop");
                Check.Equal("Hill ended: a", string.Join("|", rig.Host.Feeds), "one end");
                Check.Equal("case:race", rig.S.ActiveMode?.Key, "the host's pick");
                return "";
            });

            Add(list, "CA1", () =>
            {
                var rig = With(2);
                var pack = rig.Load("case", "commands.register{ id = 'a', who = 'everyone', run = function(p, words) " +
                    "local answers = { text = { 'hi' }, number = { 2.5 }, no = { false, 'not now' }, yes = { true }, nothing = {}, " +
                    "none = { nil, 'x' }, table = { {} }, fn = { print }, userdata = { p }, bare = { false }, " +
                    "tags = { '<b>x\\n' }, long = { string.rep('y', 300) } } return table.unpack(answers[words[1]]) end }");
                const string no = "error: a command answers with text, a number or false and a reason";
                foreach (var (word, remote, wanted) in new[]
                {
                    ("text", false, "1: hi"), ("number", false, "1: 2.5"), ("no", false, "1 error: not now"), ("yes", false, ""),
                    ("nothing", false, ""), ("none", false, ""), ("table", false, "1 " + no), ("fn", false, "1 " + no),
                    ("userdata", false, "1 " + no), ("bare", false, "1 " + no), ("tags", false, "1: <b>x\n"), ("tags", true, "2: bx"),
                    ("long", false, "1: " + Texts.Cut(new string('y', 300), 200)),
                })
                {
                    rig.Host.Answers.Clear();
                    Check.Equal("sent to case", Cmd(rig, remote ? 2u : 1u, "a " + word, remote, !remote), word);
                    Check.Equal(wanted, string.Join("|", rig.Host.Answers), word + " " + rig.LastErrors());
                }
                var other = new Rig();
                other.Start(Rig.Dir("case", "commands.register{ name = 'a', run = function() end }"));
                other.Idle();
                Check.That(other.Last.Reason != null && other.Last.Reason.EndsWith("name is called id since 1.2"), other.Last.Reason);
                return "";
            });

            Add(list, "CA2", () =>
            {
                var rig = With(2);
                var pack = rig.Load("case", "commands.register{ id = 'slow', who = 'everyone', " +
                    "run = function() task.wait(1) return 'done' end }");
                Cmd(rig, 1, "slow", isHost: true);
                Check.Equal(0, rig.Host.Answers.Count, "before the wait is over");
                Play(rig, 2);
                Check.Equal("1: done", string.Join("|", rig.Host.Answers), "after it");
                rig.Host.Answers.Clear();
                Cmd(rig, 2, "slow", remote: true);
                rig.Host.RemovePlayer(2);
                Play(rig, 2);
                Check.Equal(0, rig.Host.Answers.Count, "they left");
                return "";
            });

            Add(list, "CA3", () =>
            {
                var rig = With(1);
                rig.Load("case", "commands.register{ id = 'bad', run = function() error('boom') end }");
                Check.Equal("sent to case", Cmd(rig, 1, "bad", isHost: true), "answer");
                Check.Equal(0, rig.Host.Answers.Count, "no answer of its own");
                rig.Expect("boom");
                return "";
            });

            Add(list, "MF1", () =>
            {
                string Toggle(string id) => ", \"settings\": [{ \"id\": \"" + id + "\", \"name\": \"S\", " +
                    "\"type\": \"toggle\", \"default\": false }]";
                const string named = " can only have letters, digits and _, like round_time";
                foreach (var (extra, runtime, why) in new[]
                {
                    (", \"permissions\": [\"world.spawn\"]", "1.2", null),
                    (", \"grants\": []", "1.2", "\"grants\" is called \"permissions\" since 1.2"),
                    (", \"permissions\": [\"spawn\"]", "1.2", "the permission \"spawn\" is called \"world.spawn\" since 1.2"),
                    (", \"permissions\": 1", "1.2", "permissions must be a list"),
                    (", \"entry\": {}", "1.2", "\"entry\" is gone since 1.2: the script is always server/main.lua"),
                    (Toggle("round_time2"), "1.2", null),
                    (Toggle("round-time"), "1.2", "settings: 'round-time'" + named),
                    (Toggle("2nd"), "1.2", "settings: '2nd'" + named),
                    (Toggle("end"), "1.2", "settings: 'end'" + named),
                    ("", "soon", "\"wobblyscript\" must be a version like \"1.2\""),
                })
                    Check.Equal(why, Rig.Info(Rig.Dir("case", "", extra, runtime)).Reason, runtime + " " + extra);
                return "";
            });
        }

        // The manifest's "modes"; each is called by its id with a capital.
        private static string Declares(params string[] ids) => ", \"modes\": [" + string.Join(", ",
            ids.Select(i => "{ \"id\": \"" + i + "\", \"name\": \"" + char.ToUpperInvariant(i[0]) + i.Substring(1) + "\" }")) + "]";

        // A pack whose mode "Hill" runs with this on_start; its on_stop says whether the thing was still there.
        private static (Rig, PackRuntime) Hill(string onStart, string top = "")
        {
            var rig = new Rig();
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Load("case", top + "modes.register{ on_start = function() " + onStart + " end, " +
                "on_stop = function() print('stopped', thing ~= nil and thing.is_valid) end }", Permits("world.spawn") + Declares("hill"));
            SwitchTo(rig, "case:hill");
            return (rig, pack);
        }

        // A 1.2 pack with Alice and Bob there.
        private static (Rig, PackRuntime) Two12()
        {
            var rig = With(2);
            return (rig, rig.Load("case", ""));
        }

        // The banners so far, as target and text.
        private static string Sent(Rig rig) =>
            string.Join(" ", rig.Host.Banners.Select(b => (b.Target?.ToString() ?? "all") + ":" + b.Text));
    }
}
