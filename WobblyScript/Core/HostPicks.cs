using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>The packs and the starting mode picked for a hosted game.</summary>
    internal sealed class HostPicks
    {
        public List<string> Packs = new List<string>();
        /// <summary>"none", or &lt;pack&gt;:&lt;mode&gt; of a picked pack.</summary>
        public string Mode = "none";
        /// <summary>The permissions changed in the window, by &lt;pack&gt;/&lt;grant&gt;; saved with the picks.</summary>
        public Dictionary<string, bool> Grants = new Dictionary<string, bool>(StringComparer.Ordinal);

        public static HostPicks Parse(string packs, string mode)
        {
            var picks = new HostPicks();
            foreach (var entry in (packs ?? "").Split(','))
            {
                var id = entry.Trim(' ');   // "a, b", as typed into the config command
                if (PackManifest.IdRule.IsMatch(id) && !picks.Packs.Contains(id)) picks.Packs.Add(id);
            }
            var parts = (mode ?? "").Split(':');
            if (parts.Length == 2 && PackManifest.IdRule.IsMatch(parts[0]) && PackManifest.IdRule.IsMatch(parts[1])
                && picks.Packs.Contains(parts[0]))
                picks.Mode = mode;
            return picks;
        }

        /// <summary>The pack list, comma-separated.</summary>
        public string Format() => string.Join(",", Packs);
    }
}
