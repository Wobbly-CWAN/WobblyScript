namespace WobblyScript.Core
{
    /// <summary>
    /// The exact names a pack can reach by raw access from _G and the string metatable. Gate A1 checks it both ways, so a
    /// new builtin (a MoonSharp update) or a new core call fails until it's listed here and in docs/lua-builtins.md.
    /// </summary>
    internal static class Allowlist
    {
        public static readonly string[] Names =
        {
            "<string>", "<string>.__index", "_G", "_VERSION", "addons", "addons.register", "areas", "areas.box", "areas.circle", "assert", "bit32",
            "bit32.arshift", "bit32.band", "bit32.bnot", "bit32.bor", "bit32.btest", "bit32.bxor", "bit32.extract",
            "bit32.lrotate", "bit32.lshift", "bit32.replace", "bit32.rrotate", "bit32.rshift", "commands",
            "commands.register", "coroutine",
            "coroutine.create", "coroutine.resume", "coroutine.running", "coroutine.status", "coroutine.wrap",
            "coroutine.yield", "error", "events", "events.off", "events.on", "getmetatable", "ipairs", "log",
            "log.error", "log.info", "log.warn", "math", "math.abs", "math.acos", "math.asin", "math.atan",
            "math.atan2", "math.ceil", "math.cos", "math.cosh", "math.deg", "math.exp", "math.floor", "math.fmod",
            "math.frexp", "math.huge", "math.ldexp", "math.log", "math.max", "math.min", "math.modf", "math.pi",
            "math.pow", "math.rad", "math.random", "math.randomseed", "math.sin", "math.sinh", "math.sqrt",
            "math.tan", "math.tanh", "modes", "modes.register", "next", "notify", "notify.banner", "pack", "pairs",
            "pcall", "players", "players.all", "players.find", "rawequal", "rawget", "rawlen", "rawset", "require", "select",
            "settings", "settings.get",
            "setmetatable", "string", "string.byte", "string.char",
            "string.find", "string.format", "string.gmatch", "string.gsub", "string.len", "string.lower",
            "string.match", "string.rep", "string.reverse", "string.sub", "string.unicode",
            "string.upper", "table", "table.concat", "table.insert", "table.pack", "table.remove", "table.sort",
            "table.unpack", "task", "task.spawn", "time", "time.game", "time.real", "timer", "timer.after", "timer.cancel", "timer.every",
            "tonumber", "tostring", "type", "unpack", "use", "wait", "world", "world.hour", "world.objects", "world.set_hour", "world.set_weather", "world.spawn", "world.spawnables", "world.weather", "world.weathers", "xpcall",
        };
    }
}
