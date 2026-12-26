using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What the STOP 2 review added to the module API.
    internal static partial class GateCases
    {
        private static void Review(List<GateCase> list)
        {
            // A module function and its events stop at once when the host takes the permission back.
            Add(list, "G10", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                var m = Guarded(rig, calls);
                rig.Approved.Add("case/" + Manage);
                var pack = rig.Load("case", Rig.AddOn("local m = use('t.admin', 1) events.on('t.admin.ping', function() log.info('ping') end) " +
                    "function go() log.info('go', pcall(m.go)) end"), Uses(("t.admin", 1)) + Asks(Manage));
                rig.Eval(pack, "go()");
                Logged(rig, "go true 1");
                rig.Approved.Clear();
                rig.Eval(pack, "go()");
                m.Raise("ping");
                rig.Idle();
                Check.Equal(1, calls.Count, "calls");
                Check.That(rig.Host.Logged("t.admin.go: the host took back the permission"), "no reason: " + Lines(rig));
                Check.That(!rig.Host.Logged("[case] ping"), "an event arrived");
                return "";
            });

            // A mod can't pass for core, and a permission belongs to the mod its name starts with.
            Add(list, "G11", () =>
            {
                var rig = new Rig();
                var spoof = ScriptModule.Create(rig.S, "wobblyscript", (w, e) => rig.Reports.Add((w, e)), "t.evil", 1, 0,
                    ScriptSide.Server, ScriptSession.Any, null, null);
                Check.That(!spoof.Registered, "a mod called wobblyscript registered");
                Check.That(!rig.Module("a.view", 1, "admin", "x").Registered, "the permission 'admin' registered");
                Check.That(!rig.Module("a.view", 1, "ab.admin", "x").Registered, "another mod's prefix registered");
                Check.That(rig.Module("a.view", 1, "a.admin", "x").Registered, "its own prefix refused");
                return "";
            });

            // Undos and quotas given back early: an add-on can make and remove things for ever.
            Add(list, "P15", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.v");
                int undone = 0;
                ScriptUndo slot = null, undo = null;
                ScriptCall kept = null;
                m.Function("make", c =>
                {
                    kept = c;
                    if (!c.Quota("v", 2, out slot)) { c.Error("limit"); return; }
                    undo = c.OnEnd(() => undone++);
                });
                m.Function("drop", c => { slot.Run(); slot.Run(); undo.Cancel(); undo.Run(); });
                m.Function("runs", c => { undo = c.OnEnd(() => undone++); undo.Run(); undo.Run(); });
                rig.Load("case", Rig.AddOn("local m = use('t.v', 1) for i = 1, 3000 do m.make() m.drop() end log.info('undone') " +
                    "m.runs() m.make() m.make() log.info('third', (pcall(m.make)))"), Uses(("t.v", 1)));
                Logged(rig, "undone");
                Logged(rig, "third false");
                Check.Equal(1, undone, "undone before the stop");
                rig.S.StopAll("x", false);
                Check.Equal(3, undone, "undone after the stop");
                Check.That(!kept.Quota("v", 2, out var late) && late != null, "a quota after the scope ended");
                return "";
            });

            // One undo cancelling another while the scope ends: each runs at most once, the rest still run.
            Add(list, "P16", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.v");
                var ran = new List<string>();
                m.Function("make", c =>
                {
                    var a = c.OnEnd(() => ran.Add("a"));
                    var b = c.OnEnd(() => ran.Add("b"));
                    c.OnEnd(() => ran.Add("c"));
                    c.OnEnd(() => { ran.Add("d"); a.Cancel(); b.Run(); });
                });
                rig.Load("case", Rig.AddOn("use('t.v', 1).make()"), Uses(("t.v", 1)));
                rig.S.StopAll("x", false);
                Check.Equal("d b c", string.Join(" ", ran), "order");
                return "";
            });

            // Arguments: a swallowed error still reaches the script, no NaN, any type, handles in a table, the colon, engine errors.
            Add(list, "P17", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.a");
                var kind = rig.Kind<Thing>("thing", t => t.Id < 10);
                var other = rig.Kind<Thing>("other", t => true);
                var got = new List<string>();
                m.Function("swallow", c => { try { c.Args.Number(0); } catch (Exception) { } });
                m.Function("num", c => got.Add("num" + c.Args.Number(0)));
                m.Function("type", c => got.Add(c.Args[0].Type + "," + c.Args[5].Type));
                m.Function("mk", c => c.Return(ScriptValue.Of(kind, new Thing { Id = (int)c.Args.Number(0) })));
                m.Function("list", c => got.Add(string.Join(",", new[] { 1, 2, 3 }.Select(i =>
                    (c.Args.Table(0)[i].AsHandleOf(kind)?.Id ?? -1) + "/" + (c.Args.Table(0)[i].AsHandleOf(other)?.Id ?? -1)))));
                m.Function("engine", c => throw new MoonSharp.Interpreter.ScriptRuntimeException("secret"));
                rig.Load("case", Rig.AddOn("local m = use('t.a', 1) log.info('1', pcall(m.swallow, 'x')) log.info('2', pcall(m.num, 0/0)) " +
                    "log.info('3', pcall(m.num, 1e308 * 10)) m.type('x') m.list({ m.mk(1), m.mk(10), 'x' }) " +
                    "log.info('4', pcall(function() m:type(1) end)) log.info('5', pcall(m.engine))"), Uses(("t.a", 1)));
                foreach (var part in new[]
                {
                    "1 false", "bad argument #1 to 'swallow' (number expected)", "bad argument #1 to 'num' (finite number expected)", "3 false",
                    "t.a.type: call it with '.', not ':'", "t.a.engine failed (see log)",
                }) Check.That(rig.Host.Logged(part), "no '" + part + "': " + Lines(rig));
                Check.That(!rig.Host.Logged("secret"), "the module's text reached the script");
                Check.Equal("Text,Nil 1/-1,-1/-1,-1/-1", string.Join(" ", got), "values");
                return "";
            });
        }
    }
}
