using System;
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

            Wrappers.Install(s, pack);
            CoreApi.Install(s, pack);

            // math.randomseed is a CLR function, so this runs no Lua.
            long seed = Hash(pack.Info.Id) ^ pack.Clock.Ticks();
            s.Call(g.Get("math").Table.Get("randomseed"), DynValue.NewNumber((int)seed));
            return s;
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
