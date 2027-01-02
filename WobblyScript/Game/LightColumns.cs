using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// The light columns behind Core's column keys: the toolkit's race markers. The toolkit keeps them, shows each player
    /// their look and ends them with the world. Core guards every call.
    /// </summary>
    internal sealed class WorldLightColumns
    {
        private readonly WobblyScriptPlugin plugin;
        private readonly Dictionary<long, ModRaceMarker> markers = new Dictionary<long, ModRaceMarker>();
        private long next;

        public WorldLightColumns(WobblyScriptPlugin plugin) { this.plugin = plugin; }

        public long Add(Vec3 at, ColumnLook look, Action<string> gone, out string why)
        {
            var marker = ModRaceMarkers.Add(plugin, ModRaceMarkerKind.Column, new Vector3(at.X, at.Y, at.Z), out var result, null,
                Look(look));
            why = null;
            if (marker == null)
            {
                why = result.ToString();
                return 0;
            }
            long key = ++next;
            markers[key] = marker;
            marker.Gone += m =>
            {
                if (markers.Remove(key)) gone(m.Why.ToString());
            };
            return key;
        }

        public bool SetLook(long key, uint? player, ColumnLook? look)
        {
            if (!markers.TryGetValue(key, out var marker)) return false;
            if (!player.HasValue) return look.HasValue && marker.SetLook(Look(look.Value));
            var p = Net.PlayerById(player.Value);
            return p != null && marker.SetLook(p, look.HasValue ? Look(look.Value) : (ModRaceMarkerLook?)null);
        }

        public void Remove(long key)
        {
            if (!markers.TryGetValue(key, out var marker)) return;
            markers.Remove(key);
            marker.Remove();
        }

        public int Free => Math.Max(0, ModRaceMarkers.Most - ModRaceMarkers.Count);

        /// <summary>The world is going: the toolkit ends them itself.</summary>
        public void Clear() => markers.Clear();

        private static ModRaceMarkerLook Look(ColumnLook look)
        {
            switch (look)
            {
                case ColumnLook.Hidden: return ModRaceMarkerLook.Hidden;
                case ColumnLook.Yellow: return ModRaceMarkerLook.Yellow;
                case ColumnLook.Red: return ModRaceMarkerLook.Red;
                case ColumnLook.Finish: return ModRaceMarkerLook.Finish;
                default: return ModRaceMarkerLook.Green;
            }
        }
    }
}
