using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // From the review of part C.
    internal static partial class GateCases
    {
        /// <summary>Equal by id, as a map's records: undo makes a new one and the old one isn't valid any more.</summary>
        private sealed class ById : Item
        {
            public int Id;
            /// <summary>How often two different ones were compared.</summary>
            public static int Asked;
            public override bool Equals(object obj)
            {
                Asked++;
                return obj is ById b && b.Id == Id;
            }
            public override int GetHashCode() => Id;
        }

        private static string Reported(Rig rig) => string.Join("|", rig.Reports.Select(r => r.What + ": " + r.Error.Message));

        private static void ThingReviewCases(List<GateCase> list)
        {
            Add(list, "SE12", () =>
            {
                // The mod made an equal item anew, and a script wrote or read through it: the new one is put back.
                foreach (var use in new[] { "a.light.label = 'n'", "local x = a.light.label" })
                {
                    var w = Settable(new ThingWorld());
                    var old = w.Items["a"] = new ById { Id = 1, Label = "Lamp", Lamp = new Lamp() };
                    var pack = Holding(w, "a");
                    var mode = Open(pack, "mode");
                    Ran(w, pack, mode, "a.light.label = 'm'");
                    old.Alive = false;
                    var now = w.Items["a"] = new ById { Id = 1, Label = "Lamp", Lamp = new Lamp { Number = 2, Label = "m" } };
                    Ran(w, pack, mode, "a = lib.get('a') " + use);
                    Check.Equal("set label a", Ended(w, pack, mode), "at the end, " + use);
                    Check.Equal("a", now.Lamp.Label, "the new one, " + use);
                }
                return "";
            });

            Add(list, "SE13", () =>
            {
                // A getter that gives nil, without a reset: said at the first write, under the mod.
                var w = Settable(new ThingWorld());
                string text = null;
                w.Light.Property("note", l => ScriptValue.Of(text), (l, set) =>
                {
                    if (set.Text(40, out var t)) text = t;
                });
                w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                var mode = Open(pack, "mode");
                Ran(w, pack, mode, "a.light.note = 'x' a.light.note = 'y'");
                Check.Equal("light.note can't be put back: its getter gave nil, which a setter never gets: give it a reset", Reported(w.Rig), "report");
                Check.Equal("y", text, "set all the same");
                return "";
            });

            Add(list, "SE14", () =>
            {
                // The setter ends the mode that holds the property, or the world.
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                var label = "map";
                Action end = null;
                w.Light.Property("bye", l => ScriptValue.Of(label), (l, set) =>
                {
                    if (!set.Text(40, out var t)) return;
                    if (t == "x") end();
                    if (t == "x") set.Warn("bye");
                    label = t;
                });
                w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                foreach (var how in new[] { "mode", "world" })
                {
                    var mode = Open(pack, how);
                    end = how == "mode" ? (Action)(() => pack.EndScope(mode, "end", false)) : () => rig.S.StopAll("over", false);
                    rig.S.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = mode, What = "eval",
                        Fn = pack.Script.LoadString("a.light.bye = 'first' a.light.bye = 'x'", null, "eval"),
                    });
                    rig.Idle();
                    Check.Equal("map", label, "after the " + how);
                    Check.Equal("", Reported(rig), "reports, " + how);
                }
                Check.That(rig.Host.Feeds.Contains("bye"), "the warning: " + string.Join("|", rig.Host.Feeds));
                return "";
            });

            Add(list, "SE15", () =>
            {
                // At putting back: a part function that throws counts as away, and a kept set is used up.
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                bool broken = false;
                ScriptSet kept = null;
                var horn = w.Module.Part<Lamp>("horn");
                var tone = "low";
                horn.Property("tone", l => ScriptValue.Of(tone), (l, set) =>
                {
                    kept = set;
                    if (set.Text(40, out var t)) tone = t;
                }, l => tone = "reset");
                horn.Property("pitch", l => ScriptValue.Of("p"), (l, set) => kept = set);
                w.Thing.Add(horn, i => broken ? throw new InvalidOperationException("no horn") : i.Lamp);
                w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                var mode = Open(pack, "one");
                Ran(w, pack, mode, "a.horn.tone = 'high'");
                broken = true;
                Ended(w, pack, mode);
                broken = false;
                Check.Equal("reset", tone, "after a part function that throws");
                Check.Equal("horn.tone put back: no horn", Reported(rig), "reports");

                mode = Open(pack, "two");
                Ran(w, pack, mode, "a.horn.pitch = 'q'");
                Ended(w, pack, mode);
                rig.Reports.Clear();
                Check.Equal(ScriptValueType.Nil, kept.Value.Type, "a set kept from putting back");
                Check.Equal("horn.pitch used after it returned: keep the values, not the set", Reported(rig), "report");
                return "";
            });

            Add(list, "WA3", () =>
            {
                // A script that is stopped right after the write: the warning still comes.
                var w = Settable(new ThingWorld());
                Action stop = null;
                w.Light.Property("tag", l => ScriptValue.Of("start"), (l, set) =>
                {
                    set.Warn("careful");
                    stop?.Invoke();
                });
                w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                stop = () => pack.Guard.Budget = 0;
                Check.That(w.Rig.Eval(pack, "a.light.tag = 'x'") == null, "it wasn't stopped");
                Check.That(w.Rig.Host.Feeds.Contains("careful"), string.Join("|", w.Rig.Host.Feeds));
                return "";
            });

            Add(list, "TH15", () =>
            {
                // A method kept in a variable asks for the permission again.
                var w = Settable(new ThingWorld("test.things"));
                w.Rig.Approved.Add("things/test.things");
                w.Put("a", "Lamp");
                var pack = w.Rig.Load12("things", "", UsesThings + ", \"grants\": [\"test.things\"]");
                Check.That(w.Rig.Eval(pack, "a = use('test.things', 1).get('a') light = a.light fade = light.fade fade(light)") != null, w.Rig.LastErrors());
                int before = Made(w, "fade");
                Check.Equal(1, before, "calls");
                w.Rig.Approved.Clear();
                Refuses(w.Rig, pack, "fade(light)", "light.fade: the host took back the permission");
                Check.Equal(before, Made(w, "fade"), "calls after");
                return "";
            });

            Add(list, "WA2", () =>
            {
                // A text that changes can't fill the feed: 5 at once, then one every 10 seconds.
                var w = Settable(new ThingWorld());
                var rig = w.Rig;
                int n = 0;
                w.Module.Function("warn", c => c.Warn("late by " + ++n));
                var pack = Holding(w);
                int before = rig.Host.Feeds.Count;
                Check.That(rig.Eval(pack, "for i = 1, 5000 do lib.warn() end") != null, rig.LastErrors());
                Check.Equal(5000, n, "calls");
                Check.That(rig.Host.Feeds.Count - before == Limits.WarnBurst, "at once: " + (rig.Host.Feeds.Count - before));
                rig.Host.Time += Limits.WarnGapSeconds;
                before = rig.Host.Feeds.Count;
                Check.That(rig.Eval(pack, "for i = 1, 5000 do lib.warn() end") != null, rig.LastErrors());
                Check.Equal(1, rig.Host.Feeds.Count - before, "after the gap");
                return "";
            });

            Add(list, "MN3", () =>
            {
                // Only looking for a missing part asks for that part alone, and for no text.
                var w = new ThingWorld();
                int asked = 0, prints = 0;
                var thing = w.Module.Thing<Item>("thing", i => true);
                thing.Print(i =>
                {
                    prints++;
                    return i.Label;
                });
                for (int p = 0; p < 20; p++)
                {
                    int number = p;
                    thing.Add(w.Module.Part<Lamp>("p" + p), i =>
                    {
                        asked++;
                        return number == 0 ? i.Lamp : null;
                    });
                }
                w.Module.Function("get", c => c.Return(ScriptValue.Of(thing, w.Items[c.Args.Text(0)])));
                w.Put("a", "Lamp");
                var pack = Holding(w, "a");
                Check.That(w.Rig.Eval(pack, "local x = a.p0") != null, w.Rig.LastErrors());
                asked = prints = 0;
                Says(w.Rig, pack, "for i = 1, 100 do if a.p5 then return 'there' end end return 'not there'", "not there", "looks");
                Check.Equal("100 0", asked + " " + prints, "asked and printed");
                Refuses(w.Rig, pack, "local x = a.p5.x", "Lamp has no p5. It has: p0");
                return "";
            });

            Add(list, "TH14", () =>
            {
                // MoonSharp compares a userdata key with all the others: not by asking the mod each time.
                var w = new ThingWorld().Declare();
                var items = Enumerable.Range(0, 1000).Select(i => w.Items["i" + i] = new ById { Id = i, Label = "Item " + i }).ToArray();
                w.Module.Function("nth", c => c.Return(ScriptValue.Of(w.Thing, items[(int)c.Args.Number(0)])));
                var pack = Holding(w);
                ById.Asked = 0;
                Says(w.Rig, pack, "local t, n = {}, 0 for i = 0, 999 do t[lib.nth(i)] = i end " +
                    "for i = 0, 999 do if t[lib.nth(i)] == i then n = n + 1 end end return n", "1000", "keys");
                Check.That(ById.Asked <= 1000, "the mod was asked " + ById.Asked + " times");
                return "asked " + ById.Asked;
            });
        }
    }
}
