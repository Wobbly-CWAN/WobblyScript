using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // 1.2's number setting, the slider: NU1 the manifest, NU2 what a stored text reads as, NU3 a script's reading,
    // NU4 what a choice's stored value becomes, NU5 older packs, NU6 the other types as before.
    internal static partial class GateCases
    {
        private static void Numbers(List<GateCase> list)
        {
            Add(list, "NU1", () =>
            {
                var good = Setting("1.2", "\"type\": \"number\", \"min\": 1, \"max\": 20, \"step\": 1, \"default\": 5", out _);
                Check.Equal("True 1 20 1 5", good.Number + " " + good.Min + " " + good.Max + " " + good.Step + " " + good.Whole, "a good one");
                Check.Equal(1, Setting("1.2", Range("0", "10", null, "3"), out _).Step, "step without one");
                Check.Equal(-1000000, Setting("1.2", Range("-1000000", "1000000", "1000000", "0"), out _).Min, "the widest");

                const string Whole = "min, max, step and default must be whole numbers from -1000000 to 1000000";
                const string Step = "step must be from 1 to max - min";
                const string Default = "default must be min plus a number of steps, and at most max";
                foreach (var (min, max, step, fallback, why) in new[]
                {
                    (null, "10", null, "3", Whole), ("0", null, null, "3", Whole), ("0", "10", null, null, Whole),
                    ("0.5", "10", null, "3", Whole), ("0", "1000001", null, "3", Whole), ("-1000001", "10", null, "3", Whole),
                    ("0", "10", "0.5", "3", Whole), ("0", "10", "\"1\"", "3", Whole), ("0", "10", null, "\"3\"", Whole),
                    ("3", "3", null, "3", "max must be more than min"),
                    ("0", "10", "0", "3", Step), ("0", "10", "11", "0", Step),
                    ("0", "10", "3", "4", Default), ("0", "10", null, "11", Default), ("0", "10", "5", "-5", Default),
                })
                {
                    var json = Range(min, max, step, fallback);
                    Check.Equal(null, Setting("1.2", json, out var error), json);
                    Check.Equal("settings: goals: " + why, error, json);
                }
                Setting("1.2", "\"type\": \"slider\"", out var type);
                Check.Equal("settings: goals: type must be toggle, choice or number", type, "another type");
                return "";
            });

            Add(list, "NU2", () =>
            {
                var s = new SettingDecl { Number = true, Min = 0, Max = 23, Step = 5, Whole = 10 };
                foreach (var (stored, read) in new[]
                {
                    ("7", 5), ("8", 10), ("20", 20), ("23", 20), ("999", 20), ("-4", 0), ("abc", 10), ("7.5", 10), (null, 10), ("", 10),
                })
                    Check.Equal(read, s.NumberOf(stored), "stored " + stored);
                s.Min = -7;
                Check.Equal(-2, s.NumberOf("0"), "steps count from min");
                return "";
            });

            Add(list, "NU3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "", ", \"settings\": [{ \"id\": \"goals\", \"name\": \"Goals to win\", " +
                    "\"type\": \"number\", \"min\": 1, \"max\": 20, \"default\": 5 }]");
                const string read = "return tostring(settings.goals + 1) .. ' ' .. type(settings.goals) .. ' ' .. settings.get('goals')";
                Says(rig, pack, read, "6 number 5", "the default");
                rig.Host.Settings["case/goals"] = "12";
                Says(rig, pack, read, "13 number 12", "changed by the host while running");
                return "";
            });

            Add(list, "NU4", () =>
            {
                var s = Setting("1.2", Range("1", "20", null, "5"), out _);
                Check.Equal(10, s.NumberOf("10"), "the choice \"10\"");
                Check.Equal(5, s.NumberOf("many"), "the choice \"many\"");
                return "";
            });

            Add(list, "NU5", () =>
            {
                Check.Equal(null, Setting("1.1", Range("1", "20", null, "5"), out var error), "a pack for 1.1");
                Check.Equal("settings: goals: type must be toggle or choice", error, "today's text");
                return "";
            });

            Add(list, "NU6", () =>
            {
                foreach (var api in new[] { "1.1", "1.2" })
                {
                    var toggle = Setting(api, "\"type\": \"toggle\", \"default\": true", out _);
                    Check.Equal("False true false On", toggle.Number + " " + toggle.Effective(null) + " " + toggle.Effective("false") + " "
                        + toggle.Label("true"), api + " toggle");
                    var choice = Setting(api, "\"type\": \"choice\", \"values\": [\"5\", \"10\"], \"default\": \"5\"", out _);
                    Check.Equal("False 5 10", choice.Number + " " + choice.Effective("7") + " " + choice.Label("10"), api + " choice");
                }
                return "";
            });
        }

        private static string Range(string min, string max, string step, string fallback)
        {
            var json = "\"type\": \"number\"";
            foreach (var (key, value) in new[] { ("min", min), ("max", max), ("step", step), ("default", fallback) })
                if (value != null) json += ", \"" + key + "\": " + value;
            return json;
        }

        /// <summary>The setting "goals" of a manifest for that runtime, or null and why not.</summary>
        private static SettingDecl Setting(string api, string rest, out string error) =>
            PackManifest.Parse("{ \"id\": \"case\", \"name\": \"Case\", \"version\": \"1.0\", \"wobblyscript\": \"" + api + "\", " +
                "\"settings\": [{ \"id\": \"goals\", \"name\": \"Goals\", " + rest + " }] }", "case", out error)?.Settings[0];
    }
}
