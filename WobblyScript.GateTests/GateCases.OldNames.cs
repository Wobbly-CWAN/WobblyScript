using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a pack of 1.2 is told about a name from before: ON as it runs, OS as it loads.
    internal static partial class GateCases
    {
        private static void OldNameCases(List<GateCase> list)
        {
            Add(list, "ON1", () =>
            {
                var (rig, pack) = Kept12();
                // What a row's Where is in the script; a row for anything else has no trigger yet and fails here.
                var holders = new Dictionary<string, string>
                {
                    { "player", "p" }, { "area", "a" }, { "object", "o" }, { "color", "color" }, { "events", "events" },
                    { "timer", "timer" }, { "addons", "addons" }, { "log", "log" }, { "time", "time" }, { "notify", "notify" },
                    { "settings", "settings" }, { "world", "world" },
                };
                Check.That(OldNames.Rows.Length >= 7, "only " + OldNames.Rows.Length + " rows");
                foreach (var row in OldNames.Rows)
                {
                    // A row of nowhere is a global function.
                    if (row.Where.Length == 0)
                    {
                        Refuses(rig, pack, row.Old + "(1)", row.Text);
                        continue;
                    }
                    // Lua has its own words for calling a number; only a look at the file can name these.
                    if (row.Kind == OldNames.Kind.Form) continue;
                    if (row.Where == "events.on")
                    {
                        Refuses(rig, pack, "events.on('" + row.Old + "', function() end)", row.Text);
                        continue;
                    }
                    // events.on is a function: it speaks when it is called.
                    if (row.Where == "events" && row.Old == "on")
                    {
                        Refuses(rig, pack, "events.on('mine', function() end)", row.Text);
                        continue;
                    }
                    Check.That(holders.TryGetValue(row.Where, out var holder), "no trigger for " + row.Where + "." + row.Old);
                    Refuses(rig, pack, "local _ = " + holder + "." + row.Old, row.Text);
                }
                Refuses(rig, pack, "p:valid()", "player has no valid() since 1.2, use player.is_valid");
                Refuses(rig, pack, "p:position()", "player.position is a field since 1.2, no brackets");
                Refuses(rig, pack, "o:position()", "object.position is a field since 1.2, no brackets");
                Refuses(rig, pack, "position.new(1, 2, 3)()", "a position can't be called");
                Refuses(rig, pack, "p.position:offset(0, 0, 0)()", "a position can't be called");
                return OldNames.Rows.Length + " rows";
            });

            OldScanCases(list);
        }

        // Starts a pack of the files; the rig's log then holds what the scan found.
        private static (Rig, PackRuntime) Scanned(string main, string extra = "", params (string Path, string Text)[] files)
        {
            var rig = new Rig();
            rig.Approved.Add("p/world.spawn");
            var dir = Rig.Dir("p", main, extra);
            foreach (var f in files) dir.Memory[f.Path] = System.Text.Encoding.UTF8.GetBytes(f.Text);
            var pack = rig.Start(dir);
            rig.Idle();
            return (rig, pack);
        }

        // The scan's lines in the log, without the pack's id.
        private static string[] Finds(Rig rig) => rig.Host.Logs.Where(l => l.StartsWith("Warning [p] server/", StringComparison.Ordinal) ||
            l.StartsWith("Warning [p] shared/", StringComparison.Ordinal)).Select(l => l.Substring("Warning [p] ".Length)).ToArray();

        private static string[] Found(string code) => OldNameScan.Run(new[] { new PackFile { Path = "x", Source = code } })
            .Select(f => f.ToString()).ToArray();

        private static void StopsPack(string code, string text)
        {
            var (rig, pack) = Scanned(code);
            Check.That(pack == null && rig.Last.State == PackState.Refused, code + ": loaded; " + rig.LastErrors());
            Check.Equal("server/main.lua:1: " + text, rig.Last.Reason, code);
            Check.Equal("server/main.lua:1: " + text, string.Join(" & ", Finds(rig)), code + ", log");
        }

        // Loads and runs, with one warning.
        private static Rig Warned(string main, string find, params (string Path, string Text)[] files)
        {
            var (rig, pack) = Scanned(main, "", files);
            Check.That(pack != null && rig.Last.State == PackState.Running, main + ": " + rig.Last.Reason + " " + rig.LastErrors());
            Check.Equal(find, string.Join(" & ", Finds(rig)), main);
            return rig;
        }

        private static void OldScanCases(List<GateCase> list)
        {
            Add(list, "OS1", () =>
            {
                // A member of an object: how a script gets one, and what the scan says when it isn't the row's text.
                var objects = new Dictionary<string, string>
                {
                    { "player", "players.all()[1]" }, { "area", Circle12 }, { "object", Spawn12 },
                };
                int stopped = 0, warned = 0, silent = 0;
                foreach (var row in OldNames.Rows)
                {
                    if (objects.TryGetValue(row.Where, out var made))
                    {
                        bool field = row.Old == "is_local";
                        var use = field ? "local _ = x.is_local" : "x:" + row.Old + "()";
                        var said = row.Old == "valid" ? "valid() is gone since 1.2, use .is_valid" : row.Text;
                        var (rig, pack) = Scanned("local x = " + made + " print('run', pcall(function() " + use + " end))",
                            Permits("world.spawn"));
                        Check.That(pack != null && rig.Last.State == PackState.Running, use + ": " + rig.Last.Reason);
                        Check.Equal("server/main.lua:1: " + said, string.Join(" & ", Finds(rig)), row.Where + " " + use);
                        Check.That(rig.Host.Logs.Any(l => l.Contains("run false") && l.EndsWith(row.Text, StringComparison.Ordinal)),
                            row.Where + " " + use + " ran: " + rig.LastErrors());
                        warned++;
                        continue;
                    }
                    // Keys of an options table and colours are only named as they run (ON1).
                    if (row.Where == "color" || row.Where.StartsWith("world.", StringComparison.Ordinal))
                    {
                        Check.Equal(0, Found("local _ = " + row.Where + "." + row.Old + "(1, { " + row.Old + " = 2 })").Length, row.Where);
                        silent++;
                        continue;
                    }
                    var code = row.Where.Length == 0 ? row.Old + "(1)"
                        : row.Where == "events.on" ? "events.on(\"" + row.Old + "\", print)"
                        : row.Where == "events" && row.Old == "on" ? "events.on('mine', print)"
                        : row.Where + "." + row.Old + "()";
                    StopsPack(code, row.Text);
                    stopped++;
                }
                Check.Equal(OldNames.Rows.Length, stopped + warned + silent, "rows");
                StopsPack("log.debug('x')", "log.debug is gone since 1.2");
                StopsPack("print('a' .. log.info('x'))", "log.info is print(...) since 1.2");
                Warned("local p = players.all()[1] if false then p:position() end",
                    "server/main.lua:1: position is a field since 1.2, no brackets");
                return stopped + " stop, " + warned + " warn";
            });

            Add(list, "OS2", () =>
            {
                const string log = "log.info is print(...) since 1.2";
                var own = new (string Main, string Find, (string, string)[] Files)[]
                {
                    ("local log = { info = print } log.info('works')", "server/main.lua:1: " + log, null),
                    ("local function f(log) log.info('works') end f({ info = print })", "server/main.lua:1: " + log, null),
                    ("require('shared/own')\nlog.info('works')", "server/main.lua:2: " + log,
                        new[] { ("shared/own.lua", "log = { info = print }") }),
                    ("notify = {}\nfunction notify.all(t) print(t) end\nnotify.all('works')",
                        "server/main.lua:3: notify.all is gone since 1.2", null),
                    ("function wait(t) print(t) end\nwait('works')", "server/main.lua:2: wait is called task.wait since 1.2", null),
                    ("_G['log'] = { info = print }\nlog.info('works')", "server/main.lua:2: " + log, null),
                    ("_G.log = { info = print }\nlog.info('works')", "server/main.lua:2: " + log, null),
                    ("rawset(_G, 'log', { info = print })\nlog.info('works')", "server/main.lua:2: " + log, null),
                    ("function _G.wait(t) print(t) end\nwait('works')", "server/main.lua:2: wait is called task.wait since 1.2", null),
                    ("require('shared/own')\nlog.info('works')", "server/main.lua:2: " + log,
                        new[] { ("shared/own.lua", "_G[\"log\"] = { info = print }") }),
                    ("require('shared/own')\nlog.info('works')", "server/main.lua:2: " + log,
                        new[] { ("shared/own.lua", "rawset(_G, \"log\", { info = print })") }),
                };
                foreach (var (main, find, files) in own)
                {
                    var rig = Warned(main, find, files ?? new (string, string)[0]);
                    Check.That(rig.Host.Logged("[p] works"), main + " didn't run: " + rig.LastErrors());
                }
                // Reading the name, or setting it in a table of the pack's, doesn't make it the pack's own.
                foreach (var code in new[]
                {
                    "local _ = _G['log'] == nil", "local t = {} t['log'] = 1", "rawset({}, 'log', 1)", "local _ = rawget(_G, 'log')",
                })
                {
                    var finds = OldNameScan.Run(new[] { new PackFile { Path = "x", Source = code + "\nlog.info(1)" } });
                    Check.That(finds.Count == 1 && finds[0].Stops, code + ": doesn't stop");
                }
                return own.Length + " own names";
            });

            Add(list, "OS3", () =>
            {
                foreach (var code in new[]
                {
                    "my.world.hour()", "t:wait(1)", "task.wait(1)", "x.log.y()", "x:time.real()", "local h = world.hour",
                    "world.hour = 1", "local w = settings.get_up", "function a.valid() end valid()", "wait = 1",
                    "world.set_hour(1)", "t.fix(1)", "is_local = 2",
                })
                    Check.Equal("", string.Join(" & ", Found(code)), code);
                return "";
            });

            Add(list, "OS4", () =>
            {
                var (rig, pack) = Scanned(string.Join("\n", Enumerable.Repeat("log.info(1)", 30)));
                Check.That(pack == null, "it loaded");
                Check.Equal("server/main.lua:1: log.info is print(...) since 1.2 (and 29 more, see the log)", rig.Last.Reason, "reason");
                var finds = Finds(rig);
                Check.Equal(20, finds.Length, "lines");
                Check.Equal("server/main.lua:20: log.info is print(...) since 1.2", finds[19], "the last");
                Check.Equal(1, rig.Host.LogCount("[p] and 10 more"), "the rest");
                return "";
            });

            Add(list, "OS5", () =>
            {
                foreach (var code in new[]
                {
                    "-- log.info(1) wait(1)", "--[[\nlog.info(1)\n]] --[==[ ]] wait(1) ]==]", "x = 'log.info(1)' .. \"wait(1)\"",
                    "x = [==[\n]] log.info(1)\n]==]", "x = 'a\\' log.info(1)'", "#!it's\nx = ' log.info(1)'",
                    "x = 'never closed log.info(1)",
                })
                    Check.Equal("", string.Join(" & ", Found(code)), code);
                return "";
            });

            Add(list, "OS6", () =>
            {
                foreach (var (code, line) in new[]
                {
                    ("\r\n\r\nlog.info(1)\r\n", 3),
                    ("x = [[\r\n\r\n]]\r\nlog.info(1)", 4),
                    ("--[[\n\n]]\nlog.info(1)", 4),
                    ("x = 'a\\\nb'\nlog.info(1)", 3),
                    ("\uFEFF#!x\nlog.info(1)", 2),
                })
                    Check.Equal("x:" + line + ": log.info is print(...) since 1.2", string.Join(" & ", Found(code)), code);
                return "";
            });
        }
    }
}
