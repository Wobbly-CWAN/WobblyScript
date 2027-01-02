using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>world</c>: what stands in it, its clock and weather, and what it is.</summary>
    internal static class WorldCalls
    {
        internal static void Define(ModuleDef world)
        {
            world.Functions["spawn"] = new ModuleFn(Arguments.Spawn, max: ModuleFn.ByReader);
            world.Functions["pieces"] = new ModuleFn(Arguments.Pieces, max: ModuleFn.ByReader);
            world.Functions["objects"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Objects(c), max: 0);
            world.Functions["set_hour"] = new ModuleFn(c => c.Pack.Scheduler.World.SetHour(c), max: 2);
            world.Functions["weathers"] = new ModuleFn(c => c.Pack.Scheduler.World.Weathers(c), max: 0);
            world.Functions["set_weather"] = new ModuleFn(c => c.Pack.Scheduler.World.SetWeather(c), max: 2);
            world.Functions["set_traffic"] = new ModuleFn(c => c.Pack.Scheduler.Traffic.Set(c), max: 1);
            world.Functions["kinds"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Spawnables(c), max: 1);
            world.Facts["hour"] = p => p.Scheduler.World.Hour();
            world.Facts["weather"] = p => p.Scheduler.World.Weather();
            world.Facts["map"] = p => DynValue.NewString(MapName(p.Host.Map));
            world.Facts["is_cheats_on"] = p => DynValue.NewBoolean(p.Host.CheatsOn);
        }

        private static string MapName(MapKind map)
        {
            switch (map)
            {
                case MapKind.Island: return "island";
                case MapKind.Space: return "space";
                case MapKind.ArcadeLobby: return "arcade_lobby";
                case MapKind.Arcade: return "arcade";
                case MapKind.Empty: return "empty";
                default: return "other";
            }
        }
    }
}
