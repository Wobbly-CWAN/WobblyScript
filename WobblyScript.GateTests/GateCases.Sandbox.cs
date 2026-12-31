using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group A: the allowlist and escapes.
    internal static partial class GateCases
    {
        /// <summary>Every name reachable from _G by raw access, metatables included.</summary>
        internal static SortedSet<string> Reachable(Script s, Action<string, DynValue> visit = null)
        {
            var names = new SortedSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<Table>();
            void Walk(Table t, string prefix)
            {
                if (t == null || !seen.Add(t)) return;
                foreach (var pair in t.Pairs)
                {
                    var name = prefix + (pair.Key.Type == DataType.String ? pair.Key.String : "[" + pair.Key.ToPrintString() + "]");
                    names.Add(name);
                    visit?.Invoke(name, pair.Value);
                    if (pair.Value.Type == DataType.Table) Walk(pair.Value.Table, name + ".");
                }
                Walk(t.MetaTable, prefix + "<meta>.");
            }
            Walk(s.Globals, "");
            var strings = s.GetTypeMetatable(DataType.String);
            if (strings != null)
            {
                names.Add("<string>");
                foreach (var pair in strings.Pairs)
                {
                    var name = "<string>." + pair.Key.String;
                    names.Add(name);
                    visit?.Invoke(name, pair.Value);
                    if (pair.Value.Type == DataType.Table) Walk(pair.Value.Table, name + ".");
                }
                Walk(strings.MetaTable, "<string>.<meta>.");
            }
            return names;
        }

        private static readonly string[] Escapes =
        {
            "require \"io\"", "require \"os\"", "load(\"return 1\")", "loadstring", "dofile", "loadfile", "string.dump(print)",
            "getmetatable(\"\").__index.dump", "debug", "os", "io", "luanet", "clr", "json", "_MOONSHARP", "package",
            "collectgarbage", "setfenv", "getfenv", "rawget(_G,\"load\")",
            "string.startsWith", "string.endsWith", "string.contains", "(\"\").contains",
        };

        private static string SameNames(ICollection<string> found, string[] listed)
        {
            var extra = found.Except(listed).ToList();
            var missing = listed.Except(found).ToList();
            Check.That(extra.Count == 0 && missing.Count == 0,
                "extra: " + string.Join(" ", extra) + " missing: " + string.Join(" ", missing));
            return found.Count + " names";
        }

        private static void Sandbox(List<GateCase> list)
        {
            Add(list, "A1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                var found = Reachable(pack.Script);
                // NM1 checks every other library's members, and skips these five.
                foreach (var name in new[] { "addons", "events", "log", "notify", "timer" })
                {
                    if (!(pack.Script.Globals.Get(name).UserData?.Object is LibraryRef library)) continue;
                    foreach (var member in library.Functions.Keys.Concat(library.Facts.Keys)) found.Add(name + "." + member);
                }
                return SameNames(found, Allowlist.Names);
            });

            Add(list, "A1old", () =>
            {
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir12("case", "", runtime: "0.1"));
                return SameNames(Reachable(pack.Script), Allowlist.Old);
            });

            Add(list, "A2", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                foreach (var expression in Escapes)
                {
                    int errors = rig.Host.LogCount("eval");
                    var r = rig.Eval(pack, "local v = " + expression + " return v == nil");
                    bool nil = r != null && r.Type == DataType.Boolean && r.Boolean;
                    bool scriptError = r == null && pack.Script != null;
                    Check.That(nil || scriptError, expression + " gave something");
                    rig.Host.Time += 61;    // errors must not add up to a fault
                }
                Check.Equal(PackState.Running, pack.Info.State, "state");
                return Escapes.Length + " refused";
            });

            // The registered types are exactly MoonSharp's own five (by full name, in the snapshot); none from WobblyScript.
            Add(list, "A3", () =>
            {
                new Rig().Load12("case", "");
                Check.Equal(MoonSharpSetup.ExpectedSnapshot, MoonSharpSetup.Snapshot(), "snapshot");
                return "";
            });

            Add(list, "A4", () =>
            {
                var rig = new Rig();
                Case12(rig, 
                    "local p = players.all()[1]\n" +
                    "print(type(p), p.name, pcall(function() return p.foo end) == false, tostring(p == players.find(p.id)))\n" +
                    "local mt = getmetatable(p)\n" +
                    "print('mt', type(mt))\n" +
                    "p.name = 1");
                Check.That(rig.Host.Logged("[case] userdata Alice true true"), "handle: " + string.Join(" | ", rig.Host.Logs));
                Check.That(rig.Host.Logged("[case] mt nil"), "getmetatable(p) reaches something: " + string.Join(" | ", rig.Host.Logs));
                rig.Expect("case/server/main.lua:6: ");
                return "";
            });

            Add(list, "A5", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                var uncharged = new List<string>();
                int count = 0;
                Reachable(pack.Script, (name, v) =>
                {
                    if (v.Type != DataType.ClrFunction) return;
                    count++;
                    if (!pack.Charged.Contains(v.Callback)) uncharged.Add(name);
                });
                Check.That(count > 50 && uncharged.Count == 0, count + " functions, uncharged: " + string.Join(" ", uncharged));
                return count + " functions";
            });

            Add(list, "A6", () =>
            {
                const string refused = "this coroutine can't be resumed here";
                var rig = new Rig();
                var pack = rig.Load12("p",
                    "task.spawn(function() done=coroutine.running() " +
                    "mine=coroutine.create(function() return 7 end) wrapped=coroutine.wrap(function() return 8 end) end) " +
                    "modes.register{ id='m', on_start=function() kept=coroutine.create(function() end) " +
                    "keptw=coroutine.wrap(function() end) paused=coroutine.running() for i=1,1e6 do end end, " +
                    "on_stop=function() print('stop', pcall(coroutine.resume, paused)) end }");
                var r = rig.Eval(pack, "local ok = coroutine.resume(done) return ok");
                Check.That(r == null || !r.Boolean, "a finished handler's coroutine resumed");
                r = rig.Eval(pack, "local ok, v = coroutine.resume(mine) return ok and v + wrapped()");
                Check.That(r != null && r.Type == DataType.Number && r.Number == 15, "a live one didn't resume: " + rig.LastErrors());
                rig.S.RequestMode("p:m");
                rig.Frame();
                rig.S.RequestMode("none");
                rig.Frame();
                Check.That(rig.Host.Logs.Any(l => l.Contains("[p] stop false") && l.Contains(refused)),
                    "a paused handler: " + string.Join(" | ", rig.Host.Logs));
                foreach (var code in new[] { "coroutine.resume(kept)", "keptw()" })
                {
                    rig.Host.Logs.Clear();
                    rig.Host.Time += 11;
                    Check.That(rig.Eval(pack, code + " return 1") == null, "resumed after its mode ended: " + code);
                    rig.Expect(refused);
                }
                Check.Equal(PackState.Running, pack.Info.State, "state");
                return "";
            });
        }
    }
}
