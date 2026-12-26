using System;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>WobblyScript's "This world" page (pause &gt; Mods): the game mode and the packs' switches.</summary>
    internal static class WorldPage
    {
        public static void Add(WobblyScriptPlugin plugin) =>
            ModSettings.AddWorldPage(plugin, "WobblyScript", page => Build(plugin, page));

        private static void Build(WobblyScriptPlugin plugin, SettingsPage page)
        {
            plugin.Rescan();

            var modes = new Dictionary<string, string>(StringComparer.Ordinal) { ["none"] = "None (free roam)" };
            foreach (var pack in plugin.Scheduler.Packs.Where(p => p.Live && p.Info.State == PackState.Running))
                foreach (var mode in pack.Modes)
                    modes[pack.Info.Id + ":" + mode.Id] = mode.Name + " (" + pack.Name + ")";
            var keys = new List<string> { "none" };
            keys.AddRange(modes.Keys.Where(k => k != "none").OrderBy(k => modes[k], StringComparer.CurrentCultureIgnoreCase));

            page.Header("Game mode");
            page.Choice("Game mode", plugin.ModeSetting, keys, key => modes.TryGetValue(key, out var text) ? text : key);
            page.Note("One game mode runs at a time. Switching ends the current one and removes what it made. Add-ons keep running whatever the mode.");

            page.Header("Script packs");
            // A client also reads as Vanilla; the note about the Host button is the host's.
            if (plugin.Flow.Kind == SessionKind.CustomGame)
                page.Note("These switches are for offline play. This game's packs were picked in the Custom Multiplayer Game window.");
            else if (plugin.Flow.Kind == SessionKind.Vanilla && Net.IsAuthority)
                page.Note("Packs don't run in this game: it was started with the game's own Host button.");
            else
                page.Note("Packs switched on here load when this world starts offline. A change takes effect the next time the world loads.");
            var packs = plugin.Registry.Packs.OrderBy(p => p.Manifest?.Name ?? p.Id, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var info in packs)
            {
                if (info.State != PackState.Duplicate)
                    page.Toggle(((info.Manifest?.Name ?? info.Id) + " " + info.Manifest?.Version).TrimEnd(), plugin.PackSettings[info.Id]);
                page.Note(State(plugin, info));
                if (info.State == PackState.Duplicate || info.Manifest == null) continue;
                foreach (var (grant, label) in Grants.Asked(info.Manifest, plugin.Scheduler.Modules))
                {
                    page.Toggle("Allow " + info.Manifest.Name + ": " + label, plugin.Approval(info.Id, grant));
                    page.Note("Won't load without this permission");
                }
            }
            if (packs.Count == 0) page.Note("No script packs installed. Packs go in CWAN/scripts/.");
        }

        private static string State(WobblyScriptPlugin plugin, PackInfo info)
        {
            switch (info.State)
            {
                case PackState.Loading: return "Loading";
                case PackState.Running:
                    var pack = plugin.Scheduler.Get(info.Id);
                    var text = "Running";
                    if (pack != null && pack.AddOns.Count > 0) text += ", add-ons: " + string.Join(", ", pack.AddOns.Select(a => a.Name));
                    if (pack != null && pack.Modes.Count > 0) text += ", modes: " + string.Join(", ", pack.Modes.Select(m => m.Name));
                    return text;
                case PackState.Faulted: return "Faulted: " + info.Reason;
                case PackState.Refused:
                case PackState.NotLoaded: return "Not loaded: " + info.Reason;
                case PackState.Duplicate: return info.Reason;
                default: return "Off";
            }
        }
    }
}
