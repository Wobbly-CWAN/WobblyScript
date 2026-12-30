using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The clock and the weather: WH1 the hour and the limit on new days, WW1 the weathers, their ids and putting both back.
    internal static partial class GateCases
    {
        private const string WorldGrant = ", \"grants\": [\"world.weather\"]";

        private static PackRuntime Sky(Rig rig, string id, string main = "")
        {
            rig.Approved.Add(id + "/world.weather");
            return rig.Load(id, main, WorldGrant);
        }

        private static void WorldCases(List<GateCase> list)
        {
            Add(list, "WH1", () =>
            {
                Check.Equal("True False True False False False",
                    string.Join(" ", WorldChanges.StartsDay(10, 8), WorldChanges.StartsDay(2, 1), WorldChanges.StartsDay(23, 1),
                        WorldChanges.StartsDay(10, 12), WorldChanges.StartsDay(5, 6), WorldChanges.StartsDay(2, 8)), "new days");
                var rig = new Rig();
                var pack = Sky(rig, "case");
                var other = Sky(rig, "other");
                Says(rig, pack, "world.hour()", "12");
                Says(rig, pack, "world.set_hour(22.5)", "true");
                Says(rig, pack, "world.hour()", "22.5");
                Says(rig, pack, "world.set_hour(23)", "false too soon");
                Says(rig, other, "world.set_hour(23)", "true");        // the 10 s are each pack's own
                rig.Host.Time += 10;
                foreach (var bad in new[] { "24", "-1", "0/0" }) Says(rig, pack, "world.set_hour(" + bad + ")", "false bad hour");
                Errors(rig, pack, "world.set_hour(1, {restor = true})", "unknown option restor");
                Errors(rig, pack, "world.set_hour(1, {restore = 1})", "restore must be true or false");
                Errors(rig, pack, "world.set_hour(true)", "number expected");
                Check.Equal(2, rig.Host.HourSets.Count, "refused calls reached the game");

                // Past midnight starts a day; the next one, from any pack, is ten minutes away.
                Says(rig, pack, "world.set_hour(1)", "true");
                rig.Host.Time += 10;
                Says(rig, pack, "world.set_hour(0)", "true");          // 1 to 0 doesn't start one
                rig.Host.Time += 10;
                Says(rig, pack, "world.set_hour(10)", "true");
                rig.Host.Time += 10;
                Says(rig, pack, "world.set_hour(8)", "false too soon");
                Says(rig, other, "world.set_hour(8)", "false too soon");
                Says(rig, pack, "world.set_hour(11)", "true");         // the refused one took nothing of the rate
                rig.Host.Time += Limits.DayGapSeconds - 31;
                Says(rig, pack, "world.set_hour(8)", "false too soon");
                rig.Host.Time += 1;
                Says(rig, pack, "world.set_hour(8)", "true");

                rig.Host.Time += 1000;
                rig.Host.HourLocked = true;
                Says(rig, pack, "world.set_hour(14)", "false refused");
                rig.Host.Time += 1000;
                rig.Host.HourNow = 23.9;
                Says(rig, pack, "world.set_hour(0.1)", "true");        // 0.2 apart, round midnight
                rig.Host.Time += 1000;
                rig.Host.HourNow = 23.7;
                Says(rig, pack, "world.set_hour(0.1)", "false refused");
                rig.Host.HourLocked = false;

                rig.Host.Time += 1000;
                rig.Host.HourNow = null;
                Says(rig, pack, "world.hour()", "nil");
                Says(rig, pack, "world.set_hour(3)", "false unavailable");
                rig.Host.HourNow = 3;
                rig.Host.IsAuthority = false;
                Says(rig, pack, "world.set_hour(4)", "false not the host");
                rig.Host.IsAuthority = true;
                rig.Approved.Remove("case/world.weather");
                Says(rig, pack, "world.set_hour(4)", "false not allowed");
                var unlisted = rig.Load("unlisted", "");
                rig.Approved.Add("unlisted/world.weather");
                Says(rig, unlisted, "world.set_hour(4)", "false not allowed");
                Says(rig, unlisted, "world.hour()", "3");             // reading needs no permission
                return "";
            });

            Add(list, "WW1", () =>
            {
                Check.Equal("clear clear_2 rain heavy_rain_2x weather_4 storm snow",
                    string.Join(" ", WorldChanges.Ids(new[] { "Weather_Clear", "Clear Weather", "Rain_WeatherData",
                        "Heavy--Rain (2x)", null, "weather_Storm_weather", "Snow" })), "ids");
                var rig = new Rig();
                var pack = Sky(rig, "case");
                Says(rig, pack, "table.concat(world.weathers(), ' '), world.weather()", "clear rain storm clear");
                Says(rig, pack, "world.set_weather('rain')", "true");
                Says(rig, pack, "world.weather()", "rain");
                Says(rig, pack, "world.set_weather('storm')", "false too soon");
                Says(rig, pack, "world.set_hour(13)", "true");         // the hour has its own 10 s
                rig.Host.Time += 10;
                Says(rig, pack, "world.set_weather('snow')", "false unknown weather");
                rig.Host.WeatherLocked = true;
                Says(rig, pack, "world.set_weather('storm')", "false refused");
                rig.Host.WeatherLocked = false;
                rig.Host.Time += 10;
                rig.Approved.Remove("case/world.weather");
                Says(rig, pack, "world.set_weather('storm')", "false not allowed");
                rig.Approved.Add("case/world.weather");
                rig.Host.IsAuthority = false;
                Says(rig, pack, "world.set_weather('storm')", "false not the host");
                rig.Host.IsAuthority = true;
                var all = rig.Host.WeatherList;
                rig.Host.WeatherList = new List<string>();
                Says(rig, pack, "#world.weathers(), world.weather(), world.set_weather('rain')", "0 nil false unavailable");
                rig.Host.WeatherList = all;
                rig.Host.WeatherNow = -1;
                Says(rig, pack, "world.weather()", "nil");

                // Nothing is put back unless the pack asked.
                rig.Host.WeatherNow = 0;
                rig.Host.HourNow = 12;
                rig.Host.Time += 1000;
                var plain = Open(pack, "plain");
                In(rig, pack, plain, "world.set_hour(14) world.set_weather('rain')");
                pack.EndScope(plain, "test", false);
                Check.Equal("14 1", rig.Host.HourNow + " " + rig.Host.WeatherNow, "put back unasked");

                // What was there before the first change that asked; once, at the scope's end.
                rig.Host.Time += 1000;
                var mode = Open(pack, "mode");
                In(rig, pack, mode, "world.set_hour(15)");
                rig.Host.Time += 10;
                In(rig, pack, mode, "world.set_hour(16, {restore = true}) world.set_weather('storm', {restore = true})");
                rig.Host.Time += 10;
                In(rig, pack, mode, "world.set_hour(17, {restore = true}) world.set_weather('clear', {restore = true})");
                int sets = rig.Host.HourSets.Count;
                pack.EndScope(mode, "test", false);
                Check.Equal("15 1", rig.Host.HourNow + " " + rig.Host.WeatherNow, "put back");
                Check.Equal(sets + 1, rig.Host.HourSets.Count, "set once");

                // A fault ends the scopes too. 16 to 12 would start a day: inside the gap the hour stays.
                rig.Host.Time += 1000;
                rig.Host.HourNow = 12;
                rig.Host.WeatherNow = 0;
                var doomed = Sky(rig, "doomed");
                In(rig, doomed, Open(doomed, "one"), "world.set_hour(16, {restore = true}) world.set_weather('rain', {restore = true})");
                Says(rig, pack, "world.set_hour(10)", "true");         // the day of this window
                rig.Host.HourNow = 16;
                doomed.Fault("test");
                rig.Run(5);
                Check.Equal("16 0", rig.Host.HourNow + " " + rig.Host.WeatherNow, "after the fault");
                Check.Equal(1, rig.Host.LogCount("[doomed] the hour isn't put back"), "the skipped restore");

                // A restore that starts a day counts as the window's one.
                rig.Host.Time += 1000;
                rig.Host.HourNow = 12;
                var back = Open(pack, "back");
                In(rig, pack, back, "world.set_hour(16, {restore = true})");
                pack.EndScope(back, "test", false);
                Check.Equal(12.0, rig.Host.HourNow.Value, "restored into a new day");
                rig.Host.Time += 10;
                Says(rig, pack, "world.set_hour(9)", "false too soon");

                // Not the host any more: the sky is left alone.
                rig.Host.Time += 1000;
                var left = Open(pack, "left");
                In(rig, pack, left, "world.set_weather('storm', {restore = true})");
                rig.Host.IsAuthority = false;
                rig.S.StopAll("world unloading", true);
                Check.Equal(2, rig.Host.WeatherNow, "put back by a client");
                return "";
            });
        }
    }
}
