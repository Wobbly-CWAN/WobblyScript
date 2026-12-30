using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// The game's clock and weather. Each call into the game is its own method, not inlined, so that one a game version lacks
    /// fails alone (the caller catches).
    /// </summary>
    internal static partial class WorldClock
    {
        // The trailing Nullable<float> takes its default; through ModInterop it works on both editions.
        private static readonly MethodInfo SetWeatherMethod =
            ModInterop.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool));

        // The ids of the last world's weathers: a new world has its own system.
        private static WeatherSystem idsOf;
        private static IReadOnlyList<string> ids;

        /// <summary>0 up to 24 from the game's degrees, where 0 is 6 am; null without a clock.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double? Hour() =>
            DayNightCycle.InstanceExists ? (DayNightCycle.Instance.GetTimeOfDay() / 15.0 + 6) % 24 : (double?)null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool SetHour(double hour)
        {
            if (!DayNightCycle.InstanceExists) return false;
            DayNightCycle.Instance.SetTimeOfDay((float)(((hour - 6) % 24 + 24) % 24 * 15));
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IReadOnlyList<string> Weathers()
        {
            if (!UnitySingleton<WeatherSystem>.InstanceExists) return Array.Empty<string>();
            var w = UnitySingleton<WeatherSystem>.Instance;
            if (ids != null && ids.Count > 0 && idsOf == w) return ids;
            var all = w.GetAllWeatherData();
            if (all == null) return Array.Empty<string>();
            var names = new string[all.Length];
            for (int i = 0; i < all.Length; i++) names[i] = all[i]?.data?.name;
            idsOf = w;
            return ids = WorldChanges.Ids(names);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Weather() =>
            UnitySingleton<WeatherSystem>.InstanceExists ? CurrentIndex(UnitySingleton<WeatherSystem>.Instance) : -1;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool SetWeather(int index)
        {
            if (SetWeatherMethod == null || !UnitySingleton<WeatherSystem>.InstanceExists) return false;
            ModInterop.Call(SetWeatherMethod, UnitySingleton<WeatherSystem>.Instance, index, true);
            return true;
        }
    }
}
