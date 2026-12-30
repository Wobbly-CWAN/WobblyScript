using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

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
        }
    }
}
