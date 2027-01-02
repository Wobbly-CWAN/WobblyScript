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

        private static float Degrees(double hour) => (float)(((hour - 6) % 24 + 24) % 24 * 15);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool SetHour(double hour, bool newDay)
        {
            if (!DayNightCycle.InstanceExists) return false;
            var d = DayNightCycle.Instance;
            float degrees = Degrees(hour);
            // Before the clock is touched: where it can't be done, the clock stays and no day starts.
            if (!newDay && degrees >= 270f) NoNewDay(d);
            // SetTimeOfDay starts a new day when the new time is behind the clock or past midnight. Shown the new time first, it
            // finds neither, so the only new day left is the game's own when the clock is past midnight (its Update).
            d.UpdateTimeOfDay(degrees, true);
            d.SetTimeOfDay(degrees);
            // Another mod may have stopped SetTimeOfDay (HostTools' time lock). The game's tick counter then still holds the old
            // time and the clock would show it again a frame later: show it now, so the caller reads what holds.
            float holds = d.GetTickTimestamp() / 60f * 90f;
            if (Math.Abs(holds - degrees) > 0.01f) d.UpdateTimeOfDay(holds, true);
            return true;
        }

        // The game's Update starts a day at the first look past midnight, unless this is set; it clears it itself at every
        // look before midnight. So it is as it was that night, and the next midnight counts.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NoNewDay(DayNightCycle d) => d.bNextDaySent = true;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int? Day() => DayNightCycle.InstanceExists ? DayNightCycle.Instance.GetDayNum() : (int?)null;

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

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool OnSave(Action handler)
        {
            SaveGameManager.onPreSave += handler;
            return true;
        }

        /// <summary>Writes into the loaded scene's part of the slot, which the game writes to disk right after onPreSave.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool SetSaved(double? hour, int? weather)
        {
            if (!SaveGameManager.InstanceExists || !UnitySingleton<GameInstance>.InstanceExists) return false;
            var scene = SaveGameManager.Instance.GetActiveSlotData()?.worldData?
                .GetWorldData(UnitySingleton<GameInstance>.Instance.GetActiveLoadScene());
            if (scene == null) return false;
            if (hour.HasValue) scene.timeOfDay = Degrees(hour.Value);
            if (weather.HasValue) scene.weatherIndex = weather.Value;
            return true;
        }
    }
}
