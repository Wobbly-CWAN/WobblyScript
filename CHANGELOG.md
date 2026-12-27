# Changelog

## Unreleased

- First slice: the sandbox, server packs offline, add-ons and game modes.
- A "Script packs" section in the Custom Multiplayer Game window: pick the packs and the starting game mode. The picks are remembered.
- `mode` works in hosted games as well as offline.
- The manifest's `modes` lists a pack's game modes, so the host window can offer them.
- A faulted pack stays off until the main menu, even if the world reloads.
- An error deep in nested callbacks (a sort inside a sort) no longer crashes the Game Pass game. A script error that crosses very many nested calls can end as "aborted: stack".
- `pcall` and `xpcall` work with builtins and module functions given to them directly.
- WobblyScript 0.3.0. Other mods can offer their own modules to script packs (`ScriptModules.Register`). A pack gets one only if its manifest lists the name and major version in `uses`.
- A module can hand scripts opaque handles to its own objects (`ScriptHandles.Kind`), take Lua functions to call later, raise events a pack listens to with `events.on("mymod.admin.event", fn)`, run code when a pack starts and stops, and undo what a game mode or add-on made when it ends.
- A mod's module can need the host's permission (`grant` in `ScriptModules.Register`). A pack asks for it in its manifest's `grants` and loads once the host approves it, in the Custom Multiplayer Game window or on the world's page, once per PC.
- A pack can write a burst of 100 log lines, then 20 a second.
- Host window: the starting mode's name is no longer cut off, packs with game modes come first, and each pack says what it is.
- World page: a custom game shows only the packs picked for it, and a game from the game's own Host button says only that packs don't run.
- `require("shared/util")` shares code between a pack's files.
- `task.spawn(fn)` starts a function that can pause itself with `wait(seconds)`.
- Packs can add commands with `commands.register`; players run them with `cmd <name>` in the console.
- Dev mode (`DevMode` under `[Dev]` in the config): packs in `CWAN/scripts-dev/` load too, saved files reload the packs, and `ws reload` and `ws run <pack> <lua>` work.
- `ws errors [pack]`, `ws budget <pack>` and `ws modules`.
- The Allow switches have a padlock icon, and say what switching them does.
- `player:has_perm(name)` tells a script whether a player has a capability.
- Taking a permission back stops the running pack's calls and events at once. For mod authors: `ScriptCall.OnEnd` and `Quota` can be given back early, and a permission's name starts with the module's first word.
