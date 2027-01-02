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
            world.Functions["light_column"] = new ModuleFn(Arguments.LightColumn, max: ModuleFn.ByReader);
            world.Functions["objects"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Objects(c), max: 0);
            world.Functions["ground"] = new ModuleFn(Ground, max: 1);
            world.Functions["set_hour"] = new ModuleFn(c => c.Pack.Scheduler.World.SetHour(c), max: 2);
            world.Functions["weathers"] = new ModuleFn(c => c.Pack.Scheduler.World.Weathers(c), max: 0);
            world.Functions["set_weather"] = new ModuleFn(c => c.Pack.Scheduler.World.SetWeather(c), max: 2);
            world.Functions["set_traffic"] = new ModuleFn(c => c.Pack.Scheduler.Traffic.Set(c), max: 1);
            world.Functions["kinds"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Spawnables(c), max: 1);
            world.Facts["hour"] = p => p.Scheduler.World.Hour();
            world.Facts["weather"] = p => p.Scheduler.World.Weather();
            world.Facts["light_columns_free"] = p => p.Scheduler.Columns.Free(p);
            world.Facts["map"] = p => DynValue.NewString(MapName(p.Host.Map));
            world.Facts["is_cheats_on"] = p => DynValue.NewBoolean(p.Host.CheatsOn);
        }

        // The same place on the ground, direction kept. The look into the game is the script's own time: a loop over it is
        // stopped like any other.
        private static DynValue Ground(CallCtx c)
        {
            if (!Places.Read(c, 0, out var spot, out var refusal)) return NoGround(refusal);
            var host = c.Pack.Scheduler.Host;
            if (!host.IsAuthority) return NoGround(Reasons.NotHost);
            var at = spot.At;
            var why = host.FindGround((float)at.X, (float)at.Y, (float)at.Z, out float height);
            // The empty world has no map to load beyond its floor: far from the middle a script would wait for ever.
            if (why == "loading" && host.Map == MapKind.Empty) why = "no ground";
            return why != null ? NoGround(Reasons.FromGame(why))
                : PositionRef.Make(c.Pack, new ScriptPosition(at.X, height, at.Z, at.Yaw), faces: spot.Faces);
        }

        private static DynValue NoGround(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));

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
