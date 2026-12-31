// The other PC's held accelerator (probe V2's Keys.cs): what its game would read from the keyboard is replaced, for its own
// player only. Game structs inside the test game's own process only; nothing goes to the operating system.
using HarmonyLib;

namespace WobblyScriptPartner
{
    internal static class Keys
    {
        public static bool Gas;   // the accelerator of a car, boat or plane

        public static void Install(string id)
        {
            var h = new Harmony(id + ".keys");
            h.Patch(AccessTools.Method(typeof(PlayerVehicleRoadInput), "HandleInput"), prefix: new HarmonyMethod(typeof(Keys), nameof(CarPrefix)));
            h.Patch(AccessTools.Method(typeof(PlayerBoatInput), "HandleInput"), prefix: new HarmonyMethod(typeof(Keys), nameof(BoatPrefix)));
        }

        // The game calls HandleInput only while the controls are on.
        private static bool CarPrefix(PlayerVehicleRoadInput __instance)
        {
            if (!Gas || !__instance.IsNetworkReady()) return true;
            var driver = __instance.GetDriverController();
            if (!driver || !driver.IsLocal()) return true;
            __instance.EnqueueInput(new VehicleRoadInput { acceleration = 1f });
            return false;
        }

        private static bool BoatPrefix(PlayerBoatInput __instance)
        {
            if (!Gas || !__instance.IsNetworkReady()) return true;
            var boat = __instance.GetComponent<PlayerBoat>();
            var driver = boat ? boat.GetDriverPlayerController() : null;
            if (!driver || !driver.IsLocal()) return true;
            __instance.EnqueueInput(new BoatInput { acceleration = 1f });
            return false;
        }
    }
}
