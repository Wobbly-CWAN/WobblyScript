using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// The permissions the host has to approve. A module can name one for all of it; a pack that uses such a module asks for
    /// it in its manifest ("grants") and doesn't load until the host said yes on this PC. A module's permissions for single
    /// calls, and WobblyScript's own (<see cref="CorePermissions"/>), never stop a load.
    /// </summary>
    internal static class Grants
    {
        /// <summary><c>approved</c> says whether the host approved a pack's permission, by pack id and permission.</summary>
        /// <returns>null, or why the pack doesn't load: the first of its modules, by name, whose permission is missing.</returns>
        public static string Check(PackManifest m, Side side, SessionKind session, ModuleRegistry reg, Func<string, string, bool> approved)
        {
            foreach (var pair in m.Uses.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var def = reg.Find(pair.Key, pair.Value, side, session);
                if (def?.Grant == null) continue;
                if (!m.Permissions.Contains(def.Grant)) return "uses " + def.Name + " but doesn't ask for " + def.Grant;
                if (approved == null || !approved(m.Id, def.Grant)) return "needs your OK: " + def.Label;
            }
            return null;
        }

        /// <summary>One of WobblyScript's own permissions.</summary>
        public static bool IsCore(string grant) => CorePermissions.IsCore(grant);

        /// <summary>The permissions a pack asks for that neither WobblyScript nor an installed module names; they are ignored.</summary>
        public static List<string> Unnamed(PackManifest m, ModuleRegistry reg) =>
            m.Permissions.Where(g => !IsCore(g) && !reg.All.Any(d => d.LabelOf(g) != null)).ToList();

        /// <summary>Whether only calls need this permission: no module needs it as a whole, so it never stops a load.</summary>
        public static bool CallsOnly(string grant, ModuleRegistry reg) => IsCore(grant) || !reg.All.Any(d => d.Grant == grant);

        /// <summary>Whether, of the modules the pack names, only optional ones need this permission: it loads without it.</summary>
        public static bool OptionalOnly(PackManifest m, string grant, ModuleRegistry reg)
        {
            var named = reg.All.Where(d => d.Grant == grant && m.Names(d.Name, d.Major)).ToList();
            return named.Count > 0 && named.All(d => m.Optional.ContainsKey(d.Name));
        }

        /// <summary>
        /// What the host is asked for a pack: each permission it lists that an installed module names, with the label of the
        /// modules the pack uses, or else of every module that names it. WobblyScript's own come after the modules'.
        /// </summary>
        public static List<(string Grant, string Label)> Asked(PackManifest m, ModuleRegistry reg)
        {
            var asked = new List<(string, string)>();
            foreach (var grant in m.Permissions)
            {
                var named = reg.All.Where(d => d.LabelOf(grant) != null).OrderBy(d => d.Name, StringComparer.Ordinal).ThenBy(d => d.Major).ToList();
                if (named.Count == 0) continue;
                var used = named.Where(d => m.Names(d.Name, d.Major)).ToList();
                asked.Add((grant, string.Join(", ", (used.Count > 0 ? used : named).Select(d => d.LabelOf(grant)).Distinct())));
            }
            asked.AddRange(m.Permissions.Where(IsCore).Select(g => (g, CorePermissions.Label(g))));
            return asked;
        }
    }
}
