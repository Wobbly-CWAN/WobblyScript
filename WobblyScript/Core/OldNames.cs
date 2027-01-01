namespace WobblyScript.Core
{
    /// <summary>What to say about a name that 1.2 took away or never had but that people try.</summary>
    internal static class OldNames
    {
        /// <summary>Gone: the name doesn't exist any more. Form: the name stays and is used differently.</summary>
        internal enum Kind { Gone, Form }

        internal struct Row
        {
            public readonly string Where, Old, Text;
            /// <summary>What to write now, for docs/old-names.tsv. null: 1.1.0 didn't have the name.</summary>
            public readonly string New;
            public readonly Kind Kind;

            public Row(string where, string old, string text, string now = null, Kind kind = Kind.Gone)
            {
                Where = where;
                Old = old;
                Text = text;
                New = now;
                Kind = kind;
            }
        }

        internal static readonly Row[] Rows =
        {
            new Row("log", "info", "log.info is print(...) since 1.2", "print(...)"),
            new Row("log", "warn", "log.warn is warn(...) since 1.2", "warn(...)"),
            new Row("log", "error", "log.error is gone since 1.2, use warn(...)", "warn(...)"),
            new Row("time", "real", "time.real is time.now() since 1.2", "time.now()"),
            new Row("time", "game", "time.game is time.now() since 1.2", "time.now()"),
            new Row("events", "on", "events.on is gone since 1.2, use players.died:connect(fn)", "players.died:connect(fn)"),
            new Row("events", "off", "events.off is gone since 1.2, use connection:disconnect()", "connection:disconnect()"),
            Event("player_joined", "players.joined"),
            Event("player_left", "players.left"),
            Event("player_died", "players.died"),
            Event("player_respawned", "players.respawned"),
            Event("player_seated", "players.seated"),
            Event("player_unseated", "players.unseated"),
            Event("area_entered", "area.entered"),
            Event("area_left", "area.left"),
            Event("object_gone", "object.gone"),
            new Row("events.on", "world_unloading", "world_unloading is gone since 1.2, saving and cleaning up happen by themselves",
                "nothing: saving and cleaning up happen by themselves"),
            new Row("timer", "after", "timer.after is called task.delay since 1.2", "task.delay(seconds, fn)"),
            new Row("timer", "every", "timer.every is called task.every since 1.2", "task.every(seconds, fn)"),
            new Row("timer", "cancel", "timer.cancel is gone since 1.2, use t:cancel() on what task.delay or task.every gave you",
                "task:cancel()"),
            new Row("addons", "register", "addons.register is gone since 1.2: put the code at the top of main.lua",
                "put the code at the top of main.lua"),
            new Row("", "wait", "wait is called task.wait since 1.2", "task.wait(seconds)"),
            new Row("notify", "banner", "notify.banner is players.banner(text) or player:banner(text) since 1.2",
                "players.banner(text) or player:banner(text)"),
            new Row("settings", "get", "settings.get is settings.<id> since 1.2", "settings.<id>"),
            new Row("world", "spawnables", "world.spawnables is world.kinds(filter) since 1.2", "world.kinds(filter)"),
            new Row("world", "hour", "world.hour() is world.hour since 1.2, no brackets", "world.hour", Kind.Form),
            new Row("world", "weather", "world.weather() is world.weather since 1.2, no brackets", "world.weather", Kind.Form),
            new Row("player", "is_local", "player.is_local is player.is_on_host_pc since 1.2", "player.is_on_host_pc"),
            new Row("player", "has_perm", "player:has_perm is player:has_permission(name) since 1.2",
                "player:has_permission(name)"),
            new Row("player", "outfit", "player:outfit is player:hide_outfit() or player:show_outfit() since 1.2",
                "player:hide_outfit() or player:show_outfit()"),
            Position("player"),
            Position("object"),
            Valid("player"),
            Valid("area"),
            Valid("object"),
            new Row("object", "fix", "object:fix is object:anchor() since 1.2", "object:anchor()"),
            new Row("object", "loosen", "object:loosen is object:release() since 1.2", "object:release()"),
            new Row("object", "move", "object has no move() since 1.2, use object:teleport(position)", "object:teleport(position)"),
            new Row("object", "yaw", "object has no yaw() since 1.2, use object.position.yaw", "object.position.yaw"),
            new Row("world.set_hour", "restore", "a mode puts it back by itself; {keep = true} leaves it", kind: Kind.Form),
            new Row("world.set_weather", "restore", "a mode puts it back by itself; {keep = true} leaves it", kind: Kind.Form),
            new Row("color", "grey", "color has no member 'grey', use color.gray"),
            new Row("color", "rgba", "color.rgba isn't there yet, use color.rgb(r, g, b)"),
        };

        private static Row Valid(string kind) =>
            new Row(kind, "valid", kind + " has no valid() since 1.2, use " + kind + ".is_valid", kind + ".is_valid");

        private static Row Position(string kind) =>
            new Row(kind, "position", "position is a field since 1.2, no brackets", kind + ".position", Kind.Form);

        // An event's name as events.on took it, and what it is now.
        private static Row Event(string old, string now) =>
            new Row("events.on", old, "events.on is gone since 1.2, use " + now + ":connect(fn)", now + ":connect(fn)");

        /// <returns>The text for this name there, or null.</returns>
        public static string Text(string where, string old)
        {
            foreach (var row in Rows)
                if (row.Where == where && row.Old == old) return row.Text;
            return null;
        }
    }
}
