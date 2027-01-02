using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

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
        private readonly Action<LogLevel, string> log;
        private long next;
        // The toolkit has no public call for the sound. Its internal field with the marker's object, looked up once.
        private bool looked;
        private FieldInfo objectField;

        public WorldLightColumns(WobblyScriptPlugin plugin, Action<LogLevel, string> log)
        {
            this.plugin = plugin;
            this.log = log;
        }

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

        /// <summary>The game's checkpoint sound for that player alone. False: it wasn't sent.</summary>
        public bool Ding(long key, uint player)
        {
            if (!markers.TryGetValue(key, out var marker)) return false;
            var p = Net.PlayerById(player);
            if (p == null || !marker.IsReady) return false;
            if (!looked)
            {
                looked = true;
                objectField = FindObjectField();
                if (objectField == null)
                    log(LogLevel.Warning, "light_column:ding is off: this ModdingToolkit keeps the column's object another way");
            }
            return objectField != null && Send(objectField.GetValue(marker), p, marker.LookFor(p));
        }

        // Its own method: a game without the type fails here, inside Core's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static FieldInfo FindObjectField()
        {
            var field = typeof(ModRaceMarker).GetField("Object", BindingFlags.Instance | BindingFlags.NonPublic);
            return field != null && typeof(HawkNetworkBehaviour).IsAssignableFrom(field.FieldType) ? field : null;
        }

        // The message a race sends its own racers, with "first time" false: their PC then plays the sound. It shows the
        // column as well, so the numbers are those of the look they have. The host's own goes the same way.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Send(object made, ModPlayer player, ModRaceMarkerLook look)
        {
            var nb = made as HawkNetworkBehaviour;
            var mission = nb != null ? nb.GetComponent<RaceJobMission>() : null;
            if (mission == null) return false;
            var nodes = new short[] { -1, -1, -1, -1 };     // green, yellow, red, finish; four shorts of two bytes each
            if (look != ModRaceMarkerLook.Hidden) nodes[(int)look - (int)ModRaceMarkerLook.Green] = 0;
            int number = ModRpc.NumberOf(mission, "ClientDisplayNode");
            return number >= 0 && ModRpc.SendTo(mission, (byte)number, player.ConnectionId,
                nodes[0], nodes[1], nodes[2], nodes[3], player.NetworkId, false);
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
