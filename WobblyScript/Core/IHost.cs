using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    internal enum LogLevel { Info, Warning, Error }

    /// <summary>Vanilla is the game's own Host button and online clients: no packs run there.</summary>
    internal enum SessionKind { Offline, CustomGame, CustomServers, Vanilla }

    internal struct PlayerInfo
    {
        /// <summary>The NetworkId. The game counts from 0, so 0 is a player: never use it for "nobody".</summary>
        public uint Id;
        public string Name;
        public bool IsLocal;
        /// <summary>The first local player on their PC (the toolkit's <c>ModPlayer.IsPrimary</c>).</summary>
        public bool IsPrimary;
        public bool HasPosition;
        public float X, Y, Z;
    }

    /// <summary>The state reads of a player, <c>p.is_dead</c> and its neighbours.</summary>
    internal enum PlayerState { Dead, KnockedOut, Seated, InWater }

    internal struct Vec3
    {
        public float X, Y, Z;
    }

    internal struct Rgb
    {
        public float R, G, B;
        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }
    }

    internal struct BodyColour
    {
        /// <summary>Changes when the player gets a new body.</summary>
        public int BodyId;
        public Rgb Now;
        public Rgb Default;
    }

    internal struct OutfitState
    {
        /// <summary>Changes when the player gets a new body.</summary>
        public int BodyId;
        public bool Wearing;
        /// <summary>A parachute is on: taking it off in the air would drop the player.</summary>
        public bool Parachute;
    }

    /// <summary>What the runtime needs from the game.</summary>
    internal interface IHost
    {
        void Log(LogLevel l, string msg);
        double RealTime { get; }
        double GameTime { get; }
        bool IsAuthority { get; }
        SessionKind Session { get; }
        IReadOnlyList<PlayerInfo> Players();
        PlayerInfo? PlayerById(uint id);
        /// <summary>Whether this player definitely has the capability.</summary>
        bool HasPermission(uint id, string capability);
        /// <summary>A banner to one player, or to everyone when the target is null.</summary>
        /// <returns>The ModSendResult name.</returns>
        string Banner(uint? target, string text);
        void Feed(string text);
        /// <returns>null when the game can't say or the player left.</returns>
        bool? State(uint id, PlayerState what);
        /// <summary>Feet position and yaw in degrees. <paramref name="done"/> runs once, maybe before this returns: with null on arrival, else the toolkit's status name.</summary>
        void Teleport(uint id, float x, float y, float z, float? yaw, Action<string> done);
        /// <returns>Up to <paramref name="count"/> free places near the player, none when there's no room.</returns>
        List<Vec3> Spots(uint id, int count);
        /// <returns>null without a body. Throws when the game version can't be read.</returns>
        BodyColour? Body(uint id);
        void SetBody(uint id, Rgb colour, bool smooth);
        /// <returns>null without a body. Throws when the game version can't be read.</returns>
        OutfitState? Outfit(uint id);
        /// <summary>Takes off every piece on the host's copy of the body; the game tells the others.</summary>
        void TakeOffOutfit(uint id);
        /// <summary>Loads the player's saved outfit onto the body, as the game does at a spawn. Nothing without a body.</summary>
        void GiveBackOutfit(uint id);
        /// <summary>The body's identity, changing with every new body; null without one or when it can't be read.</summary>
        int? BodyId(uint id);
        /// <summary>done as in Teleport. Null place: the game's own spot, and then yaw isn't used.</summary>
        void Respawn(uint id, Vec3? at, float? yaw, Action<string> done);
        /// <returns>False when the game couldn't shake the camera.</returns>
        bool Shake(uint id, float seconds, float strength);
        /// <returns>What this PC has stored for a pack's setting, unchecked; null when nothing.</returns>
        string Setting(string pack, string id);
        IHostScope BeginScope(string name);
        /// <summary>The active mode after a switch or a fault; "none" for none.</summary>
        void ModeChanged(string key);
    }

    internal interface IHostScope
    {
        void OnEnd(Action a);
        void End();
    }
}
