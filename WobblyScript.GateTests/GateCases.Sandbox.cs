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
        internal static SortedSet<string> Reachable(Script s)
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
            "collectgarbage", "print", "setfenv", "getfenv", "rawget(_G,\"load\")", "rawget(_G,\"require\")",
        };

        private static void Sandbox(List<GateCase> list)
        {
            Add(list, "A1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
                var found = Reachable(pack.Script);
                var extra = found.Except(Allowlist.Names).ToList();
                var missing = Allowlist.Names.Except(found).ToList();
                Check.That(extra.Count == 0 && missing.Count == 0,
                    "extra: " + string.Join(" ", extra) + " missing: " + string.Join(" ", missing));
                return found.Count + " names";
            });

            Add(list, "A2", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "");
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

            Add(list, "A3", () =>
            {
                new Rig().Load("case", "");
                Check.Equal(MoonSharpSetup.ExpectedSnapshot, MoonSharpSetup.Snapshot(), "snapshot");
                return "";
            });

            Add(list, "A4", () =>
            {
                var rig = new Rig();
                rig.Case(
                    "local p = players.all()[1]\n" +
                    "log.info(type(p), p.name, tostring(p.foo), tostring(p == players.find(p.id)))\n" +
                    "local mt = getmetatable(p)\n" +
                    "log.info('mt', type(mt))\n" +
                    "p.name = 1");
                Check.That(rig.Host.Logged("[case] userdata Alice nil true"), "handle: " + string.Join(" | ", rig.Host.Logs));
                Check.That(rig.Host.Logged("[case] mt nil"), "getmetatable(p) reaches something: " + string.Join(" | ", rig.Host.Logs));
                rig.Expect("add-on case failed to start");
                return "";
            });
        }
    }
}
