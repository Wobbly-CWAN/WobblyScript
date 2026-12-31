using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group P: modules of other mods, through the public facade.
    internal static partial class GateCases
    {
        private static string Uses(params (string Name, int Major)[] modules) =>
            ", \"uses\": { " + string.Join(", ", modules.Select(m => "\"" + m.Name + "\": " + m.Major)) + " }";

        private static string Lines(Rig rig) => string.Join(" | ", rig.Host.Logs);

        private static void Logged(Rig rig, string line) =>
            Check.That(rig.Host.Logs.Any(l => l.EndsWith("[case] " + line)), "no line '" + line + "' in: " + Lines(rig));

        private static void Modules(List<GateCase> list)
        {
            // A passed table is read raw: none of its metamethods run.
            Add(list, "P2", () =>
            {
                var rig = new Rig();
                string seen = null;
                rig.Module("t.echo").Function("take", c =>
                {
                    var t = c.Args.Table(0);
                    seen = t["a"].AsNumber + " " + t[2].AsNumber + " " + t["missing"].Type + " " + t.Length + " " + t.Pairs.Count();
                });
                var pack = rig.Load("case", Rig.AddOn(
                    "local function loop() while true do end end " +
                    "local t = setmetatable({ 10, 20, a = 1 }, { __index = loop, __pairs = loop, __len = loop, __newindex = loop }) " +
                    "use('t.echo', 1).take(t) log.info('after')"), Uses(("t.echo", 1)));
                Logged(rig, "after");
                Check.Equal("1 20 Nil 2 3", seen, "read");
                Check.That(!rig.Host.Logged("aborted"), Lines(rig));
                Check.Equal(PackState.Running, pack.Info.State, "state");
                return "";
            });

            // The limits of one call, both ways.
            Add(list, "P3", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.limits");
                m.Function("take", c => { });
                m.Function("give", c =>
                {
                    var t = new ScriptTable();
                    switch (c.Args.Text(0))
                    {
                        case "deep":
                            for (int i = 0; i < 8; i++)
                            {
                                var outer = new ScriptTable();
                                outer[1] = ScriptValue.Of(t);
                                t = outer;
                            }
                            break;
                        case "cycle": t["self"] = ScriptValue.Of(t); break;
                        case "keys": for (int i = 1; i <= Limits.MaxGivenValues + 1; i++) t[i] = ScriptValue.Of(true); break;
                        case "chars": t[1] = ScriptValue.Of(new string('x', 262_145)); break;
                        case "values":
                            c.Return(Enumerable.Repeat(ScriptValue.Of(1.0), 4_097).ToArray());
                            return;
                    }
                    c.Return(ScriptValue.Of(t));
                });
                var pack = rig.Load("case", Rig.AddOn(
                    "local m = use('t.limits', 1) " +
                    "local got = {} local function try(name, ...) got[#got + 1] = name .. '=' .. tostring((pcall(m.take, ...))) end " +
                    "local function nest(n) local t = {} for i = 2, n do t = { t } end return t end " +
                    "local function keys(n) local t = {} for i = 1, n do t[i] = i end return t end " +
                    "local function values(n) local t, left = {}, n - 9 for i = 1, 8 do local s = {} " +
                    "for j = 1, math.min(left, 512) do s[j] = j end left = left - #s t[i] = s end return t end " +
                    "local function niled(n) local t = {} for i = 1, n do t['k' .. i] = true end " +
                    "for i = 1, n do t['k' .. i] = nil end return t end " +
                    "try('depth8', nest(8)) try('depth9', nest(9)) " +
                    "try('keys512', keys(512)) try('keys513', keys(513)) " +
                    "try('values4096', values(4096)) try('values4097', values(4097)) " +
                    "try('chars', ('x'):rep(262144)) try('chars+1', ('x'):rep(262145)) try('charskey', { [('x'):rep(131072)] = ('y'):rep(131073) }) " +
                    "local c = {} c[1] = c try('cycle', c) " +
                    "try('niled512', niled(512)) try('niled513', niled(513)) " +
                    "try('tablekey', { [{}] = 1 }) try('function', { function() end }) try('clr', math.floor) " +
                    "try('thread', coroutine.create(function() end)) " +
                    "for _, k in ipairs({ 'deep', 'cycle', 'keys', 'chars', 'values' }) do " +
                    "local ok, e = pcall(m.give, k) log.info('give', k, ok, e) end log.info(table.concat(got, ' '))"), Uses(("t.limits", 1)));
                rig.Idle();
                Logged(rig, "depth8=true depth9=false keys512=true keys513=false values4096=true values4097=false chars=true " +
                    "chars+1=false charskey=false cycle=false niled512=true niled513=false tablekey=false function=true clr=false thread=false");
                foreach (var k in new[] { "deep", "cycle", "keys", "chars", "values" })
                    Check.That(rig.Host.Logs.Any(l => l.Contains("[case] give " + k + " false") && l.Contains("t.limits.give failed (see log)")),
                        "give " + k + ": " + Lines(rig));
                Check.Equal(5, rig.Reports.Count(r => r.What == "t.limits.give" && r.Error.Message.Contains("returned a bad value")), "reports");
                rig.NextCallWorks(pack);
                return "";
            });

            // A module's exception stays with the module; Error, the arguments, the return values and a kept call.
            Add(list, "P4", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.mod");
                ScriptCall kept = null;
                m.Function("boom", c => throw new InvalidOperationException("secret-xyz"));
                m.Function("fail", c =>
                {
                    c.Return(ScriptValue.Of(1.0));
                    c.Error("first " + new string('z', 400));
                    c.Error("second");
                });
                m.Function("num", c => c.Return(ScriptValue.Of(c.Args.Number(0) + c.Args.OptNumber(1, 100))));
                m.Function("none", c => { });
                m.Function("many", c =>
                {
                    var t = new ScriptTable();
                    t["who"] = ScriptValue.PlayerWithId(c.Args.PlayerId(0).Value);
                    t[1] = ScriptValue.Of("one");
                    c.Return(ScriptValue.Of(t), ScriptValue.Nil, ScriptValue.Of(c.Script.PackId + " " + c.Args.Count), ScriptValue.Of(c.Args.OptBool(1, true)));
                });
                m.Function("keep", c => kept = c);
                var pack = rig.Load("case", Rig.AddOn(
                    "local m = use('t.mod', 1) " +
                    "local ok, e = pcall(m.boom) log.info('boom', ok, e) pcall(m.boom) " +
                    "ok, e = pcall(m.fail) log.info('fail', ok, e) " +
                    "log.info('num', m.num(1), m.num(1, 2)) " +
                    "ok, e = pcall(m.num, 'a') log.info('bad', ok, e) " +
                    "log.info('none', m.none()) " +
                    "local t, n, s, b = m.many(players.all()[1]) log.info('many', t.who == players.all()[1], t.who.name, t[1], n, s, b) " +
                    "m.keep()"), Uses(("t.mod", 1)));
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] boom false") && l.Contains("t.mod.boom failed (see log)")), Lines(rig));
                Check.That(!rig.Host.Logged("secret-xyz"), "the script or the log saw the exception's text: " + Lines(rig));
                Check.That(rig.Reports.Count(r => r.What == "t.mod.boom" && r.Error.Message == "secret-xyz") == 2, "the owner's report");
                var fail = rig.Host.Logs.First(l => l.Contains("[case] fail false"));
                Check.That(fail.Contains("first zzz") && !fail.Contains("second") && !fail.Contains(new string('z', 295)), fail);
                Logged(rig, "num 101 3");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] bad false") && l.Contains("bad argument #1 to 'num' (number expected)")), Lines(rig));
                Logged(rig, "none nil");
                Logged(rig, "many true Alice one nil case 1 true");
                Check.Equal(PackState.Running, pack.Info.State, "state");

                int before = rig.Reports.Count;
                kept.Return(ScriptValue.Of(true));
                kept.Error("late");
                Check.That(kept.Returns == null && kept.Problem == null && kept.Args.Count == 0 && kept.Args.Text(0) == null, "a kept call did something");
                Check.That(rig.Reports.Skip(before).All(r => r.What == "t.mod.keep used after it returned") && rig.Reports.Count > before, "no report");
                return "";
            });

            // Two majors side by side; the names that are refused; the wrong thread.
            Add(list, "P6", () =>
            {
                var rig = new Rig();
                var v1 = rig.Module("t.ver", 1);
                var v2 = rig.Module("t.ver", 2);
                v1.Function("which", c => c.Return(ScriptValue.Of(1.0)));
                v2.Function("which", c => c.Return(ScriptValue.Of(2.0)));
                v1.Event("done");
                v2.Event("done");
                Check.That(v1.Registered && v2.Registered && v1.Problem == null, "not registered: " + v1.Problem + v2.Problem);
                foreach (var name in new[] { "notify", "nodot", "wobblyscript.x", "Bad.name", "a..b", "a.b\n", "a." + new string('b', 63), null })
                {
                    var bad = rig.Module(name);
                    Check.That(!bad.Registered && bad.Problem != null, "registered " + name);
                    int lines = rig.Reports.Count;
                    bad.Function("f", c => { });
                    bad.Event("e");
                    Check.Equal(lines, rig.Reports.Count, "a refused module reported again");
                }
                var again = rig.Module("t.ver", 1);
                Check.That(!again.Registered && again.Problem.Contains("already registered by testmod"), again.Problem);
                var def = rig.S.Modules.All.First(d => d.Name == "t.ver" && d.Major == 1);
                int before = rig.Reports.Count;
                v1.Function("which", c => { });
                v1.Function("done", c => { });
                v1.Event("which");
                v1.Function("Bad", c => { });
                v1.Event(new string('e', 33));
                v1.Function("null", null);
                Check.Equal(before + 6, rig.Reports.Count, "refused names reported");
                Check.That(def.Functions.Count == 1 && def.Events.Count == 1, "a refused name was added");

                var thread = new Thread(() => { v1.Function("other", c => { }); rig.Module("t.thread"); });
                thread.Start();
                thread.Join();
                Check.That(def.Functions.Count == 1 && !rig.S.Modules.Named("t.thread").Any(), "another thread added something");
                Check.That(rig.Reports.Any(r => r.What.Contains("another thread")), "no thread report");

                rig.Load("one", "addons.register{ id='a', start=function() log.info(use('t.ver', 1).which()) end }", Uses(("t.ver", 1)));
                rig.Load("two", "addons.register{ id='a', start=function() log.info(use('t.ver', 2).which()) end }", Uses(("t.ver", 2)));
                Check.That(rig.Host.Logged("[one] 1") && rig.Host.Logged("[two] 2"), Lines(rig));
                return "";
            });

            // Events of two majors never mix; only the listed one can be listened to.
            Add(list, "P6e", () =>
            {
                var rig = new Rig();
                var v1 = rig.Module("t.ver", 1);
                var v2 = rig.Module("t.ver", 2);
                var other = rig.Module("t.other", 1);
                v1.Event("done");
                v2.Event("done");
                other.Event("done");
                string Listen(string extra) => "addons.register{ id='a', start=function() " +
                    "events.on('t.ver.done', function(a, t, p) log.info('got', a, t and t.n, p and p.name) end) " + extra + " end }";
                var one = rig.Load("one", Listen("log.info(pcall(events.on, 't.ver.nope', function() end)) " +
                    "events.on('t.other.done', function() end)"), Uses(("t.ver", 1), ("t.other", 1)));
                var two = rig.Load("two", Listen(""), Uses(("t.ver", 2)));
                var none = rig.Load("three", "addons.register{ id='a', start=function() log.info('unlisted', pcall(events.on, 't.ver.done', function() end)) " +
                    "local n = events.on('player_joined', function() end) events.off(n) end }");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[one] false") && l.Contains("unknown event 't.ver.nope'")), Lines(rig));
                Check.That(rig.Host.Logs.Any(l => l.Contains("[three] unlisted false") && l.Contains("t.ver isn't in this pack's uses")), Lines(rig));

                var table = new ScriptTable();
                table["n"] = ScriptValue.Of(7.0);
                v1.Raise("done", ScriptValue.Of("x1"), ScriptValue.Of(table), ScriptValue.PlayerWithId(1));
                Check.That(!rig.Host.Logged("] got "), "a listener ran inside Raise");
                rig.Idle();
                Check.That(rig.Host.Logged("[one] got x1 7 Alice"), Lines(rig));
                Check.That(!rig.Host.Logged("[two] got"), "v2 heard v1's event: " + Lines(rig));
                v2.Raise("done", ScriptValue.Of("x2"));
                rig.Idle();
                Check.That(rig.Host.Logged("[two] got x2 nil nil") && !rig.Host.Logged("[one] got x2"), Lines(rig));

                int reports = rig.Reports.Count;
                v1.Raise("nope");
                Check.Equal(reports + 1, rig.Reports.Count, "an unknown event is reported");
                var deep = new ScriptTable();
                deep["self"] = ScriptValue.Of(deep);
                v1.Raise("done", ScriptValue.Of(deep));
                Check.That(rig.Reports.Count == reports + 2 && rig.Reports.Last().Error.Message.Contains("was given a bad value"), "a bad value");
                var thread = new Thread(() => v1.Raise("done", ScriptValue.Of("thread")));
                thread.Start();
                thread.Join();
                rig.Idle();
                Check.That(!rig.Host.Logged("got thread"), "raised from another thread");

                // a full queue drops the event, with one line
                for (int i = 0; i < 300; i++) v1.Raise("done", ScriptValue.Of("many"));
                Check.Equal(256, one.Queue.Count, "queued");
                Check.Equal(1, rig.Host.LogCount("event t.ver.done dropped"), "drop lines");
                Check.Equal(0, two.Queue.Count, "two");
                return "";
            });

            // use() gives another mod's module only with the listed name and major.
            Add(list, "P7", () =>
            {
                var rig = new Rig();
                rig.Module("t.ver", 1);
                rig.Module("t.ver", 2);
                rig.Module("t.other", 1);
                rig.Load("case", Rig.AddOn(
                    "log.info('v1', type(use('t.ver', 1))) " +
                    "log.info('v2', use('t.ver', 2)) " +
                    "log.info('half', use('t.ver', 1.5)) " +
                    "log.info('other', use('t.other', 1)) " +
                    "log.info('none', use('t.none', 1)) " +
                    "log.info('core', type(use('log', 1)))"), Uses(("t.ver", 1)));
                Logged(rig, "v1 table");
                Logged(rig, "v2 nil t.ver 2 isn't in this pack's uses");
                Logged(rig, "half nil t.ver 1.5 isn't in this pack's uses");
                Logged(rig, "other nil t.other 1 isn't in this pack's uses");
                Logged(rig, "none nil t.none 1 isn't in this pack's uses");
                Logged(rig, "core table");
                return "";
            });

            // Slow module calls: their time isn't the script's, up to a point, and ten of them fault the pack.
            Add(list, "P9", () =>
            {
                Rig rig = null;
                int calls = 0;
                PackRuntime Slow(string code)
                {
                    rig = new Rig();
                    calls = 0;
                    rig.Module("t.slow").Function("go", c =>
                    {
                        calls++;
                        rig.Clock.Advance(c.Args.Number(0));
                    });
                    return rig.Load("case", "local m = use('t.slow', 1) " + code, Uses(("t.slow", 1)));
                }
                string Once(string body) => "addons.register{ id='a', start=function() " + body + " end }";

                var pack = Slow(Once("m.go(110) log.info('finished')"));
                Logged(rig, "finished");
                Check.Equal(1, rig.Reports.Count(r => r.What == "slow t.slow.go"), "slow report");

                pack = Slow(Once("m.go(110) m.go(110) seen = true"));
                Check.That(rig.Host.Logged("aborted: deadline"), "not aborted: " + Lines(rig));
                var r2 = rig.Eval(pack, "return seen == nil");
                Check.That(r2 != null && r2.Boolean, "the line after the second slow call ran");

                pack = Slow(Once("for i = 1, 20 do m.go(1) end m.go(0) m.go(60) log.info('finished')"));
                Logged(rig, "finished");
                Check.That(!rig.Host.Logged("aborted"), Lines(rig));

                pack = Slow(Once("m.go(400) seen = true"));
                Check.That(rig.Host.Logged("aborted: deadline"), "400 ms was excused: " + Lines(rig));

                pack = Slow("addons.register{ id='a', start=function() local n = 0 " +
                    "timer.every(0, function() n = n + 1 m.go(60) log.info('after', n) end) end }");
                for (int i = 0; i < 100 && calls < 9; i++) rig.Frame();
                Check.Equal(9, calls, "calls");
                Check.Equal(PackState.Running, pack.Info.State, "after 9 slow calls");
                for (int i = 0; i < 100 && pack.Info.State == PackState.Running; i++) rig.Frame();
                Check.Equal(PackState.Faulted, pack.Info.State, "after the 10th");
                Check.Equal(10, calls, "calls at the fault");
                Logged(rig, "after 10");
                Check.Equal("too many slow calls to t.slow.go", pack.Info.Reason, "reason");

                // the tenth in a mode's on_stop, which runs outside the queue
                pack = Slow("addons.register{ id='a', start=function() timer.every(0, function() if (n or 0) < 9 then n = (n or 0) + 1 m.go(60) end end) end } " +
                    "modes.register{ id='m', on_start=function() end, on_stop=function() m.go(60) log.info('stopped') end }");
                rig.S.RequestMode("case:m");
                for (int i = 0; i < 100 && calls < 9; i++) rig.Frame();
                rig.Run(3);
                Check.Equal(PackState.Running, pack.Info.State, "before on_stop");
                rig.S.RequestMode("none");
                rig.Run(2);
                Logged(rig, "stopped");
                Check.Equal(PackState.Faulted, pack.Info.State, "after on_stop");
                return "";
            });
        }
    }
}
