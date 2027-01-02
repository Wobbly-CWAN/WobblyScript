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

            // A client also reads as Vanilla; the note about the Host button is the host's.
            if (plugin.Flow.Kind == SessionKind.Vanilla)
            {
                page.Header("Script packs");
                page.Note(Net.IsAuthority ? "Packs don't run in this game: it was started with the game's own Host button."
                    : "You joined someone else's game: script packs run on the host's PC.");
                return;
            }

            var modes = new Dictionary<string, string>(StringComparer.Ordinal) { ["none"] = "None (free roam)" };
            foreach (var pack in plugin.Scheduler.Packs.Where(p => p.Live && p.Info.State == PackState.Running))
                foreach (var mode in pack.Modes)
                    modes[pack.Info.Id + ":" + mode.Id] = mode.Name + plugin.Scheduler.ModeNote(pack.Info.Id + ":" + mode.Id) + " (" + pack.Name + ")";
            var keys = new List<string> { "none" };
            keys.AddRange(modes.Keys.Where(k => k != "none").OrderBy(k => modes[k], StringComparer.CurrentCultureIgnoreCase));

            page.Choice("Game mode", plugin.ModeSetting, keys, key => modes.TryGetValue(key, out var text) ? text : key);
            page.Note("One game mode runs at a time. Switching ends the current one and removes what it made. Scripts that run in any game mode keep running. Players' cheats are off while one runs.");

            page.Header("Script packs");
            var reg = plugin.Scheduler.Modules;
            var hidden = plugin.Registry.Packs.Select(p => UsesCheck.HiddenNote(p, reg)).Where(n => n != null).ToList();
            var packs = plugin.Registry.Packs.Where(p => UsesCheck.HiddenNote(p, reg) == null && !p.Replaced)
                .OrderBy(p => p.Manifest?.Name ?? p.Id, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (plugin.Flow.Kind == SessionKind.CustomGame)
            {
                // The offline switches would contradict what runs: only this game's packs.
                page.Note("This game's packs were picked in the Custom Multiplayer Game window. The switches for offline play are on this page in an offline world.");
                foreach (var info in packs.Where(p => plugin.SessionPicks.Packs.Contains(p.Id)))
                {
                    page.Note(Name(info) + ": " + State(plugin, info));
                    LeftOn(page, info);
                    Options(plugin, page, info);
                    Permissions(plugin, page, info);
                }
                if (plugin.SessionPicks.Packs.Count == 0) page.Note("No packs were picked.");
                foreach (var note in hidden) page.Note(note);
                return;
            }
            page.Note("Packs switched on here load when this world starts offline. A change takes effect the next time the world loads.");
            foreach (var info in packs)
            {
                if (info.State != PackState.Duplicate) page.Toggle(Name(info), plugin.PackSettings[info.Id]);
                var state = State(plugin, info);
                if (state != "Off") page.Note(state);       // the switch already says Off
                LeftOn(page, info);
                Options(plugin, page, info);
                Permissions(plugin, page, info);
            }
            if (packs.Count == 0) page.Note("No script packs installed. Packs go in CWAN/scripts/.");
            foreach (var note in hidden) page.Note(note);
        }

        private static string Name(PackInfo info) => ((info.Manifest?.Name ?? info.Id) + " " + info.Manifest?.Version).TrimEnd();

        private static void LeftOn(SettingsPage page, PackInfo info)
        {
            if (info.State == PackState.Duplicate || info.Manifest == null) return;
            foreach (var note in info.Manifest.Modes.Select(m => m.LeavesOn()).Where(n => n != null)) page.Note(note);
        }

        private static void Options(WobblyScriptPlugin plugin, SettingsPage page, PackInfo info)
        {
            if (info.State == PackState.Duplicate || info.Manifest == null) return;
            foreach (var setting in info.Manifest.Settings)
                if (setting.Number) page.Slider(setting.Name, plugin.Number(info.Id, setting), setting.Min, setting.Max);
                else page.Choice(setting.Name, plugin.Setting(info.Id, setting), setting.Values, setting.Label);
        }

        private static void Permissions(WobblyScriptPlugin plugin, SettingsPage page, PackInfo info)
        {
            if (info.State == PackState.Duplicate || info.Manifest == null) return;
            foreach (var (grant, label) in Grants.Asked(info.Manifest, plugin.Scheduler.Modules))
            {
                page.Toggle("Allow " + info.Manifest.Name + ": " + label, plugin.Approval(info.Id, grant));
                page.Note(Grants.CallsOnly(grant, plugin.Scheduler.Modules)
                    ? "Switched off, those calls do nothing. It takes effect at once."
                    : Grants.OptionalOnly(info.Manifest, grant, plugin.Scheduler.Modules)
                        ? "The pack works without this, with less. Switched off, those calls stop at once."
                        : "Needed to load. Switched off, its calls stop at once. Switched on, a pack that isn't running loads with the next game.");
            }
        }

        private static string State(WobblyScriptPlugin plugin, PackInfo info)
        {
            switch (info.State)
            {
                case PackState.Loading: return "Loading";
                case PackState.Running:
                    var pack = plugin.Scheduler.Get(info.Id);
                    var text = "Running";
                    if (pack != null && pack.Modes.Count > 0) text += ", modes: " + string.Join(", ", pack.Modes.Select(m => m.Name + plugin.Scheduler.ModeNote(info.Id + ":" + m.Id)));
                    return text;
                case PackState.Faulted:
                    const string earlier = "stopped earlier in this session: ";
                    return info.Reason != null && info.Reason.StartsWith(earlier, StringComparison.Ordinal)
                        ? "Stopped by an error earlier in this session: " + info.Reason.Substring(earlier.Length)
                        : "Stopped by an error: " + info.Reason;
                case PackState.Refused:
                case PackState.NotLoaded: return "Not loaded: " + info.Reason;
                case PackState.Duplicate: return info.Reason;
                default: return "Off";
            }
        }
    }
}
