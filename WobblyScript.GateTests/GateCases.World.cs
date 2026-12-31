using System;
using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The clock and the weather: WH the hour (WH9 a save, WH10 the errors), WD1 new days, WW1 the weathers and their ids,
    // WW2 what goes back of the weather.
    internal static partial class GateCases
    {
        // A 1.2 pack that may change the clock and the weather; "show" is its mode.
        private static PackRuntime Sky(Rig rig, string id, string main = "")
        {
            rig.Approved.Add(id + "/world.weather");
            return rig.Load12(id, main, Permits("world.weather") + Declares("show"));
        }

        private static (Rig, PackRuntime) Sky()
        {
            var rig = new Rig();
            return (rig, Sky(rig, "case"));
        }

        // A scope of a game mode that stays, as many at once as a case needs.
        private static Scope Show(PackRuntime pack, string name = "show")
        {
            var scope = Open(pack, name);
            scope.Mode = new ModeDef { Id = "show", Name = "Show" };
            return scope;
        }

        private static void End(PackRuntime pack, Scope scope) => pack.EndScope(scope, "test", false);

        private static string Sky(TestHost h) => h.HourNow + " " + h.WeatherNow;

        // No limit on new days and no wait: past midnight is one day however often, back is none.
        private static string NewDays()
        {
            var (rig, c) = Sky();
            var h = rig.Host;
            void Set(string hour) => Says(rig, c, "world.set_hour(" + hour + ")", "true");
            void Days(int expected, string what) => Check.Equal(expected, h.DayNow, "days " + what);

            h.HourNow = 12;
            h.DayNow = 0;
            Set("23");
            Set("1"); Days(1, "past midnight");
            Set("23"); Days(1, "back to the evening");
            Set("1"); Days(2, "past midnight again");
            Set("0.5"); Days(2, "turned back");

            // A mode that sets night, ended and started again, gets night both times; so does its end.
            var night = Sky(rig, "night", "modes.register{ on_start = function() print('night', world.set_hour(23)) end }");
            h.HourNow = 12;
            for (int round = 1; round <= 2; round++)
            {
                SwitchTo(rig, "night:show");
                Check.Equal(23.0, h.HourNow.Value, "night, round " + round);
                SwitchTo(rig, "none");
                Check.Equal(12.0, h.HourNow.Value, "put back, round " + round);
            }
            Check.Equal(2, h.LogCount("night true"), "both starts");

            // What is put back may go past midnight: the day starts.
            h.HourNow = 1;
            var scope = Show(c);
            In(rig, c, scope, "world.set_hour(10)");
            int days = h.DayNow;
            End(c, scope);
            Check.Equal(1.0, h.HourNow.Value, "put back past midnight");
            Days(days + 1, "of putting back");
            return "";
        }

        private static void WorldCases(List<GateCase> list)
        {
            Add(list, "WH1", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                Check.That(CorePermissions.Label(CorePermissions.WorldWeather).Contains("start new days"), "the label");
                Says(rig, pack, "world.hour", "12");
                Says(rig, pack, "world.set_hour(22.5), world.set_hour(23)", "true true");      // no wait between changes
                Says(rig, pack, "world.hour", "23");
                Errors(rig, pack, "world.set_hour(1, {kep = true})", "unknown option kep");
                Errors(rig, pack, "world.set_hour(1, {keep = 1})", "keep must be true or false");
                Errors(rig, pack, "world.set_hour(1, {restore = true})",
                    "world.set_hour: a mode puts it back by itself; {keep = true} leaves it");
                Errors(rig, pack, "world.set_hour(true)", "number expected");
                Check.Equal(2, h.HourSets.Count, "refused calls reached the game");

                h.HourLocked = true;
                Says(rig, pack, "world.set_hour(14)", "false the game didn't do it");
                h.HourNow = 23.9;
                Says(rig, pack, "world.set_hour(0.1)", "true");        // 0.2 apart, round midnight
                h.HourNow = 23.7;
                Says(rig, pack, "world.set_hour(0.1)", "false the game didn't do it");
                h.HourLocked = false;

                h.HourNow = null;
                Says(rig, pack, "world.hour", "nil");
                Says(rig, pack, "world.set_hour(3)", "false not available right now");
                h.HourNow = 3;
                int asked = h.HourSets.Count;
                h.HourFails = true;
                Says(rig, pack, "world.set_hour(3)", "false not available right now");
                h.HourFails = false;
                var ended = Show(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "print('after', world.set_hour(5))");
                Logged(rig, "after false the mode or script has ended");
                Check.Equal(asked, h.HourSets.Count, "set from an ended scope");
                h.IsAuthority = false;
                Says(rig, pack, "world.set_hour(4)", "false not the host");
                Says(rig, pack, "world.set_hour(nil)", "false not the host");
                h.IsAuthority = true;
                rig.Approved.Remove("case/world.weather");
                Says(rig, pack, "world.set_hour(4)", "false not allowed");
                Says(rig, pack, "world.set_hour(nil)", "false not allowed");
                var unlisted = rig.Load12("unlisted", "");
                rig.Approved.Add("unlisted/world.weather");
                Says(rig, unlisted, "world.set_hour(4)", "false not allowed");
                Says(rig, unlisted, "world.hour", "3");             // reading needs no permission
                return "";
            });

            Add(list, "WH2", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(15, {keep = true})");
                End(pack, mode);
                Check.Equal(15.0, h.HourNow.Value, "kept");

                mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(16) world.set_hour(17, {keep = true})");
                End(pack, mode);
                Check.Equal(17.0, h.HourNow.Value, "kept after a change that goes back");

                mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(18, {keep = true}) world.set_hour(19) world.set_hour(20)");
                End(pack, mode);
                Check.Equal(18.0, h.HourNow.Value, "back to what was kept");

                Says(rig, pack, "world.set_hour(21, {keep = true})", "true");      // outside a mode: nothing to say
                Check.Equal(21.0, h.HourNow.Value, "outside a mode");
                return "";
            });

            Add(list, "WH3", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(12.1) world.set_hour(12.2) print('nil', world.set_hour(nil))");
                Logged(rig, "nil true");
                Check.Equal(12.0, h.HourNow.Value, "put back at once");
                int sets = h.HourSets.Count;
                In(rig, pack, mode, "print('again', world.set_hour(nil))");
                Logged(rig, "again true");
                End(pack, mode);
                Check.Equal(sets, h.HourSets.Count, "set with nothing to put back");

                Says(rig, pack, "world.set_hour(20), world.set_hour(nil)", "true true");
                Check.Equal(20.0, h.HourNow.Value, "nil outside a mode");

                mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(15)");
                h.HourNow = 5;
                In(rig, pack, mode, "print('changed', world.set_hour(nil))");
                Logged(rig, "changed true");
                Check.Equal(5.0, h.HourNow.Value, "nil after somebody else's change");

                In(rig, pack, mode, "world.set_hour(15)");
                h.HourFails = true;
                In(rig, pack, mode, "print('fails', world.set_hour(nil))");
                Logged(rig, "fails false not available right now");
                return "";
            });

            Add(list, "WH4", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(23)");
                h.HourNow = 5;
                End(pack, mode);                 // before the next look
                Check.Equal(5.0, h.HourNow.Value, "changed by hand");

                // Once seen, it stays somebody else's, whatever the clock shows later.
                h.HourNow = 12;
                mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(23)");
                h.HourNow = 5;
                Play(rig, 1);
                h.HourNow = 23;
                End(pack, mode);
                Check.Equal(23.0, h.HourNow.Value, "back at the mode's hour");

                // The mode's next change remembers anew: what was there just before it.
                h.HourNow = 12;
                mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(23)");
                h.HourNow = 5;
                In(rig, pack, mode, "world.set_hour(22)");
                End(pack, mode);
                Check.Equal(5.0, h.HourNow.Value, "remembered anew");
                return "";
            });

            // The clock runs on by itself, for two hours here: that's nobody's change.
            Add(list, "WH5", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(23)");
                for (int i = 0; i < 200; i++)
                {
                    h.Pass(1);
                    rig.Frame();
                }
                Check.That(h.HourNow > 0.5 && h.HourNow < 2, "the clock ran: " + h.HourNow);
                End(pack, mode);
                Check.Equal(12.0, h.HourNow.Value, "put back");
                return "";
            });

            // Another mod holds the time: a clock that stands is no jump.
            Add(list, "WH6", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;
                h.ClockRateNow = 0;
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_hour(23)");
                for (int i = 0; i < 200; i++)
                {
                    h.Pass(10);
                    rig.Frame();
                }
                End(pack, mode);
                Check.Equal(12.0, h.HourNow.Value, "put back");
                return "";
            });

            // Two packs: only the last writer puts back, to what was there before its own change.
            Add(list, "WH7", () =>
            {
                var (rig, one) = Sky();
                var two = Sky(rig, "other");
                var h = rig.Host;
                foreach (bool earlierEndsFirst in new[] { true, false })
                {
                    h.HourNow = 10;
                    h.WeatherNow = 0;
                    var first = Show(one);
                    In(rig, one, first, "world.set_hour(22) world.set_weather('rain')");
                    var second = Show(two);
                    In(rig, two, second, "world.set_hour(3) world.set_weather('storm')");
                    if (earlierEndsFirst)
                    {
                        End(one, first);
                        Check.Equal("3 2", Sky(h), "the earlier one ended");
                        End(two, second);
                    }
                    else
                    {
                        End(two, second);
                        End(one, first);
                    }
                    Check.Equal("22 1", Sky(h), "earlier first: " + earlierEndsFirst);
                }
                return "";
            });

            // A command of no mode writes in the pack's own scope: what it sets stays, also the very value the mode set.
            Add(list, "WH8", () =>
            {
                var rig = With(1);
                var h = rig.Host;
                Sky(rig, "case", "commands.register{ id = 'night', run = function() world.set_hour(23) end } " +
                    "modes.register{ on_start = function() world.set_hour(23) end }");
                Check.Equal("sent to case", Cmd(rig, 1, "night", isHost: true), "answer");
                Check.Equal(23.0, h.HourNow.Value, "night");
                h.HourNow = 12;
                SwitchTo(rig, "case:show");
                Check.Equal(23.0, h.HourNow.Value, "the mode");
                Check.Equal("sent to case", Cmd(rig, 1, "night", isHost: true), "answer");
                SwitchTo(rig, "none");
                Check.Equal(23.0, h.HourNow.Value, "night after the mode");
                return "";
            });

            Add(list, "WH9", () =>
            {
                var rig = With(1);
                var h = rig.Host;
                Sky(rig, "case", "modes.register{ on_start = function() world.set_hour(23) end } " +
                    "commands.register{ id = 'keep', mode = 'show', run = function() world.set_hour(20, { keep = true }) end }");
                void Saved(double? hour, string what)
                {
                    h.Save();
                    Check.Equal((hour, (int?)null), h.Saved, what);
                }
                Saved(null, "before any mode");
                SwitchTo(rig, "case:show");
                Saved(12, "during the mode");
                Saved(12, "and again");
                Check.Equal(23.0, h.HourNow.Value, "a save changes nothing");
                Cmd(rig, 1, "keep", isHost: true);
                Saved(null, "kept");
                SwitchTo(rig, "none");

                h.HourNow = 12;
                SwitchTo(rig, "case:show");
                h.HourNow = 5;
                Saved(null, "changed by hand, not looked at yet");
                SwitchTo(rig, "none");

                h.HourNow = 12;
                SwitchTo(rig, "case:show");
                SwitchTo(rig, "none");
                Saved(null, "after the mode");
                return "";
            });

            Add(list, "WH10", () =>
            {
                var (rig, pack) = Sky();
                foreach (var (hour, got) in new[] { ("25", "25"), ("24", "24"), ("-1", "-1"), ("0/0", "NaN") })
                    Errors(rig, pack, "world.set_hour(" + hour + ")", "world.set_hour: 0 to 24, 24 not included, got " + got);
                Errors(rig, pack, "world.set_weather('rian')", "no weather 'rian', did you mean 'rain'?");
                Errors(rig, pack, "world.set_weather('snow')", "no weather 'snow'");
                Check.Equal(0, rig.Host.HourSets.Count + rig.Host.WeatherSets.Count, "reached the game");
                return "";
            });

            Add(list, "WD1", NewDays);

            Add(list, "WW1", () =>
            {
                Check.Equal("clear clear_2 rain heavy_rain_2x weather_4 storm snow",
                    string.Join(" ", WorldChanges.Ids(new[] { "Weather_Clear", "Clear Weather", "Rain_WeatherData",
                        "Heavy--Rain (2x)", null, "weather_Storm_weather", "Snow" })), "ids");
                var (rig, pack) = Sky();
                var h = rig.Host;
                Says(rig, pack, "table.concat(world.weathers(), ' '), world.weather", "clear rain storm clear");
                Says(rig, pack, "world.set_weather('rain'), world.set_weather('storm')", "true true");
                Says(rig, pack, "world.weather", "storm");
                Errors(rig, pack, "world.set_weather('rain', {restore = true})",
                    "world.set_weather: a mode puts it back by itself; {keep = true} leaves it");
                h.WeatherLocked = true;
                Says(rig, pack, "world.set_weather('rain')", "false the game didn't do it");
                h.WeatherLocked = false;
                rig.Approved.Remove("case/world.weather");
                Says(rig, pack, "world.set_weather('rain')", "false not allowed");
                rig.Approved.Add("case/world.weather");
                h.IsAuthority = false;
                Says(rig, pack, "world.set_weather('rain')", "false not the host");
                h.IsAuthority = true;
                h.WeatherFails = true;
                Says(rig, pack, "world.set_weather('rain')", "false not available right now");
                h.WeatherFails = false;
                var ended = Show(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "print('after', world.set_weather('rain'))");
                Logged(rig, "after false the mode or script has ended");
                var all = h.WeatherList;
                h.WeatherList = new List<string>();
                Says(rig, pack, "#world.weathers(), world.weather, world.set_weather('rain')", "0 nil false not available right now");
                h.WeatherList = all;
                h.WeatherNow = -1;
                Says(rig, pack, "world.weather", "nil");
                return "";
            });

            Add(list, "WW2", () =>
            {
                var (rig, pack) = Sky();
                var h = rig.Host;

                // Goes back by itself, also after a fault; keep leaves it; nil puts it back at once.
                var mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('rain') world.set_weather('storm')");
                End(pack, mode);
                Check.Equal(0, h.WeatherNow, "put back");
                var doomed = Sky(rig, "doomed");
                In(rig, doomed, Show(doomed), "world.set_weather('rain')");
                doomed.Fault("test");
                rig.Run(5);
                Check.Equal(0, h.WeatherNow, "after the fault");
                mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('rain', {keep = true})");
                End(pack, mode);
                Check.Equal(1, h.WeatherNow, "kept");
                mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('storm') print('nil', world.set_weather(nil))");
                Logged(rig, "nil true");
                Check.Equal(1, h.WeatherNow, "nil");
                int sets = h.WeatherSets.Count;
                End(pack, mode);
                Check.Equal(sets, h.WeatherSets.Count, "set with nothing to put back");

                // Changed by others, seen at the end or before: left alone.
                h.WeatherNow = 0;
                mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('storm')");
                h.WeatherNow = 1;
                End(pack, mode);
                Check.Equal(1, h.WeatherNow, "changed by hand");
                h.WeatherNow = 0;
                mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('storm')");
                h.WeatherNow = 1;
                Play(rig, 1);
                h.WeatherNow = 2;
                End(pack, mode);
                Check.Equal(2, h.WeatherNow, "back at the mode's weather");

                // A change that didn't take is nothing to put back.
                h.WeatherNow = 0;
                mode = Show(pack);
                h.WeatherLocked = true;
                In(rig, pack, mode, "world.set_weather('storm')");
                h.WeatherLocked = false;
                h.WeatherNow = 2;
                sets = h.WeatherSets.Count;
                End(pack, mode);
                Check.Equal(sets, h.WeatherSets.Count, "put back after a refusal");

                // A save during a mode has the values from before it.
                h.WeatherNow = 0;
                mode = Show(pack);
                In(rig, pack, mode, "world.set_weather('storm')");
                h.Save();
                Check.Equal(((double?)null, (int?)0), h.Saved, "the weather in the save");
                In(rig, pack, mode, "world.set_hour(20)");
                h.Save();
                Check.Equal(((double?)12, (int?)0), h.Saved, "both in the save");
                In(rig, pack, mode, "world.set_weather('storm', {keep = true})");
                h.Save();
                Check.Equal(((double?)12, (int?)null), h.Saved, "kept weather");
                In(rig, pack, mode, "world.set_weather('rain')");
                h.WeatherNow = 2;
                h.Save();
                Check.Equal(((double?)12, (int?)null), h.Saved, "weather changed by hand");
                End(pack, mode);

                // Not the host any more: the sky is left alone.
                h.WeatherNow = 0;
                var left = Show(pack, "left");
                In(rig, pack, left, "world.set_weather('storm')");
                h.IsAuthority = false;
                rig.S.StopAll("world unloading", true);
                Check.Equal(2, h.WeatherNow, "put back by a client");
                return "";
            });
        }
    }
}
