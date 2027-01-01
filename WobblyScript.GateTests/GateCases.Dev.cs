using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group V: dev mode and the ws commands.
    internal static partial class GateCases
    {
        private static void Write(string root, string source, string id, string file, string text)
        {
            var path = Path.Combine(root, "CWAN", source, id, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static void WritePack(string root, string source, string id, string main)
        {
            Write(root, source, id, PackManifest.FileName, Rig.Manifest(id, "", "1.2"));
            Write(root, source, id, "server/main.lua", main);
        }

        /// <summary><c>ws words...</c> as the host typed it, then the queues run. Errors are marked.</summary>
        private static string Ws(Rig rig, string line, bool dev = true, Func<bool> reload = null, uint? actor = 1)
        {
            var said = new List<string>();
            var words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();
            // As the toolkit reads a typed line: a final "confirm", in any case, comes off the words.
            bool confirmed = words.Count > 0 && words[words.Count - 1].Equals("confirm", StringComparison.OrdinalIgnoreCase);
            if (confirmed) words.RemoveAt(words.Count - 1);
            WsCommands.Run(rig.S, words, line, confirmed, actor, dev, reload ?? (() => true), said.Add, e => said.Add("error: " + e));
            rig.Idle();
            return string.Join("\n", said);
        }

        private static void Dev(List<GateCase> list)
        {
            // The dev copy wins; a file being written reloads once, after it settles; a refused pack that is fixed reloads.
            Add(list, "V1", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
                try
                {
                    WritePack(root, "scripts", "case", "print('installed')");
                    WritePack(root, "scripts-dev", "case", "print('dev')");
                    Write(root, "scripts", "broken", PackManifest.FileName, "{");
                    Write(root, "scripts", "broken", "server/main.lua", "print('mended')");

                    bool dev = true;
                    var sources = FolderSource.Installed(root, () => dev);
                    var rig = new Rig();
                    var registry = new PackRegistry(rig.Host, sources);
                    var watch = new DevWatch(sources);
                    var picked = new[] { "case", "broken" };
                    double now = 100;
                    Action start = () =>
                    {
                        watch.Watch(picked, now, true);
                        registry.Scan(newWorld: true);
                        foreach (var id in picked) rig.S.StartPack(registry.Get(id), Side.Server, SessionKind.Offline);
                        rig.Idle();
                    };
                    Func<bool> look = () => watch.Poll(now += 1);
                    Action<string> reloads = what =>
                    {
                        Check.That(!look(), what + ": reloaded on the first look");
                        Check.That(look(), what + ": no reload once it settled");
                        rig.S.UnloadAll("reload");
                        rig.Host.Logs.Clear();
                        start();
                        Check.That(!look() && !look(), what + ": reloaded again");
                    };

                    start();
                    Check.That(rig.Host.Logged("[case] dev") && !rig.Host.Logged("[case] installed"), "which copy: " + Lines(rig));
                    Check.Equal(PackState.Refused, registry.Get("broken").State, "broken");
                    Check.That(!look() && !look(), "a reload with nothing changed");

                    Action<string> save = text => Write(root, "scripts-dev", "case", "server/main.lua", text);
                    save("print('half");
                    Check.That(!look(), "reloaded on the first look");
                    Check.That(!watch.Poll(now + 0.5), "looked twice in a second");
                    save("print('half way");
                    Check.That(!look(), "reloaded while it was still changing");
                    save("print('second')");
                    reloads("an edit");
                    Check.That(rig.Host.Logged("[case] second"), "the edit isn't running: " + Lines(rig));

                    save("oops(");
                    reloads("a syntax error");
                    Check.Equal(PackState.Refused, registry.Get("case").State, "with a syntax error");
                    save("print('third')");
                    reloads("the syntax error fixed");
                    Check.That(rig.Host.Logged("[case] third"), "not picked up again: " + Lines(rig));

                    Write(root, "scripts", "broken", PackManifest.FileName, Rig.Manifest("broken", "", "1.2"));
                    reloads("a refused manifest fixed");
                    Check.Equal(PackState.Running, registry.Get("broken").State, "broken, fixed");

                    Write(root, "scripts-dev", "case", "shared/util.lua", "return 1");
                    reloads("a new shared file");

                    dev = false;
                    reloads("dev mode off");
                    Check.That(rig.Host.Logged("[case] installed"), "the dev copy still runs: " + Lines(rig));
                    Write(root, "scripts-dev", "case", "server/main.lua", "print('ignored')");
                    Check.That(!look() && !look(), "a change in a folder that isn't read");
                    return "";
                }
                finally { try { Directory.Delete(root, true); } catch (IOException) { } }
            });

            // A reload is a fresh start: Lua's end hooks run, faults are forgotten, and every permission is asked again.
            Add(list, "V2", () =>
            {
                var rig = new Rig();
                rig.Module("t.adm", grant: "t.admin", label: "Ban").Function("ban", c => { });
                rig.Module("t.kik", grant: "t.kick", label: "Kick").Function("kick", c => { });
                const string main =
                    "task.every(1, function() print('tick') end)\n" +
                    "modes.register{ id='m', on_start=function() end, on_stop=function() print('mode stopped') end }";
                var first = Rig.Dir("case", main, Uses(("t.adm", 1)) + ", \"permissions\": [\"t.admin\"]");
                var other = Rig.Dir("bad", "");
                var dir = first;
                Func<PackRuntime> start = () =>
                {
                    rig.Last = Rig.Info(dir);
                    var started = rig.S.StartPack(rig.Last, Side.Server, SessionKind.Offline);
                    rig.Idle();
                    return started;
                };
                Action reload = () =>
                {
                    rig.S.UnloadAll("reload");
                    rig.Host.Logs.Clear();
                };

                rig.Approved.Add("case/t.admin");
                Check.That(start() != null, "didn't start: " + rig.Last.Reason);
                rig.Start(other).Fault("on purpose");
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Check.That(rig.S.ActiveMode != null, "no mode");

                reload();
                Check.That(rig.S.ActiveMode == null && rig.S.Packs.Count == 0 && rig.S.SessionFaults.Count == 0, "left after the unload");
                var pack = start();
                Check.That(pack != null && rig.Start(other) != null, "didn't start again: " + rig.Last.Reason);
                Check.That(rig.S.ActiveMode == null, "the mode is still on");
                rig.Host.Logs.Clear();
                rig.Run((int)(1.5 / Rig.FrameSeconds));
                Check.Equal(1, rig.Host.LogCount("[case] tick"), "timers after a reload");

                rig.S.RequestMode("case:m");
                rig.Run(3);
                rig.Host.Logs.Clear();
                rig.S.UnloadAll("reload");
                Check.That(rig.Host.Logged("[case] mode stopped"), "the end hooks: " + Lines(rig));

                // a permission taken back
                Check.That(start() != null, "didn't start: " + rig.Last.Reason);
                rig.Approved.Remove("case/t.admin");
                reload();
                Check.That(start() == null, "it runs without its permission");
                Check.Equal(PackState.NotLoaded, rig.Last.State, "without the permission");
                Check.That(rig.Last.Reason.Contains("needs your OK: Ban"), rig.Last.Reason);

                // an update that asks for one more
                rig.Approved.Add("case/t.admin");
                Check.That(start() != null, "didn't start: " + rig.Last.Reason);
                dir = Rig.Dir("case", main, Uses(("t.adm", 1), ("t.kik", 1)) + ", \"permissions\": [\"t.admin\", \"t.kick\"]");
                reload();
                Check.That(start() == null && rig.Last.Reason.Contains("needs your OK: Kick"), "the new permission: " + rig.Last.Reason);
                return "";
            });

            Add(list, "V3", () =>
            {
                var rig = new Rig();
                rig.Module("t.adm", grant: "t.admin", label: "Ban");
                var pack = rig.Load("case", "");

                // dev mode off: neither runs nor reloads anything
                int reloads = 0;
                Func<bool> reload = () => { reloads++; return true; };
                Check.That(Ws(rig, "ws run case print('no')", false).StartsWith("error: ws run needs dev mode"), "run with dev mode off");
                Check.That(Ws(rig, "ws reload", false, reload).StartsWith("error: ws reload needs dev mode"), "reload with dev mode off");
                Check.That(reloads == 0 && !rig.Host.Logged("[case] no"), "it happened anyway");
                Check.Equal("reloading the script packs", Ws(rig, "ws reload", true, reload), "reload");
                Check.Equal(1, reloads, "reloads");
                Check.Equal("error: no script packs run in this world", Ws(rig, "ws reload", true, () => false), "no packs");

                // run: the line's Lua as typed, and what one run made ends with the next
                Check.Equal("running in case", Ws(rig, "ws run case   print(\"a  b\", 'c')"), "run");
                Check.That(rig.Host.Logs.Any(l => l.EndsWith("[case] a  b c")), "the line: " + Lines(rig));
                Ws(rig, "ws run case task.every(0.1, function() print('dev tick') end)");
                rig.Run(30);
                Check.That(rig.Host.LogCount("dev tick") >= 3, "no ticks");
                Ws(rig, "ws run case print('next')");
                int ticks = rig.Host.LogCount("dev tick");
                rig.Run(30);
                Check.Equal(ticks, rig.Host.LogCount("dev tick"), "the last run's timer");
                Check.Equal(1, pack.Scopes.Count(s => s.Id == "dev:run"), "run scopes");
                Check.That(Ws(rig, "ws run case x = = 1").StartsWith("error: case/ws run:1"), "a syntax error");
                Check.That(Ws(rig, "ws run case x = " + new string('(', 300)).Contains("nested deeper"), "nesting");
                Check.Equal("error: nope isn't running", Ws(rig, "ws run nope x=1"), "no such pack");
                Check.Equal("error: " + WsCommands.Usage, Ws(rig, "ws run case"), "no Lua");
                Check.Equal("error: " + WsCommands.Usage, Ws(rig, "ws frob"), "unknown word");

                // budget: the last frame and the peak
                Ws(rig, "ws run case for i = 1, 3000 do end");
                var budget = Ws(rig, "ws budget case");
                var m = Regex.Match(budget, @"^case: last frame (\d+) instructions, \d+\.\d\d ms, \d+\.\d\d MB; peak (\d+) instructions, \d+\.\d\d ms, \d+\.\d\d MB\z");
                Check.That(m.Success && long.Parse(m.Groups[1].Value) > 3000 && long.Parse(m.Groups[2].Value) > 3000, budget);
                rig.Frame();
                budget = Ws(rig, "ws budget case");
                Check.That(budget.Contains("last frame 0 instructions") && !budget.Contains("peak 0 "), "after an idle frame: " + budget);
                Ws(rig, "ws run case x = 1");
                Check.That(long.Parse(Regex.Match(Ws(rig, "ws budget case"), @"peak (\d+)").Groups[1].Value) > 3000, "the peak was lost");
                Check.Equal("error: nope isn't running", Ws(rig, "ws budget nope"), "budget of no pack");

                // errors: the last 20 of a pack, with time and traceback
                Check.Equal("no script errors", Ws(rig, "ws errors"), "before any");
                for (int i = 0; i < 25; i++)
                {
                    rig.Host.Time += 61;
                    Ws(rig, "ws run case local function f() error('boom" + i + ".') end f()");
                }
                var errors = Ws(rig, "ws errors case").Split('\n');
                var heads = errors.Where(l => l.StartsWith("[case] ")).ToList();
                Check.Equal(20, heads.Count, "kept");
                Check.That(heads[0].Contains("boom5.") && heads[19].Contains("boom24."), heads[0] + " .. " + heads[19]);
                Check.That(heads.All(l => Regex.IsMatch(l, @"^\[case\] \d\d:\d\d:\d\d ws run \d+: ")), "the form: " + heads[0]);
                Check.That(errors.Any(l => l.StartsWith("    at ")), "no traceback");
                rig.Host.Time += 61;
                Ws(rig, "ws run case while true do end");
                Check.That(Ws(rig, "ws errors").Contains("aborted:"), "an abort isn't kept");
                rig.Start(Rig.Dir("worse", "oops("));
                Check.That(Ws(rig, "ws errors worse").Contains("refused: "), "a refused pack");
                Check.Equal("no errors from nope", Ws(rig, "ws errors nope"), "no errors");

                var modules = Ws(rig, "ws modules").Split('\n');
                Check.That(modules.Contains("t.adm 1.0, testmod, permission t.admin") && modules.Any(l => l.StartsWith("log 1.0, wobblyscript")),
                    string.Join(" | ", modules));
                Check.Equal(PackState.Running, pack.Info.State, "state");
                return "";
            });
        }
    }
}
