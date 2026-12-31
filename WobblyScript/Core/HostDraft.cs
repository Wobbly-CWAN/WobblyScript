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

        public static string GrantKey(string pack, string grant) => pack + "/" + grant;

        /// <summary>What the window shows: its own change, else what is stored.</summary>
        public bool Allowed(string key, bool stored) => Grants.TryGetValue(key, out var on) ? on : stored;

        /// <summary>The stored value changed: an older change made in the window no longer overrides it.</summary>
        public void Forget(string key) => Grants.Remove(key);

        /// <summary>
        /// The window's box of a pack. A picked pack that can't load keeps its tick, so it can be taken away; a skipped
        /// second copy has none.
        /// </summary>
        public bool Ticked(PackInfo info) => info.State != PackState.Duplicate && Picks.Packs.Contains(info.Id);

        /// <summary>The picked mode when the window doesn't offer it, or null.</summary>
        public string LostMode(ICollection<string> offered) => Picks.Mode != "none" && !offered.Contains(Picks.Mode) ? Picks.Mode : null;

        // The pack that is ticked only because its mode was picked; null when the player ticked it.
        private string tickedByMode;

        public void Load(string packs, string mode)
        {
            Picks = HostPicks.Parse(packs, mode);
            tickedByMode = null;
        }

        /// <summary>
        /// "none", or &lt;pack&gt;:&lt;mode&gt;, which also ticks its pack. The mode row steps through every mode on the way to
        /// the wanted one, so the tick goes again with the mode, unless the player had ticked the pack.
        /// </summary>
        public void SetMode(string key)
        {
            int colon = key.IndexOf(':');
            var pack = colon > 0 ? key.Substring(0, colon) : null;
            if (tickedByMode != null && tickedByMode != pack)
            {
                Picks.Packs.Remove(tickedByMode);
                tickedByMode = null;
            }
            Picks.Mode = key;
            if (pack == null || Picks.Packs.Contains(pack)) return;
            Picks.Packs.Add(pack);
            tickedByMode = pack;
        }

        public void SetPack(string id, bool on)
        {
            if (id == tickedByMode) tickedByMode = null;
            if (on)
            {
                if (!Picks.Packs.Contains(id)) Picks.Packs.Add(id);
                return;
            }
            Picks.Packs.Remove(id);
            if (Picks.Mode.StartsWith(id + ":", StringComparison.Ordinal)) Picks.Mode = "none";
        }

        /// <summary>A copy of the picks and the permissions that later changes to the draft don't reach.</summary>
        public HostPicks Snapshot() => new HostPicks
        {
            Packs = new List<string>(Picks.Packs), Mode = Picks.Mode,
            Grants = new Dictionary<string, bool>(Grants, StringComparer.Ordinal),
        };
    }
}
