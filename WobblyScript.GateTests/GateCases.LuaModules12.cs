using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group LM: modules' functions written in Lua.
    internal static partial class GateCases
    {
        private static ScriptModule Lua(Rig rig, string module, params (string Name, string Source)[] functions)
        {
            var m = rig.Module(module);
            foreach (var f in functions) m.LuaFunction(f.Name, f.Source);
            Check.That(rig.Reports.Count == 0, string.Join(" | ", rig.Reports.Select(r => r.Error.Message)));
            return m;
        }

        private static string Returning(string body, string args = "") => "return function(" + args + ")\n" + body + "\nend";

        private static void LuaModules12(List<GateCase> list)
        {
            Add(list, "LM1", () =>
            {
                var rig = new Rig();
                Lua(rig, "t.util", ("slow", Returning("task.wait(2) return 'a', n + 1", "n")));
                rig.Load("case", "local m = use('t.util') assert(m.slow == use('t.util').slow) print('got', m.slow(1))", Uses(("t.util", 1)));
                Play(rig, 1.5);
                Check.That(!rig.Host.Logs.Any(l => l.Contains("got")), "didn't wait: " + Lines(rig));
                Play(rig, 1);
                Logged(rig, "got a 2");
                return "";
            });

            // Neither side's globals reach the other, and use stays the pack's own.
            Add(list, "LM2", () =>
            {
                var rig = new Rig();
                rig.Module("t.other").Function("one", c => c.Return(ScriptValue.Of(1.0)));
                Lua(rig, "t.util",
                    ("work", Returning(
                        "local t = {} table.insert(t, string.upper('a')) coroutine.wrap(function() x = math.abs(-1) end)() " +
                        "return t[1], x, color.red ~= nil, _G.x, require, pcall(use, 't.none')")),
                    ("read", Returning("return x, use('t.other').one()")));
                rig.Load("case",
                    "color = 5 table.insert = nil string.upper = nil math.abs = nil coroutine.wrap = nil\n" +
                    "local m = use('t.util') local a, b, c, d, e, ok = m.work()\n" +
                    "print(a, b, c, d, e, ok, x, color, m.read())", Uses(("t.util", 1), ("t.other", 1)));
                Logged(rig, "A 1 true 1 nil false nil 5 1 1");
                return "";
            });

            Add(list, "LM3", () =>
            {
                Rig Fresh()
                {
                    var rig = new Rig();
                    Lua(rig, "t.util",
                    ("fail", "local function inner()\n  local x = nil\n  x.y = 1\nend\nreturn function() inner() end"),
                    ("boom", Returning("task.wait(0.1)\n error('boom')")),
                    ("core", Returning("world.nothing()")),
                    ("call", Returning("f()", "f")));
                    rig.Module("t.broken").LuaFunction("top", "local x = nil\nx.y = 1\nreturn function() end");
                    return rig;
                }
                var expected = new[]
                {
                    ("local m = use('t.util')\nlocal function mine()\n  m.fail()\nend\nmine()",
                        "case/server/main.lua:3: in t.util.fail: t.util/fail.lua:3: attempt to index a nil value (setting 'y')"),
                    ("local m = use('t.util')\ntask.wait(0.1)\nm.boom()",
                        "case/server/main.lua:3: in t.util.boom: t.util/boom.lua:3: boom"),
                    ("local m = use('t.util')\n\nm.core()",
                        "case/server/main.lua:3: in t.util.core: t.util/core.lua:2: world has no member 'nothing'"),
                    ("\nuse('t.broken')",
                        "case/server/main.lua:2: in t.broken.top: t.broken/top.lua:2: attempt to index a nil value (setting 'y')"),
                    // The script's own function failed, and no line of the script's is there: the text stays.
                    ("local m = use('t.util')\nm.call(function()\n  error('mine')\nend)", "case/server/main.lua:3: mine"),
                    ("local m = use('t.util')\ntask.spawn(m.fail)", "t.util/fail.lua:3: attempt to index a nil value (setting 'y')"),
                };
                foreach (var (main, text) in expected)
                {
                    var rig = Fresh();
                    rig.Start(Rig.Dir("case", main, Uses(("t.util", 1), ("t.broken", 1))));
                    Play(rig, 0.5);
                    Check.That(rig.Host.Logs.Any(l => l.StartsWith("Error") && (l.Contains(": " + text + "\n") || l.EndsWith(": " + text))),
                        "no '" + text + "' in: " + Lines(rig));
                }
                return expected.Length + " texts";
            });

            // The using pack's permissions, read at each call.
            Add(list, "LM4", () =>
            {
                var rig = new Rig();
                Lua(rig, "t.util", ("make", Returning("task.wait(1) return world.spawn('flag', position.new(0, 0, 0))")));
                const string main = "local m = use('t.util') print(select(2, m.make()))";
                rig.Load("none", main, Uses(("t.util", 1)));
                rig.Approved.Add("taken/world.spawn");
                rig.Load("taken", main, Uses(("t.util", 1)) + Permits("world.spawn"));
                rig.Approved.Remove("taken/world.spawn");
                Play(rig, 1.5);
                foreach (var id in new[] { "none", "taken" })
                    Check.That(rig.Host.Logs.Any(l => l.EndsWith("[" + id + "] not allowed")), id + ": " + Lines(rig));
                Check.Equal(0, rig.Host.AliveObjects, "things");
                return "";
            });

            // A module's file is stopped like the pack's own code, when it first runs and when its function does.
            Add(list, "LM5", () =>
            {
                string Outcome(string source, string main, string required = null)
                {
                    var rig = new Rig();
                    if (source != null) Lua(rig, "t.util", ("f", source));
                    var dir = Rig.Dir("case", main, source == null ? "" : Uses(("t.util", 1)));
                    if (required != null) dir.Memory["shared/more.lua"] = Encoding.UTF8.GetBytes(required);
                    var pack = rig.Start(dir);
                    Play(rig, 3);
                    var line = rig.Host.Logs.FirstOrDefault(l => l.StartsWith("Error")) ?? "ran through";
                    var kind = new[] { "aborted: budget", "aborted: memory", "stack overflow", "ran through" }
                        .FirstOrDefault(line.Contains);
                    return pack.Info.State + " " + (kind ?? line);
                }
                var codes = new[]
                {
                    "while true do end",
                    "local t = {} while true do t[#t + 1] = string.rep('x', 60000) .. #t end",
                    "local function f() return 1 + f() end f()",
                };
                var seen = new List<string>();
                foreach (var code in codes)
                {
                    var own = Outcome(null, "task.wait(0.1)\n" + code);
                    Check.That(!own.Contains("ran through"), code + ": the pack's own ran through");
                    Check.Equal(own, Outcome(Returning("task.wait(0.1) " + code), "use('t.util').f()"), code + " in the function");
                    var atUse = Outcome(null, code);
                    Check.Equal(atUse, Outcome(null, "require('shared/more')", code), code + " in a required file");
                    Check.Equal(atUse, Outcome(code + "\nreturn function() end", "use('t.util')"), code + " in the file");
                    seen.Add(own);
                }
                return string.Join("; ", seen);
            });

            Add(list, "LM6", () =>
            {
                var rig = new Rig();
                Lua(rig, "t.util", ("long", Returning(
                    "world.spawn('flag', position.new(0, 0, 0)) task.wait(2) print('ran on')")));
                rig.Approved.Add("case/world.spawn");
                var pack = rig.Load("case", "modes.register{ id = 'm', on_start = function() use('t.util').long() end }",
                    Uses(("t.util", 1)) + Permits("world.spawn"));
                SwitchTo(rig, "case:m");
                Check.Equal(1, rig.Host.AliveObjects, "things");
                SwitchTo(rig, "none");
                Play(rig, 3);
                Check.That(!rig.Host.Logs.Any(l => l.Contains("ran on")), Lines(rig));
                Check.Equal(0, rig.Host.AliveObjects, "things after");
                Running(rig, pack);
                return "";
            });

            Add(list, "LM7", () =>
            {
                var rig = new Rig();
                Lua(rig, "t.util", ("count", Returning("n = (n or 0) + 1 return n")));
                const string main = "local m = use('t.util') print(m.count(), m.count())";
                rig.Load("one", main, Uses(("t.util", 1)));
                rig.Load("two", main, Uses(("t.util", 1)));
                foreach (var id in new[] { "one", "two" })
                    Check.That(rig.Host.Logs.Any(l => l.EndsWith("[" + id + "] 1 2")), id + ": " + Lines(rig));
                return "";
            });

            Add(list, "LM8", () =>
            {
                var rig = new Rig();
                rig.Module("t.util").LuaFunction("broken", "return function(");
                var pack = rig.Load("case", "local _, why = pcall(function() use('t.util') end) print(why)");
                Check.Equal(0, pack.LuaChunks.Count, "compiled");
                Logged(rig, "case/server/main.lua:1: t.util isn't in this pack's \"uses\"");
                return "";
            });

            Add(list, "LM9", () =>
            {
                var rig = new Rig();
                rig.Module("t.syntax").LuaFunction("x", "return function()\n  local = 1\nend");
                rig.Module("t.deep").LuaFunction("x", "local t = " + new string('{', 250) + new string('}', 250));
                Lua(rig, "t.number", ("x", "return 7"));
                string Refusal(string module)
                {
                    rig.Start(Rig.Dir("case", "", Uses((module, 1))));
                    Check.Equal(PackState.Refused, rig.Last.State, module);
                    return rig.Last.Reason;
                }
                Check.That(Refusal("t.syntax").StartsWith("t.syntax/x.lua:2: "), rig.Last.Reason);
                Check.That(Refusal("t.deep").StartsWith("t.deep/x.lua:1: nested deeper"), rig.Last.Reason);
                rig.Start(Rig.Dir("case", "use('t.number')", Uses(("t.number", 1))));
                rig.Idle();
                rig.Expect("case/server/main.lua:1: t.number/x.lua must return a function");

                string Said() => string.Join(" | ", rig.Reports.Select(r => r.What + ": " + r.Error.Message));
                void Refused(string what, string why)
                {
                    Check.Equal(what + ": " + why, Said(), "refused");
                    rig.Reports.Clear();
                }
                var gated = rig.Module("t.gated", grant: "t.use");
                gated.LuaFunction("x", "return 1");
                Refused("function t.gated.x", "a module with a permission can't have Lua functions: taking the permission back wouldn't stop them");

                var full = rig.Module("t.full");
                full.LuaFunction("empty", "");
                Refused("function t.full.empty", "no source was given");
                full.LuaFunction("big", new string(' ', Limits.MaxFileBytes + 1));
                Refused("function t.full.big", "the source is over " + Limits.MaxFileBytes + " bytes");
                for (int i = 0; i < Limits.MaxLuaFunctions; i++) full.LuaFunction("f" + i, "return 1");
                full.LuaFunction("more", "return 1");
                Refused("function t.full.more", "too many Lua functions (max " + Limits.MaxLuaFunctions + ")");

                var names = rig.Module("t.names");
                names.Function("c", c => { });
                names.Event("e");
                names.LuaFunction("l", "return 1");
                foreach (var taken in new[] { "c", "e", "l" })
                {
                    names.LuaFunction(taken, "return 1");
                    Refused("t.names." + taken, "the module already has that name");
                }
                names.Function("l", c => { });
                Refused("t.names.l", "the module already has that name");
                names.Event("l");
                Refused("t.names.l", "the module already has that name");
                names.Property("l", () => ScriptValue.Of(1.0));
                Refused("t.names.l", "the module already has l, a function");
                Check.Equal("c l", string.Join(" ", names.Declared().Functions), "declared");
                var modules = Ws(rig, "ws modules").Split('\n');
                Check.That(modules.Contains("t.names 1.0, testmod, Lua: l"), string.Join(" | ", modules));
                return "";
            });

            Add(list, "LM10", () =>
            {
                var rig = new Rig();
                rig.Start(Rig.Dir("case", "", Uses(("utilities", 1))));
                Check.Equal(PackState.NotLoaded, rig.Last.State, "state");
                Check.Equal("needs WobblyScript-Utilities, which isn't installed", rig.Last.Reason, "reason");
                rig.Load("soft", "print(use('utilities'))", ", \"optional\": { \"utilities\": 1 }");
                Check.That(rig.Host.Logs.Any(l => l.EndsWith("[soft] nil utilities isn't installed")), Lines(rig));
                return "";
            });

            // Through a module's function there is nothing a pack's own code hasn't got: the same names, all charged, none
            // of the tables the pack's, and no way to the source.
            Add(list, "LM11", () =>
            {
                var own = Reachable(new Rig().Load("case", "").Script).Where(n => n != "require" && !n.StartsWith("<")).ToArray();
                var rig = new Rig();

                Lua(rig, "t.util", ("env", Returning("return _G")));
                var pack = rig.Load("case",
                    "local f = use('t.util').env\n" +
                    "local e = f()\n" +
                    "print(e == _G, e.string == string, e.table == table, e.math == math, e.coroutine == coroutine, " +
                    "string.dump, debug, getfenv, load, (pcall(function() return f.source end)))\n" +
                    "seen = e", Uses(("t.util", 1)));
                Logged(rig, "false false false false false nil nil nil nil false");

                var found = new SortedSet<string>(StringComparer.Ordinal);
                var tables = new HashSet<Table>();
                void Walk(Table t, string prefix)
                {
                    if (!tables.Add(t)) return;
                    foreach (var pair in t.Pairs)
                    {
                        var name = prefix + pair.Key.String;
                        found.Add(name);
                        if (pair.Value.Type == DataType.ClrFunction)
                            Check.That(pack.Charged.Contains(pair.Value.Callback), name + " isn't charged");
                        if (pair.Value.Type == DataType.Table) Walk(pair.Value.Table, name + ".");
                    }
                    Check.That(t.MetaTable == null, prefix + " has a metatable");
                }
                Walk(pack.Script.Globals.Get("seen").Table, "");
                return SameNames(found, own);
            });
        }
    }
}
