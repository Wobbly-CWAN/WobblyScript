using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// The messages behind <see cref="Icons"/>, all the game's own, so players without mods take them. The host's controller of
    /// the player is the sender; nothing here moves or changes a body. Each game call is in its own method, as in Bodies.
    /// </summary>
    internal static class PlayerIcons
    {
        private const string Spawned = "ClientPlayerCharacterSpawned", Named = "ClientUpdateName";

        private static object Controller(ModPlayer p) => p != null && p.IsValid ? p.GameController : null;

        public static bool Available(ModPlayer p)
        {
            var c = Controller(p) as Component;
            return c != null && ModRpc.NumberOf(c, Spawned) >= 0 && ModRpc.NumberOf(c, Named) >= 0;
        }

        public static List<(uint Id, uint? Pc, bool There)> Players(Arrivals arrivals) => Net.Players.Where(p => p.IsValid)
            .Select(p => (p.NetworkId, p.IsLocal ? (uint?)null : p.ConnectionId, arrivals.Has(p.NetworkId))).ToList();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static ulong Clock() => HawkNetworkManager.DefaultInstance.GetTimestep();

        /// <summary>The spawned message with no character: <paramref name="stamp"/> and the id nothing has.</summary>
        public static bool Block(ModPlayer p, uint pc, ulong stamp)
        {
            var c = Controller(p) as Component;
            int rpc = c != null ? ModRpc.NumberOf(c, Spawned) : -1;
            return rpc >= 0 && ModRpc.SendTo(c, (byte)rpc, pc, stamp, uint.MaxValue);
        }

        public static bool Link(ModPlayer p, uint pc, ulong stamp)
        {
            var c = Controller(p) as Component;
            int rpc = c != null ? ModRpc.NumberOf(c, Spawned) : -1;
            if (rpc < 0) return false;
            var body = CharacterId(c);
            return body.HasValue && ModRpc.SendTo(c, (byte)rpc, pc, stamp, body.Value);
        }

        public static bool SendName(ModPlayer p, uint pc, bool shown)
        {
            var c = Controller(p) as Component;
            int rpc = c != null ? ModRpc.NumberOf(c, Named) : -1;
            return rpc >= 0 && ModRpc.SendTo(c, (byte)rpc, pc, Clock(), shown ? RealName(c) : "");
        }

        /// <summary>The game repeats the spawned message to everyone who joins: that copy is taken out.</summary>
        public static void Forget(ModPlayer p)
        {
            var c = Controller(p) as Component;
            int rpc = c != null ? ModRpc.NumberOf(c, Spawned) : -1;
            if (rpc >= 0) ClearBuffered(c, (byte)rpc);
        }

        /// <summary>For later joiners. Who is in the session has a later time already and drops it.</summary>
        public static void PutBack(ModPlayer p)
        {
            var c = Controller(p) as Component;
            int rpc = c != null ? ModRpc.NumberOf(c, Spawned) : -1;
            if (rpc < 0) return;
            var body = CharacterId(c);
            if (body.HasValue) ModRpc.Send(c, (byte)rpc, ModRpcTarget.OthersBuffered, 1UL, body.Value);
        }

        /// <summary>The map icon, the picture over them and the name, for the other players on the host's PC.</summary>
        public static void OnHost(ModPlayer p, bool visible)
        {
            var c = Controller(p);
            if (c == null) return;
            foreach (var other in Net.LocalPlayers)
            {
                var viewer = Controller(other);
                if (viewer != null && other.NetworkId != p.NetworkId) MapIcon(c, viewer, visible);
            }
            BodySigns(c, visible);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static uint? CharacterId(object controller)
        {
            var body = ((PlayerController)controller).GetPlayerCharacter();
            return body ? body.networkObject.GetNetworkID() : (uint?)null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string RealName(object controller) => ((PlayerController)controller).GetPlayerName() ?? "";

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ClearBuffered(object controller, byte rpc) => ((PlayerController)controller).networkObject.ClearBuffered(rpc);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void MapIcon(object hidden, object viewer, bool visible)
        {
            var icon = ((PlayerController)hidden).GetComponent<MinimapIcon>();
            if (!icon) return;
            if (visible) icon.Show((PlayerController)viewer); else icon.Hide((PlayerController)viewer);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BodySigns(object controller, bool visible)
        {
            var body = ((PlayerController)controller).GetPlayerCharacter();
            if (!body) return;
            body.SetPlayerCamUIAllowed(visible);
            body.SetCharacterNameVisible(visible);
        }
    }
}
