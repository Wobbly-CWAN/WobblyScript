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
- Use calls marked **everyone** for anything a player has to notice.

## How to read the marks

Every call in the [script calls](script-calls.md) has one of four marks.

| Mark | In the file | What it means |
|---|---|---|
| Everyone | `everyone` | Works for players without mods the same as for the host. |
| Everyone, less | `everyone-less` | Works for them, but they see less than a player with mods. The entry says what is missing. |
| Modded only | `modded-only` | Only the host and players who have ModdingToolkit get it. |
| Host | `host` | It happens on the host's PC and there's nothing for anyone to see: timers, logs, settings. |

No call is marked "Everyone, less" yet.

## Call by call

| Calls | Mark | For a player without mods | How we know |
|---|---|---|---|
| `players.all`, `players.find`, `player.id`, `player.name`, `player.is_local`, `player.is_host`, `player:valid`, `player:position` | everyone | they are listed and found like anyone | two-PC test: Tag found, placed and tagged the joined player. `players.find` and `is_local` were not used on them: read from code |
| `event player_joined`, `event player_left` | everyone | fire for them | two-PC test |
| `player.is_dead`, `player.is_seated` | everyone | read for them | two-PC test: respawn as "it", tagged in a vehicle seat |
| `player.is_knocked_out`, `player.is_in_water` | everyone | read for them | read from code; tested for the host's own players only |
| `player:teleport` | everyone | they are moved | two-PC test |
| `event player_died`, `event player_respawned` | everyone | fire for them | two-PC test |
| `event player_seated`, `event player_unseated` | everyone | fire for them | two-PC test |
| `player:respawn` | everyone | they are respawned | two-PC test |
| `player:shake` | everyone | their camera shakes | two-PC test: the joined PC's camera moved |
| `areas.circle`, `areas.box`, `area:contains`, `area:players` | everyone | areas find them by where they stand | two-PC test for `areas.circle` and `area:players`. `areas.box` and `area:contains` were not tested with a joined player: read from code |
| `event area_entered`, `event area_left` | everyone | fire for them | two-PC test, with a round area |
| `area:remove`, `area:valid` | host | nothing to see | offline tests |
| `world.spawn`, `object:move`, `object:fix`, `object:loosen`, `object:remove` | everyone | the things are the game's own, so they see them | two-PC test: spawned things appeared, moved and went away, and things spawned with `fixed = true` stood in the right place. `object:fix` and `object:loosen` were not tested with a joined player, and neither was pushing a loose thing: read from code |
| `world.spawnables`, `world.objects`, `object.kind`, `object.is_vehicle`, `object:valid`, `object:position`, `object:yaw`, `event object_gone` | host | nothing to see | one-PC tests and offline tests |
| `world.set_hour`, `world.set_weather` | everyone | the clock and the weather are the game's own, so they see them; the sky takes a few seconds to catch up on a joined PC | two-PC test. A new day with a joined player was not tested |
| `world.hour`, `world.weather`, `world.weathers` | host | nothing to see | one-PC tests |
| `player:tint` | everyone | they see every coloured body | two-PC test, pictures from the joined PC |
| `player:outfit` | everyone | they see clothes come off and go back on | two-PC test, pictures from the joined PC: clothes going on and coming off. The saved outfit coming back was seen on the host only |
| `notify.banner` | everyone | the game's banner | two-PC tests, to everyone (picture from the joined PC) and to one joined player |
| `commands.register` | modded-only | nothing: they have no console | a joined player with ModdingToolkit typed commands in a two-PC test |
| `addons.register`, `modes.register` | host | the mode runs for them; they can't switch it | two-PC test |
| `player:has_perm` | host | answered on the host from the host's rules | read from code for a joined player |
| `player:free_spots` | host | nothing to see | one-PC tests |
| `log.info`, `log.warn`, `log.error`, `time.real`, `time.game`, `timer.after`, `timer.every`, `timer.cancel`, `events.on`, `events.off`, `settings.get`, `use`, `require`, `task.spawn`, `wait`, `event world_unloading` | host | nothing to see | one-PC tests |

## What was tested, and what wasn't

The tests for the 1.0.0 calls ran with 1.0.0, and those for the new calls ran with 1.1.0 before its release. "Offline tests" means automated checks outside the game.

Everything that says "two-PC test" was checked with a second PC that had neither ModdingToolkit nor WobblyScript, joining over the local network. That PC still ran BepInEx with small test helpers that join the host and record what the screen shows. A test program moved the players; nobody sat at the controls.

**A PC with no mod loader at all has not been tested yet.** Neither has joining through a Steam or Xbox invite, playing over the internet, PC Game Pass to PC Game Pass, the Crossplay exe, a joined player tagging someone (so far the host's players tagged the joined one), a joined player pushing a spawned thing, or more than one joined PC. We expect them to work, because the host does all the work and sends only the game's own messages. If something doesn't, please [open an issue](https://github.com/Wobbly-CWAN/WobblyScript/issues).

"Read from code" means nobody has watched it happen for a joined player yet.

## Modules from other mods

A pack can use calls that another mod adds. A mod that does so lists them on its own script calls page, with the same four marks. WobblyScript and that mod never need each other: a pack that uses a module only loads when the module's mod is installed on the host. Since 1.1.0 a pack can also list a module as `optional` and run without it (not yet shown in a game).
