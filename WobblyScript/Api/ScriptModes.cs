using System;
using System.Collections.Generic;
using BepInEx;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// How other mods list the installed game modes and start and stop one. Use it from the game's main thread, with
    /// <c>[BepInDependency("cwan.wobblyscript")]</c>. Nothing here throws.
    /// </summary>
    public static partial class ScriptModes
    {
        /// <summary>
        /// Every mode of every installed pack, also of packs that are off in this world, by name. Never null. It works with no
        /// pack running, and shows the packs as they were last read from disk. A copy each time.
        /// </summary>
        public static IReadOnlyList<ScriptModeInfo> All
        {
            get
            {
                var plugin = WobblyScriptPlugin.Instance;
                try
                {
                    if (plugin?.Registry != null) return ModeStarts.All(plugin.Registry, plugin.Scheduler).AsReadOnly();
                }
                catch (Exception e) { plugin.LogSource.LogError("listing the game modes failed: " + e); }
                return new List<ScriptModeInfo>().AsReadOnly();
            }
        }

        /// <summary>The mode that runs, or null. It counts as running from when it is switched on, which can be two frames before its <c>on_start</c>.</summary>
        public static ScriptModeInfo Running
        {
            get
            {
                var plugin = WobblyScriptPlugin.Instance;
                try
                {
                    return plugin?.Scheduler == null ? null : ModeStarts.Running(plugin.Scheduler);
                }
                catch (Exception e)
                {
                    plugin.LogSource.LogError("reading the running game mode failed: " + e);
                    return null;
                }
            }
        }

        /// <summary>
        /// Asks for a mode, as a script's <c>modes.start</c> does; the one that runs ends first. Only the host can. Ask your own
        /// permission check, such as <c>CanChangeHostRules</c>, before you call: WobblyScript can't tell who asked. What the
        /// host allowed the pack to do counts as always.
        /// </summary>
        /// <param name="mod">Your mod; the host's feed names it.</param>
        /// <param name="id">The full id, as <see cref="ScriptModeInfo.Id"/>.</param>
        /// <param name="map">What the pack gets as <c>options.map</c>, or null.</param>
        /// <param name="whyNot">Null, or why not, for the host to read.</param>
        /// <returns>
        /// True means accepted, no more: the mode is switched on in the next update, and its pack can still refuse, see
        /// <see cref="Ended"/>.
        /// </returns>
        public static bool Start(BaseUnityPlugin mod, string id, string map, out string whyNot)
        {
            if (mod == null)
            {
                whyNot = "no mod was given";
                return false;
            }
            try
            {
                var plugin = WobblyScriptPlugin.Instance;
                whyNot = plugin?.Scheduler == null || plugin.Registry == null ? "WobblyScript isn't loaded yet"
                    : ModeStarts.Start(plugin.Registry, plugin.Scheduler, plugin.Flow, mod.Info.Metadata.Name, id, map);
            }
            catch (Exception e)
            {
                ModSafe.Report(mod, "starting a game mode", e);
                whyNot = "starting failed: " + e.GetType().Name;
            }
            return whyNot == null;
        }

        /// <summary>Ends the mode that runs, and takes back a start that was accepted and hasn't happened yet.</summary>
        /// <param name="mod">Your mod; the log names it.</param>
        /// <param name="why">For the log and <see cref="ScriptModeEnd.Why"/>, or null. Scripts don't get it.</param>
        /// <returns>False when there is neither, or this PC isn't the host.</returns>
        public static bool Stop(BaseUnityPlugin mod, string why)
        {
            if (mod == null) return false;
            try
            {
                var scheduler = WobblyScriptPlugin.Instance?.Scheduler;
                return scheduler != null && ModeStarts.Stop(scheduler, mod.Info.Metadata.Name, why);
            }
            catch (Exception e)
            {
                ModSafe.Report(mod, "stopping a game mode", e);
                return false;
            }
        }
    }
}
