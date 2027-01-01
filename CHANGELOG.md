# Changelog

## 1.2.0 (unreleased)

- Vote Kick needs Host Tools 0.4.0 or newer. Your settings and your tick for it stay.
- Number boards: `world.spawn("number_board_blue", ...)`, also `_red`, `_green` and `_yellow`, and `board.number` shows a whole number on one. `position:forward(metres)` gives the place that far ahead.
- A banner that is over 200 characters with its colour tags is shown without colours. Before, it was cut, sometimes in the middle of a tag.
- `players.status(text)` and `player:status(text)` keep a line of text on players' screens. Players without mods see each change as a banner.
- The permission `players.rename` is gone: no call ever used it.
- `world.spawn` takes `respawn = true`: the thing comes back when the game takes it away, and waits for its place while somebody stands there or that part of the map isn't loaded.
- `position:right(metres)` gives the place that far to the right.
- `modes.all()` lists the game modes, `modes.start(id)` ends the running one and starts another, and the event `modes.ended` says how a mode ended. Starting one needs the permission `modes.start`, which the host allows like the others.
- For mod authors: the event `ScriptModules.ObjectTeleported` gives the network id of an object that a script moved with `object:teleport`.
- `ws data <pack>` in the console shows what a pack has saved in this world. `reset` and `prune <days>` remove saved data and keep a copy of the file first, `copy-to <new id>` copies it to another pack id. A change needs `confirm` at the end of the line.
- `player:drive` takes `done`, which says whether they got to the wheel.
- A built-in function such as `print` can be connected, scheduled or passed as `done`, like a function of your own. Before, connecting one stopped the pack.
- Areas have `object_entered` and `object_left`, for the props a pack spawned.
- `player:drive` works to a place far from everybody; it can take some seconds while the map loads there. Vehicles for the same place appear beside each other (cars 6 m apart), then in rows behind.
- For mod authors: `LuaFunction` on a script module adds a function written in Lua. It runs inside the script that uses the module, with that script's permissions and limits.
- Fixed: endless recursion at the top of a required file is reported as a stack overflow, like anywhere else, instead of as "require failed" with an error from the script engine.

## 1.1.1 (2026-12-31)

Fixed: in the Steam version on Windows, the game could freeze for two to three seconds while script packs were loading.

## 1.1.0 (2026-12-31)

Needs BepInEx and ModdingToolkit 0.7.2 or newer. No 1.0 call changed: packs written for 1.0 run as before. A pack that needs the new calls says `"wobblyscript": "1.1"` in its manifest.

**Coming in 1.2.0:** some calls will change once more, and packs written for 1.0 or 1.1 will need changes then. The hour and weather that a game mode sets will also go back by themselves when the mode ends; in 1.1.0 you ask for that with `{ restore = true }`.

### For players and hosts

- Vote Kick, a bundled pack: the players vote someone out of a hosted game. It needs Host Tools 0.3.0 or newer on the host's PC and isn't listed without it. Players without mods vote with the emote wheel.
- Three example packs to copy and try: King of the hill, Checkpoint dash and Prop storm. They are in `docs/examples/` in the source.
- New permissions for packs, each approved by the host: spawn props and vehicles; respawn players and shake their cameras; change the time of day and the weather, and start new days.

### For pack authors

- Spawning: `world.spawn`, `world.spawnables`, `world.objects`, 209 kinds (see the Kinds you can spawn page). A spawned thing is an object handle with the fields `object.kind` and `object.is_vehicle` and the methods `object:valid`, `object:position`, `object:yaw`, `object:move`, `object:fix`, `object:loosen` and `object:remove`.
- Areas: `areas.circle` and `areas.box`, with `area:contains`, `area:players`, `area:remove` and `area:valid`.
- Events: `player_died`, `player_respawned`, `player_seated`, `player_unseated`, `area_entered`, `area_left` and `object_gone`.
- Players: `player:respawn` and `player:shake`.
- Time and weather: `world.hour`, `world.set_hour`, `world.weather`, `world.weathers` and `world.set_weather`.
- Two new global names, `world` and `areas`.
- Permissions a manifest lists in `grants`: `spawn`, `players.control`, `world.weather`. The name `players.rename` is reserved for a call that doesn't exist yet.
- Area and object handles refuse names they don't have, and a method called with `.` instead of `:`.
- `optional` in the manifest lists modules a pack can do without (`"wobblyscript": "1.1"` or newer). `ws spawnables [filter]` in the console lists the kinds.
- No fixed number of timers any more (it was 64): what they run shares the pack's 2 ms of each frame.
- Every script call in the manual now has an example.

### For mod authors

- A module can no longer name its permission `spawn`, `players.control`, `world.weather` or `players.rename`: those are WobblyScript's own. A pack manifest that lists one of them no longer gets the "no installed module names the grant" warning.
- The documentation of `ScriptModules.Register` says how a mod that also works without WobblyScript declares it as a soft dependency.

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
