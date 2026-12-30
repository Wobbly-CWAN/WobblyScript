using System;

namespace WobblyScript
{
    internal static partial class WorldClock
    {
        private static int CurrentIndex(WeatherSystem w)
        {
            var all = w.GetAllWeatherData();
            var current = w.GetCurrentWeatherData();
            return all == null || current == null ? -1 : Array.IndexOf(all, current);
        }
    }
}
