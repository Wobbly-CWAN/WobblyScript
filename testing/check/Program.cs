using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript;
using WobblyScript.Testing;

/// <summary>A door that two packs and a mode hold open while a player closes it by hand, as in a map editor's test.</summary>
internal static class Program
{
    private sealed class Place
    {
        public string Id;
        public override bool Equals(object obj) => obj is Place p && p.Id == Id;
        public override int GetHashCode() => Id.GetHashCode();
    }

    // What the mod itself keeps: the map's state, and the scripts' on top of it.
    private static bool map;
    private static bool? scripts;
    private static ScriptThing<Place> thing;

    private static void Declare(ScriptModule m)
    {
        thing = m.Thing<Place>("thing", p => true);
        thing.Print(p => "\"" + p.Id + "\"");
        var door = m.Part<Place>("door");
        door.Property("is_open", p => ScriptValue.Of(scripts ?? map), (p, set) =>
        {
            if (set.Flag(out var open)) scripts = open;
        }, p => scripts = null);
        thing.Add(door, p => p);
        thing.Add(m.Part<Place>("light"), p => null);
        m.Function("find", c =>
        {
            var part = c.Args.OptPart(1, thing);
            var found = new Place { Id = c.Args.Text(0) };
            var why = thing.Missing(found, part);
            if (why != null) c.Return(ScriptValue.Nil, ScriptValue.Of(why));
            else c.Return(ScriptValue.Of(thing, found));
        });
    }

    private static void ByHand(bool open)
    {
        scripts = null;
        map = open;
        thing.Forget(new Place { Id = "Main gate" }, "door.is_open");
    }

    private static int failed;

    private static void Equal(string expected, string actual, string what)
    {
        if (expected == actual) return;
        failed++;
        Console.WriteLine("FAIL " + what + ": expected " + expected + ", got " + actual);
    }

    private static int Main()
    {
        var bench = new ScriptBench(devMode: true);
        Declare(bench.Module("mymap.things", grant: "mymap.things"));
        const string open = "gate = use('mymap.things', 1).find('Main gate') gate.door.is_open = true ";
        bench.Start("a", open);
        bench.Start("b", open + "modes.register{ id = 'm', name = 'M', on_start = function() gate.door.is_open = true end }");
        bench.Mode("b:m");
        Equal("true", bench.Run("a", "return gate.door.is_open"), "held open");
        ByHand(false);
        Equal("false", bench.Run("a", "return gate.door.is_open"), "closed by hand");
        bench.Mode(null);
        Equal("false", bench.Run("a", "return gate.door.is_open"), "after the mode");
        Equal("true", bench.Run("b", "gate.door.is_open = true return gate.door.is_open"), "set again");
        bench.Stop("a");
        Equal("True", scripts.ToString(), "after pack a");
        bench.Stop("b");
        Equal("", scripts.ToString(), "after pack b");
        bench.Start("c", "local things = use('mymap.things', 1) thing, why = things.find('Main gate', 'light') p = things.find('Main gate')");
        Equal("nil \"Main gate\" has no light. It has: door \"Main gate\"", bench.Run("c", "return thing, why, p"), "a missing part");
        Equal("error: c/run6:1: \"Main gate\" has no light. It has: door", bench.Run("c", "return p.light.color"), "an error");
        Equal("1", bench.Log.Count(l => l.Contains("mymap.things.find: \"Main gate\" has no light")).ToString(), "refusals logged");
        // Three packs hold it and the middle one ends: an older value that outlived Forget would show now.
        foreach (var pack in new[] { "d", "e", "f" }) bench.Start(pack, open);
        ByHand(false);
        bench.Stop("e");
        Equal("false", bench.Run("d", "return gate.door.is_open"), "an older value after a change by hand");
        Equal("", string.Join("|", bench.Problems), "problems");
        Console.WriteLine("RESULT testing fail=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
