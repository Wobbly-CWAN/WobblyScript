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
