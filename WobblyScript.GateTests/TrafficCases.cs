using System;
using System.Collections.Generic;

namespace WobblyScript.GateTests
{
    // TRF1 needs the game's switch compiled in, so it isn't a GateCases*.cs file: the self-test takes those.
    internal static partial class GateCases
    {
        static partial void TrafficSwitch(List<GateCase> list)
        {
            // A first "off" that fails halfway leaves the traffic as it was: the script is told that nothing happened.
            Add(list, "TRF1", () =>
            {
                var world = UnitySingleton<TrafficManager>.Instance = new TrafficManager { maxVehicles = 12, Broken = true };
                world.active_aiVehicles.Add(new PlayerVehicleRoadAI());
                bool Fails()
                {
                    try { Traffic.Set(false); return false; }
                    catch (InvalidOperationException) { return true; }
                }
                Check.That(Fails(), "the failure didn't reach the caller");
                Check.Equal(12u, world.maxVehicles, "after a first off that failed");

                // Nothing is left held: the next one notes the number anew.
                world.maxVehicles = 9;
                world.Broken = false;
                var taken = new PlayerVehicleRoadAI();
                taken.Seats.Players = 1;
                world.active_aiVehicles.Add(taken);
                Check.That(Traffic.Set(false), "off");
                Check.Equal("0|1", world.maxVehicles + "|" + world.active_aiVehicles.Count, "off: most, cars left");

                // While somebody holds it off, a failed look changes nothing back.
                world.active_aiVehicles.Add(new PlayerVehicleRoadAI());
                world.Broken = true;
                Check.That(Fails(), "the second failure didn't reach the caller");
                Check.Equal(0u, world.maxVehicles, "after a later look that failed");
                Traffic.Set(true);
                Check.Equal(9u, world.maxVehicles, "back");
                return "";
            });
        }
    }
}
