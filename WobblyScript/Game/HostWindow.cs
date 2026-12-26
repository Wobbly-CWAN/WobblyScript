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
        private static readonly ModIcon ModeIcon = ModIcon.Game("main_menu_Arcade Buttons");
        private static readonly ModIcon PackIcon = ModIcon.Game("main_menu_Arcade Screen");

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
            var packs = plugin.Registry.Packs
                .OrderBy(p => p.Manifest?.Name ?? p.Id, StringComparer.CurrentCultureIgnoreCase)
                .Select(info => (Info: info, Blocked: Blocked(plugin, info)))
                .ToList();

            var modes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pack in packs.Where(p => p.Blocked == null))
                foreach (var mode in pack.Info.Manifest.Modes)
                    modes[pack.Info.Id + ":" + mode.Id] = mode.Name + " (" + pack.Info.Manifest.Name + ")";
            var keys = new List<string> { "none" };
            keys.AddRange(modes.Keys.OrderBy(k => modes[k], StringComparer.CurrentCultureIgnoreCase));
            var labels = keys.Select(k => modes.TryGetValue(k, out var text) ? text : "None (free roam)").ToList();
            page.AddChoice("Starting game mode", ModeIcon, labels,
                () => Math.Max(0, keys.IndexOf(draft.Picks.Mode)),
                i => draft.SetMode(keys[i]));

            foreach (var pack in packs)
            {
                var info = pack.Info;
                bool loads = pack.Blocked == null;
                page.AddCheckbox(((info.Manifest?.Name ?? info.Id) + " " + info.Manifest?.Version).TrimEnd(), PackIcon,
                    () => loads && draft.Picks.Packs.Contains(info.Id),
                    on => draft.SetPack(info.Id, on),
                    readOnly: !loads);
                if (!loads)
                {
                    page.AddNote(pack.Blocked);
                    continue;
                }
                foreach (var (grant, label) in Grants.Asked(info.Manifest, plugin.Scheduler.Modules))
                {
                    var key = HostDraft.GrantKey(info.Id, grant);
                    var stored = plugin.Approval(info.Id, grant);
                    page.AddCheckbox("Allow " + info.Manifest.Name + ": " + label, PackIcon,
                        () => draft.Allowed(key, stored.Value),
                        on => draft.Grants[key] = on);
                    page.AddNote("Won't load without this permission");
                }
            }
            foreach (var id in draft.Picks.Packs.Where(id => plugin.Registry.Get(id) == null))
                page.AddNote(id + " was used last time but isn't installed any more.");
            if (packs.Count == 0) page.AddNote("No script packs installed. Packs go in CWAN/scripts/.");
            page.AddNote("Packs stay on for the whole game. You can switch the game mode while playing: pause > Mods, or mode in the console (F6).");
        }

        /// <returns>Why the pack can't load in a hosted game, or null.</returns>
        private static string Blocked(WobblyScriptPlugin plugin, PackInfo info) =>
            info.State == PackState.Refused || info.State == PackState.Duplicate
                ? info.Reason
                : UsesCheck.Check(info.Manifest, Side.Server, SessionKind.CustomGame, plugin.Scheduler.Modules);
    }
}
