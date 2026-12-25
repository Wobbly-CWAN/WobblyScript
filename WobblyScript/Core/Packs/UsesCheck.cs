using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>Why a pack doesn't load here, from what it says it uses. Nothing of the pack runs.</summary>
    internal static class UsesCheck
    {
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
