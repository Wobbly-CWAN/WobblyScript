using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group E: API, loader, faults.
    internal static partial class GateCases
    {
        private sealed class MemorySource : IPackSource
        {
            private readonly PackDir[] dirs;
            public MemorySource(string name, params PackDir[] dirs)
            {
                Describe = name;
                this.dirs = dirs;
                foreach (var d in dirs) d.Where = name + "/" + d.Id;
            }
            public string Describe { get; }
            public IEnumerable<PackDir> List() => dirs;
        }

        private static string Counts(Scope s) => s.ToString();

        private static void CheckEmpty(Scope s, BannerLimiter banners)
        {
            Check.That(s.Ended, s.Id + " isn't ended");
            Check.That(s.Timers.Count == 0 && s.Handlers.Count == 0 && s.Items == 0 && s.Coroutines.Count == 0 && s.Own.Count == 0 && s.Sleepers.Count == 0 &&
                s.QueuedBanners == 0 && s.Ends.Count == 0 && banners.Count(s) == 0, "not empty: " + Counts(s));
        }

        private const string WorldPack = @"
addons.register{ id = 'a', start = function()
  timer.every(1, function() end)
  events.on('player_joined', function(p) end)
  coroutine.create(function() end)
  use('test.spawn', 1).spawn()
  events.on('world_unloading', function() log.info('unloading') end)
end }
modes.register{ id = 'm', on_start = function()
  timer.every(1, function() end)
  events.on('player_left', function(p) end)
  use('test.spawn', 1).spawn()
end, on_stop = function() log.info('mode stopped') end }
";

        private static void Api(List<GateCase> list)
        {
            Add(list, "E1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p", WorldPack);
                rig.S.RequestMode("p:m");
                rig.Run(3);
                var scopes = pack.Scopes.ToList();
                var order = new List<string>();
                foreach (var scope in scopes)
                {
                    var s = scope;
                    s.OnEnd(() => order.Add(s.Id + " first"));
                    s.OnEnd(() => order.Add(s.Id + " second"));
                }
                Check.Equal(3, scopes.Count, "scopes");
                Check.Equal(2, rig.Modules.Spawned.Count, "spawned");
                pack.Stop("world unloading", true);
                var log = rig.Host.Logs;
                Check.Equal(1, rig.Host.LogCount("[p] mode stopped"), "on_stop runs");
                Check.Equal(1, rig.Host.LogCount("[p] unloading"), "world_unloading runs");
                Check.That(log.FindIndex(l => l.Contains("[p] mode stopped")) < log.FindIndex(l => l.Contains("[p] unloading")), "order");
                Check.Equal(0, rig.Modules.Spawned.Count, "spawned left");
                foreach (var s in scopes)
                {
                    CheckEmpty(s, rig.S.Banners);
                    Check.That(order.IndexOf(s.Id + " second") < order.IndexOf(s.Id + " first"), s.Id + ": Ends didn't run newest first");
                }
                Check.That(pack.Queue.Count == 0 && pack.Handles.Count == 0 && pack.Script == null && pack.Scopes.Count == 0, "left over");
                Check.That(rig.Host.Scopes.All(h => h.EndCalls == 1), "host scopes");
                return "";
            });

            Add(list, "E2", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(
                    "local n={} for i=1,1000 do local ok,why=notify.banner(nil, 'b'..i) n[why or 'ok']=(n[why or 'ok'] or 0)+1 end " +
                    "log.info('ok', n.ok, 'full', n['queue full']) " +
                    "local ok,why=notify.banner(nil, 'b1') log.info(why)");
                Check.That(rig.Host.Logged("[case] ok 4 full 996"), rig.LastErrors() + string.Join(" | ", rig.Host.Logs));
                Check.That(rig.Host.Logged("[case] duplicate"), "no duplicate");
                int atOnce = rig.Host.Banners.Count;
                Check.Equal(1, atOnce, "sent at once");
                rig.Run((int)(13 / Rig.FrameSeconds));
                Check.Equal(4, rig.Host.Banners.Count, "sent after 13 s");
                for (int i = 1; i < 4; i++)
                    Check.That(rig.Host.Banners[i].At - rig.Host.Banners[i - 1].At >= 4 - 1e-9, "gap under 4 s");
                return "";
            });

            Add(list, "E3", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(
                    "local n=0 timer.every(0, function() n=n+1 log.info('every', n) end) " +
                    "timer.after(1, function() log.info('after') end) " +
                    "local t=timer.every(0, function() log.info('cancelled ran') end) timer.cancel(t)");
                int before = rig.Host.LogCount("[case] every");
                rig.Run(10);
                Check.Equal(before + 10, rig.Host.LogCount("[case] every"), "every(0) in 10 frames");
                rig.Run(130);
                Check.Equal(1, rig.Host.LogCount("[case] after"), "after(1)");
                Check.Equal(0, rig.Host.LogCount("cancelled ran"), "cancel");
                var many = new Rig();
                many.Case("for i=1,10000 do timer.after(100, function() end) end log.info('10000') timer.after(100, function() end)");
                Check.That(many.Host.Logged("[case] 10000"), "10000 timers refused: " + many.LastErrors());
                many.Expect("too many timers (10000): this backstop stops a script that makes them in an endless loop");
                return "";
            });

            Add(list, "E4", () =>
            {
                var rig = new Rig();
                var pack = rig.Case(
                    "local go=use('test.boom',1).go local ok,e=pcall(go) log.info(ok, e) pcall(go) " +
                    "log.info(use('test.client',1))");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] false") && l.Contains("test.boom.go failed (see log)")),
                    string.Join(" | ", rig.Host.Logs));
                Check.Equal(1, rig.Host.LogCount("InvalidOperationException"), "log lines");
                Check.Equal(PackState.Running, pack.Info.State, "state");
                Check.That(rig.Host.Logged("[case] nil test.client 1 isn't in this pack's uses"), "client module found");
                return "";
            });

            Add(list, "E6", () =>
            {
                var rig = new Rig();
                rig.Case(
                    "log.info('p1', players.all()[1].name, players.all()[1].is_host) " +
                    "local joined " +
                    "events.on('player_joined', function(p) joined=p log.info('joined', p.name, p:valid(), p.is_host, p.is_local) end) " +
                    "events.on('player_left', function(p) log.info('left', p==joined, p:valid(), p.name, " +
                    "p.is_local, p.is_host, p:position(), notify.banner(p, 'bye')) end)");
                // a pack that first meets the handle in the leave event
                rig.Load("l",
                    "addons.register{ id='l', start=function() " +
                    "events.on('player_left', function(p) log.info('late', p.name) end) end }");
                rig.Host.AddPlayer(2, "Bob", true);
                rig.Run(3);
                rig.Host.RemovePlayer(2);
                rig.Run(3);
                Check.Equal(1, rig.Host.LogCount("[case] joined Bob true false true"), "joined: " + string.Join(" | ", rig.Host.Logs));
                Check.Equal(1, rig.Host.LogCount("[case] p1 Alice true"), "p1: " + string.Join(" | ", rig.Host.Logs));
                Check.Equal(1, rig.Host.LogCount("[case] left true false Bob true false nil false player left"), "left: " + string.Join(" | ", rig.Host.Logs));
                Check.Equal(1, rig.Host.LogCount("[l] late Bob"), "late: " + string.Join(" | ", rig.Host.Logs));
                return "";
            });

            Add(list, "E7", () =>
            {
                string errors = "timer.every(0, function() error('x') end)";
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir("case", Rig.AddOn(errors)));
                rig.Frame();
                rig.Run(4);
                Check.Equal(PackState.Running, pack.Info.State, "after 4 errors");
                rig.Run(1);
                Check.Equal(PackState.Faulted, pack.Info.State, "after 5 errors");
                Check.That(pack.Info.Reason.StartsWith("5 errors in 60 s"), pack.Info.Reason);
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");

                var loops = new Rig();
                var spin = loops.Start(Rig.Dir("case", Rig.AddOn("timer.every(0, function() while true do end end)")));
                loops.Run(200);
                Check.Equal(PackState.Faulted, spin.Info.State, "after 3 aborts");
                Check.That(spin.Info.Reason.StartsWith("3 aborts in 60 s"), spin.Info.Reason);
                Check.Equal(3, loops.Host.LogCount("aborted: budget") > 0 ? 3 : 0, "aborted");

                var slow = new Rig();
                var spread = slow.Start(Rig.Dir("case", Rig.AddOn("timer.every(0, function() error('x') end)")));
                slow.Frame();
                for (int i = 0; i < 4; i++)
                {
                    slow.Frame();
                    if (i < 3) slow.Host.Time += 20.4;
                }
                Check.Equal(PackState.Running, spread.Info.State, "4 errors over 61 s");
                return "";
            });

            Add(list, "E8", () =>
            {
                long heap = 100L << 20;
                var rig = new Rig(options: new Options { HeapSize = () => heap, HeapSizeCollected = () => heap });
                var small = rig.Load("small", Rig.AddOn("timer.every(0, function() local t={} for i=1,10 do t[i]=i end end)"));
                var large = rig.Load("large", Rig.AddOn("timer.every(0, function() local t={} for i=1,3000 do t[i]=i end end)"));
                rig.Run(400);
                Check.That(small.Info.State == PackState.Running && large.Info.State == PackState.Running, "faulted early");
                heap += 600L << 20;
                rig.Run(400);
                Check.Equal(PackState.Faulted, large.Info.State, "the large one");
                Check.Equal(PackState.Running, small.Info.State, "the small one");
                Check.That(large.Info.Reason.Contains("memory grew by 600 MB"), large.Info.Reason);
                return "";
            });

            Add(list, "E9", () =>
            {
                string M(string id = "p", string name = "P", string version = "0.1.0", string min = "0.1", string extra = "") =>
                    "{\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"version\":\"" + version + "\",\"wobblyscript\":\"" + min + "\"" + extra + "}";
                var rig = new Rig();
                void Refused(string manifest, string reason, params (string, string)[] files)
                {
                    var dir = Rig.Dir("p", "", "", files);
                    dir.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(manifest);
                    Check.That(rig.Start(dir) == null, "started: " + manifest);
                    Check.Equal(PackState.Refused, rig.Last.State, "state of " + manifest);
                    Check.That(rig.Last.Reason.Contains(reason), manifest + " gave " + rig.Last.Reason);
                }
                Refused(M(id: "Bad Id"), "id must match");
                Refused(M(id: "other"), "isn't the folder's name");
                Refused(M(name: ""), "name must be");
                Refused(M(version: "1"), "version must have");
                Refused(M(min: "9.0"), "needs WobblyScript 9.0");
                Refused(M(extra: ",\"x\":" + new string('[', 8) + new string(']', 8)), "nested deeper than 8");
                Refused(M(extra: ",\"entry\":{\"server\":\"server/other.lua\"}"), "isn't one of the pack's server files");
                Refused(M(extra: ",\"grants\":[\"A b\"]"), "grants: each one must match");
                Refused(M(extra: ",\"grants\":[\"a\\n\"]"), "grants: each one must match");
                Refused(M(extra: ",\"grants\":[1]"), "grants: each one must match");
                Refused(M(extra: ",\"grants\":[\"" + new string('a', 65) + "\"]"), "grants: each one must match");
                Refused(M(extra: ",\"grants\":[" + string.Join(",", Enumerable.Range(0, 17).Select(i => "\"g" + i + "\"")) + "]"), "too many grants");
                Refused(M(), "differ only in case", ("server/Main.lua", ""));

                var registry = new PackRegistry(rig.Host, new MemorySource("first", Rig.Dir("twice", "")),
                    new MemorySource("second", Rig.Dir("twice", "")));
                registry.Scan();
                Check.Equal(2, registry.Packs.Count, "entries");
                Check.Equal(PackState.Duplicate, registry.Packs[1].State, "second copy");
                Check.That(registry.Get("twice").State == PackState.Off && registry.Packs[1].Reason.Contains("first/twice"), registry.Packs[1].Reason);
                Check.That(rig.Host.Logs.Any(l => l.Contains("first/twice") && l.Contains("second/twice")), "no log line");

                // The manifest's version is a minimum: a pack written for 0.1 still loads in 1.1.
                Check.Equal("1.2.0", Limits.RuntimeVersion.ToString(), "runtime version");
                foreach (var min in new[] { "0.1", "0.3", "1.0", "1.0.0", "1.1", "1.2" })
                {
                    var dir = Rig.Dir("p", "", "");
                    dir.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(M(min: min));
                    var other = new Rig();
                    Check.That(other.Start(dir) != null, "asks for " + min + ": " + other.Last.Reason);
                }
                Refused(M(min: "1.3"), "needs WobblyScript 1.3");
                return "";
            });

            Add(list, "E10", () =>
            {
                var rig = new Rig();
                var pack = rig.Case("coroutine.yield()");
                rig.Expect("attempt to yield out of a handler");
                rig.NextCallWorks(pack);
                return "";
            });

            Add(list, "E11", () =>
            {
                var folder = Path.Combine(Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"), "files");
                try
                {
                    foreach (var f in new[] { "server/main.lua", "client/main.lua", "shared/util.lua", "shared/sub/deep.lua" })
                    {
                        var path = Path.Combine(folder, f);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllText(path, "-- " + f + "\nreturn 1\n");
                    }
                    File.WriteAllText(Path.Combine(folder, PackManifest.FileName), Rig.Manifest("files"));
                    var files = PackSource.ReadFiles(new PackDir { Id = "files", Folder = folder, Where = folder }, Side.Server);
                    Check.That(files.Error == null, files.Error);
                    Check.Equal("server/main.lua shared/sub/deep.lua shared/util.lua", string.Join(" ", files.Files.Select(f => f.Path)), "files");
                    foreach (var f in files.Files)
                        using (var sha = SHA256.Create())
                        {
                            var hex = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(folder, f.Path)))).Replace("-", "").ToLowerInvariant();
                            Check.Equal(hex, f.Sha256, f.Path);
                        }
                    return files.Files[0].Path + " " + files.Files[0].Sha256;
                }
                finally { Directory.Delete(Path.GetDirectoryName(folder), true); }
            });

            Add(list, "E12", () =>
            {
                var rig = new Rig();
                void NotLoaded(string uses, string reason)
                {
                    Check.That(rig.Start(Rig.Dir("u", "log.info('ran')", ",\"uses\":" + uses)) == null, "started " + uses);
                    Check.Equal(PackState.NotLoaded, rig.Last.State, "state");
                    Check.Equal(reason, rig.Last.Reason, "reason");
                }
                NotLoaded("{\"nothere\":1}", "needs nothere 1, which isn't installed");
                NotLoaded("{\"test.cs\":1}", "needs a CustomServers session (test.cs)");
                NotLoaded("{\"test.boom\":2}", "needs test.boom 2, but wobblyscript-tests has test.boom 1");
                NotLoaded("{\"test.client\":1}", "needs test.client 1 on the server side");
                Check.That(rig.S.Packs.Count == 0 && rig.Host.LogCount("[u] ran") == 0 && rig.Host.LogCount("compiled") == 0, "code ran");
                rig.Host.Session = SessionKind.CustomServers;
                var pack = rig.Start(Rig.Dir("u", "log.info('ran')", ",\"uses\":{\"test.cs\":1}"));
                rig.Idle();
                Check.That(pack != null && pack.Info.State == PackState.Running, "not running in a CustomServers session");
                return "";
            });

            Add(list, "E13", () =>
            {
                var rig = new Rig();
                foreach (var name in new[] { "notify", "addons", "modes" })
                {
                    var why = rig.S.Modules.Register(new ModuleDef { Name = name, Major = 2, Owner = "test" });
                    Check.That(why != null, name + " was registered");
                }
                Check.That(rig.S.Modules.Register(new ModuleDef { Name = "test.boom", Major = 1, Owner = "test" })
                    .Contains("already registered by wobblyscript-tests"), "a second test.boom 1");
                return "";
            });

            Add(list, "E14", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p",
                    Rig.AddOn("use('test.spawn',1).spawn()") +
                    "modes.register{ id='m', on_start=function() local s=use('test.spawn',1) s.spawn() s.spawn() s.spawn() end }");
                rig.S.RequestMode("p:m");
                rig.Run(3);
                Check.Equal(4, rig.Modules.Spawned.Count, "spawned");
                rig.S.RequestMode("none");
                rig.Run(1);
                Check.Equal(1, rig.Modules.Spawned.Count, "after the switch");
                pack.Stop("world unloading", true);
                Check.Equal(0, rig.Modules.Spawned.Count, "after Stop");
                return "";
            });

            Add(list, "E15", () =>
            {
                foreach (bool allowed in new[] { false, true })
                {
                    var rig = new Rig(options: new Options { MeterKind = MeterKind.Heap, HeapMeterAllowed = allowed });
                    var a = rig.Start(Rig.Dir("a", "log.info('main') " + Rig.AddOn("log.info('ran')")));
                    var addOnInfo = rig.Last;
                    var m = rig.Start(Rig.Dir("m", "log.info('main') modes.register{ id='m', on_start=function() end }"));
                    var modeInfo = rig.Last;
                    rig.Idle();
                    foreach (var info in new[] { addOnInfo, modeInfo })
                    {
                        if (allowed) Check.Equal(PackState.Running, info.State, info.Id);
                        else
                        {
                            Check.Equal(PackState.NotLoaded, info.State, info.Id);
                            Check.That(info.Reason.Contains("this game version can't measure script memory"), info.Reason);
                        }
                    }
                    if (!allowed) Check.Equal(0, rig.Host.LogCount("] main") + rig.Host.LogCount("] ran"), "code ran");
                }
                return "";
            });

            // Retained memory is checked by allocation, and blamed only when it survives a collection.
            Add(list, "E16", () =>
            {
                foreach (bool retained in new[] { true, false })
                {
                    const long start = 100L << 20;
                    int collected = 0;
                    Rig rig = null;
                    long Heap() => start + rig.S.Packs.Where(p => p.Live).Sum(p => p.TotalAlloc);
                    rig = new Rig(options: new Options
                    {
                        HeapSize = Heap,
                        HeapSizeCollected = () => { collected++; return retained ? Heap() : start; },
                    });
                    // retained keeps its strings, so the fake heap (the metered total) matches what is really held
                    var pack = rig.Start(Rig.Dir("case", Rig.AddOn(retained
                        ? "local keep = {} timer.every(0, function() for i=1,4 do keep[#keep+1] = ('x'):rep(4000000) end end)"
                        : "timer.every(0, function() for i=1,4 do local s=('x'):rep(4000000) end end)")));
                    int max = rig.S.MeterKind == MeterKind.Thread ? 400 : 200;
                    int frames = 0;
                    while (frames < max && pack.Info.State != PackState.Faulted)
                    {
                        rig.Frame();
                        frames++;
                    }
                    if (retained)
                    {
                        Check.Equal(PackState.Faulted, pack.Info.State, "retained: " + rig.LastErrors());
                        Check.That(pack.Info.Reason.Contains("memory grew") && frames <= 40, frames + " frames: " + pack.Info.Reason);
                        double seen = pack.TotalAlloc / (frames * 4 * 8_000_000.0);
                        Record("e16_retained_frames", frames);
                        Record("e16_retained_seen_pct", seen * 100);
                        Check.That(seen >= 0.6, "the meter saw " + (seen * 100).ToString("F0") + "% of the kept memory");
                    }
                    else
                    {
                        Check.Equal(PackState.Running, pack.Info.State, "garbage: " + pack.Info.Reason);
                        Record("e16_garbage_mb_per_frame", pack.TotalAlloc / (double)frames / 1048576);
                        Record("e16_garbage_forced", collected);
                        Check.That(collected <= frames * 0.016 + 1, "forced " + collected + " times in " + frames);
                        if (rig.S.MeterKind == MeterKind.Thread) Check.That(collected >= 1, "never forced a collection in " + frames);
                    }
                }
                return "";
            });

            Add(list, "E17", () =>
            {
                const string boom = "error(('y'):rep(4000000))";
                var rig = new Rig();
                var pack = rig.Case("for i=1,3 do timer.after(0, function() " + boom + " end) end");
                Check.Equal(PackState.Running, pack.Info.State, "after 3 errors");
                for (int i = 0; i < 2 && pack.Script != null; i++) rig.Eval(pack, boom);
                Check.Equal(PackState.Faulted, pack.Info.State, "state: " + rig.LastErrors().Length);
                Check.That(rig.Host.Logged("yyyy"), "the message isn't logged");
                Check.That(rig.Host.Logs.All(l => l.Length <= 1000), "a log line of " + rig.Host.Logs.Max(l => l.Length));
                Check.That(rig.Host.Feeds.Count == 1 && rig.Host.Feeds[0].Length <= 400, "feed " + rig.Host.Feeds.Max(l => l.Length));
                Check.That(pack.Info.Reason.Length <= 300, "reason of " + pack.Info.Reason.Length);
                return "";
            });
        }
    }
}
