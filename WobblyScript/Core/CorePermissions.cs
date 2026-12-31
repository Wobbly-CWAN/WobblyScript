using System;

namespace WobblyScript.Core
{
    /// <summary>
    /// WobblyScript's own permissions (D153). A pack loads without them: the calls that need one then answer "not allowed".
    /// </summary>
    internal static class CorePermissions
    {
        public const string Spawn = "world.spawn", PlayersControl = "players.control", WorldWeather = "world.weather",
            PlayersRename = "players.rename", PlayersMoney = "players.money";

        /// <summary><c>players.rename</c> has no call yet; a manifest may already list it.</summary>
        public static readonly (string Name, string Label)[] All =
        {
            (Spawn, "spawn props and vehicles (some, like potions, affect players)"),
            (PlayersControl, "move, hold and respawn players, put them in vehicles, and change their view"),
            (WorldWeather, "change the time of day and the weather, and start new days"),
            (PlayersRename, "change players' name tags"),
            (PlayersMoney, "take and give players' real money"),
        };

        // 1.1's tick for players.control allowed much less than it does now, so the host is asked once more and the answer
        // is kept under an entry of its own.
        private const string ControlKey = "/" + PlayersControl, ControlEntry = ControlKey + ".2";

        /// <summary>The config entry that keeps the host's answer to &lt;pack&gt;/&lt;permission&gt;.</summary>
        public static string ConfigKey(string grantKey) => grantKey.EndsWith(ControlKey, StringComparison.Ordinal)
            ? grantKey.Substring(0, grantKey.Length - ControlKey.Length) + ControlEntry : grantKey;

        /// <summary>The &lt;pack&gt;/&lt;permission&gt; of a config entry.</summary>
        public static string GrantKey(string configKey) => configKey.EndsWith(ControlEntry, StringComparison.Ordinal)
            ? configKey.Substring(0, configKey.Length - ControlEntry.Length) + ControlKey : configKey;

        /// <summary>What an entry that isn't there yet starts with: the yes given in 1.1, which called world.spawn "spawn".</summary>
        /// <remarks><paramref name="old"/> gives the text of an entry, "" when there is none.</remarks>
        public static bool StartsAllowed(string pack, string permission, Func<string, string> old) =>
            permission == Spawn && old(pack + "/spawn") == "true";

        public static bool IsCore(string name) => Label(name) != null;

        public static string Label(string name)
        {
            foreach (var p in All)
                if (p.Name == name) return p.Label;
            return null;
        }

        /// <summary>Read on each call, so a tick taken back counts at once.</summary>
        /// <returns>null, or "not allowed", logged once per pack and permission.</returns>
        public static string Check(PackRuntime pack, string permission, string call)
        {
            bool listed = pack.Info.Manifest.Permissions.Contains(permission);
            if (listed && pack.Scheduler.Options.GrantApproved?.Invoke(pack.Info.Id, permission) == true) return null;
            pack.Scheduler.Once.Log(LogLevel.Warning, "permission " + pack.Info.Id, permission,
                "[" + pack.Info.Id + "] " + call + (listed
                    ? " needs \"" + permission + "\": the host hasn't allowed \"" + permission + "\""
                    : " needs \"" + permission + "\" in the manifest's \"permissions\""));
            return Reasons.NotAllowed;
        }
    }
}
