using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group L: lifecycle, add-ons and game modes.
    internal static partial class GateCases
    {
        private const string CyclePack = @"
addons.register{ id = 'a', start = function()
  timer.every(1, function() end)
  events.on('player_joined', function(p) end)
  coroutine.create(function() end)
end }
local n = 0
modes.register{ id = 'm', on_start = function()
  n = n + 1
  for i = 1, 10 do timer.every(0, function() end) end
  for i = 1, 10 do events.on('player_left', function(p) end) end
  notify.banner(nil, 'x' .. n) notify.banner(nil, 'y' .. n) notify.banner(nil, 'z' .. n) notify.banner(nil, 'w' .. n)
  timer.after(0, function() for i = 1, 120000 do end end)
  for i = 1, 5 do coroutine.create(function() end) end
  use('test.spawn', 1).spawn()
end }
";

        private static void Lifecycle(List<GateCase> list)
        {
            Add(list, "L1", () =>
            {
                var rig = new Rig();
                var calls = new (string Id, string Code, string Name)[]
                {
                    ("after", "timer.after(1, function() end)", "timer.after"),
                    ("every", "timer.every(1, function() end)", "timer.every"),
                    ("on", "events.on('player_joined', function() end)", "events.on"),
                    ("banner", "notify.banner(nil, 'x')", "notify.banner"),
                    ("all", "players.all()", "players.all"),
                    ("spawn", "use('test.spawn',1).spawn()", "test.spawn.spawn"),
                    ("caught", "pcall(timer.after, 1, function() end) pcall(function() timer.after(1, function() end) end)", "timer.after"),
                };
                foreach (var call in calls)
                {
                    var pack = rig.Load(call.Id, call.Code);
                    Check.Equal(PackState.Faulted, pack.Info.State, call.Id);
                    Check.That(pack.Info.Reason.StartsWith("failed to load") && pack.Info.Reason.Contains(call.Name + " can't be called while the pack loads"),
                        pack.Info.Reason);
                }
                var safe = rig.Load("safe",
                    "log.info(time.real(), time.game()) use('log', 1) addons.register{ id='a', start=function() end } " +
                    "modes.register{ id='m', on_start=function() end }");
                Check.Equal(PackState.Running, safe.Info.State, "load-safe calls: " + safe.Info.Reason);
                Check.That(rig.Host.Banners.Count == 0 && rig.Modules.Spawned.Count == 0, "something happened");
                return "";
            });

            Add(list, "L2", () =>
            {
                var rig = new Rig();
                rig.Case("local ok,e=pcall(addons.register, {id='z', start=function() end}) log.info(ok, e) " +
                    "ok,e=pcall(modes.register, {id='z', on_start=function() end}) log.info(ok, e)");
                Check.Equal(2, rig.Host.LogCount("only works while the pack loads"), "late registration");
                foreach (var main in new[]
                {
                    "addons.register{id='a', start=function() end} addons.register{id='a', start=function() end}",
                    "modes.register{id='m', on_start=function() end} modes.register{id='m', on_start=function() end}",
                })
                {
                    var pack = new Rig().Load("d", main);
                    Check.That(pack.Info.State == PackState.Faulted && pack.Info.Reason.Contains("already registered"), pack.Info.Reason);
                }
                return "";
            });

            Add(list, "L3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p", CyclePack);
                var script = pack.Script;
                var addOn = pack.Scopes.Single(s => s.Id == "addon:a");
                string addOnCounts = Counts(addOn);
                int addOnCoroutines = pack.LiveCoroutines();
                long afterFirst = 0, afterLast = 0;
                int paused = 0;
                for (int cycle = 1; cycle <= 100; cycle++)
                {
                    rig.Host.Time += 11;    // the banner target is free again, so one is sent and three queue
                    rig.S.RequestMode("p:m");
                    long pauses = pack.Pauses;
                    rig.Run(3);
                    if (pack.Pauses > pauses) paused++;
                    var mode = pack.Scopes.Single(s => s.Id == "mode:m");
                    Check.That(mode.Timers.Count >= 10 && mode.Handlers.Count == 10 && mode.Coroutines.Count == 5 && mode.QueuedBanners >= 2,
                        "mode scope: " + mode);
                    var order = new List<int>();
                    mode.OnEnd(() => order.Add(1));
                    mode.OnEnd(() => order.Add(2));
                    var hostScope = (TestScope)mode.HostScope;
                    rig.S.RequestMode("none");
                    rig.Run(1);
                    CheckEmpty(mode, rig.S.Banners);
                    Check.Equal(addOnCounts, Counts(addOn), "add-on scope, cycle " + cycle);
                    Check.Equal(0, rig.Modules.Spawned.Count, "spawned");
                    Check.That(order.Count == 2 && order[0] == 2, "Ends order");
                    Check.Equal(1, hostScope.EndCalls, "HostScope.End");
                    Check.That(ReferenceEquals(pack.Script, script), "the Script changed");
                    Check.Equal(addOnCoroutines, pack.LiveCoroutines(), "live coroutines");
                    Check.Equal(PackState.Running, pack.Info.State, "state: " + rig.LastErrors());
                    rig.Host.Logs.Clear();
                    rig.Host.Banners.Clear();
                    rig.Host.Scopes.RemoveAll(s => s.EndCalls > 0);
                    rig.Host.ModeKeys.Clear();
                    if (cycle == 1) afterFirst = GC.GetTotalMemory(true);
                    if (cycle == 100) afterLast = GC.GetTotalMemory(true);
                }
                Check.That(paused >= 100, "the long timer paused in only " + paused + " cycles");
                long grown = afterLast - afterFirst;
                Check.That(OnMono || grown < 4L << 20, "memory grew by " + grown);
                return "memory " + (grown / 1024) + " KB";
            });

            Add(list, "L4", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p", "modes.register{ id='m', on_start=function() timer.every(0, function() end) " +
                    "use('test.spawn',1).spawn() end, on_stop=function() while true do end end }");
                rig.S.RequestMode("p:m");
                rig.Run(2);
                var mode = pack.Scopes.Single(s => s.Id == "mode:m");
                rig.S.RequestMode("none");
                rig.Run(1);
                rig.Expect("aborted: budget");
                CheckEmpty(mode, rig.S.Banners);
                Check.That(rig.Modules.Spawned.Count == 0 && pack.Info.State == PackState.Running, "left over");
                return "";
            });

            Add(list, "L5", () =>
            {
                foreach (var (body, text) in new[] { ("error('nope')", "nope"), ("while true do end", "aborted: budget") })
                {
                    var rig = new Rig();
                    var pack = rig.Load("p", "modes.register{ id='m', on_start=function() timer.every(0, function() end) " +
                        "use('test.spawn',1).spawn() " + body + " end, on_stop=function() log.info('mode stopped') end }");
                    rig.S.RequestMode("p:m");
                    rig.Frame();
                    rig.Idle();
                    rig.Expect(text);
                    Check.That(rig.S.ActiveMode == null, "a mode is active");
                    Check.Equal("none", rig.Host.ModeKeys.Last(), "ModeChanged");
                    Check.That(pack.Scopes.Count == 1 && rig.Modules.Spawned.Count == 0 && pack.Queue.Count == 0, "left over");
                    Check.Equal(0, rig.Host.LogCount("[p] mode stopped"), "on_stop ran");
                    Check.That(rig.Host.Scopes.Where(s => s.Name.EndsWith("mode:m")).All(s => s.EndCalls == 1), "host scope");
                }
                return "";
            });

            Add(list, "L6", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p",
                    "modes.register{ id='a', on_start=function() timer.every(0, function() end) end, on_stop=function() log.info('a stops') end }" +
                    "modes.register{ id='b', on_start=function() log.info('b starts') end }");
                rig.S.RequestMode("p:a");
                rig.Run(2);
                rig.S.RequestMode("p:b");
                rig.Run(1);
                var log = rig.Host.Logs;
                int stop = log.FindIndex(l => l.Contains("[p] a stops")), start = log.FindIndex(l => l.Contains("[p] b starts"));
                Check.That(stop >= 0 && start > stop, "order " + stop + " " + start);
                Check.Equal("mode:b", string.Join(" ", pack.Scopes.Where(s => s.Mode != null).Select(s => s.Id)), "live mode scopes");
                Check.Equal("p:b", rig.Host.ModeKeys.Last(), "ModeChanged");
                return "";
            });

            Add(list, "L7", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p",
                    "addons.register{ id='x', start=function() use('test.spawn',1).spawn() end }" +
                    "addons.register{ id='bad', start=function() timer.every(1, function() while true do end end) end }" +
                    "modes.register{ id='m', on_start=function() use('test.spawn',1).spawn() end, on_stop=function() log.info('mode stopped') end }");
                rig.S.RequestMode("p:m");
                rig.Run(2);
                var scopes = pack.Scopes.ToList();
                for (int i = 0; i < 500 && pack.Info.State != PackState.Faulted; i++) rig.Frame();
                Check.Equal(PackState.Faulted, pack.Info.State, "state");
                Check.That(rig.S.ActiveMode == null, "a mode is active");
                Check.Equal("none", rig.Host.ModeKeys.Last(), "ModeChanged");
                Check.Equal(1, rig.Host.Feeds.Count, "feed lines");
                Check.Equal(0, rig.Host.LogCount("[p] mode stopped"), "on_stop ran");
                foreach (var s in scopes) CheckEmpty(s, rig.S.Banners);
                Check.Equal(0, rig.Modules.Spawned.Count, "spawned");
                rig.Run(10);
                Check.Equal(PackState.Faulted, pack.Info.State, "state later");
                Check.That(!rig.S.ModeKeys().Any(), "its mode is listed");
                rig.S.RequestMode("p:m");
                rig.Run(1);
                rig.Expect("game mode p:m can't start");
                return "";
            });

            Add(list, "L8", () =>
            {
                foreach (bool fault in new[] { false, true })
                {
                    var rig = new Rig();
                    var u = rig.Load("u",
                        "addons.register{ id='u', start=function() " +
                        "ticks=0 timer.every(0, function() ticks=ticks+1 end) " +
                        "events.on('player_joined', function(p) log.info('u saw', p.name) end) " +
                        "events.on('player_left', function(p) if not p:valid() then while true do end end end) " +
                        "use('test.spawn',1).spawn() log.info('u started', 1) end }");
                    Check.Equal("none", rig.S.ActiveMode?.Key ?? "none", "mode at start");
                    rig.Load("g",
                        "modes.register{ id='a', on_start=function() end } modes.register{ id='b', on_start=function() end }");
                    var scope = u.Scopes.Single(s => s.Id == "addon:u");
                    bool ended = false;
                    scope.OnEnd(() => ended = true);
                    double ticks = u.Script.Globals.Get("ticks").Number;
                    int frames = rig.Frames;
                    var keys = new[] { "g:a", "g:b", "none" };
                    for (int i = 0; i < 10; i++)
                    {
                        rig.S.RequestMode(keys[i % 3]);
                        rig.Run(3);
                    }
                    Check.Equal("g:a", rig.S.ActiveMode?.Key ?? "none", "mode after 10 switches");
                    Check.Equal(ticks + rig.Frames - frames, u.Script.Globals.Get("ticks").Number, "timer fired every frame");
                    Check.Equal(1, rig.Host.LogCount("[u] u started"), "started once");
                    rig.Host.AddPlayer(2, "Bob", false);
                    rig.Run(2);
                    Check.Equal(1, rig.Host.LogCount("[u] u saw Bob"), "handler");
                    Check.That(rig.Modules.Spawned.Count == 1 && !scope.Ended && !ended, "the add-on scope was touched");
                    if (!fault) u.Stop("world unloading", true);
                    else
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            rig.Host.RemovePlayer(2);
                            rig.Run(50);    // the loop pauses about 40 times before the guard stops it
                            rig.Host.AddPlayer(2, "Bob", false);
                            rig.Run(2);
                        }
                        Check.Equal(PackState.Faulted, u.Info.State, "faulted: " + rig.LastErrors());
                        Check.Equal("g:a", rig.S.ActiveMode?.Key ?? "none", "the other pack's mode");
                    }
                    Check.That(scope.Ended && ended && rig.Modules.Spawned.Count == 0, "the scope didn't end");
                }
                return "";
            });

            Add(list, "L9", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("p", "log.info('nothing')");
                Check.Equal(PackState.Running, pack.Info.State, "state");
                Check.That(!rig.S.ModeKeys().Any(), "modes");
                pack.Stop("world unloading", true);
                Check.Equal(PackState.Stopped, pack.Info.State, "state");
                Check.That(pack.Script == null && pack.Scopes.Count == 0, "left over");
                return "";
            });
        }
    }
}
