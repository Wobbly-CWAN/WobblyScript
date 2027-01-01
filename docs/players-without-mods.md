# Players without mods

## The short answer

Only the host needs WobblyScript. A friend who joins with a plain game plays in your game modes, sees colours, banners and outfit changes, and gets moved around like everyone else. They can't type commands, and a pack can't show them windows, markers or sounds of its own.

In a vote of the bundled Vote Kick pack, which needs Host Tools on the host, they vote with the emote wheel: thumbs up is yes, thumbs down is no. A test program played those two emotes on a joined PC without our mods, and the votes were counted. Nobody has tried it with the emote wheel by hand yet.

## What the host needs

- BepInEx, ModdingToolkit 0.7.2 or newer, and WobblyScript.
- To host from the "Custom Multiplayer Game" window (World, then Custom Game). A game started with the game's own Host button runs no packs.
- Nothing else. Friends install nothing, and they don't need the pack's files.

## What a friend without mods sees

- **Banners.** The game's own message at the top left, for about 3 seconds, one at a time.
- **Colours.** Every tinted body, their own too.
- **Outfits.** Clothes coming off and going back on. Their saved outfit is never changed.
- **Being moved.** A pack can teleport them. Their PC loads the new place a little slower than a PC with ModdingToolkit does.
- **Spawned things, the time of day and the weather.** They are the game's own, so everyone has them. New in 1.1.0.
- **Respawns and camera shakes.** A pack with the host's permission can do both to them. Also new in 1.1.0.
- **The game mode itself.** A mode the host switches on runs for them. In Tag they can be "it", get tagged in a seat, and keep the role through a respawn.

## What they can't do or see

- **Type anything.** The console (F6) belongs to ModdingToolkit. No console means no `cmd`, so a pack's commands are out of reach for them.
- **Open the mods menu**, switch game modes or change a pack's settings. Those are the host's.
- **See a pack's own windows, map markers, areas or sounds.** An area is only numbers on the host, and WobblyScript has no calls for the others, because they would need a mod on every PC.
- **Run packs.** A joined player's own packs stay off in your game, whether they have the mod or not.

## If you write packs

- Don't make the game depend on a command. Give players without mods another way, or let the host do it for them.
- Say everything important in a banner. Keep it short: it stays for 3 seconds and they queue up.
- Mark places with things that exist in the world. An area a pack made with `areas.circle` or `areas.box` is invisible to everybody.
- Don't use a call marked **modkit-only** for anything the game needs: it doesn't work for players without mods.

## Which calls work

Scripts run on the host's PC only, so every call works in a game with players who have no mods, unless it is marked **modkit-only**. A modkit-only call reaches only the host and players who have ModdingToolkit on their own PC. In this version that is one call: `commands.register`.

## Call by call

What a player without mods notices of each call. Calls that aren't listed only do something on the host's PC, such as timers, logs and settings.

| Calls | For a player without mods | How we know |
|---|---|---|
| `players.all`, `players.find`, `player.id`, `player.name`, `player.is_local`, `player.is_host`, `player:valid`, `player:position` | they are listed and found like anyone | two-PC test: Tag found, placed and tagged the joined player. `players.find` and `is_local` were not used on them: read from code |
| `event player_joined`, `event player_left` | fire for them | two-PC test |
| `player.is_dead`, `player.is_seated` | read for them | two-PC test: respawn as "it", tagged in a vehicle seat |
| `player.is_knocked_out`, `player.is_in_water` | read for them | read from code; tested for the host's own players only |
| `player:teleport` | they are moved | two-PC test |
| `event player_died`, `event player_respawned` | fire for them | two-PC test |
| `event player_seated`, `event player_unseated` | fire for them | two-PC test |
| `player:respawn` | they are respawned | two-PC test |
| `player:shake` | their camera shakes | two-PC test: the joined PC's camera moved |
| `areas.circle`, `areas.box`, `area:contains`, `area:players` | areas find them by where they stand | two-PC test for `areas.circle` and `area:players`. `areas.box` and `area:contains` were not tested with a joined player: read from code |
| `event area_entered`, `event area_left` | fire for them | two-PC test, with a round area |
| `world.spawn`, `object:move`, `object:fix`, `object:loosen`, `object:remove` | the things are the game's own, so they see them | two-PC test: spawned things appeared, moved and went away, and things spawned with `anchored = true` stood in the right place. `object:fix` and `object:loosen` were not tested with a joined player, and neither was pushing a loose thing: read from code |
| `world.set_hour`, `world.set_weather` | the clock and the weather are the game's own, so they see them; the sky takes a few seconds to catch up on a joined PC | two-PC test. A new day with a joined player was not tested |
| `player:tint` | they see every coloured body | two-PC test, pictures from the joined PC |
| `player:outfit` | they see clothes come off and go back on | two-PC test, pictures from the joined PC: clothes going on and coming off. The saved outfit coming back was seen on the host only |
| `players.status`, `player:status` | the game's banner each time the text changes; nothing stays on their screen | read from code, not tested in the game yet |
| `notify.banner` | the game's banner | two-PC tests, to everyone (picture from the joined PC) and to one joined player |
| `modes.start` | the new mode runs for them, as when the host switches one; no message of its own | read from code, not tested in the game yet |
| `commands.register` | **modkit-only:** they have no console, so they can't type commands | a joined player with ModdingToolkit typed commands in a two-PC test |

## What was tested, and what wasn't

The tests for the 1.0.0 calls ran with 1.0.0, and those for the new calls ran with 1.1.0 before its release. "Offline tests" means automated checks outside the game.

Everything that says "two-PC test" was checked with a second PC that had neither ModdingToolkit nor WobblyScript, joining over the local network. That PC still ran BepInEx with small test helpers that join the host and record what the screen shows. A test program moved the players; nobody sat at the controls.

**A PC with no mod loader at all has not been tested yet.** Neither has joining through a Steam or Xbox invite, playing over the internet, PC Game Pass to PC Game Pass, the Crossplay exe, a joined player tagging someone (so far the host's players tagged the joined one), a joined player pushing a spawned thing, or more than one joined PC. We expect them to work, because the host does all the work and sends only the game's own messages. If something doesn't, please [open an issue](https://github.com/Wobbly-CWAN/WobblyScript/issues).

"Read from code" means nobody has watched it happen for a joined player yet.

## Modules from other mods

A pack can use calls that another mod adds. A mod that does so lists them on its own script calls page, with the same mark. WobblyScript and that mod never need each other: a pack that uses a module only loads when the module's mod is installed on the host. Since 1.1.0 a pack can also list a module as `optional` and run without it (not yet shown in a game).
