using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The library color and the calls that take a colour, as a pack of 1.2 uses them.
    internal static partial class GateCases
    {
        private const string Palette =
            "red:#e53935 orange:#fb8c00 yellow:#fdd835 green:#43a047 cyan:#00bcd4 blue:#1e88e5 purple:#8e24aa " +
            "pink:#f06292 brown:#795548 white:#ffffff gray:#9e9e9e black:#212121";

        private static void Colors(List<GateCase> list)
        {
            Add(list, "CO1", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                foreach (var pair in Palette.Split(' '))
                {
                    var name = pair.Split(':')[0];
                    var hex = pair.Split(':')[1];
                    Says(rig, pack, "return tostring(color." + name + ")", hex, name);
                    Says(rig, pack, "return tostring(color." + name + " == color.from_string('" + name + "'))", "true", name);
                }
                Says(rig, pack, "local c = color.red " +
                    "return tostring(c.r == 0xe5 / 255) .. tostring(c.g == 0x39 / 255) .. tostring(c.b == 0x35 / 255)", "truetruetrue", "parts");
                Says(rig, pack, "local t = {} t[color.red] = 'team' return t[color.red]", "team", "as a key");
                return "";
            });

            Add(list, "CO2", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                Refuses(rig, pack, "local _ = color.rde", "color has no member 'rde', did you mean 'red'?");
                Refuses(rig, pack, "local _ = color.grey", "color has no member 'grey', use color.gray");
                Refuses(rig, pack, "local _ = color.rgba(1, 1, 1, 1)", "color.rgba isn't there yet, use color.rgb(r, g, b)");
                Refuses(rig, pack, "color.red = 1", "color can't be changed");
                Refuses(rig, pack, "color:rgb(1, 1, 1)", "call it with '.' like color.rgb(...)");
                var older = rig.Start(Rig.Dir12("older", "", runtime: "1.1"));
                Says(rig, older, "return type(color) .. type(position)", "nilnil", "1.1 has neither");
                return "";
            });

            Add(list, "CO3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                Says(rig, pack, "return tostring(color.rgb(0, 1, 0.5))", "#00ff80", "edges");
                foreach (var (value, got) in new[] { ("-0.01", "-0.01"), ("1.01", "1.01"), ("255", "255"), ("0/0", "NaN") })
                    foreach (var call in new[] { "color.rgb(@, 0, 0)", "color.rgb(0, @, 0)", "color.rgb(0, 0, @)" })
                        Refuses(rig, pack, "local _ = " + call.Replace("@", value),
                            "color.rgb takes 0 to 1, got " + got + "; divide a value up to 255 by 255");
                Refuses(rig, pack, "local _ = color.rgb(0, 0)", null);
                return "";
            });

            Add(list, "CO4", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                foreach (var (text, wanted) in new[]
                {
                    ("#ff8800", "#ff8800"), ("FF8800", "#ff8800"), ("  #Ff8800  ", "#ff8800"), ("red", "#e53935"),
                    (" RED ", "#e53935"), ("grey", "#9e9e9e"), ("Gray", "#9e9e9e"),
                })
                    Says(rig, pack, "return tostring(color.from_string('" + text + "'))", wanted, text);
                foreach (var text in new[] { "", "reddish", "#ff880", "#ff88000", "#gg8800", "r ed" })
                    Says(rig, pack, "local c, why = color.from_string('" + text + "') return tostring(c) .. ' ' .. why",
                        "nil not a color name or #rrggbb", "'" + text + "'");
                Refuses(rig, pack, "local _ = color.from_string(5)",
                    "bad argument #1 to 'color.from_string' (string expected, got number)");
                Refuses(rig, pack, "local _ = color.from_string()", null);
                return "";
            });

            Add(list, "CO5", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                Says(rig, pack, "return color.text(color.red, 'Red team')", "<color=#e53935>Red team</color>", "words");
                Says(rig, pack, "return color.text(color.red, 'a</color><b>x')", "<color=#e53935>a/colorbx</color>", "typed tags");
                Says(rig, pack, "return color.text(color.red, 1.5)", "<color=#e53935>1.5</color>", "a number");
                Refuses(rig, pack, "local _ = color.text('red', 'x')",
                    "bad argument #1 to 'color.text' (a color like color.red, not a string)");
                Refuses(rig, pack, "local _ = color.text(color.red, {})", "bad argument #2 to 'color.text' (string expected, got table)");
                return "";
            });

            Add(list, "CO6", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                string Sent(string code, PackRuntime by)
                {
                    rig.Host.Banners.Clear();
                    rig.Host.Time += 60;
                    Says(rig, by, "return tostring(notify.banner(nil, " + code + "))", "true", code);
                    rig.Idle();
                    return rig.Host.Banners.Single().Text;
                }
                const string Open = "<color=#e53935>", Close = "</color>";
                Check.Equal("ab" + Open + new string('a', 197) + "\u2026" + Close,
                    Sent("'ab' .. color.text(color.red, string.rep('a', 300)) .. ' after'", pack), "cut inside");
                // The tags don't count, however long the text is with them.
                var whole = Open + new string('b', 100) + Close + " " + Open + new string('c', 99) + Close;
                Check.Equal(whole, Sent("color.text(color.red, string.rep('b', 100)) .. ' ' .. color.text(color.red, string.rep('c', 99))",
                    pack), "200 to see");
                Check.Equal(Open + "a" + Close + new string('b', 198) + "\u2026",
                    Sent("color.text(color.red, 'a') .. string.rep('b', 300)", pack), "cut after");
                var older = rig.Start(Rig.Dir12("older", "", runtime: "1.1"));
                Check.Equal(Open + new string('a', 184) + "\u2026", Sent("'" + Open + "' .. string.rep('a', 300)", older), "1.1");
                return "";
            });

            Add(list, "CO7", () =>
            {
                var rig = new Rig();
                rig.Host.NewBody(1);
                var pack = rig.Load12("paint", Rig.AddOn("p = players.all()[1]"));
                void Tints(string code, float r, float g, float b)
                {
                    rig.Host.Time += 60;
                    int before = rig.Host.Paints.Count;
                    Says(rig, pack, "return tostring(p:tint(" + code + "))", "true", code);
                    Check.That(rig.Host.Paints.Count > before, code + ": nothing painted");
                    var got = rig.Host.Paints[before].Colour;
                    Check.Equal(r + " " + g + " " + b, got.R + " " + got.G + " " + got.B, code);
                }
                Tints("color.red", 0xe5 / 255f, 0x39 / 255f, 0x35 / 255f);
                Tints("color.rgb(0, 1, 0.5)", 0, 1, 128 / 255f);
                int painted = rig.Host.Paints.Count;
                foreach (var (code, text) in new[]
                {
                    ("false", "player:tint takes a color like color.red, not a boolean"),
                    ("'red'", "player:tint takes a color like color.red, not a string"),
                    ("areas.circle(position.new(0, 0, 0), 5)", "player:tint takes a color like color.red, not an area"),
                    ("1, 0.8, 0", "use player:tint(color.rgb(1, 0.8, 0))"),
                    ("1", "use player:tint(color.rgb(r, g, b))"),
                    ("255, 0, 0", "use player:tint(color.rgb(r, g, b))"),
                    ("1, 1, 1, 1", "use player:tint(color.rgb(r, g, b))"),
                    ("color.red, 1", "player.tint takes 1 argument, got 2"),
                    ("nil, 1", "player.tint takes 1 argument, got 2"),
                })
                    Refuses(rig, pack, "p:tint(" + code + ")", text);
                Check.Equal(painted, rig.Host.Paints.Count, "painted by a refused call");
                // nil takes the colour back while the add-on that gave it goes on.
                rig.Host.Time += 60;
                rig.Run(2);
                rig.Host.Paints.Clear();
                rig.Load12("keeps", Rig.AddOn("local p = players.all()[1] task.spawn(function() p:tint(color.blue) wait(2) log.info(tostring(p:tint(nil))) end)"));
                rig.Run(300);
                Check.Equal(0x1e / 255f, rig.Host.Paints.First().Colour.R, "painted blue first");
                var last = rig.Host.Paints.Last().Colour;
                Check.That(rig.Host.Logged("[keeps] true"), "tint(nil) didn't answer true: " + rig.LastErrors());
                Check.Equal("1 1 1", last.R + " " + last.G + " " + last.B, "nil restores");
                return "";
            });

            Add(list, "CO8", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("paint", "");
                Refuses(rig, pack, "notify.banner(nil, color.red)", null);
                Refuses(rig, pack, "notify.banner(players.all()[1], color.red)", null);
                Refuses(rig, pack, "local _ = players.find(color.red)", null);
                Check.Equal(0, rig.Host.Banners.Count, "banners");
                return "";
            });
        }
    }
}
