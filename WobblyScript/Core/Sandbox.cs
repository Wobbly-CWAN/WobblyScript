using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>Builds one pack's Script: the allowed core modules, minus what a pack must not have, with caps.</summary>
    internal static class Sandbox
    {
        private static readonly string[] Removed =
        {
            "collectgarbage", "print", "_MOONSHARP", "package", "load", "loadsafe", "loadfile", "dofile", "require",
            "getfenv", "setfenv",
        };

        public static Script NewScript(PackRuntime pack)
        {
            var s = new Script(MoonSharpSetup.AllowedModules);
            s.Options.UseLuaErrorLocations = true;   // "file:line"
            var g = s.Globals;
            foreach (var name in Removed) g.Remove(name);
            g.Get("string").Table.Remove("dump");
            // MoonSharp's own, not Lua's: on long strings endsWith and contains take minutes in one call.
            foreach (var name in new[] { "startsWith", "endsWith", "contains" }) g.Get("string").Table.Remove(name);

            Wrappers.Install(s, pack);
            CoreApi.Install(s, pack);
            pack.NilParts = MissingParts.Install(s, pack);

            // math.randomseed is a CLR function, so this runs no Lua.
            long seed = Hash(pack.Info.Id) ^ pack.Clock.Ticks();
            s.Call(g.Get("math").Table.Get("randomseed"), DynValue.NewNumber((int)seed));

            // Last: every CLR function a pack can reach now charges the guard.
            ChargeAll(g, pack, new HashSet<Table>());
            return s;
        }

        /// <summary>
        /// Globals for a module's Lua files: what a fresh pack has, without require, with tables of their own so that neither
        /// side sees what the other sets. Take it before the pack's first line.
        /// </summary>
        public static Table ModuleGlobals(Script s)
        {
            var own = new Table(s);
            foreach (var pair in s.Globals.Pairs.ToList())
            {
                if (pair.Key.String == "require") continue;
                var value = pair.Value;
                if (pair.Key.String == "_G") value = DynValue.NewTable(own);
                else if (value.Type == DataType.Table)
                {
                    var copy = new Table(s);
                    foreach (var member in value.Table.Pairs.ToList()) copy.Set(member.Key, member.Value);
                    value = DynValue.NewTable(copy);
                }
                own.Set(pair.Key, value);
            }
            return own;
        }

        private static void ChargeAll(Table t, PackRuntime pack, HashSet<Table> seen)
        {
            if (!seen.Add(t)) return;
            foreach (var pair in t.Pairs.ToList())
            {
                var v = pair.Value;
                if (v.Type == DataType.ClrFunction)
                {
                    var cb = v.Callback;
                    var charged = DynValue.NewCallback((ctx, a) => pack.Enter(cb, ctx, a), cb.Name);
                    pack.Charged.Add(charged.Callback);
                    t.Set(pair.Key, charged);
                }
                else if (v.Type == DataType.Table) ChargeAll(v.Table, pack, seen);
            }
        }

        private static long Hash(string text)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (char c in text) h = (h ^ c) * 1099511628211UL;
                return (long)h;
            }
        }
    }
}
