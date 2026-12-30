# Changelog

## 1.1.0

## 1.0.1 (2026-12-30)

No change to the mod itself.

- New manual in `docs/`: every script call with a mark for who it works for, and a page on what players without mods see and can do.
- The list of Lua's own functions moved to `docs/lua-builtins.md`.
- For pack authors: the call list is now checked against the code on every release, and compared with the release before.

## 1.0.0 (2026-12-30)

First release. Needs BepInEx and ModdingToolkit 0.6.0 or newer. Builds for Steam and PC Game Pass.

### For players and hosts

- Script packs: Lua game modes and add-ons that run on the host's PC. Only the host installs it. A second PC without the mod has joined and played Tag over the local network.
- Tag, a game mode that comes inside WobblyScript. Settings for round length, play area and gathering everyone.
- Tag: whoever is "it" plays without their outfit and gets it back afterwards.
- Packs are off until you choose them: per world under pause > Mods, or in the "Script packs" section of the Custom Multiplayer Game window, which also picks the starting game mode and remembers your choices.
- One game mode runs at a time. Switch it under pause > Mods or with `mode` in the console (F6).
- Some packs ask for a permission. You approve it once per PC and can take it back while the pack runs.
- A pack that keeps failing is stopped until you go back to the main menu.

### For pack authors

- Put a pack in `CWAN/scripts/<id>/` with a `wobblyscript.json` manifest. A pack that asks for an older `wobblyscript` version still loads.
- A sandbox with no file, network or .NET access, and limits on instructions, time, stack and memory.
- `addons.register`, `modes.register`, `timer`, `events`, `task.spawn` with `wait`, `require`, `use`, `log` and `time`.
- Players: `players.all()` and `find`, position, state (dead, knocked out, seated, in water), `teleport`, `free_spots`, `tint`, `outfit` and `has_perm`.
- Banners with `notify.banner`, host settings declared in the manifest and read with `settings.get`, and console commands with `commands.register`.
- Dev mode: a `scripts-dev` folder, reload on save, `ws reload` and `ws run`. `ws list`, `errors`, `budget` and `modules` work without it.

### For mod authors

- Offer your own module to packs with `ScriptModules.Register`: functions, events, handles to your objects, undo, and a permission the host approves.
