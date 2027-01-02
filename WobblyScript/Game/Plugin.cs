using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// WobblyScript: Lua script packs for game modes and other packs, run by the host. Offline, packs are switched on per world; a game
    /// hosted from the Custom Multiplayer Game window runs the packs picked there.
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
        /// <summary>When the packs last started, in seconds since the game did.</summary>
        internal float PacksStartedAt { get; private set; }
        /// <summary>One switch per pack id, off by default.</summary>
        internal readonly Dictionary<string, WorldSetting<bool>> PackSettings = new Dictionary<string, WorldSetting<bool>>(StringComparer.Ordinal);
        internal WorldSetting<string> ModeSetting { get; private set; }
        /// <summary>When the packs start and stop.</summary>
        internal readonly SessionFlow Flow = new SessionFlow();
        /// <summary>What the host picked for the game being hosted; nothing until a custom game starts.</summary>
        internal HostPicks SessionPicks = new HostPicks();
        /// <summary>What the Custom Multiplayer Game window shows; lives until the game closes.</summary>
        internal readonly HostDraft Draft = new HostDraft();

        private ConfigEntry<bool> devMode;
        internal bool DevMode => devMode.Value;
        private DevWatch watch;
        private bool reloadRequested;
        /// <summary>The packs picked for this session, by id: what a reload starts again.</summary>
        private List<string> sessionPacks = new List<string>();

        private ConfigEntry<string> hostPacks;
        private ConfigEntry<string> hostMode;

        private readonly PlayerDiff diff = new PlayerDiff();
        private readonly HashSet<Type> updateErrors = new HashSet<Type>();
        private bool suppressModeEvent;
        private int loadedFrame;
        private int nextPoll;

        // No patches.
        protected override bool AutoPatch => false;

        private void Awake()
        {
            Instance = this;
            double ms = MoonSharpSetup.Init(s => Logger.LogWarning(s));
            CollectorSwitch.Init();
            MoonSharpInitMs = ms;
            Logger.LogInfo("MoonSharp initialised in " + ms.ToString("F0") + " ms");
            Logger.LogInfo(AllocMeter.Kind == MeterKind.Thread
                ? "memory meter: thread"
                : "memory meter: whole-game heap (" + AllocMeter.Reason + "); limits are coarser on this game version");
            Logger.LogInfo(StackInfo.TryLimits(out long low, out long high)
                ? "main thread stack: " + (high - low) / 1024 + " KB, " + StackInfo.Remaining() / 1024 + " KB left"
                : "main thread stack: unknown");

            ModGameMode.CarriesOn(this);
            Host = new GameHost(this);
            Scheduler = new Scheduler(Host, Clock.Real(), new Options
            {
                DevMode = () => DevMode,
                HeapMeterAllowed = true,
                GrantApproved = (pack, grant) => Approval(pack, grant).Value,
                Spawnables = () => SpawnTable.All,
            });
            Scheduler.Init();
            Scheduler.Diff = diff;
            Scheduler.BeforeModeSwitch = () => diff.Poll(Scheduler, Host);
            Flow.SessionEnded = () => Scheduler.SessionFaults.Clear();
            devMode = Config.Bind("Dev", "DevMode", false, "For script authors: also load packs from CWAN/scripts-dev/, " +
                "reload the packs when their files change, and allow ws reload and ws run");
            var sources = FolderSource.Installed(Paths.GameRootPath, () => DevMode);
            Registry = new PackRegistry(Host, sources);
            watch = new DevWatch(sources);

            World = WorldConfig.For(this);
            ModeSetting = World.Bind("Mode", "active", "none", "The game mode running in this world");
            ModeSetting.Changed += OnModeSettingChanged;
            Rescan();
            hostPacks = Config.Bind("Host", "Packs", BundledSource.DefaultHostPacks, "The script packs the last hosted game used, by id, comma-separated");
            hostMode = Config.Bind("Host", "Mode", "none", "The game mode the last hosted game started with: <pack>:<mode>, or none");
            LoadDraft();
            hostPacks.SettingChanged += OnHostSettingChanged;
            hostMode.SettingChanged += OnHostSettingChanged;
            Config.SettingChanged += OnAnySettingChanged;
            HostWindow.Add(this);
            ModHostSetup.BeforeHost += OnBeforeHost;
            WorldPage.Add(this);
            ConsoleCommands.Add(this);

            ModWorld.Loaded += OnLoaded;
            ModWorld.Unloading += OnUnloading;
            World.WorldChanged += OnWorldChanged;
            Net.SessionChanged += OnSessionChanged;
        }

        private void OnDestroy() => Host?.Destroy();

        private void LoadDraft() => Draft.Load(hostPacks.Value, hostMode.Value);

        private void OnHostSettingChanged(object sender, EventArgs e) => LoadDraft();

        /// <summary>Whether the host approved a pack's permission; asked once per PC, so kept in the config file.</summary>
        internal ConfigEntry<bool> Approval(string pack, string grant)
        {
            var key = HostDraft.GrantKey(pack, grant);
            if (!approvals.TryGetValue(key, out var entry))     // asked on every call of a module that needs it
                approvals[key] = entry = Config.Bind("Approved", CorePermissions.ConfigKey(key),
                    CorePermissions.StartsAllowed(pack, grant, old => Stored("Approved", old)),
                    "Whether the script pack '" + pack + "' may use " + grant);
            return entry;
        }

        private readonly Dictionary<string, ConfigEntry<bool>> approvals = new Dictionary<string, ConfigEntry<bool>>(StringComparer.Ordinal);

        /// <summary>The host's value of a pack's setting, kept in the config file like the approvals.</summary>
        internal ConfigEntry<string> Setting(string pack, SettingDecl setting)
        {
            var key = pack + "/" + setting.Id;
            if (!settings.TryGetValue(key, out var entry))
                // Always a string: BepInEx throws when a key is bound again with another type, which a reload can do.
                settings[key] = entry = Config.Bind("PackSettings", key, setting.Default, "The script pack '" + pack + "': " + setting.Name);
            return entry;
        }

        private readonly Dictionary<string, ConfigEntry<string>> settings = new Dictionary<string, ConfigEntry<string>>(StringComparer.Ordinal);

        /// <summary>The host's value of a pack's number setting.</summary>
        internal ConfigEntry<int> Number(string pack, SettingDecl setting)
        {
            var key = pack + "/" + setting.Id;
            if (!numbers.TryGetValue(key, out var entry))
            {
                // A section of its own, for the other type. A setting that was a choice in the pack's last version starts
                // with the number stored then.
                int start = setting.NumberOf(Stored("PackSettings", key));
                numbers[key] = entry = Config.Bind("PackNumbers", key, start, "The script pack '" + pack + "': " + setting.Name);
            }
            return entry;
        }

        private readonly Dictionary<string, ConfigEntry<int>> numbers = new Dictionary<string, ConfigEntry<int>>(StringComparer.Ordinal);

        // The text of an old entry, "" when there is none. Binding is the only way to read it, and an empty one is dropped again.
        private string Stored(string section, string key)
        {
            var entry = Config.Bind(section, key, "");
            if (entry.Value.Length == 0) Config.Remove(entry.Definition);
            return entry.Value;
        }

        // The world page and the config command write the store; the window then shows that.
        private void OnAnySettingChanged(object sender, SettingChangedEventArgs e)
        {
            if (e.ChangedSetting.Definition.Section == "Approved") Draft.Forget(CorePermissions.GrantKey(e.ChangedSetting.Definition.Key));
            if (e.ChangedSetting.Definition.Section == "PackNumbers") KeepOnStep((ConfigEntry<int>)e.ChangedSetting);
        }

        // The world page's slider and the config command know the range at most, not the step.
        private void KeepOnStep(ConfigEntry<int> entry)
        {
            var key = entry.Definition.Key.Split('/');
            var setting = Registry.Get(key[0])?.Manifest?.Settings.Find(s => s.Id == key[1] && s.Number);
            if (setting != null) entry.Value = setting.Near(entry.Value);
        }

        // A method, not a lambda: the toolkit's log then names the mod.
        private void OnBeforeHost(ModHostContext context) => SessionPicks = Draft.Snapshot();

        // Saved once the game is really hosted, so a cancelled window, slot picker or hosting saves nothing (D133).
        private void SavePicks(HostPicks picks)
        {
            // The permissions ticked in the window: the packs about to start read them from the store.
            foreach (var change in picks.Grants)
            {
                var key = change.Key.Split('/');
                if (Registry.Get(key[0]) != null) Approval(key[0], key[1]).Value = change.Value;
            }
            var installed = string.Join(",", picks.Packs.Where(id => Registry.Get(id) != null));
            var saved = HostPicks.Parse(installed, picks.Mode);
            hostPacks.Value = saved.Format();
            hostMode.Value = saved.Mode;
        }

        private void Update()
        {
            try
            {
                UpdateFlow();
                Host.FlushFeed();
                UpdateDev();
                PollPlayers();
                long began = Stopwatch.GetTimestamp();
                Scheduler.Tick();
                Host.Objects.Pump();
                Host.Pieces.Pump();
                Host.Cameras.Pump();
                Host.PumpVehicles();
                LastTickMs = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            }
            catch (Exception e)
            {
                if (updateErrors.Add(e.GetType())) Logger.LogError("update failed: " + e);
            }
            // Also after a failed update: a mode that is gone has to let go.
            finally { if (Scheduler != null) ModSafe.Run(this, "game mode control", Scheduler.ApplyControl); }
            // Outside every script and switch, so a listener may start or stop a mode.
            if (Scheduler != null) ScriptModes.Tell(Scheduler.News, e => Logger.LogError("a listener of ScriptModes failed: " + e));
        }

        private void PollPlayers()
        {
            if (!Flow.Started || Time.frameCount < nextPoll) return;
            nextPoll = Time.frameCount + PlayerPollFrames;
            diff.Poll(Scheduler, Host);
        }

        /// <summary>Looks for packs again and binds the switch of every new id.</summary>
        internal void Rescan(bool newWorld = false)
        {
            ModeStarts.Scan(Registry, Scheduler.News, newWorld);
            foreach (var info in Registry.Packs)
                if (!PackSettings.ContainsKey(info.Id))
                    PackSettings[info.Id] = World.Bind("Packs", info.Id, BundledSource.DefaultOn(info), "Run the script pack '" + info.Id + "'");
        }

        private void OnLoaded(WorldKind kind)
        {
            if (kind == WorldKind.None) return;
            Flow.WorldLoaded(kind == WorldKind.MainMenu);
            if (kind != WorldKind.MainMenu) loadedFrame = Time.frameCount;
            UpdateFlow();
        }

        private void OnWorldChanged() => UpdateFlow();

        private void OnSessionChanged() => UpdateFlow();

        // Per-world values, the world and the network come up in any order: whichever is last starts the packs.
        private void UpdateFlow()
        {
            var net = new NetState
            {
                InSession = Net.InSession,
                Authority = Net.IsAuthority,
                Offline = Net.IsOffline,
                CustomWindow = ModHostSetup.IsCustomSession,
            };
            switch (Flow.Update(net, World.IsLoaded))
            {
                case FlowAction.Start:
                    StartPacks();
                    break;
                case FlowAction.Stop:
                    ModSafe.Run(this, "stop packs", () => Scheduler.StopAll(Flow.StopReason, false));
                    Host.Objects.Orphan();
                    Host.Pieces.Orphan();
                    break;
            }
        }

        private void StartPacks()
        {
            PacksStartedAt = Time.realtimeSinceStartup;
            Logger.LogInfo("packs started after IsLoaded (frame gap " + (Time.frameCount - loadedFrame) + ")");
            Rescan(newWorld: true);
            // A world load starts at mode "none"; only a hosted session's first world has a starting mode.
            SetModeSetting("none");
            diff.Reset();
            Host.ForgetArrivals();
            nextPoll = 0;
            bool hosted = Flow.RunningAs == SessionKind.CustomGame;
            var picks = SessionPicks;
            if (hosted && Flow.FirstWorld) ModSafe.Run(this, "save the picks", () => SavePicks(picks));
            sessionPacks = hosted ? new List<string>(picks.Packs)
                : Registry.Packs.Where(p => p.State != PackState.Duplicate && PackSettings[p.Id].Value).Select(p => p.Id).ToList();
            StartPicked(hosted);
            Scheduler.StartingMode = hosted && Flow.FirstWorld ? picks.Mode : "none";
        }

        private void StartPicked(bool hosted)
        {
            watch.Watch(sessionPacks, Time.unscaledTimeAsDouble, DevMode);
            CompileHold.Open();     // one collection for all of these packs
            try
            {
                foreach (var info in Registry.Packs)
                {
                    if (info.State == PackState.Duplicate) continue;
                    info.Enabled = sessionPacks.Contains(info.Id);
                    if (!info.Enabled) continue;
                    // A refused pack starts nothing, but the scheduler then knows why its game mode can't start.
                    ModSafe.Run(this, "start pack " + info.Id, () => Scheduler.StartPack(info, Side.Server, Flow.RunningAs));
                    var line = info.FeedLine(hosted);
                    if (line != null) Host.Feed(line);
                }
            }
            finally { CompileHold.Leave(); }
            if (hosted)
                foreach (var id in sessionPacks)
                {
                    if (Registry.Get(id) != null) continue;
                    var text = id + " isn't installed; hosting without it";
                    Logger.LogWarning(text);
                    Host.Feed(text);
                }
        }

        /// <summary><c>ws reload</c>: at the next update, never inside the console's callback.</summary>
        /// <returns>False when no packs run in this world.</returns>
        internal bool RequestReload()
        {
            if (!Flow.Started) return false;
            reloadRequested = true;
            return true;
        }

        private void UpdateDev()
        {
            bool asked = reloadRequested;
            reloadRequested = false;
            if (!Flow.Started || !DevMode) return;
            if (asked) Reload("ws reload");
            else if (watch.Poll(Time.unscaledTimeAsDouble)) Reload("files changed");
        }

        // The same packs from what is on disk now, at mode "none". The window's ticked permissions aren't saved again: one
        // taken back since stays taken back.
        private void Reload(string why)
        {
            Logger.LogInfo("reloading the script packs: " + why);
            ModSafe.Run(this, "stop packs", () => Scheduler.UnloadAll("reload"));
            Host.Objects.Orphan();
            Host.Pieces.Orphan();
            Rescan(newWorld: true);
            SetModeSetting("none");
            diff.Reset();
            nextPoll = 0;
            StartPicked(Flow.RunningAs == SessionKind.CustomGame);
        }

        private void OnUnloading(WorldKind kind)
        {
            ModSafe.Run(this, "stop packs", () => Scheduler.StopAll("world unloading", true));
            Scheduler.Icons.Clear();
            Scheduler.Packs.Clear();
            Host.ClearVehicles();
            Host.Objects.Clear();
            Host.Pieces.Clear();
            Host.Columns.Clear();
            Host.Cameras.Clear();
            reloadRequested = false;
            Host.DropFeed();
            Flow.WorldUnloading();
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
            if (!suppressModeEvent && Flow.Started) Scheduler.RequestMode(value);
        }
    }
}
