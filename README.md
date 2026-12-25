# WobblyScript

Lua script packs for [Wobbly Life](https://store.steampowered.com/app/1211020/Wobbly_Life/): game modes and add-ons that the host runs. A pack is a folder of `.lua` files with a small manifest. Friends who play without any mods can join, because the host simulates the game.

The scripting engine is [MoonSharp](https://github.com/moonsharp-devs/moonsharp). Scripts run in a sandbox with no file, network or .NET access, and every call into a script has limits on instructions, time, stack and memory. A pack that keeps failing is switched off until the world is left.

Other mods will be able to add their own modules to the scripts. That API isn't public yet.

**Not released yet.** Packs currently run offline only: put them in `CWAN/scripts/<id>/` in the game folder and switch them on per world under pause > Mods.

## Building

`dotnet build WobblyScript/WobblyScript.csproj`. Game types come from the WobblyLife.GameLibs package.

MoonSharp: `lib/MoonSharp.Interpreter.dll`, rebuilt by `tools/moonsharp/build.sh` (see `tools/moonsharp/PIN`).

Offline tests: `tools/gate-tests.sh` (needs the .NET 6 runtime and Mono).

## License

LGPL-3.0. MoonSharp's license is in `THIRD-PARTY-NOTICES.md`.
