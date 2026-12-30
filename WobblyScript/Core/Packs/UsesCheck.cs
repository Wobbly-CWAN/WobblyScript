using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>Why a pack doesn't load here, from what it says it uses. Nothing of the pack runs.</summary>
    internal static class UsesCheck
    {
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
            if (missing == null) return null;
            var mod = missing.StartsWith("hosttools.", System.StringComparison.Ordinal) ? "Host Tools" : missing;
            return info.Manifest.Name + " needs " + mod + ".";
        }

        /// <returns>null, or the first reason.</returns>
        public static string Check(PackManifest m, Side side, SessionKind session, ModuleRegistry reg)
        {
            foreach (var pair in m.Uses.OrderBy(p => p.Key, System.StringComparer.Ordinal))
            {
                string name = pair.Key;
                int major = pair.Value;
                var named = reg.Named(name).ToList();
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
