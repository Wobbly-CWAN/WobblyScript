using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// The exact names a pack can reach by raw access from _G and the string metatable. Gate A1 checks it both ways, so a
    /// new builtin (a MoonSharp update) or a new core call fails until it's listed here and in docs/lua-builtins.md.
    /// </summary>
    /// <remarks>The website's build reads <see cref="Lua"/> and <see cref="Core"/> from this file: keep both names, as plain lists of strings.</remarks>
    internal static class Allowlist
    {
        /// <summary>Lua's own names.</summary>
        public static readonly string[] Lua =
        {
            "<string>", "<string>.__index", "_G", "_VERSION", "assert", "bit32", "bit32.arshift", "bit32.band",
            "bit32.bnot", "bit32.bor", "bit32.btest", "bit32.bxor", "bit32.extract", "bit32.lrotate",
            "bit32.lshift", "bit32.replace", "bit32.rrotate", "bit32.rshift", "coroutine", "coroutine.create",
            "coroutine.resume", "coroutine.running", "coroutine.status", "coroutine.wrap", "coroutine.yield",
            "error", "getmetatable", "ipairs", "math", "math.abs", "math.acos", "math.asin", "math.atan",
            "math.atan2", "math.ceil", "math.cos", "math.cosh", "math.deg", "math.exp", "math.floor", "math.fmod",
            "math.frexp", "math.huge", "math.ldexp", "math.log", "math.max", "math.min", "math.modf", "math.pi",
            "math.pow", "math.rad", "math.random", "math.randomseed", "math.sin", "math.sinh", "math.sqrt",
            "math.tan", "math.tanh", "next", "pack", "pairs", "pcall", "rawequal", "rawget", "rawlen", "rawset",
            "select", "setmetatable", "string", "string.byte", "string.char", "string.find",
            "string.format", "string.gmatch", "string.gsub", "string.len", "string.lower", "string.match",
            "string.rep", "string.reverse", "string.sub", "string.unicode", "string.upper", "table", "table.concat",
            "table.insert", "table.pack", "table.remove", "table.sort", "table.unpack", "tonumber", "tostring",
            "type", "unpack", "xpcall",
        };

        /// <summary>What a pack reaches of WobblyScript's, the old names that only say what replaces them included.</summary>
        public static readonly string[] Core =
        {
            "addons", "areas", "color", "commands", "events", "events.on", "log", "modes", "notify", "players",
            "position", "print", "require", "settings", "storage", "task", "time", "timer", "use", "wait", "warn", "world",
        };

        public static readonly string[] Names = Lua.Concat(Core).ToArray();
    }
}
