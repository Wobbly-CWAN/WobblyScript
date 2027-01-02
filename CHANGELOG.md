# Changelog

## 1.3.0 (2027-01-02)

### For players

- Needs ModdingToolkit 0.10.0 or newer.
- While a game mode runs, players' cheats are off, and Cheats Menu steps back until it ends. Scripts can still use cheats. Other mods follow with their own updates: they step back once they have a version that listens to ModdingToolkit's game mode switch, and until then they carry on. Build Mode closes during a game mode from Build Mode 0.6.0 on.
- Status lines can show a clock, and a second line with details, in packs that use it. With ModdingToolkit 0.9.0 or newer they are at the top of your view and the clock counts every second. Vanilla players (vanilla, the game without mods) see the time left in banners: when the text changes, at 1 minute and at 10 seconds. Friends with an older ModdingToolkit see banners until they update.
- Vote Kick: everyone, vanilla players too, can start a vote with two thumbs down. This is the default now, and the choice "Anyone with the console" is gone. If you had picked it, "Anyone (two thumbs down)" applies. "Host only" stays.
- Vote Kick: when you vote with an emote, a banner says "Your vote counted."
- Vote Kick: a thumbs down from whoever started the vote doesn't count as a No in the first 4 seconds.
- A race or another game mode can turn the game's own traffic off. It comes back when the mode ends. Vanilla players see the cars disappear and come back too.
- Two building site fences can be spawned: Hard Hat Fence and Building Fence with Sign. Vanilla players see them too.
- When a newer copy of Tag or Vote Kick is in `CWAN/scripts`, you see one row for it, without the greyed-out built-in one.

### For script writers

- While a game mode runs, `player:has_permission` is false for permissions that need cheats. `world.is_cheats_on` stays as it was.
- When no game mode ran before, `on_start` runs two frames after the mode is on.
- `player:hide_icon()` and `player:show_icon()` take a player's icon off the map and the minimap, with the picture over them from far away and their name, and bring them back. It works from the player's next body, so call `player:respawn(place)` after hiding. For about 6 seconds the place the player left is still marked, and after that the full map shows one icon at the centre of the world that doesn't move. Vanilla players: the same for them. Everybody can still see the player. Somebody who plays on the same joined PC also still sees the icon; on the host's PC they don't.
- `players.status` and `player:status` take the options `ends_at`, `started_at` and `details`. See [Script calls](docs/script-calls.md#playersstatustext-string--nil-options-ends_at-number-started_at-number-details-string-banner-boolean---boolean-string).
- `banner = false` on those two calls: a new text comes without a banner for vanilla players. They still get the ones at 1 minute and 10 seconds.
- Setting the same status text again no longer moves it in front of another pack's text.
- `world.set_traffic(on)` turns the game's traffic off and back on. It works for vanilla players too.
- `world.pieces(kind, places)` builds up to 600 props without collision and handles them as one thing, to write a sign or to draw a line on the ground. Vanilla players see them; whether they can walk through them on their own screen isn't tried in a game.
- `world.light_column(place)` puts up one of the game's columns of light, to show where to go. Its look can be different for each player, and `world.light_columns_free` says how many more there can be. Vanilla players see them.
- `light_column:ding(player)` plays the checkpoint sound of the game's own races for one player. Vanilla players hear it too.
- There is a new kind, `game_2`, a small cassette.
- `world.ground(place)` gives the same place on the ground, or says why there is none there, such as water. Inside a house you get its floor, and floors built with Build Mode count. It reads the world on the host's PC and changes nothing for vanilla players.
- When a game mode that changed the time of day ends, putting the clock back no longer starts a new day, and neither does `world.set_hour(nil)`. Before, a mode that made day out of the night reset the daily missions at its end. Hours that a script sets itself still start a new day as before.
- The manifest's modes take `short_name`, `players`, `without_map`, `needs` and `maps`. `modes.all()` gives them back.
- An entry of `needs` can also say `most`, `numbered` and `inside`. `modes.all()` and `ScriptModes` give them back. They are for the host's scripts, and change nothing for vanilla players.
- In the game's empty world, `world.ground` answers `no ground` far from the middle, not `the area isn't there yet`. It changes nothing for vanilla players.
- `modes.start` takes `{ map = "..." }`, and `on_start` gets it in a table. Vanilla players see only what your mode does with it.
- In a pack that says `"wobblyscript": "1.3"`, `on_start` can also refuse with `return false, "why"` after a wait. Vanilla players see the mode end.
- `world.spawn` and `player:drive` can answer `the area isn't there yet` while that part of the map is loading.
- `world.map` answers `empty` in the empty world, where scripts run with ModdingToolkit 0.9.0 or newer.
- `player:drive` has the option `keep_speed`: a player who drives changes into the new vehicle at the speed they had, and only where there's room for it. The hovercraft and hamster ball stop at 20 m/s, bumper boats at 10, and helicopters start from 0.

### For mod authors

- Mods can list the installed game modes and start and stop one, and hear how each one ended, with `ScriptModes`. See [Starting a game mode from a mod](README.md#starting-a-game-mode-from-a-mod). Vanilla players see only what the mode does.

### Changes to make

- A script that checks `world.map == "other"` to find the empty world has to check for `"empty"`.

## 1.2.0 (2027-01-01)

Needs BepInEx and ModdingToolkit 0.7.2 or newer. **Packs written for 1.0 or 1.1 don't run any more.** The reason is shown, and you can untick the pack. Look for a newer version of it. Tag and Vote Kick come with WobblyScript and are up to date.

### New for hosts

- A mistake in a script no longer turns the whole pack off. A timer or event function that fails 5 times in a row is stopped, and the feed says so.
- The hour and weather that a game mode sets go back by themselves when the mode ends.
- Packs can save values with your world. `ws data <pack>` in the console shows them. `reset` and `prune <days>` remove them and keep a copy of the file first, and `copy-to <new id>` copies them to another pack id. A change needs `confirm` at the end of the line.
- Settings can be sliders.
- `players.control` now covers more: moving, holding and respawning players, putting them in vehicles and changing their view. You are asked again, also if you said yes in 1.1. Your yes for spawning stays.
- A new permission lets a pack start and end game modes, also those of other packs.
- Vote Kick needs Host Tools 0.4.0 or newer. Your settings and your tick for it stay.
- A joined player whose command runs into a Lua error is no longer locked out for it.

### New for script writers

- Events are connected with `:connect(fn)` or `:once(fn)`. `players.joined` also runs for those who are already there. Players, areas and spawned things have events of their own.
- `task.spawn`, `task.delay`, `task.every` and `task.wait`. You can wait inside event functions and commands too.
- `position` and `color` are values. `color.text` colours words in a banner.
- Players: `player:drive` puts them at the wheel of a new vehicle. `player:anchor` and `player:release` hold and free them. `player:set_camera` changes their view. `players.teleport` moves many at once. Also `player:hide_outfit`, `player:show_outfit`, `player:distance_to` and `player.body_position`.
- `players.status` and `player:status` keep a line of text on screens. Players without mods see each change as a banner.
- Saving: `storage` for the world and `player.data` for each person.
- Game modes: `modes.all`, `modes.start` (permission `modes.start`), `modes.stop(text)` and the event `modes.ended`. `on_start` can return `false` and why.
- Areas: `object_entered` and `object_left` for the props and number boards your pack spawned.
- World: `world.map`, `world.is_cheats_on`, number boards (`number_board_blue`, `_red`, `_green`, `_yellow`) with `object.number`, `object.id`, and `respawn = true` for things that come back.
- Number settings in the manifest (`"type": "number"`).
- A module of another mod can ask for a permission for single calls.
- `docs/script-calls.lua` gives editors with the Lua language server completion for every call.

### Changes to make in a 1.1 pack

Set `"wobblyscript": "1.2"` in the manifest. A pack that still uses an old library name, such as `timer.after`, doesn't start. The reason names the file, the line and what to write now. Old methods, such as `player:position()`, and old arguments give an error when the call runs.

These changes give no error, so look for them yourself:

- `players.joined` and `players.all()` count a player once they have appeared, no longer while they are loading. Take out a wait for their position or for the loading picture.
- `players.joined` also runs for everyone who is there already. Take out a loop over `players.all()` that did this, or it happens twice.
- The position of `areas.box` is the middle of its floor.
- `players.find` gives nil when two players have the name.

| 1.1 | 1.2 |
|---|---|
| `"grants"`, `"spawn"` | `"permissions"`, `"world.spawn"` |
| `"entry"` | gone: the script is `server/main.lua` |
| Host Tools' old modules in `uses` | `"hosttools": 1` |
| `log.info`, `log.warn`, `log.error` | `print`, `warn`, `warn` |
| `time.real`, `time.game` | `time.now()` |
| `events.on("player_died", fn)`, `events.off` | `players.died:connect(fn)`, `connection:disconnect()` |
| `area_entered(area, player)`, `area_left` | `area.entered:connect(fn)`, `area.left`: the function gets the player |
| `object_gone(object, why)` | `object.gone:connect(fn)`: the function gets `why` |
| `world_unloading` | gone: saving and cleaning up happen by themselves |
| `timer.after`, `timer.every`, `timer.cancel` | `task.delay`, `task.every`, `task:cancel()` |
| `wait` | `task.wait` |
| `addons.register` | put the code at the top of `main.lua` |
| `modes.register{ id, name, ... }` | the name is in the manifest; `id` only with several modes |
| `commands.register{ name = ... }` | `commands.register{ id = ... }` |
| `use(name, major)` | `use(name)` |
| `notify.banner(nil, text)`, `notify.banner(player, text)` | `players.banner(text)`, `player:banner(text)` |
| `settings.get("laps")` | `settings.laps` |
| `players.find(name)` with two of that name | nil and why, not the first one |
| `player.is_local`, `player:has_perm` | `player.is_on_host_pc`, `player:has_permission` |
| `player:valid()`, `area:valid()`, `object:valid()` | `.is_valid` |
| `player:position()` gave x, y, z | `player.position` is a position at the feet, `player.body_position` at the middle of the body |
| `player:teleport(x, y, z, { yaw })` | `player:teleport(position)` |
| `player:respawn{ x, y, z }` | `player:respawn(position)` |
| `player:free_spots(n)` | gives positions |
| `player:tint(r, g, b)` | `player:tint(color.rgb(r, g, b))` |
| `player:outfit(false)`, `player:outfit(true)` | `player:hide_outfit()`, `player:show_outfit()` |
| `areas.circle(x, z, radius, { y })` | `areas.circle(position, radius, { height })`. In 1.1 a circle with `y` was 4 metres high unless you gave `height`; now leaving out `height` means no top or bottom, so write `{ height = 4 }` |
| `areas.box(x, y, z, sx, sy, sz, { yaw })` | `areas.box(position, width, height, depth)`. The position is now the middle of the floor, not of the box |
| `world.spawn(kind, x, y, z, { yaw, fixed })` | `world.spawn(kind, position, { anchored })` |
| `world.spawnables` | `world.kinds` |
| `world.hour()`, `world.weather()` | `world.hour`, `world.weather` |
| `{ restore = true }` | a mode puts it back by itself; `{ keep = true }` leaves it |
| `object:position()`, `object:yaw()` | `object.position`, `object.position.yaw` |
| `object:move` | `object:teleport(position)` |
| `object:fix`, `object:loosen` | `object:anchor`, `object:release` |
| `object:remove()` returned true | returns nothing |

Reasons for a refused call are phrases now, such as `too many at once`. Check code that compares them.

### Fixes

- A banner that a mode sent just before it ended still shows.
- A pack that sends many banners no longer keeps another pack's banner out.
- A banner over 200 characters with its colour tags is shown without colours. Before, it could be cut in the middle of a tag.
- A player who crosses a small area fast is noticed.
- `players.died` also runs for a death the game answers with a new body at once, such as falling out of the map.
- Endless recursion at the top of a required file is reported as a stack overflow.
- The permission `players.rename` is gone: no call used it.

### For mod authors

- Script modules can offer things and parts with properties, events and methods, and functions written in Lua (`LuaFunction`). Module names may be one word.
- `ScriptModules.ObjectTeleported` gives the network id of an object that a script moved with `object:teleport`.
- `testing/` runs Lua against your module without the game.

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
