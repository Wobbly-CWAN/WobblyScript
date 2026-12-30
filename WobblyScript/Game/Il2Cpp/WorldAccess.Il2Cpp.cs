using Il2CppInterop.Runtime.InteropTypes;

namespace WobblyScript
{
    internal static partial class WorldClock
    {
        // Two wrappers of the same game object aren't the same reference: the pointers are compared.
        private static int CurrentIndex(WeatherSystem w)
        {
            var all = w.GetAllWeatherData();
            var current = w.GetCurrentWeatherData() as Il2CppObjectBase;
            if (all == null || current == null) return -1;
            for (int i = 0; i < all.Length; i++)
                if (all[i] is Il2CppObjectBase one && one.Pointer == current.Pointer) return i;
            return -1;
        }
    }
}
