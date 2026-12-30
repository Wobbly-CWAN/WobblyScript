using System;
using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The clock and the weather: WH1 the hour, WD1 the limit on new days, WW1 the weathers, their ids and putting both back.
    internal static partial class GateCases
    {
        private const string WorldGrant = ", \"grants\": [\"world.weather\"]";

        private static PackRuntime Sky(Rig rig, string id, string main = "")
        {
            rig.Approved.Add(id + "/world.weather");
            return rig.Load(id, main, WorldGrant);
        }

        // Lines 1 to 20 of the new-day rule; C is pack "case", O is "other".
        private static string NewDays()
        {
            var rig = new Rig();
            var c = Sky(rig, "case");
            var o = Sky(rig, "other");
            var h = rig.Host;
            var world = rig.S.World;
            void Tick() => rig.Run(1);
            void Line() { h.Time += 10; Tick(); }
            void Clear() => world.DayAt = double.NegativeInfinity;
            void Day() => world.DayAt = h.Time;
            void Set(PackRuntime p, string hour, string answer) => Says(rig, p, "world.set_hour(" + hour + ")", answer);
            void Yes(PackRuntime p, string hour) => Set(p, hour, "true");
            void No(PackRuntime p, string hour) => Set(p, hour, "false too soon");
            void Days(int expected, string line) => Check.Equal(expected, h.DayNow, "days after line " + line);
            // A scope of C that sets an hour and asks for it back.
            Scope Asks(string hour)
            {
                var scope = Open(c, "restore" + hour);
                In(rig, c, scope, "world.set_hour(" + hour + ", {restore = true})");
                return scope;
            }
            void End(Scope scope) => c.EndScope(scope, "test", false);
            void NoDay(string line) => Check.That(double.IsNegativeInfinity(world.DayAt), "line " + line + ": a day was seen");

            Line(); h.HourNow = 12; h.DayNow = 0; Tick(); Clear();
            Yes(c, "8"); Days(0, "1");
            Line(); Yes(c, "1"); Days(1, "2");
            Line(); Yes(c, "3"); Days(1, "3");
            Line(); No(c, "23.9"); No(o, "23.9"); No(c, "18"); Yes(c, "0.5");
            Check.Equal(0.5, h.HourNow.Value, "line 4 hour"); Days(1, "4");
            Line(); h.HourNow = 0.5; Day();
            No(c, "12.5"); Yes(c, "12");
            Line(); h.HourNow = 7; Day(); h.Time += 300;
            No(c, "15.5"); Yes(o, "15");
            Line(); h.HourNow = 7; Day(); h.Time += 600;
            Yes(c, "23");
            Line(); h.HourNow = 20; Day();
            int days = h.DayNow;
            Yes(c, "23"); Yes(o, "19"); Days(days, "8");
            Line(); h.HourNow = 20; Day();
            Yes(c, "10"); No(o, "21");
            Line(); h.HourNow = 23; Day();
            No(c, "0"); Yes(c, "22");
            Line(); h.HourNow = 23.9; Clear(); days = h.DayNow; h.Pass(20); Tick();
            Days(days + 1, "11");
            Check.That(Math.Abs(h.HourNow.Value - 0.1) < 0.01 && h.Time - world.DayAt <= 20, "line 11: " + h.HourNow);
            No(c, "23.9"); Yes(c, "0.5");
            Line(); h.HourNow = 6; Clear(); h.DayNow++; Tick();
            No(c, "18"); Yes(c, "9");
            Line(); h.HourNow = 7; Day(); h.ClockRateNow = 0;
            Yes(c, "17");
            h.ClockRateNow = 0.01;
            Line(); h.HourNow = 12; Clear(); h.DayUnseen = true;
            Yes(c, "1"); No(o, "23");
            h.DayUnseen = false;
            Line(); h.HourNow = 12; h.DayReads = false;
            Set(c, "13", "false unavailable");
            Says(rig, c, "world.hour()", "12");
            h.DayReads = true;
            Line(); h.DayNow = 5; Tick(); Clear(); h.HourNow = null; Tick(); h.HourNow = 12; h.DayNow = 9; Tick();
            NoDay("16");
            Line(); h.HourNow = 20; Clear();
            var back = Asks("9");
            Day();
            int logged = h.LogCount("[case] the hour isn't put back");
            End(back);
            Check.Equal(9.0, h.HourNow.Value, "line 17 hour");
            Check.Equal(logged + 1, h.LogCount("[case] the hour isn't put back"), "line 17 log");
            Line(); h.HourNow = 9; Clear();
            back = Asks("11");
            Day(); days = h.DayNow;
            End(back);
            Check.Equal(9.0, h.HourNow.Value, "line 18 hour"); Days(days, "18");
            Line(); h.HourNow = 1; Clear();
            back = Asks("10");
            days = h.DayNow;
            End(back);
            Check.Equal(1.0, h.HourNow.Value, "line 19 hour"); Days(days + 1, "19");
            Check.Equal(h.Time, world.DayAt, "line 19 day seen");
            Line(); h.DayNow = 5; Tick(); Clear(); rig.S.StopAll("world unloading", true); h.DayNow = 9; Tick();
            NoDay("20");
            return "";
        }

        private static void WorldCases(List<GateCase> list)
        {
            Add(list, "WH1", () =>
            {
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
                rig.Host.Time += 1000;
                int asked = rig.Host.HourSets.Count;
                rig.Host.HourFails = true;                             // the game couldn't: the rate isn't used up
                Says(rig, pack, "world.set_hour(3)", "false unavailable");
                rig.Host.HourFails = false;
                Says(rig, pack, "world.set_hour(3)", "true");
                rig.Host.Time += 10;
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "log.info('after', world.set_hour(5))");
                Logged(rig, "after false stopped");
                Check.Equal(asked + 1, rig.Host.HourSets.Count, "set from an ended scope");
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

            Add(list, "WD1", NewDays);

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
                doomed.Fault("test");
                rig.Run(5);
                Check.Equal("12 0", rig.Host.HourNow + " " + rig.Host.WeatherNow, "after the fault");

                // The game couldn't: said so, and the rate isn't used up.
                rig.Host.Time += 1000;
                rig.Host.WeatherFails = true;
                int asked = rig.Host.WeatherSets.Count;
                Says(rig, pack, "world.set_weather('storm')", "false unavailable");
                Check.Equal(asked, rig.Host.WeatherSets.Count, "recorded a failed set");
                rig.Host.WeatherFails = false;
                Says(rig, pack, "world.set_weather('storm')", "true");
                rig.Host.Time += 10;
                var ended = Open(pack, "ended");
                ended.Ended = true;
                In(rig, pack, ended, "log.info('after', world.set_weather('rain'))");
                Logged(rig, "after false stopped");
                Check.Equal(asked + 1, rig.Host.WeatherSets.Count, "set from an ended scope");

                // A change that didn't take arms no restore.
                rig.Host.Time += 1000;
                rig.Host.WeatherNow = 0;
                rig.Host.WeatherLocked = true;
                var refused = Open(pack, "refused weather");
                In(rig, pack, refused, "log.info('refused', world.set_weather('storm', {restore = true}))");
                Logged(rig, "refused false refused");
                rig.Host.WeatherLocked = false;
                rig.Host.WeatherNow = 2;
                asked = rig.Host.WeatherSets.Count;
                pack.EndScope(refused, "test", false);
                Check.Equal("2 " + asked, rig.Host.WeatherNow + " " + rig.Host.WeatherSets.Count, "weather restored after a refusal");
                rig.Host.Time += 1000;
                rig.Host.HourNow = 12;
                rig.Host.HourLocked = true;
                refused = Open(pack, "refused hour");
                In(rig, pack, refused, "log.info('refused hour', world.set_hour(16, {restore = true}))");
                Logged(rig, "refused hour false refused");
                rig.Host.HourLocked = false;
                rig.Host.HourNow = 18;
                asked = rig.Host.HourSets.Count;
                pack.EndScope(refused, "test", false);
                Check.Equal("18 " + asked, rig.Host.HourNow + " " + rig.Host.HourSets.Count, "hour restored after a refusal");

                // Two packs: each scope puts back what it saw, so the last to end wins.
                var two = Sky(rig, "other");
                rig.Host.Time += 1000;
                rig.Host.HourNow = 10;
                var first = Open(pack, "first");
                In(rig, pack, first, "world.set_hour(22, {restore = true})");
                var second = Open(two, "second");
                In(rig, two, second, "world.set_hour(3, {restore = true})");
                rig.Host.Time += 1000;                                 // past the window of the day that started
                pack.EndScope(first, "test", false);
                Check.Equal(10.0, rig.Host.HourNow.Value, "the first pack's restore");
                two.EndScope(second, "test", false);
                Check.Equal(22.0, rig.Host.HourNow.Value, "the last restore wins");

                // Not the host any more: the sky is left alone.
                rig.Host.Time += 1000;
                rig.Host.WeatherNow = 0;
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
