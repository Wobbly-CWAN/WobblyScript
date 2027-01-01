using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;

namespace WobblyScript
{
    /// <summary>
    /// The game's traffic, off and back. Never the game's own switch (<c>SetTrafficEnabled</c>), which destroys every car at
    /// once, one with a passenger too: the most cars there may be goes to 0, and the driving ones go back into the game's pool.
    /// Each call into the game is its own method, not inlined, so that one a game version lacks fails alone (the caller
    /// catches).
    /// </summary>
    internal static class Traffic
    {
        private static TrafficManager held;     // null: nothing to put back
        private static uint most;

        /// <returns>False when this map has no traffic.</returns>
        internal static bool Set(bool on) => on ? Back() : Off();

        private static bool Off()
        {
            var manager = Manager();
            if (!manager) return false;
            bool first = manager != held;      // also another one than last time: a new world
            if (first)
            {
                most = Most(manager);
                held = manager;
            }
            try
            {
                SetMost(manager, 0);
                foreach (var driver in Driving(manager))
                    if (Empty(driver))
                        Put(manager, driver);
            }
            catch
            {
                if (first) Back();      // the caller answers false, so nobody would put it back
                throw;
            }
            return true;
        }

        private static bool Back()
        {
            var manager = held;
            held = null;
            if (manager) SetMost(manager, most);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static TrafficManager Manager() => UnitySingleton<TrafficManager>.GetRawInstance();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static uint Most(TrafficManager manager) => manager.maxVehicles;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetMost(TrafficManager manager, uint value) => manager.maxVehicles = value;

        // A copy: putting one away takes it out of the game's list.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<PlayerVehicleRoadAI> Driving(TrafficManager manager) =>
            new List<PlayerVehicleRoadAI>(ModInterop.Items<PlayerVehicleRoadAI>(manager.active_aiVehicles));

        // It has a vehicle and no player sits in it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Empty(PlayerVehicleRoadAI driver)
        {
            if (!driver) return false;
            var vehicle = driver.GetPlayerVehicle();
            if (!vehicle) return false;
            var seats = vehicle.GetActionEnterExitInteract();
            return !seats || seats.GetControllersInVehicleCount() <= 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Put(TrafficManager manager, PlayerVehicleRoadAI driver) => manager.MakeAvaliable(driver);
    }
}
