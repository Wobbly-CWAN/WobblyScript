using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>What the Custom Multiplayer Game window edits.</summary>
    internal sealed class HostDraft
    {
        public HostPicks Picks = new HostPicks();
        /// <summary>Only the permissions changed in the window, by &lt;pack&gt;/&lt;grant&gt;.</summary>
        public readonly Dictionary<string, bool> Grants = new Dictionary<string, bool>(StringComparer.Ordinal);

        public void Load(string packs, string mode) => Picks = HostPicks.Parse(packs, mode);

        /// <summary>"none", or &lt;pack&gt;:&lt;mode&gt;, which also ticks its pack.</summary>
        public void SetMode(string key)
        {
            Picks.Mode = key;
            int colon = key.IndexOf(':');
            if (colon > 0) SetPack(key.Substring(0, colon), true);
        }

        public void SetPack(string id, bool on)
        {
            if (on)
            {
                if (!Picks.Packs.Contains(id)) Picks.Packs.Add(id);
                return;
            }
            Picks.Packs.Remove(id);
            if (Picks.Mode.StartsWith(id + ":", StringComparison.Ordinal)) Picks.Mode = "none";
        }

        /// <summary>A copy of the picks that later changes to the draft don't reach.</summary>
        public HostPicks Snapshot() => new HostPicks { Packs = new List<string>(Picks.Packs), Mode = Picks.Mode };
    }
}
