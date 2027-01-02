# Vanilla players

## The short answer

Only the host needs WobblyScript. Vanilla players (vanilla, the game without mods) play in your game modes, get moved around like everyone else, and see colours, banners, outfit changes and the things your pack spawns. They can't type commands, and a pack can't show them windows, map markers or sounds of its own.

In a vote of the bundled Vote Kick pack, which needs Host Tools on the host, they vote with the emote wheel: thumbs up is yes, thumbs down is no. A test program played those two emotes on a joined PC without our mods, and the votes were counted. Nobody has tried it with the emote wheel by hand yet.

## What the host needs

- BepInEx, ModdingToolkit 0.10.0 or newer, and WobblyScript.
- To host from the "Custom Multiplayer Game" window (Play World, then Custom Game). A game started with the game's own Host button runs no packs.
- Nothing else. Vanilla players install nothing, and they don't need the pack's files.

## What vanilla players see

- **Banners.** The game's own message at the top left, for about 3 seconds, one at a time. A status line reaches them as a banner each time its text changes, and one with a countdown also at 1 minute and 10 seconds.
- **Colours.** Every tinted body, their own too.
- **Outfits.** Clothes coming off and going back on. Taking clothes off doesn't change their saved outfit. [Tag](../README.md#tag) names one exception, where the game itself saves what they wear at that moment.
- **Being moved.** A pack can teleport them, put them in a vehicle, hold them in place and move their camera. Their PC loads a new place a little slower than a PC with ModdingToolkit does.
- **Spawned things, number boards, the time of day and the weather.** These are the game's own, so everyone has them.
- **Respawns and camera shakes.**
- **Hidden icons.** A pack can take a player off the map of everyone on another PC. One icon then stands still at the centre of the world on the full map, and for about 6 seconds the place the player left is still marked. Somebody who joins while the hidden player sits in a vehicle may see a placeholder name over them until they get out.
- **The game mode itself.** A mode the host switches on runs for them. In Tag they can be "it", get tagged in a seat, and keep the role through a respawn.

## What they can't do or see

- **Type commands.** The console (F6) belongs to ModdingToolkit. No console means no `cmd`, so a pack's commands are out of reach for them.
- **Open the mods menu**, switch game modes or change a pack's settings. Those are the host's.
- **Read what is meant for the host.** `print` and `warn` go to the log on the host's PC. The line that says a mode ended, and the text of `modes.stop`, appear on the host's screen only.
- **See areas.** An area is only numbers on the host.
- **See windows, map markers or sounds of a pack's own.** WobblyScript has no calls for them.
- **Run packs.** A joined player's own packs stay off in your game, whether they have the mod or not.

## Call by call

What a vanilla player notices of each call. The last column says how we know:

- **tried, 1.2.0:** seen in a game with a second PC that had none of our mods, using builds of 1.2.0 before its release. **tried, 1.3.0** is the same with builds of 1.3.0.
- **tried, 1.1.0:** the same, with 1.0.0 or 1.1.0. The call may have had another name or form then.
- **read from the code, not tried:** nobody has watched it for such a player yet.

Calls marked **modkit-only** need ModdingToolkit on the player's own PC. Scripts themselves run on the host, so every other call works in a game with vanilla players.

### Text and looks

| Call | For a vanilla player | How we know |
|---|---|---|
| `players.banner`, `player:banner` | they see the game's banner | tried, 1.1.0 |
| `players.status`, `player:status` | a banner each time the text changes; nothing stays on their screen. With `banner = false` a new text brings none. With `ends_at` the banner has the time left, and two more come at 1 minute and 10 seconds. `details` and the clock itself stay away. Somebody who joins later gets it after loading. The same for a player with ModdingToolkit older than 0.9.0 | banners tried, 1.2.0. The time left: tried, 1.3.0 |
| `object.number` | they see the number on the board | tried, 1.2.0 |
| `player:tint` | they see every coloured body | tried, 1.1.0 |
| `player:hide_outfit` | they see the clothes come off | tried, 1.1.0 |
| `player:show_outfit` | they see the clothes go back on. The saved outfit coming back was seen on the host's screen only | tried, 1.1.0 |
| `player:hide_icon` | the hidden player's icon leaves their map and minimap, and the picture and name over the player are gone, from that player's next body on. For about 6 seconds they still see the icon and the picture at the place the player left. Then their full map shows one icon at the centre of the world that doesn't move. They still see the player. The name is also empty in their pause menu | tried, 1.3.0 |
| `player:show_icon` | icon, picture and name are back | tried, 1.3.0 |
| `player:shake` | their camera shakes | tried, 1.2.0 |

### Moving and holding players

| Call | For a vanilla player | How we know |
|---|---|---|
| `player:teleport` | they are moved | tried, 1.1.0 |
| `players.teleport` | they are moved, each to their own place | tried, 1.2.0 |
| `player:drive` | they are put at the wheel, also of a vehicle far away, which can take some seconds. With keep_speed the new vehicle takes over with the speed they had and their camera turns with it; how that looks for them was watched at low speed only | tried, 1.2.0. With keep_speed: tried, 1.3.0 |
| `player:anchor`, `player:release` | they are held on foot or in a vehicle and their own controls do nothing, until released | tried, 1.2.0 |
| `player:set_camera` | their camera looks from the place you give, or follows another player, and comes back | tried, 1.2.0 |
| `player:respawn` | they are respawned | tried, 1.2.0 |

### Players and their events

| Call | For a vanilla player | How we know |
|---|---|---|
| `players.all`, `players.find`, `player.id`, `player.name`, `player.is_host`, `player.is_valid`, `player.position` | they are listed and found like anyone | tried, 1.1.0 (Tag). `players.find`: read from the code, not tried |
| `player.body_position` | read for them | tried, 1.2.0 (Tag) |
| `player.is_on_host_pc`, `player:distance_to`, `player:free_spots`, `player:has_permission` | they get an answer like anyone; nothing changes on their screen | read from the code, not tried |
| `player.is_dead`, `player.is_seated` | read for them | tried, 1.1.0 |
| `player.is_knocked_out`, `player.is_in_water` | read for them | read from the code, not tried (tried for the host's own players) |
| `event players.joined`, `event players.left`, `event players.died`, `event players.respawned`, `event players.seated`, `event players.unseated` | they fire for them | tried, 1.1.0 |
| `event player.left`, `event player.died`, `event player.respawned`, `event player.seated`, `event player.unseated` | the same events, connected on one player | read from the code, not tried |

### Areas

| Call | For a vanilla player | How we know |
|---|---|---|
| `areas.circle`, `area:players`, `event area.entered`, `event area.left` | they count like everyone else, by where they stand. They see nothing of the area | tried, 1.1.0, with a round area |
| `areas.box` | the same | tried, 1.2.0 |
| `area:contains` | the same | tried, 1.2.0 |
| `event area.object_entered`, `event area.object_left` | a thing they push or carry counts like any other | tried, 1.2.0, with a pushed ball. Carrying: read from the code, not tried |

### Things you spawn

| Call | For a vanilla player | How we know |
|---|---|---|
| `world.spawn` | they see the thing, also when they join later. They can push a loose one; an anchored one stays put. Vehicles can't be anchored | tried, 1.2.0. The two building site fences: read from the code, not tried |
| `world.pieces`, `pieces.places`, `pieces.color`, `pieces:remove` | they see the pieces appear, move, change colour and disappear, also when they join later. Collision is switched off on the host's PC only, so they may bump into a piece on their own screen | seeing them, also after joining later: tried, 1.3.0. Colour changes and walking through them: read from the code, not tried |
| `world.light_column`, `light_column:set_look`, `light_column:remove` | they see the column, each with their own look, also when they join later | read from the code, not tried |
| `light_column:ding` | the one you name hears the game's checkpoint sound, the others nothing | tried with a vanilla player in a race |
| `object:teleport`, `object:remove` | they see the thing move or disappear | tried, 1.2.0 |
| `object:anchor`, `object:release` | an anchored thing stays put for them; a released one they can push again | read from the code, not tried (things spawned with `anchored = true` were tried) |

### Time and weather

| Call | For a vanilla player | How we know |
|---|---|---|
| `world.set_hour`, `world.set_weather` | the clock and the weather are the game's own, so they see them; the sky takes a few seconds to catch up on their PC | tried, 1.2.0. A new day: read from the code, not tried |
| `world.set_traffic` | the cars disappear and come back for them too | read from the code, not tried |

### Game modes

| Call | For a vanilla player | How we know |
|---|---|---|
| `modes.register` | the mode runs for them; they can't switch it. When it refuses after a wait, it ends for them too | tried, 1.2.0. Refusing after a wait: read from the code, not tried |
| `modes.start` | the new mode runs for them, as when the host switches one. A `map` is not sent to them: they see what the mode does with it | tried, 1.2.0. With a map: read from the code, not tried |
| `modes.stop` | the mode ends for them too. They don't see its text: tell them with `players.banner` | tried, 1.2.0 |

### Saved values and commands

| Call | For a vanilla player | How we know |
|---|---|---|
| `player.data` | they have their own values like everyone. A player who joined by IP address has them only while they stay: after they leave and join again, the values are gone | tried, 1.2.0 |
| `player_data:get`, `player_data:set`, `player_data.is_saved` | `is_saved` says whether this player's values are kept for another visit. It is `false` after joining by IP address | tried, 1.2.0 |
| `player_data:remove` | it removes that player's value, like anyone's | read from the code, not tried |

Values can be kept for another visit only if the game tells the host the player's Steam or Epic account. That part is read from the code: nobody has tried it with a joined player yet. `storage` values belong to the world and live on the host's PC, so a joined player makes no difference to them.

| Call | For a vanilla player | How we know |
|---|---|---|
| `commands.register` | **modkit-only:** they have no console, so they can't type commands | tried, 1.1.0 (a joined player with ModdingToolkit typed commands) |
| `print`, `warn` | they never see the text; it goes to the log on the host's PC | read from the code, not tried |

Calls that aren't in these tables only do something on the host's PC, such as tasks, settings and `storage`.

## Showing them text

WobblyScript has no call that opens a window on a joined PC. These ways use only what the game has:

- `players.banner` for one message, `players.status` for a line that changes, such as a score or a countdown. For a vanilla player both are banners.
- A number board: spawn one of the `number_board_...` kinds and set its `number`.
- Words built out of spawned things. Anchor small things, such as `bowling_ball`, side by side in the shape of letters. In a 1.2.0 test, two words made of 89 bowling balls were all in their places on a joined PC without our mods, also after it left and joined again. WobblyScript has no call that writes the letters for you: your script places each ball.

## If you write packs

- Don't make the game depend on a command. Give vanilla players another way, or let the host do it for them.
- Say everything important in a banner. Keep it short: it stays for about 3 seconds and they queue up.
- Mark places with things that exist in the world, such as flags or foam blocks. An area is invisible to everybody.
- Map Overlay is another mod. Some things a host places with its Build Mode, the walls of the game's houses among them, may exist only on the host's PC. What your pack spawns with `world.spawn` is the game's own, and everyone sees it.
- The game can take away a thing that is far from every player. Spawn it with `respawn = true` if it has to come back.
- Don't use a **modkit-only** call for anything the game needs: it doesn't work for vanilla players.

## What was tested, and what wasn't

Everything that says "tried" was checked with a second PC that had neither ModdingToolkit nor WobblyScript, joining over the local network. That PC still ran BepInEx with small test helpers that join the host and record what the screen shows. A test program moved the players; nobody sat at the controls.

In 1.3.0 a short race changed vehicles between land, sea and air with such a player, and the checkpoint sound played on their PC.

**A PC with no mod loader at all has not been tested yet.** Neither has joining through a Steam or Xbox invite, playing over the internet, PC Game Pass to PC Game Pass, the Crossplay exe, or more than one joined PC. We expect them to work, because the host does all the work and sends only the game's own messages. If something doesn't, please [open an issue](https://github.com/Wobbly-CWAN/WobblyScript/issues).

## Modules from other mods

A pack can use calls that another mod adds. A mod that does so lists them on its own script calls page, with the same mark. WobblyScript and that mod never need each other: a pack that uses a module only loads when the module's mod is installed on the host. Since 1.1.0 a pack can also list a module as `optional` and run without it (not yet shown in a game).
