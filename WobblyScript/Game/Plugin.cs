using System;
using System.Collections.Generic;
using System.Diagnostics;
using BepInEx;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// WobblyScript: Lua script packs for game modes and add-ons, run by the host. In this version packs run offline,
    /// switched on per world.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    [ModNetwork(NetworkSide.Host)]
    public sealed class WobblyScriptPlugin : ToolkitMod
    {
        private const int PlayerPollFrames = 15;

        internal static WobblyScriptPlugin Instance { get; private set; }

        internal BepInEx.Logging.ManualLogSource LogSource => Logger;
        internal GameHost Host { get; private set; }
        internal Scheduler Scheduler { get; private set; }
        internal PackRegistry Registry { get; private set; }
        internal WorldConfigFile World { get; private set; }
        /// <summary>How long MoonSharp's static constructor took.</summary>
        internal double MoonSharpInitMs { get; private set; }
        /// <summary>How long the last frame's <see cref="Core.Scheduler.Tick"/> took.</summary>
        internal double LastTickMs { get; private set; }
        /// <summary>One switch per pack id, off by default.</summary>
        internal readonly Dictionary<string, WorldSetting<bool>> PackSettings = new Dictionary<string, WorldSetting<bool>>(StringComparer.Ordinal);
        internal WorldSetting<string> ModeSetting { get; private set; }
        /// <summary>Packs were started in the loaded world.</summary>
        internal bool StartedThisWorld { get; private set; }

        private readonly PlayerDiff diff = new PlayerDiff();
        private readonly HashSet<Type> updateErrors = new HashSet<Type>();
        private bool loadedSeen;
        private bool suppressModeEvent;
        private int loadedFrame;
        private int nextPoll;

        // No patches.
        protected override bool AutoPatch => false;

        private void Awake()
        {
            Instance = this;
            double ms = MoonSharpSetup.Init(s => Logger.LogWarning(s));
            MoonSharpInitMs = ms;
            Logger.LogInfo("MoonSharp initialised in " + ms.ToString("F0") + " ms");
            Logger.LogInfo(AllocMeter.Kind == MeterKind.Thread
                ? "memory meter: thread"
                : "memory meter: whole-game heap (" + AllocMeter.Reason + "); limits are coarser on this game version");
            Logger.LogInfo(StackInfo.TryLimits(out long low, out long high)
                ? "main thread stack: " + (high - low) / 1024 + " KB, " + StackInfo.Remaining() / 1024 + " KB left"
                : "main thread stack: unknown");

            Host = new GameHost(this);
            Scheduler = new Scheduler(Host, Clock.Real(), new Options { HeapMeterAllowed = true });
            Scheduler.Init();
            Registry = new PackRegistry(Host, new CwanScriptsSource());

            World = WorldConfig.For(this);
            ModeSetting = World.Bind("Mode", "active", "none", "The game mode running in this world");
            ModeSetting.Changed += OnModeSettingChanged;
            Rescan();
            WorldPage.Add(this);
            ConsoleCommands.Add(this);

            ModWorld.Loaded += OnLoaded;
            ModWorld.Unloading += OnUnloading;
            World.WorldChanged += OnWorldChanged;
            Net.SessionChanged += OnSessionChanged;
        }

        private void Update()
        {
            try
            {
                PollPlayers();
                long began = Stopwatch.GetTimestamp();
                Scheduler.Tick();
                LastTickMs = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            }
            catch (Exception e)
            {
                if (updateErrors.Add(e.GetType())) Logger.LogError("update failed: " + e);
            }
        }

        private void PollPlayers()
        {
            if (!StartedThisWorld || Time.frameCount < nextPoll) return;
            nextPoll = Time.frameCount + PlayerPollFrames;
            diff.Poll(Scheduler, Host);
        }

        /// <summary>Looks for packs again and binds the switch of every new id.</summary>
        internal void Rescan(bool newWorld = false)
        {
            Registry.Scan(newWorld);
            foreach (var info in Registry.Packs)
                if (!PackSettings.ContainsKey(info.Id))
                    PackSettings[info.Id] = World.Bind("Packs", info.Id, false, "Run the script pack '" + info.Id + "'");
        }

        private void OnLoaded(WorldKind kind)
        {
            if (kind == WorldKind.None || kind == WorldKind.MainMenu) return;
            loadedSeen = true;
            loadedFrame = Time.frameCount;
            TryStartWorld();
        }

        private void OnWorldChanged() => TryStartWorld();

        // Per-world values can load before or after the world does: whichever comes last starts the packs.
        private void TryStartWorld()
        {
            if (!loadedSeen || StartedThisWorld || !World.IsLoaded || Host.Session != SessionKind.Offline) return;
            StartedThisWorld = true;
            Logger.LogInfo("packs started after IsLoaded (frame gap " + (Time.frameCount - loadedFrame) + ")");
            Rescan(newWorld: true);
            // A world load always starts at mode "none".
            SetModeSetting("none");
            diff.Reset();
            nextPoll = 0;
            foreach (var info in Registry.Packs)
            {
                if (info.State == PackState.Refused || info.State == PackState.Duplicate) continue;
                info.Enabled = PackSettings[info.Id].Value;
                if (info.Enabled) ModSafe.Run(this, "start pack " + info.Id, () => Scheduler.StartPack(info, Side.Server, Host.Session));
            }
        }

        private void OnUnloading(WorldKind kind)
        {
            ModSafe.Run(this, "stop packs", () => Scheduler.StopAll("world unloading", true));
            Scheduler.Packs.Clear();
            loadedSeen = StartedThisWorld = false;
        }

        private void OnSessionChanged()
        {
            // Also a world hosted mid-session: the game's Host button stays vanilla (D133). StartedThisWorld stays true,
            // so nothing restarts until the next world load.
            if (Net.IsAuthority && Host.Session == SessionKind.Offline) return;
            var why = !Net.IsAuthority ? "not the host any more" : "the session went online; packs run offline in this version";
            ModSafe.Run(this, "stop packs", () => Scheduler.StopAll(why, false));
        }

        internal void SetModeSetting(string key)
        {
            suppressModeEvent = true;
            try { ModeSetting.Value = key; }
            finally { suppressModeEvent = false; }
        }

        // A world load fires Changed with the file's old value: ignored until the packs started.
        private void OnModeSettingChanged(string value)
        {
            if (!suppressModeEvent && StartedThisWorld) Scheduler.RequestMode(value);
        }
    }
}
