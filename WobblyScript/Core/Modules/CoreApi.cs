using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// The core Lua API. Every call acts on the host only, or reaches players through the game's own replication or a
    /// vanilla-visible channel, so friends without mods can play.
    /// </summary>
    internal static class CoreApi
    {
        private static readonly string[] EventNames =
            { "world_unloading", "player_joined", "player_left", "player_died", "player_respawned", "player_seated", "player_unseated",
              "area_entered", "area_left", "object_gone" };
        private static readonly Regex Id = new Regex("^[a-z0-9][a-z0-9_.-]{0,63}\\z");

        /// <summary>Core's functions that differ for a pack of 1.2 or that only it has, by "module.function".</summary>
        internal static readonly Dictionary<string, ModuleFn> New = new Dictionary<string, ModuleFn>(StringComparer.Ordinal)
        {
            { "areas.circle", new ModuleFn(NewArguments.Circle, max: ModuleFn.ByReader) },
            { "areas.box", new ModuleFn(NewArguments.Box, max: ModuleFn.ByReader) },
            { "world.spawn", new ModuleFn(NewArguments.Spawn, max: ModuleFn.ByReader) },
            { "world.kinds", new ModuleFn(c => c.Pack.Scheduler.Objects.Spawnables(c), max: 1) },
            { "players.find", new ModuleFn(PlayersNamed, max: 1) },
            { "players.teleport", new ModuleFn(Teleports.Run, max: ModuleFn.ByReader) },
            { "use.use", new ModuleFn(UseNamed, max: ModuleFn.ByReader) },
            { "players.banner", new ModuleFn(BannerToAll, max: 2) },
            { "modes.register", new ModuleFn(ModeDeclared, true, 1) },
            { "modes.stop", new ModuleFn(ModeStop, max: 1) },
            { "events.on", new ModuleFn(EventsOnGone, max: ModuleFn.Any) },
            { "time.now", new ModuleFn(c => DynValue.NewNumber(c.Pack.Host.RealTime), max: 0) },
        };

        private static string MapName(MapKind map)
        {
            switch (map)
            {
                case MapKind.Island: return "island";
                case MapKind.Space: return "space";
                case MapKind.ArcadeLobby: return "arcade_lobby";
                case MapKind.Arcade: return "arcade";
                default: return "other";
            }
        }

        /// <summary>
        /// Core's libraries that only packs of 1.2 have. Not in the registry: CALLS1 and LUA compare that with the 1.1 page.
        /// </summary>
        internal static readonly List<ModuleDef> NewLibraries = new List<ModuleDef> { PositionLibrary.Make(), ColorLibrary.Make(), StoredCalls.Library() };

        /// <summary>Core's values that only a pack of 1.2 has, by "library.name": not in the registry either.</summary>
        internal static readonly Dictionary<string, Func<PackRuntime, DynValue>> NewFacts =
            new Dictionary<string, Func<PackRuntime, DynValue>>(StringComparer.Ordinal)
            {
                { "storage.is_saved", p => DynValue.NewBoolean(p.Storage.Saved(p.Storage.World)) },

                { "world.hour", p => p.Scheduler.World.Hour() },
                { "world.weather", p => p.Scheduler.World.Weather() },
                { "world.map", p => DynValue.NewString(MapName(p.Host.Map)) },
                { "world.is_cheats_on", p => DynValue.NewBoolean(p.Host.CheatsOn) },
                { "players.joined", p => EventDescriptor.Make(p, "player_joined", "players.joined") },
                { "players.left", p => EventDescriptor.Make(p, "player_left", "players.left") },
                { "players.died", p => EventDescriptor.Make(p, "player_died", "players.died") },
                { "players.respawned", p => EventDescriptor.Make(p, "player_respawned", "players.respawned") },
                { "players.seated", p => EventDescriptor.Make(p, "player_seated", "players.seated") },
                { "players.unseated", p => EventDescriptor.Make(p, "player_unseated", "players.unseated") },
            };

        public static void Register(ModuleRegistry reg)
        {
            var log = Def("log");
            log.Functions["info"] = new ModuleFn(c => Log(c, LogLevel.Info), true, ModuleFn.Any);
            log.Functions["warn"] = new ModuleFn(c => Log(c, LogLevel.Warning), true, ModuleFn.Any);
            log.Functions["error"] = new ModuleFn(c => Log(c, LogLevel.Error), true, ModuleFn.Any);

            var time = Def("time");
            time.Functions["real"] = new ModuleFn(c => DynValue.NewNumber(c.Pack.Host.RealTime), true, 0);
            time.Functions["game"] = new ModuleFn(c => DynValue.NewNumber(c.Pack.Host.GameTime), true, 0);

            var addons = Def("addons");
            addons.Functions["register"] = new ModuleFn(AddOnRegister, true, 1);

            var modes = Def("modes");
            modes.Functions["register"] = new ModuleFn(ModeRegister, true, 1);

            var events = Def("events");
            events.Events.AddRange(EventNames);
            events.Functions["on"] = new ModuleFn(EventOn, max: 2);
            events.Functions["off"] = new ModuleFn(EventOff, max: 1);

            var timer = Def("timer");
            timer.Functions["after"] = new ModuleFn(c => Timer(c, false), max: 2);
            timer.Functions["every"] = new ModuleFn(c => Timer(c, true), max: 2);
            timer.Functions["cancel"] = new ModuleFn(TimerCancel, max: 1);

            var players = Def("players");
            players.Functions["all"] = new ModuleFn(PlayersAll, max: 0);
            players.Functions["find"] = new ModuleFn(PlayersFind, max: 1);

            var areas = Def("areas");
            areas.Functions["circle"] = new ModuleFn(OldArguments.Circle);
            areas.Functions["box"] = new ModuleFn(OldArguments.Box);

            var world = Def("world");
            world.Functions["spawn"] = new ModuleFn(OldArguments.Spawn);
            world.Functions["spawnables"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Spawnables(c), max: 1);
            world.Functions["objects"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Objects(c), max: 0);
            world.Functions["hour"] = new ModuleFn(c => c.Pack.Scheduler.World.Hour(), max: 0);
            world.Functions["set_hour"] = new ModuleFn(c => c.Pack.Scheduler.World.SetHour(c), max: 2);
            world.Functions["weather"] = new ModuleFn(c => c.Pack.Scheduler.World.Weather(), max: 0);
            world.Functions["weathers"] = new ModuleFn(c => c.Pack.Scheduler.World.Weathers(c), max: 0);
            world.Functions["set_weather"] = new ModuleFn(c => c.Pack.Scheduler.World.SetWeather(c), max: 2);

            var settings = Def("settings");
            settings.Functions["get"] = new ModuleFn(SettingGet, true, 1);

            var notify = Def("notify");
            notify.Functions["banner"] = new ModuleFn(Banner, max: 3);

            var use = Def("use");
            use.Functions["use"] = new ModuleFn(Use, true, 2);

            var require = Def("require");
            require.Functions["require"] = new ModuleFn(Require.Run, true, 1);

            var task = Def("task");
            task.Functions["spawn"] = new ModuleFn(Tasks.Spawn, max: 1);
            New["task.spawn"] = new ModuleFn(TaskLibrary.Spawn, max: 1);
            New["task.delay"] = new ModuleFn(TaskLibrary.Delay, max: 2);
            New["task.every"] = new ModuleFn(TaskLibrary.Every, max: 2);
            New["task.wait"] = new ModuleFn(TaskLibrary.Wait, true, 1);

            var wait = Def("wait");
            wait.Functions["wait"] = new ModuleFn(Tasks.Wait, max: 1);

            var commands = Def("commands");
            commands.Functions["register"] = new ModuleFn(PackCommands.Register, true, 1);

            foreach (var d in new[] { log, time, addons, modes, events, timer, players, areas, world, settings, notify, use, require, task, wait, commands })
                reg.Register(d);
        }

        private static ModuleDef Def(string name) => new ModuleDef { Name = name, Major = 1, Owner = ModuleRegistry.CoreOwner };

        /// <summary>Core's modules as globals; "use", "require" and "wait" are global functions.</summary>
        public static void Install(Script s, PackRuntime pack)
        {
            foreach (var def in pack.Scheduler.Modules.All.Where(m => m.Owner == ModuleRegistry.CoreOwner && m.Fits(pack.Side, pack.Session)))
            {
                if (!pack.Old && def.Name == "wait") s.Globals.Set(def.Name, Removed(pack, def.Name));
                else if (def.Functions.TryGetValue(def.Name, out var global))
                {
                    if (!pack.Old && New.TryGetValue(def.Name + "." + def.Name, out var own)) global = own;
                    s.Globals.Set(def.Name, Boundary(pack, def, def.Name, global));
                }
                else s.Globals.Set(def.Name, pack.ModuleTable(s, def));
            }
            if (pack.Old) return;
            foreach (var def in NewLibraries) s.Globals.Set(def.Name, pack.ModuleTable(s, def));
            Global(s, pack, "print", c => Log(c, LogLevel.Info));
            Global(s, pack, "warn", c => Log(c, LogLevel.Warning));
        }

        // A global function that only a pack of 1.2 has.
        private static void Global(Script s, PackRuntime pack, string name, Func<CallCtx, DynValue> f)
        {
            var function = Boundary(pack, Def(name), name, new ModuleFn(f, true, ModuleFn.Any));
            pack.Charged.Add(function.Callback);
            s.Globals.Set(name, function);
        }

        // A global function that 1.2 took away: calling it says what to use.
        private static DynValue Removed(PackRuntime pack, string name)
        {
            var function = DynValue.NewCallback((exec, args) =>
            {
                pack.Charge();
                throw new ScriptRuntimeException(OldNames.Text("", name));
            }, name);
            pack.Charged.Add(function.Callback);
            return function;
        }

        /// <summary>Wraps a module function: refused during load unless load-safe, and no CLR exception reaches Lua raw.</summary>
        public static DynValue Boundary(PackRuntime pack, ModuleDef def, string fnName, ModuleFn f, LibraryRef library = null)
        {
            string name = def.Owner == ModuleRegistry.CoreOwner && def.Name == fnName ? fnName : def.Name + "." + fnName;
            return DynValue.NewCallback((exec, args) =>
            {
                pack.Charge();
                // Before anything else, also before a module's own "not ':'": world:spawn() passes world first.
                if (library != null && args.Count > 0 && ReferenceEquals(args[0].UserData?.Object, library))
                    throw new ScriptRuntimeException("call it with '.' like " + name + "(...)");
                if (pack.Old && pack.Phase == Phase.Loading && !f.LoadSafe)
                {
                    var msg = name + " can't be called while the pack loads; do it in an add-on's start or a mode's on_start";
                    if (pack.LoadRefused == null) pack.LoadRefused = msg;
                    throw new ScriptRuntimeException(msg);
                }
                var call = new CallCtx { Pack = pack, Def = def, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (def.Owner != ModuleRegistry.CoreOwner)
                {
                    if (!pack.Allowed(def)) throw new ScriptRuntimeException(name + ": the host took back the permission");
                    return ModuleCall(def, f, call);
                }
                if (!pack.Old && f.Max >= 0) call.NoMore(f.Max);
                Exception error;
                try
                {
                    return f.Fn(call);
                }
                catch (Exception e) { error = e; }      // no throw in here: see PackRuntime.Enter
                if (error is ScriptAbort || error is InterpreterException) throw error;
                pack.Scheduler.Once.Log(LogLevel.Error, "module " + name, name, "[" + pack.Info.Id + "] " + name + " failed: " + error);
                throw new ScriptRuntimeException(name + " failed (see log)");
            }, name);
        }

        // A module core doesn't own: its code may be slow, and may throw anything.
        private static DynValue ModuleCall(ModuleDef def, ModuleFn f, CallCtx c) => ModuleCode(def, c.Pack, c.Name, () => f.Fn(c));

        /// <summary>
        /// Every call into a mod's code goes through here: its functions, and what reads its things. It is timed, the pack is
        /// charged after it, and an exception is reported under the mod and reaches the script as "name failed".
        /// </summary>
        internal static T ModuleCode<T>(ModuleDef def, PackRuntime pack, string name, Func<T> f)
        {
            T result = default;
            Exception error = null;
            long began = pack.Clock.Ticks();
            try { result = f(); }
            catch (Exception e) { error = e; }      // no throw in here: see PackRuntime.Enter
            finally { Timed(def, pack, name, (pack.Clock.Ticks() - began) / (double)pack.Clock.TicksPerMs); }
            if (error != null && !(error is ScriptAbort || error is InterpreterException))
            {
                Complain(def, pack, name, name, error);
                error = new ScriptRuntimeException(name + " failed (see log)");
            }
            pack.Charge();      // the call may have used up the time or the memory
            if (error != null) throw error;
            return result;
        }

        internal static void Timed(ModuleDef def, PackRuntime pack, string name, double ms)
        {
            pack.Guard?.Excuse(ms);
            if (ms <= Limits.SlowCallMs) return;
            Complain(def, pack, name, "slow " + name, new TimeoutException("took " + (long)ms + " ms; the game froze for that long"));
            uint? remote = pack.CurrentRemote;
            if (remote.HasValue) pack.RemoteSlow(remote.Value, pack.Host.RealTime);
            else if (pack.Faults.Slow(pack.Host.RealTime)) pack.PendingFault = "too many slow calls to " + name;
        }

        private static void Complain(ModuleDef def, PackRuntime pack, string name, string what, Exception e)
        {
            if (def.Report != null) def.Report(what, e);
            else pack.Scheduler.Once.Log(LogLevel.Error, "module " + what, name, "[" + pack.Info.Id + "] " + what + " failed: " + e);
        }

        private static DynValue Log(CallCtx c, LogLevel level)
        {
            var b = new StringBuilder("[").Append(c.Pack.Info.Id).Append("] ");
            for (int i = 0; i < c.Args.Count && b.Length < Limits.LogLineChars; i++)
            {
                if (i > 0) b.Append(' ');
                var text = c.Args[i].ToPrintString() ?? "nil";      // raw: no __tostring
                b.Append(text, 0, Math.Min(text.Length, Limits.LogLineChars));
            }
            if (b.Length > Limits.LogLineChars) b.Length = Limits.LogLineChars;
            c.Pack.ScriptLog(level, b.ToString());
            return DynValue.Nil;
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
            var v = t.Get(key);
            if (v.IsNil() && !required) return null;
            if (v.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": " + key + " must be a function");
            return v;
        }

        /// <summary>A register call after the pack has loaded.</summary>
        internal static ScriptRuntimeException Late(CallCtx c) => new ScriptRuntimeException(c.Name +
            (c.Pack.Old || c.Def.Name == "addons" ? " only works while the pack loads"
                : ": register modes and commands at the top of main.lua, before the first task.wait"));

        private static (string id, string name, Table t) Registration(CallCtx c)
        {
            if (c.Pack.Phase != Phase.Loading) throw Late(c);
            var t = c.ArgTable(0);
            var id = Field(c, t, "id", null);
            if (!Id.IsMatch(id)) throw new ScriptRuntimeException(c.Name + ": id '" + id + "' must match [a-z0-9][a-z0-9_.-]{0,63}");
            var name = Field(c, t, "name", id);
            if (name.Length < 1 || name.Length > 64) throw new ScriptRuntimeException(c.Name + ": name must be 1 to 64 characters");
            return (id, name, t);
        }

        private static DynValue AddOnRegister(CallCtx c)
        {
            var (id, name, t) = Registration(c);
            var start = Function(c, t, "start", true);
            if (c.Pack.AddOns.Any(a => a.Id == id)) throw new ScriptRuntimeException(c.Name + ": add-on '" + id + "' is already registered");
            if (c.Pack.AddOns.Count >= Limits.MaxAddOns) throw new ScriptRuntimeException(c.Name + ": too many add-ons (max " + Limits.MaxAddOns + ")");
            c.Pack.AddOns.Add(new AddOnDef { Id = id, Name = name, Start = start });
            return DynValue.Nil;
        }

        private static DynValue ModeRegister(CallCtx c)
        {
            var (id, name, t) = Registration(c);
            var start = Function(c, t, "on_start", true);
            var stop = Function(c, t, "on_stop", false);
            if (c.Pack.Modes.Any(m => m.Id == id)) throw new ScriptRuntimeException(c.Name + ": mode '" + id + "' is already registered");
            if (c.Pack.Modes.Count >= Limits.MaxModes) throw new ScriptRuntimeException(c.Name + ": too many modes (max " + Limits.MaxModes + ")");
            c.Pack.Modes.Add(new ModeDef { Id = id, Name = name, OnStart = start, OnStop = stop });
            return DynValue.Nil;
        }

        // 1.2: the manifest has the mode and its name; the script gives it its functions.
        private static DynValue ModeDeclared(CallCtx c)
        {
            if (c.Pack.Phase != Phase.Loading) throw Late(c);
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

        // Only notes the wish: the scheduler ends the mode once the calling function ends or waits.
        private static DynValue ModeStop(CallCtx c)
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

        internal static string Where(CallCtx c) =>
            c.Exec?.CallingLocation == null ? "" : " " + c.Exec.CallingLocation.FormatLocation(c.Exec.GetScript(), true);

        /// <summary>A call that gave <c>nil, reason</c> where the script's line is worth telling, once per line.</summary>
        internal static void LogRefusal(CallCtx c, string reason)
        {
            var text = "[" + c.Pack.Info.Id + "] " + c.Name + ": " + reason + Where(c);
            c.Pack.Scheduler.Once.Log(LogLevel.Warning, "refused " + c.Name, text, text);
        }

        // Gone in 1.2, and still a function: only a call says which event the script wants.
        private static DynValue EventsOnGone(CallCtx c) => throw new ScriptRuntimeException(
            (c.Args[0].Type == DataType.String ? OldNames.Text("events.on", c.Args[0].String) : null) ?? OldNames.Text("events", "on"));

        private static DynValue EventOn(CallCtx c)
        {
            var name = c.ArgString(0);
            var fn = c.ArgFunction(1);
            int dot = name.LastIndexOf('.');
            if (dot >= 0) ModuleEvent(c, name, name.Substring(0, dot), name.Substring(dot + 1));
            else if (!EventNames.Contains(name))
                throw new ScriptRuntimeException("unknown event '" + name + "' (known: " + string.Join(", ", EventNames) + ")");
            var h = Connect(c, new EventKey(name), fn, "events." + name);
            if (!c.Scope.Ended) c.Pack.Listeners.Add(h);
            return DynValue.NewNumber(h.Token);
        }

        /// <summary>A new connection, not yet in the table; refused when the pack has as many as it may.</summary>
        internal static ScriptHandler Connect(CallCtx c, EventKey key, DynValue fn, string what)
        {
            var pack = c.Pack;
            if (pack.Old)
            {
                if (pack.HandlerCount >= Limits.MaxHandlers)
                    throw new ScriptRuntimeException(c.Name + ": too many handlers (max " + Limits.MaxHandlers + ")");
            }
            else if (pack.HandlerCount + pack.Queue.Onces >= Limits.MaxConnections)
            {
                // With the queued runs of a "once": players.joined:once in its own handler would fill the memory.
                // It asks the mods about every target, so at most once a second, and on their time: a script that tries again
                // in a loop at the limit must not hold the game.
                double now = pack.Host.RealTime;
                if (now - pack.Listeners.Swept >= Limits.HandleSweepSeconds)
                {
                    pack.Listeners.Swept = now;
                    long began = pack.Clock.Ticks();
                    try { pack.Listeners.EndInvalid(); }
                    finally { PlayerActions.Excuse(pack, began); }
                }
                if (pack.HandlerCount + pack.Queue.Onces >= Limits.MaxConnections)
                    throw new ScriptRuntimeException(c.Name + ": too many connections (max " + Limits.MaxConnections + ")");
            }
            return new ScriptHandler
            {
                Token = pack.Scheduler.NextToken(), Scope = c.Scope, Key = key, Fn = fn, Actor = pack.CurrentActor,
                FromRemote = pack.FromRemote, What = what + Where(c), Where = Where(c).TrimStart(),
            };
        }

        // "<module>.<event>": only of a module the pack lists, in the listed major.
        private static void ModuleEvent(CallCtx c, string full, string module, string name)
        {
            var pack = c.Pack;
            if (!pack.Info.Manifest.Uses.TryGetValue(module, out int major) && !pack.Info.Manifest.Optional.TryGetValue(module, out major))
                throw new ScriptRuntimeException(c.Name + ": " + module + " isn't in this pack's uses");
            var def = pack.Scheduler.Modules.Find(module, major, pack.Side, pack.Session);
            if (def == null || def.Owner == ModuleRegistry.CoreOwner || !def.Events.Contains(name))
                throw new ScriptRuntimeException("unknown event '" + full + "'");
        }

        private static DynValue EventOff(CallCtx c)
        {
            long token = (long)c.ArgNumber(0);
            foreach (var h in c.Pack.Scopes.SelectMany(s => s.Handlers).Where(h => h.Token == token).ToList())
                c.Pack.Listeners.Remove(h);
            c.Pack.Queue.RemoveAll(w => w.Token == token && !w.Started);
            return DynValue.Nil;
        }

        private static DynValue Timer(CallCtx c, bool repeat)
        {
            double seconds = c.ArgNumber(0);
            var fn = c.ArgFunction(1);
            return DynValue.NewNumber(AddTimer(c, seconds, fn, repeat).Token);
        }

        internal static ScriptTimer AddTimer(CallCtx c, double seconds, DynValue fn, bool repeat)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            if (c.Pack.TimerCount + c.Pack.Queue.Fired >= Limits.MaxTimers)
                throw new ScriptRuntimeException(c.Name + ": too many timers (" + Limits.MaxTimers +
                    "): this backstop stops a script that makes them in an endless loop");
            uint? remote = c.Pack.CurrentRemote;
            if (remote.HasValue && c.Pack.Scopes.Sum(s => s.Timers.Values.Count(x => x.RemoteFrom.HasValue)) >= Limits.RemoteTimers)
                throw new ScriptRuntimeException(c.Name + ": joined players' commands have too many timers (max " + Limits.RemoteTimers + ")");
            var t = new ScriptTimer
            {
                Token = c.Pack.Scheduler.NextToken(), Scope = c.Scope, Fn = fn, Interval = seconds, Repeat = repeat,
                Actor = c.Pack.CurrentActor, RemoteFrom = remote, FromRemote = c.Pack.FromRemote, About = c.Pack.CurrentAbout,
                Due = c.Pack.Host.RealTime + seconds, What = c.Name + Where(c), Where = Where(c).TrimStart(),
            };
            if (!c.Scope.Ended)
            {
                c.Scope.Timers.Add(t.Token, t);
                c.Scope.Pack.Timers.Add(t);
            }
            return t;
        }

        private static DynValue TimerCancel(CallCtx c)
        {
            long token = (long)c.ArgNumber(0);
            foreach (var scope in c.Pack.Scopes)
            {
                if (!scope.Timers.TryGetValue(token, out var t)) continue;
                c.Pack.Timers.Remove(t);
                scope.Timers.Remove(token);
            }
            c.Pack.Queue.RemoveAll(w => w.Token == token && !w.Started);
            return DynValue.Nil;
        }

        // The host's players first, then by id. 0 is an id like any other: the host's player 1 has it in the first world after the game starts.
        internal static List<PlayerInfo> Sorted(CallCtx c) => Sorted(c.Pack.Host, c.Pack.Host.Players());

        internal static List<PlayerInfo> Sorted(IHost host, IEnumerable<PlayerInfo> players)
        {
            bool authority = host.IsAuthority;
            return players.OrderByDescending(p => authority && p.IsLocal).ThenBy(p => p.Id).ToList();
        }

        private static DynValue PlayersAll(CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var p in Sorted(c)) list.Append(c.Pack.Handles.Get(p.Id, p));
            return DynValue.NewTable(list);
        }

        private static DynValue PlayersFind(CallCtx c)
        {
            var key = c.ArgString(0);
            var all = Sorted(c);
            foreach (var p in all)
                if (p.Id.ToString(CultureInfo.InvariantCulture) == key) return c.Pack.Handles.Get(p.Id, p);
            foreach (var p in all)
                if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)) return c.Pack.Handles.Get(p.Id, p);
            return DynValue.Nil;
        }

        // 1.2: an id, or a name, both as a script reads it and as it is.
        private static DynValue PlayersNamed(CallCtx c)
        {
            var key = c.ArgString(0);
            var all = Sorted(c);
            foreach (var p in all)
                if (p.Id.ToString(CultureInfo.InvariantCulture) == key) return c.Pack.Handles.Get(p.Id, p);
            var named = all.Where(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Texts.CleanName(p.Name), key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count == 1) return c.Pack.Handles.Get(named[0].Id, named[0]);
            var asked = Texts.Cut(Texts.CleanName(key), Limits.TraceNameChars);
            return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(named.Count == 0
                ? "no player called " + asked : named.Count + " players are called " + asked));
        }

        // The host's value of one of the manifest's settings.
        private static DynValue SettingGet(CallCtx c)
        {
            var pack = c.Pack;
            var id = c.ArgString(0);
            var setting = pack.Info.Manifest.Settings.Find(s => s.Id == id)
                ?? throw new ScriptRuntimeException(c.Name + ": the manifest has no setting '" + Texts.Cut(id, Limits.TraceNameChars) + "'");
            return SettingValue(pack, setting);
        }

        internal static DynValue SettingValue(PackRuntime pack, SettingDecl setting)
        {
            var stored = pack.Host.Setting(pack.Info.Id, setting.Id);
            if (setting.Number) return DynValue.NewNumber(setting.NumberOf(stored));
            var value = setting.Effective(stored);
            return setting.Toggle ? DynValue.NewBoolean(value == "true") : DynValue.NewString(value);
        }

        private static DynValue Banner(CallCtx c)
        {
            uint? target = c.Args[0].IsNil() ? (uint?)null : c.ArgPlayer(0).Id;
            if (!c.Pack.Old) return Send(c, target, 1);
            var text = Texts.Cut(c.ArgString(1), Limits.BannerChars);
            return Show(c, target, text, ReplaceKey(c, 2));
        }

        private static DynValue BannerToAll(CallCtx c)
        {
            if (c.Args[0].UserData?.Object is PlayerRef)
                throw new ScriptRuntimeException(c.Name + "(text) is for everyone, use player:banner(text) for one");
            return Send(c, null, 0);
        }

        /// <summary>1.2: the text and then the options, from argument <paramref name="first"/> on.</summary>
        internal static DynValue Send(CallCtx c, uint? target, int first)
        {
            var words = c.ArgString(first);
            // A banner may hold coloured text, whose tags must stay whole.
            var text = Texts.CutRich(words, Limits.BannerChars, Limits.BannerBytes);
            // CutRich gives null only for a text over the limit, whose own size is told then.
            int bytes = Encoding.UTF8.GetByteCount(text ?? words);
            if (bytes > Limits.BannerBytes)
                throw new ScriptRuntimeException(c.Name + ": that banner is too long to send: " +
                    bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes with its colour tags, at most " +
                    Limits.BannerBytes.ToString("N0", CultureInfo.InvariantCulture) + ". Shorten it or use fewer colours");
            return Show(c, target, text, ReplaceKey(c, first + 1));
        }

        private static DynValue Show(CallCtx c, uint? target, string text, string replace)
        {
            var why = target.HasValue && c.Pack.Host.PlayerById(target.Value) == null ? Reasons.PlayerLeft
                : c.Pack.Scheduler.Banners.Banner(c.Scope, target, text, replace);
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
        }

        // The banner's options: { replace = "key" } and nothing else.
        private static string ReplaceKey(CallCtx c, int at)
        {
            if (c.Args[at].IsNil()) return null;
            var t = c.ArgTable(at);
            foreach (var pair in t.Pairs)
                if (pair.Key.Type != DataType.String || pair.Key.String != "replace")
                    throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
            var key = t.Get("replace");
            if (key.Type != DataType.String || key.String.Length < 1 || key.String.Length > Limits.MaxReplaceKey)
                throw new ScriptRuntimeException(c.Name + ": replace must be a string of 1 to " + Limits.MaxReplaceKey + " characters");
            return key.String;
        }

        private static DynValue Use(CallCtx c)
        {
            var name = c.ArgString(0);
            double major = c.ArgNumber(1);
            var asked = name + " " + major.ToString(CultureInfo.InvariantCulture);
            // Another mod's module only with the name and major the manifest lists: UsesCheck and grants go by that list.
            if (!IsCoreModule(c, name) && !(major == (int)major && c.Pack.Info.Manifest.Names(name, (int)major)))
                return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(asked + " isn't in this pack's uses"));
            return Module(c, name, (int)major, asked, "grants");
        }

        // 1.2: the number is the manifest's.
        private static DynValue UseNamed(CallCtx c)
        {
            var name = c.ArgString(0);
            if (c.Args.Count > 1) throw new ScriptRuntimeException("use takes only the name: the number stands in wobblyscript.json");
            if (IsCoreModule(c, name) || NewLibraries.Any(d => d.Name == name))
                throw new ScriptRuntimeException(name + " is there already, use(...) is for other mods");
            var manifest = c.Pack.Info.Manifest;
            if (!manifest.Uses.TryGetValue(name, out int major) && !manifest.Optional.TryGetValue(name, out major))
                throw new ScriptRuntimeException(name + " isn't in this pack's \"uses\"");
            return Module(c, name, major, name, "permissions");
        }

        private static bool IsCoreModule(CallCtx c, string name) =>
            c.Pack.Scheduler.Modules.Named(name).Any(d => d.Owner == ModuleRegistry.CoreOwner);

        // The module, or nil and why not. "asked" is how the reason names it, "list" the manifest's key for permissions.
        private static DynValue Module(CallCtx c, string name, int major, string asked, string list)
        {
            var def = c.Pack.Scheduler.Modules.Find(name, major, c.Pack.Side, c.Pack.Session);
            if (def == null)
                return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(asked + " isn't installed"));
            // A required module's permission stopped the load already (Grants); an optional one answers here instead.
            if (def.Grant != null && c.Pack.Info.Manifest.Optional.ContainsKey(name))
            {
                if (!c.Pack.Info.Manifest.Permissions.Contains(def.Grant))
                    return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(name + " needs the permission " + def.Grant + " in " + list));
                if (!c.Pack.Allowed(def))
                    return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(def.Label + ": not allowed by the host"));
            }
            return c.Pack.ModuleTable(c.Exec.GetScript(), def);
        }
    }
}
