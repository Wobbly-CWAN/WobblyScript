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

    // A press opens the main gate: by a script through SetByScript, else by hand.
    private static void Press()
    {
        if (!thing.SetByScript(new Place { Id = "Main gate" }, "door.is_open", ScriptValue.Of(true))) ByHand(true);
    }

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
        var button = m.Part<Place>("button");
        button.Event("pressed");
        button.Method("press", (p, call) =>
        {
            Press();
            thing.Raise(p, "button.pressed", ScriptValue.Nil);
        });
        thing.Add(button, p => p);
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
        const string open = "gate = use('mymap.things').find('Main gate') gate.door.is_open = true ";
        bench.Start("a", open);
        bench.Start("b", open + "modes.register{ id = 'm', on_start = function() gate.door.is_open = true end }");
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
        bench.Start("c", "local things = use('mymap.things') thing, why = things.find('Main gate', 'light') p = things.find('Main gate')");
        Equal("nil \"Main gate\" has no light. It has: door, button \"Main gate\"", bench.Run("c", "return thing, why, p"), "a missing part");
        Equal("error: c/run6:1: \"Main gate\" has no light. It has: door, button", bench.Run("c", "return p.light.color"), "an error");
        Equal("1", bench.Log.Count(l => l.Contains("mymap.things.find: \"Main gate\" has no light")).ToString(), "refusals logged");
        // Three packs hold it and the middle one ends: an older value that outlived Forget would show now.
        foreach (var pack in new[] { "d", "e", "f" }) bench.Start(pack, open);
        ByHand(false);
        bench.Stop("e");
        Equal("false", bench.Run("d", "return gate.door.is_open"), "an older value after a change by hand");
        foreach (var pack in new[] { "d", "f" }) bench.Stop(pack);
        // A pressed button opens the gate for the pack that pressed, until it stops.
        ByHand(false);
        const string find = "gate = use('mymap.things').find('Main gate') ";
        bench.Start("g", find + "gate.button:press()");
        Equal("true", bench.Run("g", "return gate.door.is_open"), "pressed by a script");
        bench.Stop("g");
        Equal("", scripts.ToString(), "after the pack that pressed");
        bench.Start("h", find + "gate.button.pressed:connect(function() gate.door.is_open = true end)");
        bench.Start("i", find + "gate.button:press()");
        bench.Stop("i");
        bench.Wait(0.1);
        Equal("True", scripts.ToString(), "opened by a handler");
        ByHand(false);
        Equal("false", bench.Run("h", "return gate.door.is_open"), "a change by hand wins");
        bench.Stop("h");
        Equal("False False", (scripts ?? false) + " " + map, "nothing put back over it");
        bench.Start("j", "joined = '' players.joined:connect(function(p) joined = joined .. p.name end)");
        Equal("Alice", bench.Run("j", "return joined"), "the player who was there");
        Equal("", string.Join("|", bench.Problems), "problems");
        Console.WriteLine("RESULT testing fail=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
