using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>Why a pack doesn't load here, from what it says it uses. Nothing of the pack runs.</summary>
    internal static class UsesCheck
    {
        /// <summary>The mod behind a module, where the module's name doesn't say it.</summary>
        private static readonly Dictionary<string, string> Mods = new Dictionary<string, string>
        {
            { "hosttools", "Host Tools" }, { "utilities", "WobblyScript-Utilities" },
        };

        private static string ModOf(string module) => Mods.TryGetValue(module, out var mod) ? mod : null;

        /// <summary>
        /// A bundled pack that needs a module nothing here has isn't listed where the host picks packs: a player didn't
        /// install it, and couldn't use it. <c>ws list</c> still shows it with the reason.
        /// </summary>
        /// <returns>The line shown instead, such as "Vote Kick needs Host Tools.", or null for a pack that is listed.</returns>
        public static string HiddenNote(PackInfo info, ModuleRegistry reg)
        {
            if (info.Dir == null || !info.Dir.Bundled || info.Manifest == null
                || info.State == PackState.Refused || info.State == PackState.Duplicate) return null;
            var missing = info.Manifest.Uses.Keys.Where(n => !reg.Named(n).Any()).OrderBy(n => n, System.StringComparer.Ordinal).FirstOrDefault();
            // An old Host Tools is here: the pack is listed, since updating helps.
            if (missing == null || IsHostTools(missing) && reg.Refused.Count > 0) return null;
            var mod = IsHostTools(missing) ? Mods["hosttools"] : ModOf(missing) ?? missing;
            return info.Manifest.Name + " needs " + mod + ".";
        }

        private static bool IsHostTools(string module) =>
            module == "hosttools" || module.StartsWith("hosttools.", System.StringComparison.Ordinal);

        /// <returns>null, or the first reason.</returns>
        public static string Check(PackManifest m, Side side, SessionKind session, ModuleRegistry reg)
        {
            var old = m.Uses.Keys.Concat(m.Optional.Keys).FirstOrDefault(ModuleRegistry.OldHostTools.Contains);
            if (old != null)
                return old + " is part of hosttools since 1.2: write \"" + (m.Uses.ContainsKey(old) ? "uses" : "optional") +
                    "\": { \"hosttools\": 1 }";
            foreach (var pair in m.Uses.OrderBy(p => p.Key, System.StringComparer.Ordinal))
            {
                string name = pair.Key;
                int major = pair.Value;
                var named = reg.Named(name).ToList();
                if (named.Count == 0 && name == "hosttools" && reg.Refused.Count > 0)
                    return "needs Host Tools 0.4.0 or newer, an older one is installed";
                if (named.Count == 0 && ModOf(name) != null) return "needs " + ModOf(name) + ", which isn't installed";
                if (named.Count == 0) return "needs " + name + " " + major + ", which isn't installed";
                var same = named.FirstOrDefault(d => d.Major == major);
                if (same == null)
                    return "needs " + name + " " + major + ", but " + named[0].Owner + " has " + name + " " +
                        string.Join(", ", named.Select(d => d.Major).OrderBy(v => v));
                if (same.Side != Side.Both && same.Side != side)
                    return "needs " + name + " " + major + " on the " + side.ToString().ToLowerInvariant() + " side";
                if (same.Needs == SessionNeeds.CustomServers && session != SessionKind.CustomServers)
                    return "needs a CustomServers session (" + name + ")";
            }
            return null;
        }
    }
}
