using System;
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
            modes.Functions["start"] = new ModuleFn(ModeStart, max: 1);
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
            c.Pack.Modes.Add(new ModeDef { Id = id, Name = mode.Name, OnStart = start, OnStop = stop });
            return DynValue.Nil;
        }

        // Other packs may not be there yet.
        private static void NotWhileLoading(CallCtx c)
        {
            if (c.Pack.Phase == Phase.Loading)
                throw new ScriptRuntimeException(c.Name + ": not while the script loads; call it in a function that runs later");
        }

        /// <summary>A mode as <c>modes.all</c> and <c>modes.ended</c> give it: a new table each time.</summary>
        internal static DynValue ModeEntry(Script script, string id, string name, string pack, bool running)
        {
            var entry = new Table(script);
            entry["id"] = id;
            entry["name"] = name;
            entry["pack"] = pack;
            entry["is_running"] = running;
            return DynValue.NewTable(entry);
        }

        internal static DynValue ModesAll(CallCtx c)
        {
            NotWhileLoading(c);
            var scheduler = c.Pack.Scheduler;
            var list = new Table(c.Pack.Script);
            foreach (var (pack, mode) in scheduler.RunningModes()
                    .OrderBy(m => m.Mode.Name, StringComparer.Ordinal).ThenBy(m => m.Pack.Info.Id, StringComparer.Ordinal))
                list.Append(ModeEntry(c.Pack.Script, pack.Info.Id + ":" + mode.Id, mode.Name, pack.Info.Id,
                    scheduler.ActiveMode?.Mode == mode));
            return DynValue.NewTable(list);
        }

        internal static DynValue ModeStart(CallCtx c)
        {
            var id = c.ArgString(0);
            NotWhileLoading(c);
            var why = CorePermissions.Check(c.Pack, CorePermissions.ModesStart, c.Name)
                ?? (!c.Pack.Host.IsAuthority ? Reasons.NotHost
                    : c.Scope.Ending || c.Pack.Stopping ? Reasons.Stopped
                    : c.Pack.Scheduler.RequestStart(c.Pack, id));
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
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
