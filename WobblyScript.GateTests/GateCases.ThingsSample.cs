using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a map editor would write: records by id, a lamp, and a gate with a door and a button.
    internal static partial class GateCases
    {
        /// <summary>One record of the map file. Undo makes a new one with the same id.</summary>
        private sealed class MapRecord
        {
            public string Id, Label, Kind;
            public ScriptColor Color = new ScriptColor(255, 255, 255);
            public bool Open = false;
            public double X = 0, Y = 0, Z = 0, Yaw = 0;
        }

        /// <summary>What scripts did on top of the map; the map file never sees it.</summary>
        private sealed class MapSession
        {
            public ScriptColor? Color;
            public bool? Open;
        }

        /// <summary>What a script holds: the record's id only. Everything is looked up at each use.</summary>
        private sealed class MapThing
        {
            public readonly MapSample Map;
            public readonly string Id;
            public MapThing(MapSample map, string id) { Map = map; Id = id; }
            public MapRecord Record => Map.Records.TryGetValue(Id, out var r) ? r : null;
            public override bool Equals(object obj) => obj is MapThing t && t.Id == Id;
            public override int GetHashCode() => Id.GetHashCode();
        }

        private sealed class MapSample
        {
            public readonly Dictionary<string, MapRecord> Records = new Dictionary<string, MapRecord>();
            public readonly Dictionary<string, MapSession> Sessions = new Dictionary<string, MapSession>();
            public readonly List<string> Shown = new List<string>();
            public double Now = 0, LastPress = double.NegativeInfinity;
            private readonly Dictionary<string, string> names = new Dictionary<string, string>();   // kept for .name of a gone one

            public MapSession Of(MapThing t) => Sessions.TryGetValue(t.Id, out var s) ? s : Sessions[t.Id] = new MapSession();
            private MapSession Peek(MapThing t) => Sessions.TryGetValue(t.Id, out var s) ? s : null;
            public ScriptColor Color(MapThing t) => Peek(t)?.Color ?? t.Record?.Color ?? default(ScriptColor);
            public bool Open(MapThing t) => Peek(t)?.Open ?? t.Record?.Open ?? false;
            public void Show(MapThing t) { if (t.Record != null) Shown.Add(t.Record.Label + " " + Color(t) + " " + (Open(t) ? "open" : "shut")); }
            public MapThing Find(string label)
            {
                var r = Records.Values.FirstOrDefault(x => x.Label == label);
                if (r == null) return null;
                names[r.Id] = r.Label;
                return new MapThing(this, r.Id);
            }
            public string Name(MapThing t) => t.Record?.Label ?? (names.TryGetValue(t.Id, out var n) ? n : "?");
        }

        // The one method that both the game and the offline test call.
        private static void DeclareMap(ScriptModule m, MapSample map)
        {
            var thing = m.Thing<MapThing>("thing", t => t.Record != null);
            thing.Print(t => "\"" + map.Name(t) + "\"");
            thing.Position(t => t.Record == null ? (ScriptPosition?)null
                : new ScriptPosition(t.Record.X, t.Record.Y, t.Record.Z, t.Record.Yaw));
            thing.Property("name", t => ScriptValue.Of(map.Name(t))).WhenGone();

            var light = m.Part<MapThing>("light");
            light.Property("color", t => ScriptValue.Of(map.Color(t)), (t, set) =>
            {
                if (!set.Color(out var c)) return;
                map.Of(t).Color = c;
                map.Show(t);
            }, t =>
            {
                map.Of(t).Color = null;
                map.Show(t);
            });

            var door = m.Part<MapThing>("door");
            door.Property("is_open", t => ScriptValue.Of(map.Open(t))).Hint("use gate.door:open()");
            Action<bool, MapThing, ScriptCall> swing = (open, t, call) =>
            {
                if (map.Open(t) == open) { call.Return(ScriptValue.Of(true)); return; }
                map.Of(t).Open = open;
                call.OnEnd("open", () => { map.Of(t).Open = null; map.Show(t); });
                map.Show(t);
                call.Return(ScriptValue.Of(true));
            };
            door.Method("open", (t, call) => swing(true, t, call));
            door.Method("close", (t, call) => swing(false, t, call));
            door.Event("opened");

            var button = m.Part<MapThing>("button");
            button.Method("press", (t, call) =>
            {
                if (map.Now - map.LastPress < 0.25)
                {
                    call.Return(ScriptValue.Of(false), ScriptValue.Of("too fast"));
                    return;
                }
                map.LastPress = map.Now;
                map.Shown.Add("press " + map.Name(t));
                call.Return(ScriptValue.Of(true));
            });
            button.Event("pressed");

            thing.Add(light, t => t.Record?.Kind == "lamp" ? t : null);
            thing.Add(door, t => t.Record?.Kind == "gate" ? t : null);
            thing.Add(button, t => t.Record?.Kind == "gate" ? t : null);

            m.Property("red", () => ScriptValue.Of(new ScriptColor(255, 0, 0)));     // color.red comes with part B
            m.Property("count", () => ScriptValue.Of(map.Records.Count));
            m.Function("find", c =>
            {
                var label = c.Args.Text(0);
                var part = c.Args.OptPart(1, thing);
                var t = map.Find(label);
                if (t == null) c.Return(ScriptValue.Nil, ScriptValue.Of("no thing called " + label));
                else if (part != null && !thing.Has(t, part)) c.Return(ScriptValue.Nil, ScriptValue.Of(label + " has no " + part));
                else c.Return(ScriptValue.Of(thing, t));
            });
        }

        private static void ThingSampleCases(List<GateCase> list)
        {
            Add(list, "MAP1", () =>
            {
                var map = new MapSample();
                var offline = ScriptModules.Offline("mapoverlay.things", 1);
                DeclareMap(offline, map);
                Check.Equal("", string.Join("|", offline.Problems), "problems offline");
                Check.Equal("light,door,button", string.Join(",", offline.Declared().Parts.Select(p => p.Name)), "parts");

                map.Records["1"] = new MapRecord { Id = "1", Label = "Stage lamp", Kind = "lamp" };
                map.Records["2"] = new MapRecord { Id = "2", Label = "Main gate", Kind = "gate", X = 5 };
                var rig = new Rig();
                DeclareMap(rig.Module("mapoverlay.things"), map);
                var pack = rig.Load12("party", "local things = use('mapoverlay.things', 1)\n" +
                    "modes.register{ id = 'm', name = 'M', on_start = function()\n" +
                    " lamp = things.find('Stage lamp') gate = things.find('Main gate', 'door')\n" +
                    " lamp.light.color = things.red gate.door:open()\n" +
                    " log.info(tostring(lamp), lamp.light.color, gate.door.is_open, things.count, gate.position.x)\n" +
                    " log.info('press', gate.button:press()) log.info('press', gate.button:press())\n" +
                    " log.info('find', things.find('Main gate', 'light')) end }", ", \"uses\": { \"mapoverlay.things\": 1 }");
                rig.S.RequestMode("party:m");
                rig.Idle();
                var said = string.Join("|", rig.Host.Logs.Where(l => l.Contains("[party] ")));
                // Build Mode: the lamp is deleted, comes back by undo as a new record, and the mode ends after it.
                var old = map.Records["1"];
                map.Records.Remove("1");
                map.Records["1"] = new MapRecord { Id = "1", Label = old.Label, Kind = "lamp" };
                map.Shown.Clear();
                rig.S.RequestMode("none");
                rig.Idle();
                Check.Equal("Main gate #ffffff shut|Stage lamp #ffffff shut", string.Join("|", map.Shown), "put back");
                Check.Equal("", string.Join("|", rig.Reports.Select(r => r.What + ": " + r.Error.Message)), "reports");
                foreach (var line in new[] { "\"Stage lamp\" #ff0000 true 2 5", "press true", "press false too fast", "find nil Main gate has no light" })
                    Check.That(said.Contains("[party] " + line), line + ": " + said);
                return "";
            });
        }
    }
}
