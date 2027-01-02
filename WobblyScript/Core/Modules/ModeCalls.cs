using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>modes</c>: a pack says what its modes do, and lists, starts and stops them.</summary>
    internal static class ModeCalls
    {
        internal static void Define(ModuleDef modes)
        {
            modes.Functions["register"] = new ModuleFn(ModeDeclared, max: 1);
            modes.Functions["all"] = new ModuleFn(ModesAll, max: 0);
            modes.Functions["start"] = new ModuleFn(ModeStart, max: 2);
            modes.Functions["stop"] = new ModuleFn(ModeStop, max: 1);
            modes.Facts["ended"] = p => EventDescriptor.Make(p, "modes.ended");
        }

        private static string Field(CallCtx c, Table t, string key, string fallback)
        {
            var v = t.Get(key);
            if (v.IsNil() && fallback != null) return fallback;
            if (v.Type != DataType.String) throw new ScriptRuntimeException(c.Name + ": " + key + " must be a string");
            return v.String;
        }

        private static DynValue Function(CallCtx c, Table t, string key, bool required)
        {
            var v = c.Pack.LuaFunction(t.Get(key));
            if (v.IsNil() && !required) return null;
            if (v.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": " + key + " must be a function");
            return v;
        }

        // The manifest has the mode and its name; the script gives it its functions.
        internal static DynValue ModeDeclared(CallCtx c)
        {
            if (c.Pack.Phase != Phase.Loading) throw CoreApi.Late(c);
            var t = c.ArgTable(0);
            foreach (var pair in t.Pairs)
            {
                var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                if (key == "name") throw new ScriptRuntimeException("the name stands in wobblyscript.json, not here");
                if (key != "id" && key != "on_start" && key != "on_stop")
                    throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
            }
            var declared = c.Pack.Info.Manifest.Modes;
            if (declared.Count == 0) throw new ScriptRuntimeException("wobblyscript.json lists no modes");
            if (t.Get("id").IsNil() && declared.Count > 1)
                throw new ScriptRuntimeException(c.Name + ": this pack has " + declared.Count + " modes, say which: " +
                    string.Join(" or ", declared.Select(m => "id = \"" + m.Id + "\"")));
            var id = Field(c, t, "id", declared[0].Id);
            var mode = declared.Find(m => m.Id == id)
                ?? throw new ScriptRuntimeException("wobblyscript.json has no mode '" + Texts.Cut(id, Limits.TraceNameChars) + "'" +
                    Members.DidYouMean(id, declared.Select(m => m.Id)));
            var start = Function(c, t, "on_start", true);
            var stop = Function(c, t, "on_stop", false);
            if (c.Pack.Modes.Any(m => m.Id == id)) throw new ScriptRuntimeException(c.Name + ": mode '" + id + "' is already registered");
            c.Pack.Modes.Add(new ModeDef { Id = id, Name = mode.Name, OnStart = start, OnStop = stop, Decl = mode });
            return DynValue.Nil;
        }

        // Other packs may not be there yet.
        private static void NotWhileLoading(CallCtx c)
        {
            if (c.Pack.Phase == Phase.Loading)
                throw new ScriptRuntimeException(c.Name + ": not while the script loads; call it in a function that runs later");
        }

        /// <summary>
        /// A mode as <c>modes.all</c> and <c>modes.ended</c> give it: new tables each time. <paramref name="decl"/> is null
        /// for a mode nobody has.
        /// </summary>
        internal static DynValue ModeEntry(Script script, string id, string name, string pack, ModeDecl decl, bool running, string map)
        {
            var entry = new Table(script);
            entry["id"] = id;
            entry["name"] = name;
            entry["pack"] = pack;
            entry["is_running"] = running;
            entry["without_map"] = decl != null && decl.WithoutMap;
            if (map != null) entry["map"] = map;
            if (decl == null) return DynValue.NewTable(entry);
            entry["short_name"] = decl.ShortName;
            entry["players"] = Players(script, decl.From, decl.To);
            if (decl.Needs != null) entry["needs"] = List(script, decl.Needs, Need);
            if (decl.Maps != null) entry["maps"] = List(script, decl.Maps, Map);
            return DynValue.NewTable(entry);
        }

        private static Table List<T>(Script script, List<T> from, Func<Script, T, Table> make)
        {
            var list = new Table(script);
            foreach (var x in from) list.Append(DynValue.NewTable(make(script, x)));
            return list;
        }

        private static Table Players(Script script, int? from, int? to)
        {
            if (from == null && to == null) return null;
            var players = new Table(script);
            if (from != null) players["from"] = from.Value;
            if (to != null) players["to"] = to.Value;
            return players;
        }

        private static Table Need(Script script, NeedDecl need)
        {
            var t = new Table(script);
            t["tag"] = need.Tag;
            t["name"] = need.Name;
            t["part"] = need.Part;
            t["least"] = need.Least;
            t["most"] = need.Most;
            t["numbered"] = need.Numbered;
            t["inside"] = need.Inside;
            t["kind"] = need.Kind;
            t["about"] = need.About;
            if (need.Values != null) t["values"] = List(script, need.Values, Value);
            return t;
        }

        private static Table Value(Script script, ValueDecl value)
        {
            var t = new Table(script);
            t["name"] = value.Name;
            t["type"] = value.Type;
            t["default"] = value.Default;
            t["about"] = value.About;
            return t;
        }

        private static Table Map(Script script, MapDecl map)
        {
            var t = new Table(script);
            t["id"] = map.Id;
            t["name"] = map.Name;
            t["short_name"] = map.ShortName;
            t["players"] = Players(script, map.From, map.To);
            t["world"] = map.World;
            if (map.Game != null)
            {
                var game = new Table(script);
                foreach (var version in map.Game) game.Append(DynValue.NewString(version));
                t["game"] = game;
            }
            return t;
        }

        internal static DynValue ModesAll(CallCtx c)
        {
            NotWhileLoading(c);
            var scheduler = c.Pack.Scheduler;
            var list = new Table(c.Pack.Script);
            foreach (var (pack, mode) in scheduler.RunningModes()
                    .OrderBy(m => m.Mode.Name, StringComparer.Ordinal).ThenBy(m => m.Pack.Info.Id, StringComparer.Ordinal))
            {
                var active = scheduler.ActiveMode?.Mode == mode ? scheduler.ActiveMode : null;
                list.Append(ModeEntry(c.Pack.Script, pack.Info.Id + ":" + mode.Id, mode.Name, pack.Info.Id, mode.Decl,
                    active != null, active?.Map));
            }
            return DynValue.NewTable(list);
        }

        internal static DynValue ModeStart(CallCtx c)
        {
            var id = c.ArgString(0);
            var map = StartMap(c);
            NotWhileLoading(c);
            var why = CorePermissions.Check(c.Pack, CorePermissions.ModesStart, c.Name)
                ?? (!c.Pack.Host.IsAuthority ? Reasons.NotHost
                    : c.Scope.Ending || c.Pack.Stopping ? Reasons.Stopped
                    : c.Pack.Scheduler.RequestStart(c.Pack, id, map));
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
        }

        // modes.start's options. The text means what the mode's pack says: nothing looks whether such a map exists.
        private static string StartMap(CallCtx c)
        {
            if (c.Args[1].IsNil()) return null;
            var options = c.ArgTable(1);
            foreach (var pair in options.Pairs)
                if (pair.Key.Type != DataType.String || pair.Key.String != "map")
                    throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
            var map = options.Get("map");
            if (map.IsNil()) return null;
            if (map.Type != DataType.String) throw new ScriptRuntimeException(c.Name + ": map must be a string");
            if (!PackManifest.Plain(map.String, Limits.MaxMapText))
                throw new ScriptRuntimeException(c.Name + ": map must be 1 to " + Limits.MaxMapText + " characters" + PackManifest.NoControl);
            return map.String;
        }

        // Only notes the wish: the scheduler ends the mode once the calling function ends or waits.
        internal static DynValue ModeStop(CallCtx c)
        {
            var text = c.Args[0];
            if (!text.IsNil() && text.Type != DataType.String)
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (string expected)");
            var active = c.Pack.Scheduler.ActiveMode;
            if (active == null || active.Pack != c.Pack || active.Scope.Ending)
                return DynValue.NewTuple(DynValue.False, DynValue.NewString(Reasons.NoMode));
            if (active.StopText == null)
            {
                active.StopText = text.IsNil() ? "" : Texts.Cut(text.String, Limits.ReasonChars);
                active.StopItem = c.Pack.CurrentItem;
            }
            return DynValue.True;
        }
    }
}
