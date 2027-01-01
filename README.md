# WobblyScript

Lua script packs for [Wobbly Life](https://store.steampowered.com/app/1211020/Wobbly_Life/): game modes and add-ons that the host runs. A pack is a folder of `.lua` files with a small manifest. Only the host needs the mod: the host's PC runs the scripts and the game, so friends without the mod can join. [What was tested](#what-was-tested) says how far that has been checked. [Players without mods](docs/players-without-mods.md) says what they see and can't do.

The scripting engine is [MoonSharp](https://github.com/moonsharp-devs/moonsharp). Scripts run in a sandbox with no file, network or .NET access, and every call into a script has limits on instructions, time, stack and memory. A pack that keeps failing is faulted and stays off until you go back to the main menu (or join someone else's game), even if the world reloads.

Other mods can add their own modules to the scripts; see [Modules from other mods](#modules-from-other-mods).

Needs BepInEx and [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) 0.7.2 or newer, on game version 1.2 (Steam or PC Game Pass). Install it with CWAN, or unzip `WobblyScript-1.1.1.zip` into `BepInEx/plugins/`. To unzip by hand on PC Game Pass, use `WobblyScript-IL2CPP-1.1.1.zip` instead. Tag is built in. Other packs go in `CWAN/scripts/<id>/` in the game folder.

## Running packs

Packs are off until you choose them.

- **Offline:** switch packs on per world under pause > Mods. A change takes effect the next time the world loads.
- **Hosting:** on the main menu, open **World** and press **Custom Game**. The "Custom Multiplayer Game" window has a "Script packs" section, where you pick the packs and the game mode to start with. It remembers what you hosted with last. A game started with the game's own Host button runs no packs.
- **Game modes:** one runs at a time. The host switches it under pause > Mods, or with `mode <name>` and `mode none` in the console (F6), offline and in hosted games.

### What was tested

All of this ran on game version 1.2. Test programs moved the players; nobody sat at the controls.

With the 1.0.0 code:

- **Steam, one PC:** hosting with split-screen players, the pack menus and rounds of Tag.
- **Steam, two PCs:** a second PC joined the host over a direct connection on the same network and played Tag. It had neither ModdingToolkit nor WobblyScript, only BepInEx with two small test helpers: one joins the host, the other takes pictures. It was tagged on foot and in a vehicle seat, kept the role through a respawn, and the role passed on when it left. Its screen showed the green, the messages, and the outfit going on and coming off.
- **PC Game Pass, one PC:** hosting with a friends-only lobby and split-screen players, the pack menus and rounds of Tag.

New in 1.1.0, run before the release:

- **Steam, one PC:** all 209 kinds spawned; moving, fixing, loosening and removing spawned things; areas; the new events; respawn and camera shake; hour of day, new days and weather.
- **Steam, one PC, the 1.0.0 checks:** hosting with split-screen players, the pack menus and rounds of Tag passed again.
- **Steam, a joined PC without our mods:** spawned things appeared, moved and went away, both for a player already there and for one who joined later. Fixed props stood in the right place. The player's clock and weather followed the host's. A round area noticed them coming and going, the death, respawn and seat events fired for them, and `player:respawn` and `player:shake` worked on them. Tag was played with them again.
- **Vote Kick, with a joined PC without our mods:** they saw the banners, and their thumbs up and thumbs down were counted. A test program played the emote; nobody has tried it with the emote wheel by hand.
- **PC Game Pass, one PC:** spawning, moving and removing things, hour of day and weather, and a hosted game with Vote Kick in the list. Areas, respawn, camera shake, the new events and an actual vote haven't run there.

If a pack takes more than 10 seconds to load, which no pack is known to do, it is refused, and the game can freeze once more right after: up to about 12 seconds in our tests.

No test has covered these yet:

- joining through a Steam or Xbox lobby or invite, which is how friends join
- a second PC with no mod loader at all
- playing over the internet
- Game Pass to Game Pass, and the Crossplay exe
- a joined player pushing a spawned ball or other loose thing, and how that looks on their screen
- `object:fix` and `object:loosen` as a joined player sees them
- `areas.box` with a joined player
- a new day with a joined player
- a joined player tagging someone (so far the host's players tagged the joined one)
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
| Play area | off, or a circle of 40, 80 or 160 m around the start | 80 m |
| Gather everyone at the start | on, off | on |
| "It" plays without an outfit | on, off | on |

A changed round length or play area counts from the next round; gathering and the outfit setting from the next time the mode starts.

Clothes don't turn green, so whoever is "it" plays without their outfit and gets it back when someone else is "it" or the game ends. Gadgets you wear (a jetpack, moon boots) go with it; while you wear a parachute you keep your whole outfit. Your saved outfit isn't touched, with one exception we know of: if an ice cream scoop lands on your head or a mission dresses you while you're "it", the game saves what you wear at that moment. Pick your outfit again at a wardrobe; nothing you unlocked is lost. The "It plays without an outfit" setting turns all of this off. The messages at the top left of the screen name who's "it". Friends without the mod see the green, the outfit coming off and the messages too. A copy of the pack in `CWAN/scripts/tag/` takes its place.

## Vote Kick

Vote Kick comes inside WobblyScript. It lets the players vote someone out of a hosted custom game, and it needs [Host Tools](https://github.com/Wobbly-CWAN/HostTools) 0.4.0 or newer on the host's PC. Without Host Tools it isn't listed. The window says "Vote Kick needs Host Tools." instead. One known limit: if Vote Kick is ticked and Host Tools is removed later, the feed gets a line each game and there is no box to untick.

**Friends without mods** see every vote banner and vote with the emote wheel: thumbs up is yes, thumbs down is no. They have no console, so they can't type `votekick`, and they can only start a vote if the host picks "Anyone (two thumbs down)". They get no "your vote counted" answer; the running tally is the only feedback.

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
| Who can start a vote | host only; anyone with the console; anyone (two thumbs down) | anyone with the console |
| Votes needed | more than half, two thirds, everyone else | two thirds |
| Smallest game that can vote | 3, 4, 5 or 6 players | 4 |
| Time to vote | 20, 30, 45 or 60 seconds | 30 s |
| Voting out a split-screen guest removes | only the guest, their whole PC | only the guest |

On a PC Game Pass host a single split-screen guest can't be removed, and the pack says so.

**What was tested:** the rules run offline against a stand-in for Host Tools. The pack hasn't run in the game yet. A script's banner and a joined player's thumbs reaching a script have been seen between two PCs; nobody has watched someone use the emote wheel itself for this, and a banner to one player (the pack's "why not" answers) is only read from the code.

What each Host Tools call does for players without mods is on [its script calls page](https://github.com/Wobbly-CWAN/HostTools/blob/main/docs/script-calls.md).

## Example packs

[docs/examples/](docs/examples/) has four small packs to read and copy. They aren't built into the mod, and each file explains itself in comments. They pass their tests outside the game; none has been run in a game yet.

| Pack | What it does | Ticks it asks for |
|---|---|---|
| [checkpoint-dash](docs/examples/checkpoint-dash/server/main.lua) | A race through flags. The host walks the course and types `cmd gate` at each checkpoint, then starts the mode. A player who respawns is taken back to their last gate. | `world.spawn` |
| [king-of-the-hill](docs/examples/king-of-the-hill/server/main.lua) | A point for every second you stand in the circle alone. The hill moves every minute, and 60 points win. | `world.spawn` |
| [podium](docs/examples/podium/server/main.lua) | The end of a game: the first three on blocks with their points behind them, and everyone's camera on the scene. The points are made up. | `world.spawn`, `players.control` |
| [prop-storm](docs/examples/prop-storm/server/main.lua) | While the weather is a storm, beach balls fall around everyone and cameras shake. It doesn't start the storm itself. | `world.spawn`, `players.control` |

To try one, copy its whole folder into `CWAN/scripts/` in the game folder, so you get `CWAN/scripts/checkpoint-dash/wobblyscript.json`. Then switch the pack on as in [Running packs](#running-packs) and tick what it asks for.

## Writing a pack

A pack is a folder `CWAN/scripts/<id>/` with a manifest, `wobblyscript.json`, next to a `server/main.lua`. Code both of your files need goes in `shared/`.

```json
{
  "id": "party",
  "name": "Party Pack",
  "version": "0.1.0",
  "wobblyscript": "1.2",
  "modes": [ { "id": "round", "name": "Round" } ]
}
```

The `id` has to be the folder's name. `modes` lists the game modes the pack registers with `modes.register`. The host window opens before any script has run, so it can only offer what the manifest declares. A mismatch is logged as a warning.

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

A mode runs while it's the active one, and the timers, connections and tasks it made end with it. A pack with several modes says which one it registers with `id = "..."`. `modes.stop("Red wins")` ends the running mode.

### The core API

Every call, event and player field is in [docs/script-calls.md](docs/script-calls.md). They work with players who have no mods, except where [Players without mods](docs/players-without-mods.md) says modkit-only. That page still describes 1.1.0. In short: `print` and `warn`, `time.now`, `task`, `players`, `settings`, `modes`, `commands`, `require`, `use`, `position`, `color`, `world` (spawning, hour of day, weather) and `areas`, and on a player `teleport`, `free_spots`, `tint`, `hide_outfit`, `respawn`, `shake` and more [events](#events).

A banner shows for a few seconds, one at a time, at most one every 4 s to everyone (`players.banner`) and one every 4 s to each player (`player:banner`). The two queues are separate, so a pack that uses both can fill a player's screen faster than it empties. The same text to the same target is refused for 10 s. With `{ replace = "key" }` a banner of yours that is still waiting under that key is replaced, and the text may repeat.

The host's settings for your pack are declared in the manifest, at most 12:

```json
"settings": [
  { "id": "minutes", "name": "Round length", "type": "choice", "values": ["2", "5"], "labels": ["2 min", "5 min"], "default": "2" },
  { "id": "gather", "name": "Gather everyone", "type": "toggle", "default": true }
]
```

`settings.gather` is a boolean for a `toggle`, `settings.minutes` a string for a `choice`. An id is a Lua name: letters, digits and `_`. Each PC stores what its host chose, so a `default` you change later doesn't reach PCs that already stored the old one; use a new `id` if it has to.

Two things to watch for with players:

- Key your own tables by `player.id`. Names can repeat and change hands.
- `players.joined` also runs for everyone who is there when you connect, so adding a player twice should do no harm.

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

`task.spawn(fn)` queues a function that may pause itself with `task.wait(seconds)`.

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

`task.wait` doesn't work at the top of a required file or in a coroutine your script made. A pack can have 256 functions waiting at once.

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
- Each player has half a second between commands. What goes wrong in a joined player's command, or in a task or `timer.after` it started, doesn't count against your pack; after three commands that run out of time, memory or stack, or ten slow module calls, in a minute that player is refused for a minute. A Lua error alone doesn't count, except in a pack whose manifest says a `wobblyscript` version before 1.2. A `task.every` or connection it started counts as usual. Joined players' commands together can have 128 functions waiting and 128 timers.
- Friends who play without mods have no console, so don't make the game depend on a command. [Players without mods](docs/players-without-mods.md) says what they see and can't do.

### Permissions

A pack that spawns things, moves players about or changes the weather says so in its manifest's `permissions`:

```json
"permissions": [ "world.spawn", "players.control", "world.weather" ]
```

The host sees one checkbox for each, "Allow &lt;pack name&gt;: &lt;label&gt;", in the Custom Multiplayer Game window and on the world's page under pause > Mods. The answer is remembered on that PC and can be taken back while the pack runs.

| Permission | What the checkbox says | What it covers |
|---|---|---|
| `world.spawn` | spawn props and vehicles (some, like potions, affect players) | `world.spawn`, `object:teleport`, `object:anchor`, `object:release` |
| `players.control` | move, hold and respawn players, put them in vehicles, and change their view | `player:drive`, `player:respawn`, `player:anchor`, `player:shake`, `player:set_camera` |
| `world.weather` | change the time of day and the weather, and start new days | `world.set_hour`, `world.set_weather` |
| `modes.start` | start and end game modes, also those of other packs | `modes.start` |

Without the tick the pack still loads. The call fails with `not allowed`, and the log says whether the manifest or the host is missing it. A module of another mod can't use any of WobblyScript's own names for its own permission.

A pack written like the ones here says `"wobblyscript": "1.2"`. Older versions of WobblyScript then refuse it with "needs WobblyScript 1.2 or newer".

Some calls will change once more in 1.2.0, and packs written for 1.0 or 1.1 will need changes then.

### Spawning things

`world.spawn(kind, position, options)` puts a prop or a vehicle into the world. This pack drops a beach ball about 3 m from the host. A place where somebody stands is refused with `blocked`, so leave some room.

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

The handle isn't valid until the game has put the thing down, and the `done` option says when. What a mode spawns is removed when it ends. A pack can have 150 things at once (32 of them vehicles), and all packs together 300 (48 vehicles). It can spawn 32 at once, then 10 a second. `object:teleport`, `object:anchor`, `object:release` and `object:remove` act on the handle, and `object.gone` tells you when the game took something. The [script calls](docs/script-calls.md) have the rest.

There are 209 kinds, 128 props and 81 vehicles: the [Kinds you can spawn](docs/spawn-ids.md) page lists them, and `ws spawnables` shows what your game version has. They come from the Sandbox's catalog, with things left out on purpose: money bags (the fish among them), things that unlock something or write to a player's save, the things a mission or a job asks for, vases that can drop a museum artifact and potions that can give one, the potion sack (which potions it hands out isn't checked), and a few the toolkit can't hold.

### Areas

`areas.circle(position, radius)` and `areas.box` make a place on the map that only your pack knows about. `area.entered` and `area.left` tell you who came and went, and `area:players()` and `area:contains(thing)` ask at any moment. Nobody sees an area, so mark it with something in the world, a spawned flag for instance. A pack can have 128.

### Events

Every event is connected with `:connect(fn)` or `:once(fn)`.

| Event | When |
|---|---|
| `players.joined`, `players.left` | a player came or went |
| `players.died`, `players.respawned` | a player died, or has a new body |
| `players.seated`, `players.unseated` | a player sat down or got up |
| `area.entered`, `area.left` | a player came into or left one of your areas |
| `object.gone` | something your pack spawned is gone: removed, stopped, lost or replaced by `player:drive` |

A player has the same events for that player alone, like `player.died`.

### Which map

`world.map` is `"island"`, `"space"`, `"arcade_lobby"`, `"arcade"` or `"other"` (a map this version doesn't know). It needs no permission and can be read while the pack loads. It never changes while a pack runs: when the host changes the map, every pack stops and starts again on the new one. A mode that only works on one map says so itself:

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

`world.hour` and `world.weather` read, `world.weathers()` lists this version's weather ids, and `world.set_hour` and `world.set_weather` change them for everybody (permission `world.weather`, one change a second per pack). Both are kept in the world's save, like the game's own.

A new day resets daily missions. A new day starts when the clock passes midnight, by itself or because you set an hour from 0:00 to 6:00 while it was earlier in the day, or when everybody sleeps, which the game allows from 18:00. Turning the clock back never starts one. There is no limit on how often a script starts a new day: the host allows or refuses it with the `world.weather` permission.

Nothing is put back when a mode ends unless you ask with `{ restore = true }`. From 1.2.0, the hour and weather that a game mode sets go back by themselves when the mode ends.

### Modules from other mods

A mod can offer a module. List it in the manifest's `uses` with the major version you were written for, and get it with `use(name)`. A name the manifest doesn't list is an error.

**Modules you can do without.** List them under `optional` instead. A name can't be in both lists. The pack loads either way, and `use` answers `nil` and why: the module isn't installed, the host didn't allow its permission, or the permission is missing from `permissions`.

Some modules need the host's permission. Then your pack also lists the permission in `permissions` (the module's mod says its name), or it doesn't load. The host approves it once per PC, in the host window or on the world's page. The host can take it back while you run: calls then fail and events stop.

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

It runs inside the script that uses the module, with that script's permissions, limits, settings and storage, and it can use `task.wait`. The files have globals of their own. An error in one starts with the script's line: `server/main.lua:12: in mymod.tools.countdown: mymod.tools/countdown.lua:1: ...`. One difference: `s:upper()` and other method calls on strings go through the script's own `string` table, so write `string.upper(s)` where that matters. A module with a `grant` can't have Lua functions, and a module has at most 16.

`Register` never throws; check `Registered` and `Problem`. A function's arguments and results are copies, and it runs on the game's main thread: a call over 50 ms is reported, and ten in a minute fault the pack. `call.Require(capability)` is false, and the script gets "not allowed", when it acts for a player who doesn't have the capability: return then. Never offer file, network or process access, reflection, running code or granting permissions. The XML docs cover handles (`ScriptHandles.Kind`), script functions, undo (`OnEnd`, `Quota`) and per-pack state.

### Limits and faults

- One call gets 2,000,000 instructions, 64 MB of allocations and 100 ms per frame (250 ms for a pack's main chunk and a mode's `on_start`), and recursion has a stack limit. Going over aborts it. The time is looked at before every instruction, so a call is cut at the first one after its time is up; a single instruction or built-in call that is slow by itself still runs to its end first. A long handler pauses every 50,000 instructions and goes on in the next frame.
- Three aborts or five errors within a minute fault the pack. A call that runs out of time after fewer than 10,000 instructions counts as a stall of the PC, not as an abort: it's still cut off, and ten stalls within a minute fault the pack. It stays off until you go back to the main menu, even if the world reloads.
- Some steps work through everything they are given: comparing two long strings, using one as a table key, and `#t`, which is counted again after every new entry. So `t[#t + 1] = v` and `table.insert(t, v)` get slower as a list grows (building a list of 2,000 that way takes about half of a call's 100 ms, and at 3,000 the call can be cut). For long lists keep your own count: `n = n + 1; t[n] = v`.
- A pack can write 100 log lines at once, then 20 a second. Lines over that are dropped, and the log says how many. A line is cut at 500 characters.
- A pack is at most 64 files and 1 MB, a file at most 256 KB.
- `load`, `dofile`, `io`, `os` and `package` aren't there. MoonSharp's own `string.startsWith`, `endsWith` and `contains` aren't either: calling one fails with "attempt to call a nil value". Use `s:sub(1, #p) == p`, `s:sub(-#p) == p` (for a `p` that isn't empty) and `s:find(p, 1, true) ~= nil`. See `docs/lua-builtins.md` for every builtin.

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
