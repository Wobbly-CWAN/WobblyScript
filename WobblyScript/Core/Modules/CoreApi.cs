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
        /// Core's libraries that aren't in the registry.
        /// </summary>
        internal static readonly List<ModuleDef> Libraries = new List<ModuleDef> { PositionLibrary.Make(), ColorLibrary.Make(), StoredCalls.Library() };

        public static void Register(ModuleRegistry reg)
        {
            // Gone in 1.2: empty libraries, whose members OldNames speaks for. events.on is a function, to name the event.
            var log = Def("log");
            var timer = Def("timer");
            var addons = Def("addons");
            var notify = Def("notify");
            var events = Def("events");
            events.Functions["on"] = new ModuleFn(EventsOnGone, max: ModuleFn.Any);

            var time = Def("time");
            time.Functions["now"] = new ModuleFn(c => DynValue.NewNumber(c.Pack.Host.RealTime), max: 0);

            var modes = Def("modes");
            modes.Functions["register"] = new ModuleFn(ModeCalls.ModeDeclared, true, 1);
            modes.Functions["all"] = new ModuleFn(ModeCalls.ModesAll, max: 0);
            modes.Functions["start"] = new ModuleFn(ModeCalls.ModeStart, max: 1);
            modes.Functions["stop"] = new ModuleFn(ModeCalls.ModeStop, max: 1);
            modes.Facts["ended"] = p => EventDescriptor.Make(p, "modes.ended");

            var players = Def("players");
            players.Functions["all"] = new ModuleFn(PlayerCalls.PlayersAll, max: 0);
            players.Functions["find"] = new ModuleFn(PlayerCalls.PlayersNamed, max: 1);
            players.Functions["teleport"] = new ModuleFn(Teleports.Run, max: ModuleFn.ByReader);
            players.Functions["banner"] = new ModuleFn(BannerCalls.BannerToAll, max: 2);
            players.Functions["status"] = new ModuleFn(BannerCalls.StatusToAll, max: 2);
            foreach (var name in new[] { "joined", "left", "died", "respawned", "seated", "unseated" })
            {
                var full = "players." + name;
                players.Facts[name] = p => EventDescriptor.Make(p, full);
            }

            var areas = Def("areas");
            areas.Functions["circle"] = new ModuleFn(Arguments.Circle, max: ModuleFn.ByReader);
            areas.Functions["box"] = new ModuleFn(Arguments.Box, max: ModuleFn.ByReader);

            var world = Def("world");
            world.Functions["spawn"] = new ModuleFn(Arguments.Spawn, max: ModuleFn.ByReader);
            world.Functions["objects"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Objects(c), max: 0);
            world.Functions["set_hour"] = new ModuleFn(c => c.Pack.Scheduler.World.SetHour(c), max: 2);
            world.Functions["weathers"] = new ModuleFn(c => c.Pack.Scheduler.World.Weathers(c), max: 0);
            world.Functions["set_weather"] = new ModuleFn(c => c.Pack.Scheduler.World.SetWeather(c), max: 2);
            world.Functions["kinds"] = new ModuleFn(c => c.Pack.Scheduler.Objects.Spawnables(c), max: 1);
            world.Facts["hour"] = p => p.Scheduler.World.Hour();
            world.Facts["weather"] = p => p.Scheduler.World.Weather();
            world.Facts["map"] = p => DynValue.NewString(MapName(p.Host.Map));
            world.Facts["is_cheats_on"] = p => DynValue.NewBoolean(p.Host.CheatsOn);

            var settings = Def("settings");

            var use = Def("use");
            use.Functions["use"] = new ModuleFn(UseNamed, max: ModuleFn.ByReader);

            var require = Def("require");
            require.Functions["require"] = new ModuleFn(Require.Run, true, 1);

            var task = Def("task");
            task.Functions["spawn"] = new ModuleFn(TaskLibrary.Spawn, max: 1);
            task.Functions["delay"] = new ModuleFn(TaskLibrary.Delay, max: 2);
            task.Functions["every"] = new ModuleFn(TaskLibrary.Every, max: 2);
            task.Functions["wait"] = new ModuleFn(TaskLibrary.Wait, true, 1);

            // Install puts the word about task.wait in its place.
            var wait = Def("wait");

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
                if (def.Name == "wait") s.Globals.Set(def.Name, Removed(pack, def.Name));
                else if (def.Functions.TryGetValue(def.Name, out var global))
                    s.Globals.Set(def.Name, Boundary(pack, def, def.Name, global));
                else s.Globals.Set(def.Name, pack.ModuleTable(def));
            }
            foreach (var def in Libraries) s.Globals.Set(def.Name, pack.ModuleTable(def));
            Global(s, pack, "print", c => Log(c, LogLevel.Info));
            Global(s, pack, "warn", c => Log(c, LogLevel.Warning));
        }

        // A global function that is none of the modules'.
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

        /// <summary>Wraps a module function: no CLR exception reaches Lua raw.</summary>
        public static DynValue Boundary(PackRuntime pack, ModuleDef def, string fnName, ModuleFn f, LibraryRef library = null)
        {
            string name = def.Owner == ModuleRegistry.CoreOwner && def.Name == fnName ? fnName : def.Name + "." + fnName;
            return DynValue.NewCallback((exec, args) =>
            {
                pack.Charge();
                // Before anything else, also before a module's own "not ':'": world:spawn() passes world first.
                if (library != null && args.Count > 0 && ReferenceEquals(args[0].UserData?.Object, library))
                    throw new ScriptRuntimeException("call it with '.' like " + name + "(...)");
                var call = new CallCtx { Pack = pack, Def = def, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (def.Owner != ModuleRegistry.CoreOwner)
                {
                    if (!pack.Allowed(def)) throw new ScriptRuntimeException(name + ": the host took back the permission");
                    return ModuleCall(def, f, call);
                }
                if (f.Max >= 0) call.NoMore(f.Max);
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

        /// <summary>A register call after the pack has loaded.</summary>
        internal static ScriptRuntimeException Late(CallCtx c) => new ScriptRuntimeException(c.Name +
            ": register modes and commands at the top of main.lua, before the first task.wait");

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

        /// <summary>A new connection, not yet in the table; refused when the pack has as many as it may.</summary>
        internal static ScriptHandler Connect(CallCtx c, EventKey key, DynValue fn, string what)
        {
            var pack = c.Pack;
            if (pack.HandlerCount + pack.Queue.Onces >= Limits.MaxConnections)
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

        // The host's value of one of the manifest's settings.
        internal static DynValue SettingValue(PackRuntime pack, SettingDecl setting)
        {
            var stored = pack.Host.Setting(pack.Info.Id, setting.Id);
            if (setting.Number) return DynValue.NewNumber(setting.NumberOf(stored));
            var value = setting.Effective(stored);
            return setting.Toggle ? DynValue.NewBoolean(value == "true") : DynValue.NewString(value);
        }

        // The number is the manifest's.
        private static DynValue UseNamed(CallCtx c)
        {
            var name = c.ArgString(0);
            if (c.Args.Count > 1) throw new ScriptRuntimeException("use takes only the name: the number stands in wobblyscript.json");
            if (IsCoreModule(c, name) || Libraries.Any(d => d.Name == name))
                throw new ScriptRuntimeException(name + " is there already, use(...) is for other mods");
            var manifest = c.Pack.Info.Manifest;
            if (!manifest.Uses.TryGetValue(name, out int major) && !manifest.Optional.TryGetValue(name, out major))
                throw new ScriptRuntimeException(name + " isn't in this pack's \"uses\"");
            return Module(c, name, major);
        }

        private static bool IsCoreModule(CallCtx c, string name) =>
            c.Pack.Scheduler.Modules.Named(name).Any(d => d.Owner == ModuleRegistry.CoreOwner);

        // The module, or nil and why not.
        private static DynValue Module(CallCtx c, string name, int major)
        {
            var def = c.Pack.Scheduler.Modules.Find(name, major, c.Pack.Side, c.Pack.Session);
            if (def == null)
                return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(name + " isn't installed"));
            // A required module's permission stopped the load already (Grants); an optional one answers here instead.
            if (def.Grant != null && c.Pack.Info.Manifest.Optional.ContainsKey(name))
            {
                if (!c.Pack.Info.Manifest.Permissions.Contains(def.Grant))
                    return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(name + " needs the permission " + def.Grant + " in permissions"));
                if (!c.Pack.Allowed(def))
                    return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(def.Label + ": not allowed by the host"));
            }
            return c.Pack.ModuleTable(def);
        }
    }
}
