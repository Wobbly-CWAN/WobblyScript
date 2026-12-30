using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>The value types of 1.2 (colour and position), and what of MoonSharp they rest on.</summary>
    internal static partial class GateCases
    {
        /// <summary>A userdata's object: equal by its number.</summary>
        private sealed class Ms
        {
            public readonly int N;
            public Ms(int n) { N = n; }
            public override bool Equals(object obj) => obj is Ms other && other.N == N;
            public override int GetHashCode() => N;
        }

        private sealed class MsDescriptor : IUserDataDescriptor
        {
            public string Concat, Call;
            public int Eq;
            public bool? MethodCall;

            public string Name => "ms";
            public Type Type => typeof(Ms);
            public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing) =>
                DynValue.NewCallback((c, a) =>
                {
                    MethodCall = a.IsMethodCall;
                    return DynValue.Nil;
                });
            public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;
            public string AsString(object obj) => "ms";
            public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);

            public DynValue MetaIndex(Script script, object obj, string metaname)
            {
                if (metaname == "__concat")
                    return DynValue.NewCallback((c, a) =>
                    {
                        Concat = Side(a[0]) + "+" + Side(a[1]);
                        return DynValue.NewString(Concat);
                    });
                if (metaname == "__call")
                    return DynValue.NewCallback((c, a) =>
                    {
                        Call = Side(a[0]) + "," + Side(a[1]) + "," + Side(a[2]);
                        return DynValue.True;
                    });
                if (metaname == "__eq")
                    return DynValue.NewCallback((c, a) =>
                    {
                        Eq++;
                        return DynValue.NewBoolean(a[0].UserData?.Object is Ms x && x.Equals(a[1].UserData?.Object));
                    });
                return null;
            }

            private static string Side(DynValue v) => v.UserData?.Object is Ms ? "v" : v.ToPrintString();
        }

        private static (Script Script, MsDescriptor Descriptor) MsScript()
        {
            var script = new Script();
            var d = new MsDescriptor();
            script.Globals["v"] = UserData.Create(new Ms(1), d);
            script.Globals["same"] = UserData.Create(new Ms(1), d);
            script.Globals["other"] = UserData.Create(new Ms(2), d);
            return (script, d);
        }

        /// <summary>A module that hands out and takes colours and positions, and a pack that lists it.</summary>
        private sealed class ValueRig
        {
            public readonly Rig Rig = new Rig();
            public readonly PackRuntime Pack;
            /// <summary>What <c>take</c> was given, as text.</summary>
            public readonly List<string> Took = new List<string>();
            /// <summary>How many calls got past reading their argument.</summary>
            public int Finished;

            public ValueRig()
            {
                var m = Rig.Module("t.val");
                m.Function("color", c => c.Return(ScriptValue.Of(new ScriptColor(
                    (byte)c.Args.OptNumber(0, 255), (byte)c.Args.OptNumber(1, 136), (byte)c.Args.OptNumber(2, 0)))));
                m.Function("position", c => c.Return(ScriptValue.Of(new ScriptPosition(
                    c.Args.OptNumber(0, 100), c.Args.OptNumber(1, 20), c.Args.OptNumber(2, -50), c.Args.OptNumber(3, 90)))));
                m.Function("color_table", c => c.Return(Wrapped(ScriptValue.Of(new ScriptColor(1, 2, 3)))));
                m.Function("position_table", c => c.Return(Wrapped(ScriptValue.Of(new ScriptPosition(1, 2, 3, 45)))));
                m.Function("take", c => Took.Add(Told(c.Args[0])));
                m.Function("floats", c =>
                    c.Return(ScriptValue.Of(ScriptColor.FromFloats(c.Args.Number(0), c.Args.Number(1), c.Args.Number(2)))));
                m.Function("paint", c => { c.Args.Color(0); Finished++; });
                m.Function("near", c => { c.Args.Position(0); Finished++; c.Return(ScriptValue.Of(true)); });
                m.Function("near_catch", c =>
                {
                    try { c.Args.Position(0); }
                    catch (Exception) { }
                    c.Return(ScriptValue.Of(true));
                });
                var lift = Rig.Kind<string>("elevator", _ => true);
                m.Function("lift", c => c.Return(ScriptValue.Of(lift, "one")));
                m.Function("opt", c => c.Return(
                    ScriptValue.Of(c.Args.OptColor(0, new ScriptColor(9, 9, 9))),
                    ScriptValue.Of(c.Args.OptPosition(1, new ScriptPosition(9, 9, 9)))));
                Pack = Rig.Load("case", Rig.AddOn("v = use('t.val', 1) log.info('loaded')"), Uses(("t.val", 1)));
                Logged(Rig, "loaded");
            }

            private static ScriptValue Wrapped(ScriptValue v)
            {
                var t = new ScriptTable();
                t["it"] = v;
                return ScriptValue.Of(t);
            }

            private static string Told(ScriptValue v)
            {
                if (v.AsTable != null) return "table " + Told(v.AsTable["it"]);
                var p = v.AsPosition;
                if (p.HasValue)
                    return v.Type + " " + string.Join(" ", new[] { p.Value.X, p.Value.Y, p.Value.Z, p.Value.Yaw }
                        .Select(n => n.ToString(CultureInfo.InvariantCulture)));
                return v.Type + " " + v.AsColor;
            }

            public DynValue Run(string code)
            {
                var r = Rig.Eval(Pack, "local v = use('t.val', 1) " + code);
                Check.That(r != null, code + ": " + Rig.LastErrors());
                return r;
            }

            /// <summary>The code gets as far as its last statement, which fails with this text.</summary>
            public void Fails(string code, string text)
            {
                // Caught in Lua: a pack with many uncaught errors is stopped.
                Rig.Host.Logs.Clear();
                var r = Run("log.info('here') local ok, e = pcall(function() " + code + " end) return ok, tostring(e)").Tuple;
                Logged(Rig, "here");
                Check.That(!r[0].Boolean, code + " didn't fail");
                Check.That(r[1].String.EndsWith(text, StringComparison.Ordinal), code + ": wanted \"" + text + "\", got " + r[1].String);
            }
        }

        static partial void Values12(List<GateCase> list)
        {
            Add(list, "MS1", () =>
            {
                var (script, d) = MsScript();
                Check.Equal("a+v", script.DoString("return 'a' .. v").String, "text on the left");
                Check.Equal("v+a", script.DoString("return v .. 'a'").String, "text on the right");
                return "__concat gets the sides in order";
            });
            Add(list, "MS2", () =>
            {
                var (script, d) = MsScript();
                Check.That(script.DoString("return v(1, 2)").Boolean, "__call wasn't asked");
                Check.Equal("v,1,2", d.Call, "what __call got");
                return "__call gets the userdata first";
            });
            Add(list, "MS3", () =>
            {
                var (script, _) = MsScript();
                var r = script.DoString("local t = {} t[v] = 'x' return t[same], t[other]").Tuple;
                Check.Equal("x", r[0].String, "an Equals object's entry");
                Check.That(r[1].IsNil(), "an unequal object found the entry");
                return "table keys go by Equals";
            });
            Add(list, "MS4", () =>
            {
                var (script, d) = MsScript();
                var r = script.DoString("return v == 5, v == nil, v == 'x', 5 == v, v == same").Tuple;
                for (int i = 0; i < 4; i++) Check.That(!r[i].CastToBool(), "comparison " + (i + 1) + " is true");
                Check.That(r[4].CastToBool(), "two equal userdata aren't ==");
                return "== with a foreign side is false; __eq asked " + d.Eq + " times";
            });
            Add(list, "MS5", () =>
            {
                var (script, d) = MsScript();
                script.DoString("v:go()");
                Check.That(d.MethodCall.HasValue, "the function didn't run");
                return "a ':' call on a userdata's function: IsMethodCall is " + d.MethodCall.Value;
            });
            Add(list, "VA1", () =>
            {
                var t = new ValueRig();
                var r = t.Run("local c = v.color() v.take(c) v.take({ it = c }) v.take(v.color_table()) " +
                    "return tostring(c), tostring(v.color_table().it)").Tuple;
                Check.Equal("#ff8800", r[0].String, "out, alone");
                Check.Equal("#010203", r[1].String, "out, in a table");
                Check.Equal("Color #ff8800 / table Color #ff8800 / table Color #010203", string.Join(" / ", t.Took), "back in");
                return "a colour goes out and in, alone and in a table";
            });
            Add(list, "VA2", () =>
            {
                var t = new ValueRig();
                var r = t.Run("local p = v.position() v.take(p) v.take({ it = p }) v.take(v.position_table()) " +
                    "local q = v.position_table().it return p.x, p.y, p.z, p.yaw, q.yaw").Tuple;
                Check.Equal("100 20 -50 90 45", string.Join(" ", r.Select(n => n.Number.ToString(CultureInfo.InvariantCulture))), "out");
                Check.Equal("Position 100 20 -50 90 / table Position 100 20 -50 90 / table Position 1 2 3 45",
                    string.Join(" / ", t.Took), "back in");
                return "a position goes out and in with its yaw, alone and in a table";
            });
            Add(list, "VA3", () =>
            {
                var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                comma.NumberFormat.NumberDecimalSeparator = ",";
                var before = Thread.CurrentThread.CurrentCulture;
                try
                {
                    Thread.CurrentThread.CurrentCulture = comma;
                    var t = new ValueRig();
                    var r = t.Run("local a, b, turned = v.position(), v.position(), v.position(100, 20, -50, 91) " +
                        "local t = {} t[a] = 'first' " +
                        "return a == b, a ~= turned, a == v.color(), a == 5, tostring(a), t[a], t[b] == nil").Tuple;
                    Check.That(r[0].Boolean, "two equal positions aren't ==");
                    Check.That(r[1].Boolean, "positions that differ by yaw are ==");
                    Check.That(!r[2].Boolean && !r[3].Boolean, "a position is == a colour or a number");
                    Check.Equal("(100.0, 20.0, -50.0)", r[4].String, "as text");
                    Check.Equal("first", r[5].String, "one userdata is one key");
                    Check.That(r[6].Boolean, "two equal positions are one table key");
                    r = t.Run("local a = v.position(1.5, 2, 3, 30) local b, f = a:offset(1, -1, 0.5), a:facing(180) " +
                        "return tostring(b), b.yaw, tostring(f), f.yaw, a.x").Tuple;
                    Check.Equal("(2.5, 1.0, 3.5)", r[0].String, "offset");
                    Check.Equal(30d, r[1].Number, "offset keeps yaw");
                    Check.Equal("(1.5, 2.0, 3.0)", r[2].String, "facing");
                    Check.Equal(180d, r[3].Number, "facing sets yaw");
                    Check.Equal(1.5, r[4].Number, "the first position is as it was");
                    t.Rig.Host.Logs.Clear();
                    t.Run("log.info(v.position())");
                    Logged(t.Rig, "(100.0, 20.0, -50.0)");
                    // The same text on Mono and .NET 6, and no "-0.0".
                    foreach (var (code, text) in new[]
                    {
                        ("v.position(-0.04, 0.05, 0.25)", "(0.0, 0.1, 0.3)"), ("v.position(0.15, 2.5, -0.35)", "(0.2, 2.5, -0.4)"),
                        ("v.position(1e300, -1e300, 0)", "(1E+300, -1E+300, 0.0)"),
                    })
                        Check.Equal(text, t.Run("return tostring(" + code + ")").String, code);
                    return "== by value, two table keys, printed with a point";
                }
                finally { Thread.CurrentThread.CurrentCulture = before; }
            });
            Add(list, "VA4", () =>
            {
                var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                comma.NumberFormat.NumberDecimalSeparator = ",";
                var before = Thread.CurrentThread.CurrentCulture;
                try
                {
                    Thread.CurrentThread.CurrentCulture = comma;
                    var t = new ValueRig();
                    var r = t.Run("local a, b, other = v.color(), v.color(), v.color(1, 2, 3) " +
                        "local t = {} t[a] = 'red team' " +
                        "return a == b, a == other, a == 'x', t[b], 'is ' .. a, a .. '!', a .. other, a .. 1.5, t[other] == nil").Tuple;
                    Check.That(r[0].Boolean && !r[1].Boolean && !r[2].Boolean, "==");
                    Check.Equal("red team", r[3].String, "equal colours are one table key");
                    Check.Equal("is #ff8800", r[4].String, "text on the left");
                    Check.Equal("#ff8800!", r[5].String, "text on the right");
                    Check.Equal("#ff8800#010203", r[6].String, "two colours");
                    Check.Equal("#ff88001.5", r[7].String, "a number");
                    Check.That(r[8].Boolean, "another colour found the entry");
                    t.Fails("local x = v.color() .. {}", "can't join a color and a table");
                    t.Fails("local x = v.color() .. areas.circle(0, 0, 5)", "can't join a color and an area");
                    t.Fails("local x = nil .. v.color()", "can't join a color and nil");
                    return "==, '..' and one table key";
                }
                finally { Thread.CurrentThread.CurrentCulture = before; }
            });
            Add(list, "VA5", () =>
            {
                var t = new ValueRig();
                t.Run("for n = 0, 255 do local c = v.color(n, 255 - n, n) v.take(v.floats(c.r, c.g, c.b)) end return 1");
                Check.Equal(256, t.Took.Count, "colours");
                for (int n = 0; n < 256; n++)
                {
                    Check.Equal("Color " + new ScriptColor((byte)n, (byte)(255 - n), (byte)n), t.Took[n], "byte " + n);
                    // Unity's colours are floats: the same has to hold for those.
                    var c = ScriptColor.FromFloats(n / 255f, n / 255f, n / 255f);
                    Check.Equal(n, (int)c.R, "as a float, byte " + n);
                }
                // Every byte divided by 255 comes back even when cut off, so the rounding shows only between two bytes.
                Check.Equal("#656464", ScriptColor.FromFloats(100.6 / 255, 100.4 / 255, 99.5 / 255).ToString(), "to the nearest");
                Check.Equal("#00ff00", ScriptColor.FromFloats(-1, 2, double.NaN).ToString(), "clamped");
                Check.That(ScriptColor.FromHex("#Ff8800", out var hex) && hex.Equals(new ScriptColor(255, 136, 0))
                    && ScriptColor.FromHex("010203", out hex) && hex.Equals(new ScriptColor(1, 2, 3)), "from hex");
                Check.That(!ScriptColor.FromHex("#ff880", out _) && !ScriptColor.FromHex("#gg8800", out _)
                    && !ScriptColor.FromHex(" ff8800", out _) && !ScriptColor.FromHex(null, out _), "bad hex is taken");
                return "all 256 bytes survive";
            });
            Add(list, "VA6", () =>
            {
                var t = new ValueRig();
                t.Fails("v.paint('red')", "bad argument #1 to 'paint' (a color like color.red, not a string)");
                t.Fails("v.paint(5)", "bad argument #1 to 'paint' (a color like color.red, not a number)");
                t.Fails("v.paint(nil)", "bad argument #1 to 'paint' (a color like color.red, not nil)");
                t.Fails("v.paint(v.position())", "bad argument #1 to 'paint' (a color like color.red, not a position)");
                t.Fails("v.paint(v.lift())", "bad argument #1 to 'paint' (a color like color.red, not an elevator)");
                t.Fails("v.near(players.all()[1])", "bad argument #1 to 'near' (a position, not a player: use player.position)");
                const string Wanted = "bad argument #1 to 'near' (a position like player.position or position.new(x, y, z))";
                t.Fails("v.near({ x = 1, y = 2, z = 3 })", Wanted);
                t.Fails("v.near(5)", Wanted);
                t.Fails("v.near(v.color())", Wanted);
                Check.Equal(0, t.Finished, "functions that went on after a bad argument");

                foreach (var (code, reason) in new[]
                {
                    ("nil", "no position"), ("v.position(1991, 0, 0, 0)", "position out of range"),
                    ("v.position(0, -1e9, 0, 0)", "position out of range"), ("v.position(0, 1e9, 0, 0)", "position out of range"),
                    ("v.position(0, 0, 1e9, 0)", "position out of range"),
                    ("v.position(0, 0, 0, 1e300)", "position out of range"),
                })
                {
                    t.Rig.Host.Logs.Clear();
                    foreach (var f in new[] { "near", "near_catch" })
                    {
                        var r = t.Run("local function ask() return v." + f + "(" + code + ") end " +
                            "local a, b = ask() local c, d = ask() return a, b, c, d").Tuple;
                        Check.That(r[0].IsNil() && r[2].IsNil(), f + "(" + code + ") gave a value");
                        Check.Equal(reason, r[1].String, f + "(" + code + ")");
                        Check.Equal(reason, r[3].String, f + "(" + code + "), again");
                    }
                    Check.Equal(0, t.Finished, "near went on after " + reason);
                }
                var lines = new ValueRig();
                lines.Rig.Host.Logs.Clear();
                lines.Run("local function ask() v.near(nil) end ask() ask() return 1");
                Check.Equal(1, lines.Rig.Host.Logs.Count(l => l.Contains("t.val.near: no position")),
                    "log lines for two calls from one line");
                Check.That(t.Run("return v.near(v.position(1990, -1990, 0, 0))").Boolean, "the edge is out of range");
                Check.Equal(1, t.Finished, "near with a good position");

                var o = t.Run("local c, p = v.opt() local d, q = v.opt(v.color(), v.position()) " +
                    "return tostring(c), tostring(p), tostring(d), tostring(q)").Tuple;
                Check.Equal("#090909 (9.0, 9.0, 9.0) #ff8800 (100.0, 20.0, -50.0)",
                    string.Join(" ", o.Select(x => x.String)), "the Opt forms");
                return "exact texts, and nil, reason without the function going on";
            });
            // Every read and call of the value types and of a thing is charged, so that a loop of them ends.
            Add(list, "VA8", () =>
            {
                var (rig, pack) = Kept12();
                long Charged(PackRuntime of, int times, Action act)
                {
                    of.Guard.Arm(1000, 10_000, long.MaxValue, long.MaxValue);
                    for (int i = 0; i < times; i++) act();
                    long used = of.Guard.Used;
                    of.Guard.Disarm();
                    return used;
                }
                DynValue Value(Rig r, PackRuntime of, string code)
                {
                    var v = r.Eval(of, "return " + code);
                    Check.That(v != null, code + ": " + r.LastErrors());
                    return v;
                }
                DynValue Read(PackRuntime of, DynValue on, string key) =>
                    on.UserData.Descriptor.Index(of.Script, on.UserData.Object, DynValue.NewString(key), false);
                // A method or a part to use later; reading it is charged too, so the guard has to be armed for it.
                DynValue Got(PackRuntime of, DynValue on, string key)
                {
                    DynValue got = null;
                    Charged(of, 1, () => got = Read(of, on, key));
                    return got;
                }
                DynValue Call(DynValue f, params DynValue[] args) =>
                    f.Callback.ClrCallback(null, new CallbackArguments(args, false));
                DynValue Meta(PackRuntime of, DynValue on, string name) =>
                    on.UserData.Descriptor.MetaIndex(of.Script, on.UserData.Object, name);

                DynValue p = Value(rig, pack, "p"), a = Value(rig, pack, "a"), o = Value(rig, pack, "o"),
                    at = Value(rig, pack, "position.new(1, 2, 3)"), red = Value(rig, pack, "color.red");
                foreach (var (name, on, key) in new[]
                {
                    ("p.id", p, "id"), ("a.is_valid", a, "is_valid"), ("o.kind", o, "kind"),
                    ("pos.x", at, "x"), ("color.r", red, "r"),
                })
                    Check.Equal(10L, Charged(pack, 10, () => Read(pack, on, key)), name + ", ten reads");

                foreach (var (name, on, meta, args) in new[]
                {
                    ("color ==", red, "__eq", new[] { red, red }), ("color tostring", red, "__tostring", new[] { red }),
                    ("color ..", red, "__concat", new[] { DynValue.NewString("x"), red }),
                    ("position ==", at, "__eq", new[] { at, at }), ("position tostring", at, "__tostring", new[] { at }),
                })
                {
                    var f = Meta(pack, on, meta);
                    Check.Equal(1L, Charged(pack, 1, () => Call(f, args)), name);
                }
                // A player's, an area's and an object's text is charged too; comparing them is free.
                foreach (var (name, on) in new[] { ("player", p), ("area", a), ("object", o) })
                {
                    var text = Meta(pack, on, "__tostring");
                    Check.Equal(1L, Charged(pack, 1, () => Call(text, on)), name + " tostring");
                    var equal = Meta(pack, on, "__eq");
                    Check.Equal(0L, Charged(pack, 1, () => Call(equal, on, on)), name + " ==");
                }

                var one = DynValue.NewNumber(1);
                foreach (var (name, on, method, args) in new[]
                {
                    ("pos:offset", at, "offset", new[] { at, one, one, one }), ("pos:facing", at, "facing", new[] { at, one }),
                    ("pos:distance_to", at, "distance_to", new[] { at, at }), ("p:distance_to", p, "distance_to", new[] { p, at }),
                    ("a:contains", a, "contains", new[] { a, p }), ("o:distance_to", o, "distance_to", new[] { o, at }),
                })
                {
                    var f = Got(pack, on, method);
                    Check.Equal(1L, Charged(pack, 1, () => Call(f, args)), name);
                }

                var (w, holding, _, _) = ChairAndLamp();
                var lamp = Value(w.Rig, holding, "lamp");
                var light = Got(holding, lamp, "light");
                Check.Equal(10L, Charged(holding, 10, () => Read(holding, lamp, "is_valid")), "thing.is_valid, ten reads");
                Check.Equal(10L, Charged(holding, 10, () => Read(holding, light, "thing")), "part.thing, ten reads");
                var same = Meta(holding, light, "__eq");
                Check.Equal(1L, Charged(holding, 1, () => Call(same, light, light)), "part ==");
                return "";
            });

            Add(list, "VA7", () =>
            {
                var t = new ValueRig();
                const string Pos = "a position can't be changed, use pos:offset(x, y, z) or position.new(x, y, z, yaw)";
                const string Col = "a color can't be changed, use color.rgb(r, g, b)";
                t.Fails("v.position().x = 1", Pos);
                t.Fails("v.position().extra = 1", Pos);
                t.Fails("rawset(v.position(), 'x', 1)", "");
                // The object doesn't count, as in every method.
                t.Fails("v.position():offset(1)", "bad argument #2 to 'position.offset' (number expected, got no value)");
                t.Fails("v.position():facing()", "bad argument #1 to 'position.facing' (number expected, got no value)");
                t.Fails("v.color().r = 1", Col);
                t.Fails("local a = v.position().yew", "position has no member 'yew', did you mean 'yaw'?");
                t.Fails("local a = v.position().altitude", "position has no member 'altitude'");
                t.Fails("local a = v.color().rr", "color has no member 'rr', did you mean 'r'?");
                t.Fails("local a = v.color()[12345]", "color has no member '12345'");
                t.Fails("v.position().offset(1, 2, 3)", "call it with ':' like pos:offset(x, y, z)");
                t.Fails("v.position().facing(90)", "call it with ':' like pos:facing(yaw)");
                return "read-only and strict";
            });
        }
    }
}
