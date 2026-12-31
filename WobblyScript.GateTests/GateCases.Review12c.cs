using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What the review of the mods' events and linked changes found (review-120-events-names.md).
    internal static partial class GateCases
    {
        // Lever "v" moves door "d"; its setter leaves the door alone when it is there already.
        private static (Links, PackRuntime, Scope, Node, Node) Levered()
        {
            var m = new Links { OnlyChanges = true };
            var door = m.Add("d", "door");
            var lever = m.Add("v", "switch", door);
            var pack = m.Pack("a", "v", "d");
            return (m, pack, Open(pack, "go"), lever, door);
        }

        // The linked changes noted on all held values together. Nothing outside PropertyHolds sees them.
        private static int Linked(Rig rig)
        {
            object Get(object of, string name) => of?.GetType()
                .GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(of);
            return ((IDictionary)Get(rig.S.Holds, "holds")).Values.Cast<object>()
                .SelectMany(hold => ((IEnumerable)Get(hold, "Entries")).Cast<object>())
                .Sum(entry => ((ICollection)Get(Get(entry, "From"), "Linked"))?.Count ?? 0);
        }

        private static void Review12c(List<GateCase> list)
        {
            // A lever the script lets go with nil takes the door along that its setter had moved.
            Add(list, "LK16", () =>
            {
                var m = new Links();
                var door = m.Add("d", "door");
                var own = m.Add("o", "door");
                var lever = m.Add("v", "switch", m.Add("w", "switch", door), own);
                var a = m.Pack("a", "v", "o");
                var b = m.Pack("b", "v");
                var one = Open(a, "go");
                var two = Open(b, "go");
                string Now() => lever.On + " " + door.On + " " + own.On;
                In(m.Rig, a, one, "v.switch.is_on = true");
                Check.Equal("True True True", Now(), "on");
                In(m.Rig, b, two, "v.switch.is_on = false");
                In(m.Rig, b, two, "v.switch.is_on = nil");
                Check.Equal("True True True", Now(), "b let go: a's again");
                In(m.Rig, a, one, "o.door.is_open = true v.switch.is_on = nil");
                Check.Equal("False False True", Now(), "a let go; the door it set itself since stays");
                b.EndScope(two, "end", false);
                a.EndScope(one, "end", false);
                Check.Equal("False False False 0", Now() + " " + m.Saved, "after both; " + m.Rig.LastErrors());
                return "";
            });

            // A lever whose setter only writes what changes: nil still takes the door along.
            Add(list, "HL1", () =>
            {
                var (m, pack, scope, lever, door) = Levered();
                In(m.Rig, pack, scope, "v.switch.is_on = true v.switch.is_on = true v.switch.is_on = nil");
                Check.Equal("False False 1", lever.On + " " + door.On + " " + door.Resets, m.Rig.LastErrors());
                return "";
            });

            Add(list, "HL2", () =>
            {
                var (m, pack, scope, lever, door) = Levered();
                In(m.Rig, pack, scope, "for i = 1, 200 do v.switch.is_on = true end");
                Check.Equal(1, Linked(m.Rig), "linked");
                In(m.Rig, pack, scope, "v.switch.is_on = nil");
                Check.Equal("False False", lever.On + " " + door.On, m.Rig.LastErrors());
                return "";
            });

            Add(list, "HL3", () =>
            {
                var (m, pack, scope, lever, door) = Levered();
                In(m.Rig, pack, scope, "v.switch.is_on = true v.switch.is_on = true d.door.is_open = true v.switch.is_on = nil");
                Check.Equal("False True", lever.On + " " + door.On, m.Rig.LastErrors());
                pack.EndScope(scope, "end", false);
                Check.That(!door.On, "after the end");
                return "";
            });

            Add(list, "HL4", () =>
            {
                var (m, pack, scope, lever, door) = Levered();
                In(m.Rig, pack, scope, "v.switch.is_on = true v.switch.is_on = true");
                pack.EndScope(scope, "end", false);
                Check.Equal("False False 3 1 0", lever.On + " " + door.On + " " + lever.Sets + " " + door.Resets + " " + m.Saved,
                    m.Rig.LastErrors());
                return "";
            });

            Add(list, "HL5", () =>
            {
                var (m, pack, scope, lever, door) = Levered();
                var other = m.Pack("b", "d");
                var theirs = Open(other, "go");
                In(m.Rig, other, theirs, "d.door.is_open = true");
                In(m.Rig, pack, scope, "v.switch.is_on = true v.switch.is_on = true v.switch.is_on = nil");
                Check.Equal("False True", lever.On + " " + door.On, "theirs stays; " + m.Rig.LastErrors());
                other.EndScope(theirs, "end", false);
                Check.That(!door.On, "after theirs");
                return "";
            });

            // The second write only changes one of the two doors.
            Add(list, "HL6", () =>
            {
                var m = new Links { OnlyChanges = true };
                var one = m.Add("d", "door");
                var two = m.Add("e", "door");
                m.Add("v", "switch", one, two);
                var pack = m.Pack("a", "v");
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "v.switch.is_on = true");
                one.On = false;
                In(m.Rig, pack, scope, "v.switch.is_on = true");
                Check.Equal("True True 2 1", one.On + " " + two.On + " " + one.Sets + " " + two.Sets, "written; " + m.Rig.LastErrors());
                In(m.Rig, pack, scope, "v.switch.is_on = nil");
                Check.Equal("False False", one.On + " " + two.On, m.Rig.LastErrors());
                return "";
            });

            Add(list, "HL7", () =>
            {
                var m = new Links { OnlyChanges = true };
                var one = m.Add("v", "switch");
                var two = m.Add("w", "switch", one);
                one.Targets.Add(two);
                var pack = m.Pack("a", "v");
                var scope = Open(pack, "go");
                In(m.Rig, pack, scope, "v.switch.is_on = true v.switch.is_on = true");
                Check.Equal("True True", one.On + " " + two.On, "on");
                In(m.Rig, pack, scope, "v.switch.is_on = nil");
                Check.Equal("False False", one.On + " " + two.On, m.Rig.LastErrors());
                return "";
            });

            // isValid finds a dead thing and calls Gone itself. It only fails on Mono without the copy.
            Add(list, "GO6", () =>
            {
                var rig = new Rig();
                var module = rig.Module("test.things");
                var items = Enumerable.Range(0, Limits.MaxConnections).Select(i => new Item { Label = "Item " + i }).ToArray();
                ScriptThing<Item> thing = null;
                thing = module.Thing<Item>("thing", i =>
                {
                    if (!i.Alive) thing.Gone(i, "found dead");
                    return i.Alive;
                });
                module.Function("nth", c => c.Return(ScriptValue.Of(thing, items[(int)c.Args.Number(0)])));
                var pack = rig.Load12("things", "", UsesThings);
                Keep(rig, pack, "lib = use('test.things') for i = 0, 1023 do lib.nth(i).gone:connect(function() end) end");
                items[3].Alive = items[9].Alive = false;
                Play(rig, 1.1);
                Keep(rig, pack, "players.died:connect(function() end)");
                Check.Equal("Running " + (Limits.MaxConnections - 1), pack.Info.State + " " + pack.Listeners.Count, rig.LastErrors());
                return "";
            });

            // A pack that only listens isn't told that its handler goes round.
            Add(list, "TE6d", () =>
            {
                var w = PressWorld(out _);
                var pack = Holding(w, "a");
                Keep(w.Rig, pack, "a.button.pressed:connect(function() a.button:press() end)");
                var two = w.Rig.Load12("two", "", UsesThings);
                Keep(w.Rig, two, "use('test.things').get('a').button.pressed:connect(function() end)");
                Keep(w.Rig, pack, "a.button:press()");
                w.Rig.Run(2000);
                var told = w.Rig.Host.Logs.Where(l => l.Contains("events in a row")).ToList();
                Check.Equal(1, told.Count, string.Join(" | ", told));
                Check.That(told[0].StartsWith("Warning [things] "), told[0]);
                return "";
            });

            // At the limit, a call that changes many things asks the mod about all of them once.
            Add(list, "LK17", () =>
            {
                var rig = new Rig();
                var module = rig.Module("test.things");
                var items = Enumerable.Range(0, Limits.MaxHolds + 100).Select(i => new Item { Label = "Item " + i, Gate = new Gate() }).ToArray();
                int asked = 0, next = 0;
                var thing = module.Thing<Item>("thing", i => { asked++; return true; });
                var door = module.Part<Gate>("door");
                door.Property("is_open", d => ScriptValue.Of(d.Open), (d, set) => d.Open = true);
                thing.Add(door, i => i.Gate);
                module.Function("open", c =>
                {
                    for (int n = (int)c.Args.Number(0); n > 0; n--) thing.SetByScript(items[next++], "door.is_open", ScriptValue.Of(true));
                });
                var pack = rig.Load12("things", "", UsesThings);
                Keep(rig, pack, "lib = use('test.things')");
                for (int i = 0; i < 4; i++) Keep(rig, pack, "lib.open(4096)");
                asked = 0;
                Keep(rig, pack, "lib.open(100)");
                Check.That(asked <= Limits.MaxHolds + 100, "isValid was asked " + asked + " times; " + rig.LastErrors());
                return "";
            });

            // print names a thing as tostring does.
            Add(list, "PT4", () =>
            {
                var w = new ThingWorld().Declare();
                w.Put("a", "Main bell");
                var pack = Holding(w, "a");
                Keep(w.Rig, pack, "print('say', a, a.button) print('say', tostring(a), tostring(a.button))");
                Check.Equal("\"Main bell\" button of \"Main bell\", \"Main bell\" button of \"Main bell\"", Said(w.Rig), w.Rig.LastErrors());
                return "";
            });
        }
    }
}
