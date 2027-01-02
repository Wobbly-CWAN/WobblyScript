using System;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>WobblyScript's section of the toolkit's "Custom Multiplayer Game" window: the starting mode and the packs.</summary>
    internal static class HostWindow
    {
        private static readonly ModIcon ModeIcon = ModIcon.FromResource(typeof(HostWindow).Assembly, "mode.png");
        private static readonly ModIcon PackIcon = ModIcon.Game("main_menu_Arcade Screen");
        private static readonly ModIcon AllowIcon = ModIcon.FromResource(typeof(HostWindow).Assembly, "allow.png");
        private static readonly ModIcon OptionIcon = ModIcon.FromResource(typeof(HostWindow).Assembly, "option.png");

        public static void Add(WobblyScriptPlugin plugin)
        {
            // No validate: a pack problem warns, it never blocks Start (D130).
            ModHostSetup.AddSection(plugin, "Script packs", page => Build(plugin, page));
            if (!ModHostSetup.Available)
                plugin.LogSource.LogWarning("The toolkit's Custom Multiplayer Game window is off on this game version; script packs run offline only.");
        }

        private static void Build(WobblyScriptPlugin plugin, MenuPage page)
        {
            // At the menu a pack that faulted last time would otherwise keep its old manifest.
            var world = ModWorld.Kind;
            plugin.Rescan(newWorld: world == WorldKind.None || world == WorldKind.MainMenu);
            var draft = plugin.Draft;
            // Packs with game modes first: picking a mode ticks its pack, which should be in sight.
            var reg = plugin.Scheduler.Modules;
            var hidden = plugin.Registry.Packs.Select(p => UsesCheck.HiddenNote(p, reg)).Where(n => n != null).ToList();
            var packs = plugin.Registry.Packs
                .Where(p => UsesCheck.HiddenNote(p, reg) == null && !p.Replaced)
                .OrderByDescending(p => p.Manifest?.Modes.Count > 0)
                .ThenBy(p => p.Manifest?.Name ?? p.Id, StringComparer.CurrentCultureIgnoreCase)
                .Select(info => (Info: info, Blocked: Blocked(plugin, info)))
                .ToList();

            var modes = new Dictionary<string, string>(StringComparer.Ordinal);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pack in packs.Where(p => p.Blocked == null))
                foreach (var mode in pack.Info.Manifest.Modes)
                {
                    var key = pack.Info.Id + ":" + mode.Id;
                    modes[key] = mode.Name + " (" + pack.Info.Manifest.Name + ")";
                    names[key] = mode.Name;
                }
            var keys = new List<string> { "none" };
            keys.AddRange(modes.Keys.OrderBy(k => modes[k], StringComparer.CurrentCultureIgnoreCase));
            // A saved mode that can't run stays on offer: it is still what the game starts with, so the row mustn't say "None".
            var lost = draft.LostMode(keys);
            string lostLabel = null, lostHelp = null;
            if (lost != null)
            {
                keys.Add(lost);
                var parts = lost.Split(':');
                var pack = plugin.Registry.Get(parts[0]);
                lostLabel = parts[1] + " (can't run)";
                lostHelp = parts[0] + " can't run: " +
                    (pack == null ? "it isn't installed" : Blocked(plugin, pack) ?? "the pack has no such mode");
            }
            // The arrow value is narrow: the mode's name alone, and the full text on the help line.
            var labels = keys.Select(k => k == lost ? lostLabel : !names.TryGetValue(k, out var name) ? "None"
                : names.Values.Count(n => n == name) > 1 ? modes[k] : name).ToList();
            string Full(string k) => k == lost ? lostHelp : modes.TryGetValue(k, out var text) ? "Starts with " + text + "."
                : "No game mode: free roam, with the ticked packs.";
            MenuRow row = null;
            row = page.AddChoice("Starting game mode", ModeIcon, labels,
                () => Math.Max(0, keys.IndexOf(draft.Picks.Mode)),
                i =>
                {
                    draft.SetMode(keys[i]);
                    row.Help = Full(keys[i]);
                });
            row.Help = Full(draft.Picks.Mode);

            foreach (var pack in packs)
            {
                var info = pack.Info;
                bool loads = pack.Blocked == null;
                var box = page.AddCheckbox(((info.Manifest?.Name ?? info.Id) + " " + info.Manifest?.Version).TrimEnd(), PackIcon,
                    () => draft.Ticked(info),
                    on =>
                    {
                        draft.SetPack(info.Id, on);
                        row.Help = Full(draft.Picks.Mode);     // unticking the mode's pack drops the mode
                    },
                    readOnly: !loads && !draft.Ticked(info));
                if (!loads)
                {
                    page.AddNote(pack.Blocked);
                    continue;
                }
                box.Help = info.Manifest.Modes.Count > 0
                    ? "Game modes: " + string.Join(", ", info.Manifest.Modes.Select(m => m.Name))
                    : "Runs in any game mode";
                foreach (var note in info.Manifest.Modes.Select(m => m.LeavesOn()).Where(n => n != null)) page.AddNote(note);
                foreach (var setting in info.Manifest.Settings) Option(plugin, page, info.Id, setting);
                foreach (var (grant, label) in Grants.Asked(info.Manifest, plugin.Scheduler.Modules))
                {
                    var key = HostDraft.GrantKey(info.Id, grant);
                    var stored = plugin.Approval(info.Id, grant);
                    page.AddCheckbox("Allow " + info.Manifest.Name + ": " + label, AllowIcon,
                        () => draft.Allowed(key, stored.Value),
                        on => draft.Grants[key] = on);
                    page.AddNote(info.Manifest.Name + (Grants.CallsOnly(grant, reg) ? " runs without this, but those calls do nothing."
                        : Grants.OptionalOnly(info.Manifest, grant, reg) ? " works without this, with less." : " won't load without this.") +
                        " Your answer is remembered on this PC.");
                }
            }
            foreach (var id in draft.Picks.Packs.Where(id => plugin.Registry.Get(id) == null))
                page.AddNote(id + " was used last time but isn't installed any more.");
            if (packs.Count == 0) page.AddNote("No script packs installed. Packs go in CWAN/scripts/.");
            foreach (var note in hidden) page.AddNote(note);
            page.AddNote("Packs stay on for the whole game. You can switch the game mode while playing: pause > Mods, or mode in the console (F6).");
        }

        // Stored at once, unlike the picks and the permissions.
        private static void Option(WobblyScriptPlugin plugin, MenuPage page, string pack, SettingDecl setting)
        {
            if (setting.Number)
            {
                var number = plugin.Number(pack, setting);
                page.AddSlider(setting.Name, OptionIcon, () => setting.Near(number.Value), v => number.Value = (int)Math.Round(v),
                    setting.Step, setting.Min, setting.Max, "0");
                return;
            }
            var stored = plugin.Setting(pack, setting);
            if (setting.Toggle)
                page.AddCheckbox(setting.Name, OptionIcon, () => setting.Effective(stored.Value) == "true",
                    on => stored.Value = on ? "true" : "false");
            else
                page.AddChoice(setting.Name, OptionIcon, setting.Labels,
                    () => setting.Values.IndexOf(setting.Effective(stored.Value)),
                    i => stored.Value = setting.Values[i]);
        }

        /// <returns>Why the pack can't load in a hosted game, or null.</returns>
        private static string Blocked(WobblyScriptPlugin plugin, PackInfo info) =>
            info.State == PackState.Refused || info.State == PackState.Duplicate
                ? info.Reason
                : UsesCheck.Check(info.Manifest, Side.Server, SessionKind.CustomGame, plugin.Scheduler.Modules);
    }
}
