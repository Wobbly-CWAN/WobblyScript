# WobblyScript

Lua script packs for [Wobbly Life](https://store.steampowered.com/app/1211020/Wobbly_Life/): game modes and other additions that the host runs. A pack is a folder of `.lua` files with a small manifest. Only the host needs the mod: the host's PC runs the scripts and the game, so vanilla players can join (vanilla, the game without mods). [What was tested](#what-was-tested) says how far that has been checked. [Vanilla players](docs/players-without-mods.md) says what they see and can't do.

Needs BepInEx and [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) 0.10.0 or newer, on game version 1.2 (Steam or PC Game Pass). Install it with CWAN, or unzip `WobblyScript-1.3.0.zip` into `BepInEx/plugins/`. To unzip by hand on PC Game Pass, use `WobblyScript-IL2CPP-1.3.0.zip` instead. Tag and Vote Kick are built in. Other packs go in `CWAN/scripts/<id>/` in the game folder.

The scripting engine is [MoonSharp](https://github.com/moonsharp-devs/moonsharp). Scripts run in a sandbox with no file, network or .NET access, and every call into a script has limits on instructions, time, stack and memory. An error in a script ends the function that made it, and the pack goes on. A pack that keeps running over its limits is faulted and stays off until you go back to the main menu (or join someone else's game), even if the world reloads.

Other mods can add their own modules to the scripts; see [Modules from other mods](#modules-from-other-mods).

## Running packs

Packs are off until you choose them.

- **Offline:** switch packs on per world under pause > Mods. A change takes effect the next time the world loads.
- **Hosting:** on the main menu, open **Play World** and press **Custom Game**. The "Custom Multiplayer Game" window has a "Script packs" section, where you pick the packs and the game mode to start with. It remembers what you hosted with last. A game started with the game's own Host button runs no packs.
- **Game modes:** one runs at a time. The host switches it under pause > Mods, or with `mode <name>` and `mode none` in the console (F6), offline and in hosted games. While one runs, players' cheats are off.

A pack made for WobblyScript 1.0 or 1.1 doesn't run in 1.2.0 or newer. The reason is shown, and you can untick the pack. Look for a newer version of it. Tag and Vote Kick come with WobblyScript and are up to date.

### What was tested

1.3.0 was tested on game version 1.2. Test programs moved the players; nobody sat at the controls.

- On Steam, with a vanilla player on a second PC who joined by IP address: they got the time left in banners, map icons and names were hidden and came back, a sign built with `world.pieces` appeared on their PC too, and they ended up at the wheel of a vehicle changed with `keep_speed`. How the speed carried over was watched on their screen at low speed only.
- On PC Game Pass, on one PC: traffic off and back on, the clock on the toolkit's display, and a vehicle change that kept its speed.
- A short race changed between land, sea and air vehicles and back, and the checkpoint sound played on the vanilla player's PC.

Not tried with a vanilla player: how light columns look, turning the traffic off, and joining through a Steam lobby, the Crossplay exe or PC Game Pass.

1.2.0 was tested on game version 1.2. Test programs moved the players; nobody sat at the controls.

**On Steam, with a joined player:** one PC hosted and a second PC joined. The second PC had no ModdingToolkit and none of our mods, but it did run BepInEx with our small test plugin. It joined by IP address over a direct connection on the local network, not through a lobby.

These passed with the finished version:

- Status lines for everyone (`players.status`) and for one player (`player:status`). The joined player saw each new text as a banner, and after leaving and coming back saw the current one once the world had loaded.
- Moving players to places and holding them there, also when they were lying down, running or sitting in a car, and again after they had died.
- A game mode started by a script.
- A joined player pushed one spawned ball into a goal and carried another one in. The area noticed both.
- A player who joined in the middle of a ball game was put in a team and brought to its start.

These passed with test versions from the last days before it:

- Tag with a joined player: tagging in both directions, and the winner's banner.
- Votes with Vote Kick; [its own section](#vote-kick) has the details.
- Putting players into cars, boats and planes, also far away, and changing the car under a driver.
- A camera view and a camera shake set by a script, on the joined PC.
- Spawned things appeared, moved and went away, also for a player who joined later.
- A spawned flag, ball and number board came back after they were removed (`respawn = true`).
- The hour and weather that a game mode set went back when it ended.
- Packs stopped and started again when the host changed from the island to Space and back.
- What a pack saved for the world and the host was there after closing the world and hosting it again.
- `ws data <pack> reset` removed one player's saved values, and `reset world` the world's.
- A race in karts: held at the start, laps counted, the winner's banner, a camera view and back, and the mode ending. The test put the joined player's kart at each checkpoint.

**On PC Game Pass, on one PC, with nobody joined:** the finished version loaded, hosted a game with packs and ran Tag with two and with four split-screen players. Scripts heard when a player died and came back, and changed the car under a driver. In a slightly older test version, all 213 kinds of things could be spawned, and the hour went back when a game mode ended.

**Updating from 1.1.1**, on Steam: the settings and the ticked packs stayed. A pack made for 1.1 was refused, and the reason was shown in the log.

**Map editing**, on Steam: Build Mode and Map Overlay 0.3.0 worked as before with WobblyScript 1.2.0 installed, also next to a pack that fails. Worlds made with their versions 0.2.0 and 0.3.0 still opened.

If a pack takes more than 10 seconds to load, which no pack is known to do, it is refused, and the game can freeze once more right after: up to about 12 seconds in our tests.

No test in the game has covered these yet:

- game versions older than 1.2
- any joined player with PC Game Pass on either side: joining a Game Pass host, or joining from Game Pass
- on PC Game Pass: saving, a trip to Space, and whether status lines, camera views and camera shakes show on the screen
- saved player values (`player.data`) for a friend with a Steam or Epic account. A player who joined by IP address started again without them, as described under [Saving](#saving)
- joining through a Steam or Xbox lobby or invite, which is how friends join
- a second PC with no mod loader at all
- playing over the internet
- the Crossplay exe
- a new day with a joined player
- a round steered by people
- more than one joined PC, more than four players, and joining in the middle of a Tag round. Only automated checks outside the game cover those.

If one of them goes wrong for you, please [open an issue](https://github.com/Wobbly-CWAN/WobblyScript/issues).

## Tag

Tag comes inside WobblyScript, so there's nothing to copy. Like every pack, it's off until you choose it.

- **Hosting:** pick "Tag" under "Starting game mode" in the Custom Multiplayer Game window. That ticks the pack too, and its settings sit under the pack's row.
- **Offline:** switch the pack on under pause > Mods and load the world again. Its settings are on the same page. Then pick the mode there or type `mode tag`. You need a second, split-screen player. `mode none` ends the game.
- **In a game you already host:** if Tag was ticked when you started it, pick the mode under pause > Mods or type `mode tag`. Otherwise start the game again.

One player turns green, loses their outfit for the time being and is "it". Touch someone and they're "it" instead. When the round ends, whoever was free the longest wins.

- A round starts with 2 players. From 7 players two are "it", from 13 three. The game's own limit is 4 players; [Host Tools](https://github.com/Wobbly-CWAN/HostTools) raises it to 16.
- Nobody can be tagged for the first 5 seconds. A new "it" waits 3 seconds, and the one who passed it on is safe for 5.
- You're in reach at about 1.2 m from body to body, an arm's length, or 3 m when you sit in a vehicle. An "it" has to be on foot and awake.
- You score a point for every second you aren't "it". Time spent dead, away or out of play doesn't count. 15 seconds pass between rounds.
- An "it" who leaves, has no character (in an arcade machine, say) or stays dead for 15 seconds hands the role to someone else. Someone who joins mid-round starts with 0 points and is safe for 5 seconds.
- With a play area on, anyone outside it for 8 seconds is brought back, up to 3 times a round. After that they're out until they walk back in; an "it" who stays out for 15 seconds hands the role to someone else.
- "Gather everyone" brings the players to the host before the first round, and again after a round stopped for lack of players. The host needs open ground around them; without it nobody is moved and there is no play area. The play area is centred on that spot, so turning gathering off turns the area off too.

| Setting | Values | Default |
|---|---|---|
| Round length | 2, 3, 5 or 10 minutes | 3 |
| Play area | off, or a circle that reaches 40, 80 or 160 m from the start | 80 m |
| Gather everyone at the start | on, off | on |
| "It" plays without an outfit | on, off | on |

A changed round length or play area counts from the next round; gathering and the outfit setting from the next time the mode starts.

Clothes don't turn green, so whoever is "it" plays without their outfit and gets it back when someone else is "it" or the game ends. Gadgets you wear (a jetpack, moon boots) go with it; while you wear a parachute you keep your whole outfit. Your saved outfit isn't touched, with one exception we know of: if an ice cream scoop lands on your head or a mission dresses you while you're "it", the game saves what you wear at that moment. Pick your outfit again at a wardrobe; nothing you unlocked is lost. The "It plays without an outfit" setting turns all of this off. The messages at the top left of the screen name who's "it". Vanilla players see the green, the outfit coming off and the messages too. A copy of the pack in `CWAN/scripts/tag/` takes its place, unless it was made for an older WobblyScript.

## Vote Kick

Vote Kick comes inside WobblyScript. It lets the players vote someone out of a hosted custom game, and it needs [Host Tools](https://github.com/Wobbly-CWAN/HostTools) 0.4.0 or newer on the host's PC. Without Host Tools it isn't listed. The window says "Vote Kick needs Host Tools." instead. One known limit: if Vote Kick is ticked and Host Tools is removed later, the feed gets a line each game and there is no box to untick.

**Vanilla players** see every vote banner and vote with the emote wheel: thumbs up is yes, thumbs down is no. They have no console, so they can't type `votekick`: they start a vote with two thumbs down, unless the host picks "Host only". A vote by emote is answered with the banner "Your vote counted."

The pack is off until the host ticks it in the Custom Multiplayer Game window and allows "Kick joined players (they can come back)". The answer is remembered for this pack on this PC, updates included.

- `cmd votekick <name>` starts a vote (F6). `cmd yes` and `cmd no` answer; a split-screen player adds `p2`, `p3` or `p4`. The host can end a vote with `cmd votecancel`, which starts the same waits as a failed vote.
- With two thumbs down: stand within 3 m of the player and give two thumbs down within 6 seconds.
- Every PC has one vote, whoever on it answered last. The PC being voted on has none. Saying nothing counts as no, and starting a vote doesn't vote for you.
- The host's own players can't be voted out. Voting out a PC's first player takes everyone on that PC.
- The voted-out player is told so and can join again. Nobody is banned.
- With one vote per PC, in a game on two PCs only the host's PC could out-vote the other, and the host can kick anyway; from three PCs it takes a majority.
- After a failed vote the one who started it waits 5 minutes, the same target is safe for 10, and any new vote waits 30 seconds.
- Banners: one when the vote starts, the running tally every 5 seconds while it runs, and the result. A banner shows for about 3 seconds. All packs share the banner queue, so with another chatty pack running a banner can come late.

| Setting | Values | Default |
|---|---|---|
| Who can start a vote | host only; anyone (two thumbs down) | anyone (two thumbs down) |
| Votes needed | more than half, two thirds, everyone else | two thirds |
| Smallest game that can vote | 3, 4, 5 or 6 players | 4 |
| Time to vote | 20, 30, 45 or 60 seconds | 30 s |
| Voting out a split-screen guest removes | only the guest, their whole PC | only the guest |

On a PC Game Pass host a single split-screen guest can't be removed, and the pack says so.

**What was tested:** votes ran in the game between two PCs on Steam, with Host Tools 0.4.0 on the host. The joined PC had no ModdingToolkit and none of our mods, but it did run our small test plugin.

- The host started votes with `cmd votekick`. The joined PC showed the question, the running tally and the result.
- A joined player was voted out and could join again. A vote that nobody answered failed, and the host could cancel one.
- The waits after a failed or cancelled vote held, also after the player had left and come back.
- A thumbs up from the joined PC counted, and the vote removed only that PC's split-screen guest. This used a slightly changed copy of the pack, because with two PCs the joined PC has no vote about its own guest.
- Two thumbs down from the joined PC next to one of the host's players got the answer that the host's players can't be voted out.
- A vote during a round of Tag: both results were shown.

On PC Game Pass the pack was listed, could be allowed and refused a vote against the host's own player. No vote has run there with a joined player.

Not tested in the game: a person using the emote wheel (the test plugin played the emotes), a vote that two thumbs down really start, and a game with three or more PCs.

What each Host Tools call does for vanilla players is on [its script calls page](https://github.com/Wobbly-CWAN/HostTools/blob/main/docs/script-calls.md).

## Example packs

[docs/examples/](docs/examples/) has three small packs to read and copy. They aren't built into the mod, and each file explains itself in comments. They pass their tests outside the game; none has been run in a game yet.

| Pack | What it does | Ticks it asks for |
|---|---|---|
| [checkpoint-dash](docs/examples/checkpoint-dash/server/main.lua) | A race through flags. The host walks the course and types `cmd gate` at each checkpoint, then starts the mode. A player who respawns is taken back to their last gate. | `world.spawn` |
| [king-of-the-hill](docs/examples/king-of-the-hill/server/main.lua) | A point for every second you stand in the circle alone. The hill moves every minute, and 60 points win. | `world.spawn` |
| [prop-storm](docs/examples/prop-storm/server/main.lua) | While the weather is a storm, beach balls fall around everyone and cameras shake. It doesn't start the storm itself. | `world.spawn`, `players.control` |

The podium for the end of a game is `utilities.podium` in [WobblyScript-Utilities](https://github.com/Wobbly-CWAN/WobblyScript-Utilities), a separate mod.

To try one, copy its whole folder into `CWAN/scripts/` in the game folder, so you get `CWAN/scripts/checkpoint-dash/wobblyscript.json`. Then switch the pack on as in [Running packs](#running-packs) and tick what it asks for.

## Writing a pack

A pack is a folder `CWAN/scripts/<id>/` with a manifest, `wobblyscript.json`, next to a `server/main.lua`. You can split your script into more files, in `server/` or `shared/`, and load them with [require](#require).

```json
{
  "id": "party",
  "name": "Party Pack",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "modes": [ { "id": "round", "name": "Round" } ]
}
```

The `id` has to be the folder's name. `modes` lists the game modes the pack registers with `modes.register`. The host window opens before any script has run, so it can only offer what the manifest declares. A mode that `main.lua` doesn't register is logged as a warning. Registering one that `modes` doesn't list is an error.

### Scripts and game modes

`main.lua` runs once when the pack loads. What you connect and start there lasts as long as the pack is on. A game mode registers itself there too, and does its work in `on_start`.

```lua
-- server/main.lua
players.joined:connect(function(player)        -- also runs for everyone who is here already
  players.banner("Hi " .. player.name .. "!")
end)
players.left:connect(function(player) print(player.name .. " left") end)

modes.register{
  on_start = function()
    local seconds, ticker = 0
    ticker = task.every(1, function()
      seconds = seconds + 1
      if seconds == 3 then
        players.banner("Three seconds in")
        ticker:cancel()
      end
    end)
  end,
  on_stop = function() print("round over") end,
}
```

A mode runs while it's the active one, and the timers, connections and tasks it made end with it. `on_start` can refuse by returning `false` and why, also after a wait (in a pack that says `"wobblyscript": "1.3"`). A pack with several modes says which one it registers with `id = "..."`. `modes.stop("Red wins")` ends the running mode.

### What a game mode says about itself

These fields of a mode in `modes` are new in 1.3.0. All are optional. A pack that uses them says `"wobblyscript": "1.3"`. Other scripts on the host read them with `modes.all()`; vanilla players see none of it, and the game runs for them as before.

```json
{
  "id": "racing",
  "name": "Racing",
  "version": "0.1.0",
  "wobblyscript": "1.3",
  "modes": [ {
    "id": "race",
    "name": "Race",
    "short_name": "RACE",
    "players": { "from": 1, "to": 16 },
    "without_map": false,
    "needs": [
      { "tag": "start", "kind": "marker_start", "numbered": true, "inside": "track", "about": "Where racers begin",
        "values": [ { "name": "vehicle", "type": "text", "default": "jeep", "about": "What they drive" } ] },
      { "tag": "checkpoint", "part": "area", "least": 2, "numbered": true },
      { "tag": "track", "part": "area" },
      { "tag": "podium", "least": 0, "most": 1 }
    ],
    "maps": [
      { "id": "harbour", "name": "Harbour", "short_name": "HARBOUR", "players": { "from": 2, "to": 8 },
        "world": "island", "game": [ "1.2" ] }
    ]
  } ]
}
```

```lua
-- server/main.lua
modes.register{ on_start = function(options)
  print("racing at " .. (options.map or "the host's choice"))
end }
```

| Field | What it says | Form | If you leave it out |
|---|---|---|---|
| `short_name` | a short form of the name, for tight places | 1 to 16 characters | nil |
| `players` | how many players the mode is made for | `from`, `to` or both, 1 to 16 | any number |
| `without_map` | the mode can be played with no map | `true` or `false` | `false` |
| `needs` | what a map has to have for this mode | up to 32 entries | nil |
| `maps` | the maps your pack brings along | up to 16 entries | nil |

Each entry of `needs` has exactly one of `tag` (a tag that things on the map carry) or `name` (the name of one thing). The rest is optional:

- `part`: which part of the thing you mean, such as `"area"`.
- `least`: how many there must be. 1 if you leave it out, 0 for something the map may do without.
- `most`: at most how many there may be, 1 to 100 and not below `least`.
- `numbered`: `true` when the things are numbered 1, 2, 3 without a gap or a double, such as checkpoints. The number is the thing's `index` value if it has one, else its marker's Number.
- `inside`: the tag of an area that these things have to stand in.
- `kind`: what sort of thing it is, such as `"marker_start"`.
- `about`: one line that tells a map maker what it's for.
- `values`: up to 16 values the thing carries, each with a `name` (letters, digits and `_`), a `type` (`text`, `number` or `toggle`), and if you like a `default` and an `about`.

WobblyScript checks the form of these entries and nothing else. It doesn't look whether a map has them, so your mode checks that when it starts.

Build Mode, which map makers use, allows shorter texts than the manifest does. A tag there has up to 24 characters, a thing's name up to 40, a value's name up to 24, a text value up to 60, and a thing has at most 16 values. A pack that asks for more asks for something nobody can enter.

#### Maps

`maps` lists the maps your pack comes with, so that a vote or a menu can offer them before your mode runs. Each map has an `id` (up to 32 of `a-z`, `0-9` and `_`, each once per mode) and a `name` (1 to 32 characters). It can also have a `short_name` (up to 16), `players` as above, a `world` such as `"island"`, and `game`, a list of the starts of the game versions you checked it on.

```json
"maps": [
  { "id": "harbour", "name": "Harbour", "short_name": "HARBOUR", "players": { "from": 2, "to": 8 }, "world": "island", "game": [ "1.2" ] },
  { "id": "hills", "name": "Hill climb" }
]
```

WobblyScript doesn't load a map, and doesn't hide one for another world or game version. Your mode gets the id in `on_start` when a script passes it to `modes.start`. `modes.start` passes on any text of 1 to 80 characters, so refuse a map you don't know with `return false, "why"`. Vanilla players play whatever your mode builds with the game's own things.

### Coming from 1.1

A pack for 1.2.0 says `"wobblyscript": "1.2"` in its manifest. Many names and forms changed: [CHANGELOG.md](CHANGELOG.md) lists them, and [the page about the change](https://wobbly-cwan.github.io/mod-development/reference/wobblyscript/lua/from-1.1.html) goes through them. A pack that still uses an old library name, such as `timer.after`, doesn't start. The reason names the file, the line and what to write now. Old methods, such as `player:position()`, and old arguments give an error when the call runs.

### The core API

Every call, event and value is in [docs/script-calls.md](docs/script-calls.md). They work with vanilla players, except where it says modkit-only. [Vanilla players](docs/players-without-mods.md) says what they see. In short:

- `print` and `warn`, `time.now`, `task`, `settings`, `commands`, `require` and `use`
- `players` and each `player`: moving, holding, driving, the camera, looks and banners
- `modes`, `world` (spawning, hour of day, weather, which map) and `areas`
- the values `position` and `color`, and saving with `storage` and `player.data`

A banner has room for about four lines of 25 characters; the rest of a longer text isn't seen. It shows for a few seconds, one at a time, at most one every 4 s to everyone (`players.banner`) and one every 4 s to each player (`player:banner`). The two queues are separate, so a pack that uses both can fill a player's screen faster than it empties. The same text to the same target is refused for 10 s. With `{ replace = "key" }` a banner of yours that is still waiting under that key is replaced, and the text may repeat. A banner you sent just before your mode ended still shows.

`players.status(text)` and `player:status(text)` keep a line of text on screens until you change it. Vanilla players see each change as a banner.

The host's settings for your pack are declared in the manifest, at most 12:

```json
"settings": [
  { "id": "minutes", "name": "Round length", "type": "choice", "values": ["2", "5"], "labels": ["2 min", "5 min"], "default": "2" },
  { "id": "gather", "name": "Gather everyone", "type": "toggle", "default": true }
]
```

A `number` setting is a slider, with whole numbers for `min`, `max`, `default` and, if you like, `step`:

```json
"settings": [
  { "id": "laps", "name": "Laps", "type": "number", "min": 1, "max": 10, "default": 3 }
]
```

`settings.gather` is a boolean for a `toggle`, `settings.minutes` a string for a `choice`, and `settings.laps` a number. An id is a Lua name: letters, digits and `_`. Each PC stores what its host chose, so a `default` you change later doesn't reach PCs that already stored the old one; use a new `id` if it has to.

Two things to watch for with players:

- Key your own tables by `player.id`. Names can repeat and change hands.
- `players.joined` also runs for everyone who is there when you connect, so adding a player twice should do no harm. Somebody who is still loading isn't counted yet: the event comes when they appear.

### require

`require("shared/util")` runs a file of your pack once and gives you what it returned (`true` if it returned nothing). Write the path without `.lua`. Only your own `server/` files and `shared/` are there, and the entry file can't be required.

```lua
-- shared/scores.lua
local scores = {}
return {
  add = function(player) scores[player.id] = (scores[player.id] or 0) + 1 end,
  of = function(player) return scores[player.id] or 0 end,
}
```

```lua
-- server/main.lua
local scores = require("shared/scores")

players.joined:connect(function(player)
  scores.add(player)
  print(player.name .. " has " .. scores.of(player))
end)
```

A required file can't pause, so no `task.wait` at its top level, and it runs on the time and budget of whoever called it: keep it under the 100 ms a call gets. Files can require each other 8 deep, and a cycle is an error.

### Tasks

`task.spawn(fn)` queues a function, `task.delay(seconds, fn)` runs one later, and `task.every(seconds, fn)` runs one again and again. Each gives you a task, and `task:cancel()` stops it. `task.wait(seconds)` pauses the function that calls it, also in an event's function or a command.

```lua
-- server/main.lua
task.spawn(function()
  for i = 3, 1, -1 do
    players.banner(tostring(i))
    task.wait(1)
  end
  print("go")
end)
```

The three numbers show about 4 seconds apart, not 1: banners to everyone are at least 4 s apart, and the later ones wait their turn.

`task.wait` doesn't work at the top of a required file, in `on_stop` or in a coroutine your script made. A pack can have 256 functions waiting at once.

### Commands

`commands.register` adds a command players type in the console (F6) as `cmd <id> [words]`. `cmd` alone lists what you can run.

```json
{
  "id": "games",
  "name": "Games",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "modes": [ { "id": "race", "name": "Race" } ]
}
```

```lua
-- server/main.lua
commands.register{
  id = "say",
  help = "Shows your words to everyone",
  who = "everyone",
  run = function(player, args)
    players.banner(player.name .. ": " .. table.concat(args, " "))
  end,
}

commands.register{
  id = "flag",
  help = "Drops the flag (host, during a race)",
  mode = "race",
  run = function(player) return player.name .. " dropped the flag" end,
}

modes.register{ on_start = function() print("race on") end }
```

- What `run` returns answers who typed the command: a text, or `false` and why it didn't work.
- `who` is `"host"` (the default) or `"everyone"`. `"host"` means the host's first player.
- With `mode`, the command only works while that mode of your pack is on.
- `args` holds the words after the name, up to 16 of 200 characters. `"two words"` in quotes is one.
- The console takes a trailing `p1` to `p4` (which split-screen player is typing) and `confirm` off the line. Quote them to pass them as words.
- When two packs have the same name, it's `cmd <pack>:<name>`.
- A joined player's next command to your pack is refused while their last one is still waiting to run. Their whole line is at most 300 characters.
- Connect events at the top of `main.lua` or in `on_start`, not inside a command: a command that connects each time piles up connections, whoever types it.
- Each player has half a second between commands. What goes wrong in a joined player's command, or in a task it started, doesn't count against your pack; after three commands that run out of time, memory or stack, or ten slow module calls, in a minute that player is refused for a minute. A Lua error alone doesn't count. A `task.every` or connection it started counts as usual. Joined players' commands together can have 128 functions waiting and 128 timers.
- Vanilla players have no console, so don't make the game depend on a command. [Vanilla players](docs/players-without-mods.md) says what they see and can't do.

### Permissions

A pack that spawns things, moves players about or changes the weather says so in its manifest's `permissions`:

```json
"permissions": [ "world.spawn", "players.control", "world.weather" ]
```

The host sees one checkbox for each, "Allow &lt;pack name&gt;: &lt;label&gt;", in the Custom Multiplayer Game window and on the world's page under pause > Mods. The answer is remembered on that PC and can be taken back while the pack runs.

| Permission | What the checkbox says | What it covers |
|---|---|---|
| `world.spawn` | spawn props and vehicles (some, like potions, affect players) | `world.spawn`, `object:teleport`, `object:anchor`, `object:release`, `player:drive` |
| `players.control` | move, hold and respawn players, put them in vehicles, and change their view | `player:drive`, `player:respawn`, `player:anchor`, `player:shake`, `player:set_camera` |
| `world.weather` | change the time of day and the weather, and start new days | `world.set_hour`, `world.set_weather` |
| `modes.start` | start and end game modes, also those of other packs | `modes.start` |

`player:drive` needs both `players.control` and `world.spawn`. `player:teleport` and `players.teleport` need no permission. Without the tick the pack still loads. The call fails with `not allowed`, and the log says whether the manifest or the host is missing it. A module of another mod can't use any of WobblyScript's own names for its own permission.

### Spawning things

`world.spawn(kind, position, options)` puts a prop or a vehicle into the world. This pack drops a beach ball about 3 m from the host. Nothing appears in a place where somebody stands, so leave some room. The `done` option then gets `blocked`; this pack doesn't use it, so the script wouldn't notice.

```json
{
  "id": "party",
  "name": "Party Pack",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "permissions": [ "world.spawn" ],
  "modes": [ { "id": "ball", "name": "Ball" } ]
}
```

```lua
-- server/main.lua
modes.register{ on_start = function()
  local position = players.all()[1].position
  if not position then return false, "the host has no body" end
  local ball, why = world.spawn("beach_ball", position:offset(3, 1, 0))
  if not ball then print("no ball: " .. why) end
end }
```

The handle isn't valid until the game has put the thing down, and the `done` option says when. What a mode spawns is removed when it ends. A pack can have 150 things at once (32 of them vehicles), and all packs together 300 (48 vehicles). It can spawn 32 at once, then 10 a second. `object:teleport`, `object:anchor`, `object:release` and `object:remove` act on what you spawned, and `object.gone` tells you when it's gone. With `anchored = true` nobody can push a prop away. With `respawn = true` a thing comes back when the game takes it away, which it does far from every player. One known limit: when everybody leaves a place and somebody is back within a few seconds, a thing spawned there at once can vanish again. With `respawn = true` it comes back, but friends may see a second copy that stays until they join again. Waiting before you spawn makes this less likely. In our tests the place was usually ready again 1 to 2 seconds after somebody came back, on a slow PC after 8 to 10 seconds, and once after 35. The [script calls](docs/script-calls.md) have the rest.

There are 216 kinds, 131 props, 4 number boards and 81 vehicles: the [Kinds you can spawn](docs/spawn-ids.md) page lists them, and `ws spawnables` shows what your game version has. They come from the Sandbox's catalog, with things left out on purpose: money bags (the fish among them), things that unlock something or write to a player's save, the things a mission or a job asks for, vases that can drop a museum artifact and potions that can give one, the potion sack (which potions it hands out isn't checked), and a few the toolkit can't hold.

### Areas

`areas.circle(position, radius)` and `areas.box(position, width, height, depth)` make a place on the map that only your pack knows about. The position of a box is the middle of its floor. `area.entered` and `area.left` tell you which players came and went, and `area.object_entered` and `area.object_left` do it for props and number boards that your pack spawned. `area:players()` and `area:contains(target)` ask at any moment. A player counts by the middle of their body. Nobody sees an area, so mark it with something in the world, a spawned flag for instance. A pack can have 128.

### Events

Every event is connected with `:connect(fn)` or `:once(fn)`. Both give you a connection, and `connection:disconnect()` ends it.

| Event | When |
|---|---|
| `players.joined`, `players.left` | a player appeared or left |
| `players.died`, `players.respawned` | a player died, or has a new body |
| `players.seated`, `players.unseated` | a player sat down or got up |
| `area.entered`, `area.left` | a player came into or left one of your areas |
| `area.object_entered`, `area.object_left` | something your pack spawned came into or left one of your areas |
| `object.gone` | something your pack spawned is gone: removed, stopped, lost or replaced by `player:drive` |
| `modes.ended` | a game mode ended or didn't start |

A player has the player events for that player alone, like `player.died`.

A timer or connection that fails 5 times in a row is stopped. For an event about a player, that counts for each player by themselves, and it stops for everyone only when it fails for one player after another.

### Which map

`world.map` is `"island"`, `"space"`, `"arcade_lobby"`, `"arcade"`, `"empty"` (the game's empty world, with ModdingToolkit 0.9.0 or newer) or `"other"` (a map this version doesn't know). It needs no permission and can be read while the pack loads. It never changes while a pack runs: when the host changes the map, every pack stops and starts again on the new one. A mode that only works on one map says so itself:

```json
{
  "id": "beachday",
  "name": "Beach Day",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "modes": [ { "id": "beach", "name": "Beach" } ]
}
```

```lua
-- server/main.lua
modes.register{
  on_start = function()
    if world.map ~= "island" then return false, "this game is for the island" end
  end,
}
```

### Time and weather

`world.hour` and `world.weather` are values you read, `world.weathers()` lists this version's weather ids, and `world.set_hour` and `world.set_weather` change them for everybody (permission `world.weather`). Both are kept in the world's save, like the game's own.

What a game mode sets goes back by itself when the mode ends, unless somebody else changed it since. With `{ keep = true }` it stays. While a mode holds a change, the game saves the value from before it.

`world.set_traffic(false)` sends the game's own cars away until your mode ends, and then they come back. It needs no permission. Vanilla players see the cars disappear and return too.

A new day resets daily missions. A new day starts when the clock passes midnight, by itself or because you set an hour from 0:00 to 6:00 while it was between 6:00 and midnight, or when everybody sleeps. Turning the clock back never starts one, and neither does putting it back when a mode ends or with `world.set_hour(nil)`. There is no limit on how often a script starts a new day: the host allows or refuses it with the `world.weather` permission.

### Saving

`storage.get`, `storage.set` and `storage.remove` keep values with the world on the host's PC. `player.data` does the same for one person, so their values are there when they come back. A value can be text, a number, true or false, a table, a position or a colour. In the game's empty world nothing is saved: values last until you leave it, and the ones saved on the island aren't there.

The saved file holds no names. It keeps a code made from the account and the day the person was last there, so it does show who has played in the world. A joined player is recognised only when the game gives the host their Steam or Epic account; nobody has tried that in a game yet. Others, such as players who joined by IP address, are not, and in the arcade nothing is saved: those values last until the pack stops. One person's values can take 262,144 characters, and all of a pack's in one world 8,388,608. The host can look at and remove what was saved with `ws data`, see [Dev mode](#dev-mode). `ws data <pack> prune <days>` doesn't count somebody who is still loading as here.

### Modules from other mods

A mod can offer a module. List it in the manifest's `uses` with the major version you were written for, and get it with `use(name)`. A name the manifest doesn't list is an error.

**Modules you can do without.** List them under `optional` instead. A name can't be in both lists. The pack loads either way, and `use` answers `nil` and why: the module isn't installed, the host didn't allow its permission, or the permission is missing from `permissions`.

Some modules ask for a permission only for single calls. Without it such a call answers `not allowed`, and the pack loads anyway.

Other modules need the host's permission for all of their calls. Then your pack also lists the permission in `permissions` (the module's mod says its name), or it doesn't load. The host approves it once per PC, in the host window or on the world's page. The host can take it back while you run: calls then fail and events stop.

```json
{
  "id": "moderator",
  "name": "Moderator",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "uses": { "mymod.admin": 1 },
  "permissions": [ "mymod.admin.manage" ]
}
```

```lua
-- server/main.lua
local admin = use("mymod.admin")

admin.frozen:connect(function(who) print(who.name .. " is frozen") end)
for _, player in ipairs(players.all()) do
  if not player.is_host then admin.freeze(player) end
end
```

`mymod.admin` is made up: the names, functions and events are whatever the other mod registers. `ws modules` lists the ones installed. A module can hand you handles to its own objects (they print as `vehicle#12`); all you can do is keep one, compare it and give it back.

`player:has_permission("some.capability")` is true only when the player definitely has it. A pack can ask about 32 different names.

#### Offering a module (for mod authors)

Register from your plugin's `Awake`, with `[BepInDependency("cwan.wobblyscript")]`:

```csharp
var admin = ScriptModules.Register(this, "mymod.admin", 1,
    grant: "mymod.admin.manage", grantLabel: "Freeze players");
admin.Function("freeze", call => Freeze(call.Args.Player(0)));
admin.Event("frozen");
// later: admin.Raise("frozen", ScriptValue.Of(player));
```

A mod that works without WobblyScript makes the dependency soft. Declare it with `SoftDependency`, keep every line that names a WobblyScript type in one class, and reach that class through a method marked `NoInlining`, only when the assembly is loaded:

```csharp
[BepInDependency("cwan.wobblyscript", BepInDependency.DependencyFlags.SoftDependency)]
public class MyPlugin : BaseUnityPlugin
{
    void Awake()
    {
        if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "WobblyScript")) OfferScripts();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void OfferScripts() => MyScriptModules.Register(this);
}
```

A module can also offer functions written in Lua. `source` is a file that returns the function:

```csharp
var tools = ScriptModules.Register(this, "mymod.tools", 1);
tools.LuaFunction("countdown", "return function(seconds) for i = seconds, 1, -1 do players.banner(tostring(i)) task.wait(1) end end");
```

It runs inside the script that uses the module, with that script's permissions, limits, settings and storage, and it can use `task.wait`. The files have globals of their own. An error in one starts with the script's line: `server/main.lua:12: in mymod.tools.countdown: mymod.tools/countdown.lua:1: ...`. One difference: `s:upper()` and other method calls on strings go through the script's own `string` table, so write `string.upper(s)` where that matters. A module that needs a permission for all calls can't have Lua functions, and a module has at most 16.

`Register` never throws; check `Registered` and `Problem`. A function's arguments and results are copies, and it runs on the game's main thread: a call over 50 ms is reported, and ten in a minute fault the pack. `call.Require(capability)` is false, and the script gets "not allowed", when it acts for a player who doesn't have the capability: return then. Never offer file, network or process access, reflection, running code or giving permissions. The XML docs cover handles (`ScriptHandles.Kind`), things and parts, script functions, undo (`OnEnd`, `Quota`) and per-pack state. To run Lua against your module without the game, import `testing/WobblyScript.Testing.props` into a test project.

#### Starting a game mode from a mod

A mod can list the installed game modes, start one and stop it, with `ScriptModes`. Your plugin declares `[BepInDependency("cwan.wobblyscript")]` and calls it from the game's main thread.

```csharp
ScriptModes.Ended += end =>
{
    if (end.Id == "race:race" && (end.How == "refused" || end.How == "failed"))
        Logger.LogInfo("Race didn't start: " + end.Why);
};

// This player has to be allowed to change the host's rules: ask first.
if (canChangeHostRules && !ScriptModes.Start(this, "race:race", "file:Harbour", out var whyNot))
    Logger.LogInfo(whyNot);
```

| Member | What it does |
|---|---|
| `All` | every mode of every installed pack, by name, also of packs that are off. `IsOn`: its pack runs in this world, so it can be started |
| `Running` | the mode that runs, or null |
| `Start(mod, id, map, out whyNot)` | asks for a mode. `map` is what the script gets as `options.map`, or null |
| `Stop(mod, why)` | ends the mode that runs and takes back an accepted start |
| `Ended` | a mode ended or didn't start, whoever asked: `Id`, `Name`, `Map`, `How`, `Why` |
| `Changed` | a mode started or ended, a pack loaded or stopped, or the list of packs is different |

**Who may.** Only the host can start and stop. WobblyScript can't tell which player pressed your button, so ask your own check first, such as `CanChangeHostRules`. What the host allowed a pack to do still counts: a pack that loads maps without that permission hears "not allowed", whoever started it.

**`true` means accepted.** The mode is switched on in the next update. After that it shows up as `Running`, or `Ended` comes for it. `Running` begins when the mode is switched on, up to two frames before its `on_start` and before its map is built, so keep listening to `Ended`. The mode that already runs is refused, also with another map: call `Stop` first, in the same frame is fine.

| `How` | When |
|---|---|
| `refused` | it didn't start: `on_start` answered `false, "why"`, the pack was gone, another choice came first, or `Stop` took it back |
| `failed` | `on_start` ran into an error, or the pack was stopped for using too much |
| `finished` | the script called `modes.stop("why")` |
| `switched` | another mode was chosen |
| `stopped` | by `Stop`, the console or the Mods window, or the world was left |

A script error after `on_start`, in a timer or an event, doesn't end the mode, so no `Ended` comes. A pack that refuses after a wait has to say `"wobblyscript": "1.3"`.

### Limits and faults

- One call gets 2,000,000 instructions, 64 MB of allocations and 100 ms per frame (250 ms for a pack's main chunk and a mode's `on_start`), and recursion has a stack limit. Going over aborts it. The time is looked at before every instruction, so a call is cut at the first one after its time is up; a single instruction or built-in call that is slow by itself still runs to its end first. A long handler pauses every 50,000 instructions and goes on in the next frame.
- An error ends the function that made it, never the pack. `ws errors` lists them.
- Three aborts within a minute fault the pack. A call that runs out of time after fewer than 10,000 instructions counts as a stall of the PC, not as an abort: it's still cut off, and ten stalls within a minute fault the pack. It stays off until you go back to the main menu, even if the world reloads.
- Some steps work through everything they are given: comparing two long strings, using one as a table key, and `#t`, which is counted again after every new entry. So `t[#t + 1] = v` and `table.insert(t, v)` get slower as a list grows (building a list of 2,000 that way takes about half of a call's 100 ms, and at 3,000 the call can be cut). For long lists keep your own count: `n = n + 1; t[n] = v`.
- A pack can write 100 log lines at once, then 20 a second. Lines over that are dropped, and the log says how many. A line is cut at 500 characters.
- A pack is at most 64 files and 1 MB, a file at most 256 KB.
- `load`, `dofile`, `io`, `os` and `package` aren't there. MoonSharp's own `string.startsWith`, `endsWith` and `contains` aren't either: calling one fails with "attempt to call a nil value". Use `s:sub(1, #p) == p`, `s:sub(-#p) == p` (for a `p` that isn't empty) and `s:find(p, 1, true) ~= nil`. See `docs/lua-builtins.md` for every builtin.

### Completion in your editor

[docs/script-calls.lua](docs/script-calls.lua) describes every call for editors that use the Lua language server, such as VS Code with the Lua extension. Each release has it as `WobblyScript.lua`. Put the file anywhere, add its path to `Lua.workspace.library`, and set `Lua.runtime.version` to `Lua 5.2`. Your editor then suggests names and marks typos. It doesn't cover the calls of other mods.

### Dev mode

Set `DevMode = true` under `[Dev]` in WobblyScript's config file. Then:

- Packs in `CWAN/scripts-dev/` are loaded too, and a pack there wins over one with the same id in `CWAN/scripts/`.
- The picked packs' files are checked once a second. When a change has stayed the same for a second, all packs reload: `on_stop` runs, faults are forgotten and the mode is `none`. A permission you took back stays taken back.
- `ws reload` does that at once. `ws run <pack> <lua>` runs a line of Lua in a running pack, with that pack's limits; its errors count like any other. What it made lasts until the next `ws run`.
- A reload restarts the packs the world started with, so a new pack needs the world loaded again. If you switch `DevMode` on in a running world, the `scripts-dev` copies load at the next edit or `ws reload`.

Every `"` on a `ws run` line needs its partner, also inside a `'...'` string.

`ws` is for the host's first player only, and `ws run` acts for that player. The console reads a last word `p2`, `p3` or `p4` as "typed by that player" and refuses the line. If your Lua really ends in such a name, put a `;` after it.

These work without dev mode, for the host:

| Command | Shows |
|---|---|
| `ws list` | the packs, their state and what they have running |
| `ws errors [pack]` | the last 20 errors of each pack, with the time |
| `ws budget <pack>` | what the pack cost in the last frame, and its peak since it loaded; the peak in ms is usually its first start, when .NET compiles |
| `ws modules` | the installed modules and the permission each needs |
| `ws spawnables [filter]` | the kinds `world.spawn` takes on this game version, each as prop or vehicle, with group and name |
| `ws data <pack>` | what the pack has saved in this world. `reset world`, `reset all`, `reset <code>` or `prune <days>` (people who haven't been here for that long) removes data and keeps a copy of the file; `copy-to <new id>` copies it to another pack id, with both packs off. A change happens only when the line ends in `confirm` |

## Building

`dotnet build WobblyScript/WobblyScript.csproj`. Game types come from the WobblyLife.GameLibs package.

MoonSharp: `lib/MoonSharp.Interpreter.dll`, rebuilt by `tools/moonsharp/build.sh` (see `tools/moonsharp/PIN`).

Offline tests: `tools/gate-tests.sh` (needs the .NET 6 runtime and Mono).

## License

LGPL-3.0. MoonSharp's license is in `THIRD-PARTY-NOTICES.md`.
