using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>The game behind the runtime, through the toolkit.</summary>
    internal sealed class GameHost : IHost
    {
        private readonly WobblyScriptPlugin plugin;

        public GameHost(WobblyScriptPlugin plugin) { this.plugin = plugin; }

        public void Log(LogLevel l, string msg)
        {
            var log = plugin.LogSource;
            if (l == LogLevel.Error) log.LogError(msg);
            else if (l == LogLevel.Warning) log.LogWarning(msg);
            else log.LogInfo(msg);
        }

        public double RealTime => Time.unscaledTimeAsDouble;
        public double GameTime => Time.timeAsDouble;
        public bool IsAuthority => Net.IsAuthority;
        public SessionKind Session => plugin.Flow.Kind ?? SessionKind.Vanilla;

        public IReadOnlyList<PlayerInfo> Players()
        {
            var list = new List<PlayerInfo>();
            foreach (var p in Net.Players)
                if (p.NetworkId != 0 && p.IsValid) list.Add(Info(p));
            return list;
        }

        public PlayerInfo? PlayerById(uint id)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid ? Info(p) : (PlayerInfo?)null;
        }

        public bool HasPermission(uint id, string capability)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid && ModPermissions.Can(p, capability).State == ModPermissionState.Yes;
        }

        private static PlayerInfo Info(ModPlayer p)
        {
            var info = new PlayerInfo { Id = p.NetworkId, Name = p.Name, IsLocal = p.IsLocal, IsPrimary = p.IsPrimary };
            var position = p.Position;
            if (position.HasValue)
            {
                info.HasPosition = true;
                info.X = position.Value.x;
                info.Y = position.Value.y;
                info.Z = position.Value.z;
            }
            return info;
        }

        public string Banner(uint? target, string text) =>
            (target.HasValue ? ModNotify.Banner(plugin, Net.PlayerById(target.Value), text) : ModNotify.BannerToAll(plugin, text)).ToString();

        public void Feed(string text)
        {
            if (waiting.Count < MaxWaitingFeed) waiting.Enqueue(text);
            FlushFeed();
        }

        // Packs can start before the host's player is there: the lines wait for it.
        private const int MaxWaitingFeed = 16;
        private readonly Queue<string> waiting = new Queue<string>();

        public void FlushFeed()
        {
            if (waiting.Count == 0) return;
            var local = Net.LocalPlayers;
            if (local.Count == 0) return;
            while (waiting.Count > 0) ModNotify.Show(plugin, local[0], ModNotifyPlace.Feed, waiting.Dequeue());
        }

        public void DropFeed() => waiting.Clear();

        public IHostScope BeginScope(string name) => new HostScope(ModScope.Begin(plugin, "pack " + name));

        public void ModeChanged(string key)
        {
            if (plugin.World.CanEdit && plugin.ModeSetting.Value != key) plugin.SetModeSetting(key);
        }

        private sealed class HostScope : IHostScope
        {
            private readonly ModScope scope;
            public HostScope(ModScope scope) { this.scope = scope; }
            public void OnEnd(Action a) => scope.OnEnd(a);
            public void End() => scope.End();
        }
    }
}
