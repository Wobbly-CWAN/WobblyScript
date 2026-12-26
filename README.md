# WobblyScript

Lua script packs for [Wobbly Life](https://store.steampowered.com/app/1211020/Wobbly_Life/): game modes and add-ons that the host runs. A pack is a folder of `.lua` files with a small manifest. Friends who play without any mods can join, because the host simulates the game.

The scripting engine is [MoonSharp](https://github.com/moonsharp-devs/moonsharp). Scripts run in a sandbox with no file, network or .NET access, and every call into a script has limits on instructions, time, stack and memory. A pack that keeps failing is faulted and stays off until you go back to the main menu (or join someone else's game), even if the world reloads.

Other mods will be able to add their own modules to the scripts. That API isn't public yet.

**Not released yet.** Put packs in `CWAN/scripts/<id>/` in the game folder.

## Running packs

- **Offline:** switch packs on per world under pause > Mods. A change takes effect the next time the world loads.
- **Hosting:** the "Custom Multiplayer Game" window has a "Script packs" section, where you pick the packs and the game mode to start with. It remembers what you hosted with last. A game started with the game's own Host button runs no packs.
- **Game modes:** one runs at a time. The host switches it under pause > Mods, or with `mode <name>` and `mode none` in the console (F6), offline and in hosted games.

The hosting side hasn't been tested in the game yet.

## Writing a pack

`wobblyscript.json` sits next to a `server/main.lua`:

```json
{
  "id": "party",
  "name": "Party Pack",
  "version": "0.1.0",
  "wobblyscript": "0.1",
  "modes": [ { "id": "round", "name": "Round" } ]
}
```

`modes` lists the game modes the pack registers with `modes.register`. The host window opens before any script has run, so it can only offer what the manifest declares. A mismatch is logged as a warning.

A pack can write 100 log lines at once, then 20 a second. Lines over that are dropped, and the log says how many.

A module of another mod can need the host's permission. A pack that lists it in `uses` also lists the permission in `"grants": ["mymod.admin.manage"]` (the module's mod says its name), or it doesn't load. The host approves it once per PC, in the host window or on the world's page.

`player:has_perm("some.capability")` is true only when the player definitely has it. A pack can ask about 32 different names.

Two things to watch for with players:

- Key your own tables by `player.id`. Names can repeat and change hands.
- `player_joined` can name someone you already have, for example from `players.all()` in `on_start`: a full queue can delay `on_start`. Adding a player twice should do no harm.

## Building

`dotnet build WobblyScript/WobblyScript.csproj`. Game types come from the WobblyLife.GameLibs package.

MoonSharp: `lib/MoonSharp.Interpreter.dll`, rebuilt by `tools/moonsharp/build.sh` (see `tools/moonsharp/PIN`).

Offline tests: `tools/gate-tests.sh` (needs the .NET 6 runtime and Mono).

## License

LGPL-3.0. MoonSharp's license is in `THIRD-PARTY-NOTICES.md`.
