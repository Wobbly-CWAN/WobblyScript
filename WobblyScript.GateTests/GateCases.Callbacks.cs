using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The rest of group P: script callbacks, handles, undo, the actor, hooks, and a module call that ends the world.
    internal static partial class GateCases
    {
        private sealed class Thing
        {
            public int Id;
            public bool Throws;
            public override bool Equals(object obj) => Throws ? throw new InvalidOperationException("no compare") : obj is Thing t && t.Id == Id;
            public override int GetHashCode() => Id;
        }

        private sealed class Box { public int N; }

        /// <summary>Runs a global function of the pack as a work item that acts for the player.</summary>
        private static void Act(Rig rig, PackRuntime pack, string global, uint? actor)
        {
            rig.S.Enqueue(new WorkItem
            {
                Pack = pack, Scope = pack.NewScope("addon:act" + rig.Frames), Fn = pack.Script.Globals.Get(global), What = global, Actor = actor,
            });
            rig.Idle();
        }

        private static void Callbacks(List<GateCase> list)
        {
            // ScriptFunction: queued, never run inside Call; its scope, its pack and the queue limit.
            Add(list, "P5", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.cb");
                ScriptFunction stored = null;
                var results = new List<ScriptCallResult>();
                m.Function("take", c => stored = c.Args.Function(0));
                m.Function("poke", c => results.Add(stored.Call(ScriptValue.Of(5.0))));
                m.Function("give", c => c.Return(ScriptValue.Of(stored)));
                var pack = rig.Load("case", Rig.AddOn(
                    "local m = use('t.cb', 1) m.take(function(x) ran = x end) m.poke() log.info('inside', ran) " +
                    "log.info('clr', (pcall(m.take, math.floor)), (pcall(m.take, coroutine.wrap(function() end))))"), Uses(("t.cb", 1)));
                Logged(rig, "inside nil");
                Logged(rig, "clr false false");
                Check.Equal(ScriptCallResult.Queued, results[0], "result");
                var r = rig.Eval(pack, "return ran");
                Check.That(r != null && r.Number == 5, "it didn't run: " + Lines(rig));
                // a looping callback ends on the budget, inside the pack
                pack = rig.Load("loop", "local m = use('t.cb', 1) addons.register{ id='a', start=function() m.take(function() while true do end end) end }",
                    Uses(("t.cb", 1)));
                Check.That(stored.Alive, "not alive");
                Check.Equal(ScriptCallResult.Queued, stored.Call(), "queued");
                Check.That(!rig.Host.Logged("aborted"), "it ran inside Call");
                rig.Idle();
                Check.That(rig.Host.Logged("aborted: budget"), "no budget abort: " + Lines(rig));

                // its own pack gets the function back, another one doesn't
                pack = rig.Load("own", "local m = use('t.cb', 1) addons.register{ id='a', start=function() " +
                    "local f = function() return 9 end m.take(f) log.info('own', m.give() == f, m.give()()) end }", Uses(("t.cb", 1)));
                Logged2(rig, "[own] own true 9");
                int reports = rig.Reports.Count;
                rig.Load("thief", "local m = use('t.cb', 1) addons.register{ id='a', start=function() log.info('thief', (pcall(m.give))) end }",
                    Uses(("t.cb", 1)));
                Logged2(rig, "[thief] thief false");
                Check.That(rig.Reports.Count == reports + 1 && rig.Reports.Last().Error.Message.Contains("a function of another pack"), "no report");

                // bad arguments are the module's fault; 256 waiting, then busy
                var cycle = new ScriptTable();
                cycle["self"] = ScriptValue.Of(cycle);
                Check.Equal(ScriptCallResult.Refused, stored.Call(ScriptValue.Of(cycle)), "a bad value");
                Check.That(rig.Reports.Last().Error.Message.Contains("was given a bad value"), "no report for a bad value");
                for (int i = 0; i < 256; i++) Check.Equal(ScriptCallResult.Queued, stored.Call(), "item " + (i + 1));
                Check.Equal(ScriptCallResult.Busy, stored.Call(), "item 257");
                rig.Idle();
                Check.Equal(ScriptCallResult.Queued, stored.Call(), "after the queue ran");

                var other = ScriptCallResult.Queued;
                var thread = new Thread(() => other = stored.Call());
                thread.Start();
                thread.Join();
                Check.Equal(ScriptCallResult.Stopped, other, "from another thread");
                rig.S.StopAll("end", false);
                Check.Equal(ScriptCallResult.Stopped, stored.Call(), "after the pack stopped");

                // a mode's function stops with the mode
                rig = new Rig();
                m = rig.Module("t.cb");
                m.Function("take", c => stored = c.Args.Function(0));
                rig.Load("case", "local m = use('t.cb', 1) modes.register{ id='m', on_start=function() m.take(function() log.info('called') end) end }",
                    Uses(("t.cb", 1)));
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Check.Equal(ScriptCallResult.Queued, stored.Call(), "while the mode is on");
                rig.Idle();
                Logged(rig, "called");
                rig.S.RequestMode("none");
                rig.Run(2);
                Check.Equal(ScriptCallResult.Stopped, stored.Call(), "after the mode ended");
                return "";
            });

            // Handles: opaque, per kind, one per object, at most 1,024 live.
            Add(list, "P8", () =>
            {
                var rig = new Rig();
                var gone = new HashSet<int>();
                bool askingThrows = false, throws = false;
                Func<Thing, bool> valid = t => askingThrows ? throw new InvalidOperationException("can't tell") : !gone.Contains(t.Id);
                var vehicle = rig.Kind<Thing>("vehicle", valid);
                var boat = rig.Kind<Thing>("boat", valid);
                Check.That(vehicle.Registered && boat.Registered && vehicle.Problem == null, "not registered");
                var bad = rig.Kind<Thing>("Bad.name", valid);
                Check.That(!bad.Registered && bad.Problem != null && ScriptValue.Of(bad, new Thing()).Type == ScriptValueType.Nil, "a bad name");
                Check.That(ScriptValue.Of(vehicle, null).Type == ScriptValueType.Nil, "null");
                var m = rig.Module("t.h");
                m.Function("make", c => c.Return(ScriptValue.Of(c.Args.Text(0) == "boat" ? boat : vehicle,
                    new Thing { Id = (int)c.Args.Number(1), Throws = throws })));
                m.Function("take", c => c.Return(ScriptValue.Of((double)c.Args.Handle(vehicle, 0).Id)));
                m.Function("back", c => c.Return(c.Args.Table(0)[1]));
                var pack = rig.Load("case", Rig.AddOn(
                    "local m = use('t.h', 1) " +
                    "local a, b, c = m.make('vehicle', 1), m.make('vehicle', 1), m.make('boat', 1) " +
                    "log.info('same', a == b, rawequal(a, b), a == c, a ~= m.make('vehicle', 2)) " +
                    "log.info('index', a.x, a[1], a[true], a.__eq, a[{}]) " +
                    "log.info('set', (pcall(function() a.x = 1 end))) " +
                    "log.info('text', tostring(a), c) " +
                    "log.info('take', m.take(a), m.back({ a }) == a) " +
                    "local ok, e = pcall(m.take, c) log.info('kind', ok, e) " +
                    "log.info('number', (pcall(m.take, 5))) keep = a"), Uses(("t.h", 1)));
                Logged(rig, "same true true false true");
                Logged(rig, "index nil nil nil nil nil");
                Logged(rig, "set false");
                Logged(rig, "text vehicle#1 boat#2");
                Logged(rig, "take 1 true");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] kind false") && l.Contains("bad argument #1 to 'take' (vehicle expected)")), Lines(rig));
                Logged(rig, "number false");
                gone.Add(1);
                rig.Eval(pack, "local ok, e = pcall(use('t.h', 1).take, keep) log.info('gone', ok, e)");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] gone false") && l.Contains("vehicle is gone")), Lines(rig));
                gone.Clear();
                askingThrows = true;
                rig.Eval(pack, "local ok, e = pcall(use('t.h', 1).take, keep) log.info('throwing', ok, e)");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] throwing false") && l.Contains("vehicle is gone")), Lines(rig));
                askingThrows = false;
                throws = true;     // an object that can't be compared still gets a handle
                var r = rig.Eval(pack, "return use('t.h', 1).make('vehicle', 1) ~= nil");
                Check.That(r != null && r.Boolean, "no handle for an object whose Equals throws: " + Lines(rig));
                throws = false;

                pack = rig.Load("full", "local m = use('t.h', 1) addons.register{ id='a', start=function() kept = {} " +
                    "for i = 1, 1024 do kept[i] = m.make('vehicle', i) end log.info('made', #kept) " +
                    "local ok, e = pcall(m.make, 'vehicle', 1025) log.info('over', ok, e) " +
                    "log.info('known', m.make('vehicle', 7) == kept[7]) end }", Uses(("t.h", 1)));
                Logged2(rig, "[full] made 1024");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[full] over false") && l.Contains("too many handles")), Lines(rig));
                Logged2(rig, "[full] known true");
                gone.Add(3);
                r = rig.Eval(pack, "return (pcall(use('t.h', 1).make, 'vehicle', 1025))");
                Check.That(r != null && !r.Boolean, "the dead ones are dropped more than once a second");
                rig.Run(70);
                r = rig.Eval(pack, "local m = use('t.h', 1) return (pcall(m.make, 'vehicle', 1025)) and m.make('vehicle', 7) == kept[7] " +
                    "and tostring(kept[3]) == 'vehicle#3'");
                Check.That(r != null && r.Boolean, "no room after a dead one: " + Lines(rig));
                return "";
            });

            // What a call leaves to be undone: at the mode's end and the pack's stop, and at most 1,024 per scope.
            Add(list, "P10", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.q");
                var alive = new List<int>();
                int next = 0, undone = 0;
                ScriptCall kept = null;
                m.Function("spawn", c =>
                {
                    if (!c.Quota("cars", 2)) { c.Return(ScriptValue.Of(false)); return; }
                    int id = ++next;
                    alive.Add(id);
                    c.OnEnd(() => alive.Remove(id));
                    c.Return(ScriptValue.Of(true));
                });
                m.Function("undo", c => c.OnEnd(() => undone++));
                m.Function("broken", c =>
                {
                    c.OnEnd(() => undone++);
                    c.OnEnd(() => throw new InvalidOperationException("undo-broke"));
                });
                m.Function("keep", c => kept = c);
                var pack = rig.Load("case", "local m = use('t.q', 1) " +
                    "modes.register{ id='m', on_start=function() log.info('mode', m.spawn(), m.spawn(), m.spawn()) m.broken() end } " +
                    "addons.register{ id='a', start=function() log.info('addon', m.spawn()) end }", Uses(("t.q", 1)));
                Logged(rig, "addon true");
                for (int i = 1; i <= 2; i++)
                {
                    rig.S.RequestMode("case:m");
                    rig.Run(3);
                    Check.Equal(i, rig.Host.LogCount("[case] mode true false false"), "the quota is per pack");
                    Check.Equal(2, alive.Count, "alive with the mode");
                    rig.S.RequestMode("none");
                    rig.Run(2);
                    Check.Equal(1, alive.Count, "alive after the mode");
                    Check.Equal(i, undone, "the undo next to a broken one");
                    Check.That(rig.Reports.Count(x => x.What == "t.q.broken undo" && x.Error.Message == "undo-broke") == i, "the broken undo's report");
                }
                rig.S.StopAll("end", false);
                Check.Equal(0, alive.Count, "alive after the stop");

                pack = rig.Load("many", "local m = use('t.q', 1) addons.register{ id='a', start=function() " +
                    "for i = 1, 1024 do m.undo() end log.info('full') local ok, e = pcall(m.undo) log.info('over', ok, e) m.keep() end }",
                    Uses(("t.q", 1)));
                Logged2(rig, "[many] full");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[many] over false") && l.Contains("too many things to undo")), Lines(rig));
                Check.Equal(3, undone, "the 1,025th runs at once");
                rig.S.StopAll("end", false);
                Check.Equal(1027, undone, "the rest at the stop");
                kept.OnEnd(() => undone++);
                Check.Equal(1028, undone, "a kept call after the end");
                return "";
            });

            // The game counts network ids from 0, and the host's player 1 has 0 in the first world after the game starts: 0 is a player.
            Add(list, "P18", () =>
            {
                var rig = new Rig();
                rig.Host.RemovePlayer(1);
                rig.Diff.Poll(rig.S, rig.Host);
                var m = rig.Module("t.act");
                var seen = new List<string>();
                ScriptFunction stored = null;
                m.Function("who", c =>
                {
                    seen.Add(c.Args.Text(0) + " " + (c.ActorId?.ToString() ?? "none") + " " + c.ForPlayer + " " + c.Require("kick"));
                });
                m.Function("same", c => c.Return(ScriptValue.PlayerWithId(c.Args.PlayerId(0).Value)));
                m.Function("opt", c => c.Return(ScriptValue.Of(c.Args.OptPlayerId(0, out var id) ? "id " + id : "none")));
                m.Function("later", c => stored = c.Args.Function(0));
                var pack = rig.Load("case", "local m = use('t.act', 1) local function who(x) pcall(m.who, x) end " +
                    "addons.register{ id='a', start=function() " +
                    "events.on('player_joined', function(p) log.info('joined', p.id, p.name, p.is_host) end) " +
                    "events.on('player_left', function(p) log.info('left', p.id, p.name) end) end } " +
                    "commands.register{ name='act', run=function(p) who('command') " +
                    "timer.after(0, function() who('timer') end) task.spawn(function() who('task') end) " +
                    "m.later(function() who('function') end) " +
                    "log.info('caller', p.id, p == players.all()[1], p == players.find('0'), m.same(p) == p, m.opt(p), m.opt(nil)) " +
                    "log.info('banner', notify.banner(p, 'hi')) end }", Uses(("t.act", 1)));
                rig.Host.AddPlayer(0, "Alice", true, primary: true);
                rig.Diff.Poll(rig.S, rig.Host);
                rig.Idle();
                Logged(rig, "joined 0 Alice true");
                Check.Equal("act", Cmd(rig, 0, "", isHost: true), "the list");
                Check.Equal("sent to case", Cmd(rig, 0, "act", isHost: true), "the command");
                Logged(rig, "caller 0 true true true id 0 none");
                Logged(rig, "banner true");
                Check.That(rig.Host.Banners.Count == 1 && rig.Host.Banners[0].Target == 0u, "the banner's target");
                stored.Call();
                rig.Run(3);
                Check.Equal("running in case", Ws(rig, "ws run case pcall(use('t.act', 1).who, 'ws')", actor: 0), "ws run");
                // It acts for a player who may not, never for the pack itself; with the permission it may.
                Check.Equal("command 0 True False, function 0 True False, task 0 True False, timer 0 True False, ws 0 True False",
                    string.Join(", ", seen.OrderBy(x => x)), "who it acts for");
                seen.Clear();
                rig.Host.Permissions.Add("0 kick");
                Ws(rig, "ws run case pcall(use('t.act', 1).who, 'ws')", actor: 0);
                Ws(rig, "ws run case pcall(use('t.act', 1).who, 'nobody')", actor: null);
                Check.Equal("ws 0 True True, nobody none False True", string.Join(", ", seen), "with the permission, and for nobody");
                // A joined player's errors don't count against the pack, whatever the id.
                var own = rig.Load("own", "commands.register{ name='boom', who='everyone', run=function() " +
                    "for i = 1, 6 do task.spawn(function() error('boom') end) end end }");
                Cmd(rig, 0, "boom", remote: true);
                rig.Run(3);
                Check.Equal(PackState.Running, own.Info.State, "a joined player's errors");
                Check.That(Cmd(rig, 0, "boom", remote: true).Contains("refuses your commands"), "shut out");
                rig.Host.RemovePlayer(0);
                rig.Diff.Poll(rig.S, rig.Host);
                rig.Idle();
                Logged(rig, "left 0 Alice");
                // What nobody typed is no joined player's: errors in on_stop count.
                var stops = rig.Load("stops", "modes.register{ id='m', on_start=function() end, on_stop=function() error('stop') end }");
                for (int i = 0; i < 5; i++)
                {
                    rig.S.RequestMode("stops:m");
                    rig.Run(3);
                    rig.S.RequestMode("none");
                    rig.Run(3);
                }
                Check.Equal(PackState.Faulted, stops.Info.State, "5 errors in on_stop");
                return "";
            });

            // The player a script acts for stays on whatever it creates.
            Add(list, "P11", () =>
            {
                var rig = new Rig();
                rig.Host.AddPlayer(7, "Bob", false);
                var m = rig.Module("t.act");
                var seen = new List<string>();
                ScriptFunction stored = null;
                m.Function("who", c => seen.Add(c.Args.Text(0) + " " + (c.ActorId?.ToString() ?? "none") + " " + c.Require("kick")));
                m.Function("later", c => stored = c.Args.Function(0));
                m.Event("ping");
                var pack = rig.Load("case", "local m = use('t.act', 1) " +
                    "local function who(x) pcall(m.who, x) end " +
                    "function act() " +
                    "timer.after(0, function() who('timer') timer.after(0, function() who('nested') end) end) " +
                    "events.on('player_joined', function() who('joined') end) " +
                    "events.on('t.act.ping', function() who('ping') end) " +
                    "events.on('world_unloading', function() who('unloading') end) " +
                    "task.spawn(function() who('task') wait(0) who('woken') end) " +
                    "m.later(function() who('function') end) who('direct') end " +
                    "function plain() timer.after(0, function() who('plain') end) end " +
                    "function deny() local ok, e = pcall(m.who, 'denied') log.info('deny', ok, e) end " +
                    "modes.register{ id='m', on_start=function() end, on_stop=function() who('on_stop') end }", Uses(("t.act", 1)));
                Act(rig, pack, "plain", null);
                Act(rig, pack, "act", 7);
                Check.Equal(null, pack.CurrentActor, "the actor after the resume");
                rig.Host.AddPlayer(8, "Cid", false);
                m.Raise("ping");
                stored.Call();
                rig.Run(3);
                rig.S.RequestMode("case:m");
                rig.Run(3);
                rig.S.RequestMode("none");
                rig.Run(2);
                rig.S.StopAll("end", true);
                var expected = new[] { "plain none True", "direct 7 False", "timer 7 False", "nested 7 False", "joined 7 False", "ping 7 False",
                    "function 7 False", "task 7 False", "woken 7 False", "on_stop none True", "unloading 7 False" };
                Check.That(string.Join(", ", expected.OrderBy(x => x)) == string.Join(", ", seen.OrderBy(x => x)), "seen: " + string.Join(", ", seen) + "; " + Lines(rig));

                // the capability; an actor who left
                pack = rig.Load("two", "local m = use('t.act', 1) function deny() local ok, e = pcall(m.who, 'x') log.info('deny', ok, e) end", Uses(("t.act", 1)));
                seen.Clear();
                Act(rig, pack, "deny", 7);
                Check.That(rig.Host.Logs.Any(l => l.Contains("[two] deny false") && l.Contains("t.act.who: not allowed")), Lines(rig));
                rig.Host.Permissions.Add("7 kick");
                Act(rig, pack, "deny", 7);
                rig.Host.RemovePlayer(7);
                Act(rig, pack, "deny", 7);
                Check.Equal("x 7 False, x 7 True, x 7 False", string.Join(", ", seen), "permission");
                return "";
            });

            // Hooks run for the packs that list the module and major; State is per run.
            Add(list, "P13", () =>
            {
                var rig = new Rig();
                var ran = new List<string>();
                var v1 = rig.Module("t.hook", 1);
                var v2 = rig.Module("t.hook", 2);
                var throwing = rig.Module("t.throws", 1);
                ScriptContext context = null;
                v1.OnScriptStart(c => ran.Add("start1 " + c.PackId));
                v1.OnScriptStop(c => { c.State<Box>().N++; ran.Add("stop1 " + c.PackId + " " + c.State<Box>().N); });
                v2.OnScriptStart(c => ran.Add("start2 " + c.PackId));
                v2.OnScriptStop(c => ran.Add("stop2 " + c.PackId));
                throwing.OnScriptStart(c => throw new InvalidOperationException("hook-broke"));
                throwing.OnScriptStop(c => ran.Add("stopT " + c.PackId));
                v1.Function("count", c =>
                {
                    context = c.Script;
                    c.Return(ScriptValue.Of((double)++c.Script.State<Box>().N));
                });
                string code = "addons.register{ id='a', start=function() log.info('n', use('t.hook', 1).count(), use('t.hook', 1).count()) end }";
                var dir = Rig.Dir("case", code, Uses(("t.hook", 1), ("t.throws", 1)));
                rig.Start(dir);
                rig.Idle();
                rig.Load("none", "log.info('x')");
                Logged(rig, "n 1 2");
                Check.Equal("start1 case", string.Join(", ", ran), "starts");
                Check.That(rig.Reports.Any(r => r.What == "OnScriptStart of t.throws" && r.Error.Message == "hook-broke"), "no report of the hook");
                var late = rig.Module("t.late", 1);
                late.OnScriptStop(c => ran.Add("late"));
                ran.Clear();
                rig.S.StopAll("end", false);
                rig.S.StopAll("again", false);
                Check.Equal("stop1 case 3, stopT case", string.Join(", ", ran), "stops");

                int reports = rig.Reports.Count;
                var a = context.State<Box>();
                var b = context.State<Box>();
                Check.That(a.N == 0 && b != a && rig.Reports.Count == reports + 1, "State after the stop");
                rig.Start(dir);
                rig.Idle();
                Check.Equal(2, rig.Host.LogCount("[case] n 1 2"), "State is new after a restart");
                return "";
            });

            // A module call that ends the world: nothing more of the pack runs, and nothing is held against it.
            Add(list, "P14", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.end");
                m.Function("stop", c => rig.S.StopAll("world gone", false));
                void Ended(string id, PackInfo info, string what)
                {
                    Check.Equal(PackState.Stopped, info.State, what + " state");
                    Check.That(!rig.Host.Logged("aborted") && !rig.Host.Logged("faulted") && !rig.Host.Logged("[" + id + "] after"),
                        what + ": " + Lines(rig));
                }
                var dir = Rig.Dir("case", "local m = use('t.end', 1) addons.register{ id='a', start=function() pcall(m.stop) log.info('after') end }",
                    Uses(("t.end", 1)));
                for (int i = 0; i < 2; i++)
                {
                    rig.Start(dir);
                    var info = rig.Last;
                    rig.Idle();
                    Ended("case", info, "start " + i);
                }
                var mode = rig.Load("mode", "local m = use('t.end', 1) " +
                    "modes.register{ id='m', on_start=function() end, on_stop=function() m.stop() log.info('after') end }", Uses(("t.end", 1)));
                rig.S.RequestMode("mode:m");
                rig.Run(3);
                rig.S.RequestMode("none");
                rig.Run(2);
                Ended("mode", mode.Info, "on_stop");
                var again = rig.Load("ok", "log.info('fine')");
                Check.Equal(PackState.Running, again.Info.State, "the next start");
                return "";
            });
        }

        private static void Logged2(Rig rig, string line) =>
            Check.That(rig.Host.Logs.Any(l => l.EndsWith(line)), "no line '" + line + "' in: " + Lines(rig));
    }
}
