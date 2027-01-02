using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal enum Phase { Loading, Loaded }

    internal sealed class ModeDef
    {
        public string Id;
        public string Name;
        public DynValue OnStart;
        public DynValue OnStop;
        /// <summary>What the manifest says about it.</summary>
        public ModeDecl Decl;
    }

    /// <summary>One started pack on one side: its Script, guard, scopes and queue.</summary>
    internal sealed class PackRuntime
    {
        public readonly Scheduler Scheduler;
        public readonly PackInfo Info;
        public readonly Side Side;
        public readonly SessionKind Session;
        public Script Script;
        /// <summary>The nil metatable's state; null until the pack's Script is built.</summary>
        public MissingParts NilParts;
        public Guard Guard;
        public Phase Phase = Phase.Loading;
        /// <summary>The pack's own scope: the main chunk's, and where the commands without a mode run.</summary>
        public Scope LoadScope;
        /// <summary>The live scopes: the pack's own and the active mode.</summary>
        public readonly List<Scope> Scopes = new List<Scope>();
        public readonly TimerHeap Timers = new TimerHeap();
        public readonly List<ModeDef> Modes = new List<ModeDef>();
        public readonly WorkQueue Queue = new WorkQueue();
        public readonly Stack<DynValue> Pool = new Stack<DynValue>();
        public readonly FaultCounter Faults = new FaultCounter();
        /// <summary>The connections of every scope.</summary>
        public readonly Listeners Listeners = new Listeners();
        public readonly HandleTable Handles;
        public readonly ObjectHandles ObjectHandles;
        /// <summary>What modules counted for this pack (ScriptCall.Quota).</summary>
        public readonly Dictionary<string, int> Quotas = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>What modules warned this pack's host about, with the line.</summary>
        private readonly HashSet<string> warned = new HashSet<string>(StringComparer.Ordinal);
        private readonly Bucket warnBucket = new Bucket(Limits.WarnBurst, 1.0 / Limits.WarnGapSeconds);
        /// <summary>The player the running resume acts for, or 0.</summary>
        public uint? CurrentActor;
        /// <summary>A module event was dropped on a full queue: it is logged once.</summary>
        /// <summary>The names <c>player:has_perm</c> asked the host about.</summary>
        public readonly HashSet<string> PermNames = new HashSet<string>(StringComparer.Ordinal);
        public bool PermCapLogged;
        /// <summary>When the pack last respawned each player, and last shook their camera.</summary>
        public readonly Dictionary<uint, double> RespawnAt = new Dictionary<uint, double>();
        /// <summary>When the pack last changed the hour, and the weather.</summary>
        /// <summary>Areas made so far: the next one is area#(AreaNumber + 1).</summary>
        public long AreaNumber;
        /// <summary>Things spawned so far: the next one is object#(ObjectNumber + 1).</summary>
        public long ObjectNumber;
        public readonly Bucket SpawnBucket = new Bucket(Limits.SpawnBurst, Limits.SpawnsPerSecond),
            MoveBucket = new Bucket(Limits.MovesPerSecond, Limits.MovesPerSecond);
        /// <summary>When the pack last looked for free spots.</summary>
        public readonly Bucket SpotsBucket = new Bucket(Limits.SpotsBurst, Limits.SpotsPerSecond);
        /// <summary>The item being resumed; null in an on_stop, and between resumes.</summary>
        public WorkItem CurrentItem;
        /// <summary>The joined player whose cmd the running item comes from, or 0.</summary>
        public uint? CurrentRemote => CurrentItem?.RemoteFrom;
        /// <summary>See <see cref="WorkItem.FromRemote"/>: copied to everything the running item makes.</summary>
        public bool FromRemote => CurrentItem != null && CurrentItem.FromRemote;
        /// <summary>See <see cref="WorkItem.About"/>: copied to what the running item makes, but not to a connection.</summary>
        public uint? CurrentAbout => CurrentItem?.About;
        /// <summary>
        /// How many C# calls that may call Lua the running resume is inside: no wait there. MoonSharp's own refusal can't be
        /// relied on, since after one nested call has returned it lets the outer one yield, which ends in a raw exception.
        /// </summary>
        public int Nested;

        /// <summary>The functions paused in a wait: asleep, or woken and not yet resumed.</summary>
        public int Paused => Scopes.Sum(s => s.Sleepers.Count) + Queue.Woken;
        public int PausedRemote => Scopes.Sum(s => s.Sleepers.Count(w => w.FromRemote)) + Queue.WokenRemote;
        public IEnumerable<WorkItem> PausedItems => Scopes.SelectMany(s => s.Sleepers).Concat(Queue.Where(w => w.Woken));

        /// <summary>The unfinished coroutines the script made itself; finished ones are dropped here.</summary>
        public int OwnCoroutines()
        {
            int n = 0;
            foreach (var scope in Scopes)
            {
                scope.Prune();
                n += scope.Own.Count;
            }
            return n;
        }

        /// <summary>Those of them that a joined player's cmd made.</summary>
        public int RemoteCoroutines() => Scopes.Sum(s => s.Own.Count(o => o.Remote));
        /// <summary>The files compiled at load, by pack-relative path: all that require can reach.</summary>
        public Dictionary<string, DynValue> Chunks;
        /// <summary>What each required file returned, by the name given to require.</summary>
        public readonly Dictionary<string, DynValue> Required = new Dictionary<string, DynValue>(StringComparer.Ordinal);
        /// <summary>The files being required, outermost first.</summary>
        public readonly List<string> Requiring = new List<string>();
        /// <summary>The compiled Lua functions of the modules the pack lists, by name.</summary>
        public readonly Dictionary<ModuleDef, List<(string Name, DynValue Chunk)>> LuaChunks =
            new Dictionary<ModuleDef, List<(string, DynValue)>>();
        /// <summary>The files behind <see cref="LuaChunks"/>: <c>utilities/podium.lua</c> to <c>utilities.podium</c>.</summary>
        private readonly Dictionary<string, string> luaFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<CommandDef> Commands = new List<CommandDef>();
        private readonly Dictionary<uint, List<double>> remoteFailures = new Dictionary<uint, List<double>>();
        private readonly Dictionary<uint, List<double>> remoteSlow = new Dictionary<uint, List<double>>();
        private readonly Dictionary<uint, double> remoteShutOut = new Dictionary<uint, double>();
        public double FrameMs;
        public long FrameAlloc;
        /// <summary>Instructions of the queued work this frame; with the two above and the peaks, <c>ws budget</c>.</summary>
        public long FrameInstructions;
        public long PeakInstructions;
        public double PeakMs;
        public long PeakAlloc;
        /// <summary>When a collection for its coroutines may be forced again, if the last one freed too few.</summary>
        public double CollectAfter = double.NegativeInfinity;
        private readonly Dictionary<string, HashSet<string>> errorTexts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> stoppedFeed = new Dictionary<string, double>(StringComparer.Ordinal);
        public long TotalAlloc;
        public double StartedAt;
        /// <summary>How long <see cref="Start"/> took, compile and debugger attach included.</summary>
        public double StartMs;
        /// <summary>How many times a call was paused to go on next frame.</summary>
        public long Pauses;
        public Scope CurrentScope;
        /// <summary>Why the pack is faulted once the running resume ends.</summary>
        public string PendingFault;
        public bool Stopping;
        public PackFiles Files;
        /// <summary>What the pack saves; null until it starts.</summary>
        public PackStorage Storage;
        /// <summary>Every CLR function reachable from _G, each of which charges the guard.</summary>
        public readonly HashSet<CallbackFunction> Charged = new HashSet<CallbackFunction>();

        private readonly Dictionary<ModuleDef, DynValue> moduleTables = new Dictionary<ModuleDef, DynValue>();
        private readonly Dictionary<ModuleDef, ScriptContext> contexts = new Dictionary<ModuleDef, ScriptContext>();
        /// <summary>The modules this pack's load started; their OnStop hooks run when it stops.</summary>
        private readonly List<ModuleDef> started = new List<ModuleDef>();
        private double logAllowance = Limits.LogBurstLines, logRefilled, logDroppedSince;
        private int logDropped;

        public PackRuntime(Scheduler scheduler, PackInfo info, Side side, SessionKind session)
        {
            Scheduler = scheduler;
            Info = info;
            Side = side;
            Session = session;
            Handles = new HandleTable(this);
            ObjectHandles = new ObjectHandles(this);
        }

        public IHost Host => Scheduler.Host;
        public ScriptContext ContextFor(ModuleDef def)
        {
            if (!contexts.TryGetValue(def, out var context)) contexts[def] = context = new ScriptContext(this, def);
            return context;
        }

        /// <summary>Whether the pack has this module: core's, or one its manifest lists by name and major (uses or optional).</summary>
        public bool Lists(ModuleDef def) =>
            def.Fits(Side, Session) && (def.Owner == ModuleRegistry.CoreOwner
                || Info.Manifest.Names(def.Name, def.Major));

        /// <summary>False once the host took back the permission a module needs, also while the pack runs.</summary>
        public bool Allowed(ModuleDef def) =>
            def.Grant == null || Scheduler.Options.GrantApproved != null && Scheduler.Options.GrantApproved(Info.Id, def.Grant);
        public Clock Clock => Scheduler.Clock;
        public string Name => Info.Manifest?.Name ?? Info.Id;
        public bool Live => Script != null && (Info.State == PackState.Loading || Info.State == PackState.Running);

        public int TimerCount => Scopes.Sum(s => s.Timers.Count);
        public int HandlerCount => Listeners.Count;

        /// <summary>The coroutines Lua created that aren't finished; finished ones are dropped here.</summary>
        public int LiveCoroutines()
        {
            int n = 0;
            foreach (var scope in Scopes)
            {
                scope.Prune();
                n += scope.Own.Count + scope.Sleepers.Count;
            }
            return n + Queue.Count(w => w.IsTask);
        }

        /// <summary>The one place that decides what running out of stack does: it drops the pack (D164).</summary>
        internal InterpreterException StackOverflow(string text, uint? remote)
        {
            if (!remote.HasValue) PendingFault = text;      // without this line it is an ordinary error
            return new OutOfStack(text);
        }

        /// <summary>
        /// What the log counts an error under. A pack isn't dropped for errors, so one whose text always changes would fill
        /// the log: after <see cref="Limits.ErrorTexts"/> different ones the rest of a place are counted together.
        /// </summary>
        public string ErrorKey(string what, string message)
        {
            if (!errorTexts.TryGetValue(what, out var texts)) errorTexts[what] = texts = new HashSet<string>(StringComparer.Ordinal);
            if (texts.Contains(message)) return message;
            if (texts.Count >= Limits.ErrorTexts) return "other errors";
            texts.Add(message);
            return message;
        }

        private readonly Dictionary<string, HashSet<string>> refusals = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        /// <summary>
        /// Dev mode: a mod's function answered nil or false and why. Once per line of script and reason, and at most
        /// <see cref="Limits.ErrorTexts"/> reasons a line: one with a number in it would else fill the log.
        /// </summary>
        public void Refused(string call, string why, string where)
        {
            if (!Scheduler.Options.DevMode()) return;
            var at = call + where;
            if (!refusals.TryGetValue(at, out var known)) refusals[at] = known = new HashSet<string>(StringComparer.Ordinal);
            if (known.Count >= Limits.ErrorTexts || !known.Add(why)) return;
            ScriptLog(LogLevel.Info, "[" + Info.Id + "] " + call + " " + Texts.Cut(why, Limits.ReasonChars) + where);
        }

        /// <summary>Whether the feed may say that this place was stopped: not again for a minute.</summary>
        public bool FeedStopped(string what, double now)
        {
            if (stoppedFeed.TryGetValue(what, out var at) && now - at < Limits.StoppedFeedSeconds) return false;
            stoppedFeed[what] = now;
            return true;
        }

        /// <summary>
        /// A joined player's cmd ran out of time, memory or stack.
        /// </summary>
        public void RemoteFailed(uint player, double now) => RemoteCount(remoteFailures, player, now, Limits.RemoteFailures);

        /// <summary>A joined player's cmd made a slow module call.</summary>
        public void RemoteSlow(uint player, double now) => RemoteCount(remoteSlow, player, now, Limits.FaultSlowCalls);

        private void RemoteCount(Dictionary<uint, List<double>> counts, uint player, double now, int limit)
        {
            if (!counts.TryGetValue(player, out var at)) counts[player] = at = new List<double>();
            at.RemoveAll(t => now - t > Limits.FaultWindowSeconds);
            at.Add(now);
            if (at.Count < limit) return;
            at.Clear();
            remoteShutOut[player] = now + Limits.RemoteShutOutSeconds;
        }

        /// <summary>A player who left takes along what their cmds did wrong: the number isn't used again.</summary>
        public void ForgetRemote(uint player)
        {
            remoteFailures.Remove(player);
            remoteSlow.Remove(player);
            remoteShutOut.Remove(player);
        }

        /// <summary>The entries of the three lists of joined players, for the gates.</summary>
        public int RemoteEntries => remoteFailures.Count + remoteSlow.Count + remoteShutOut.Count;

        /// <summary>Whether this player's cmd to the pack is refused for now.</summary>
        public bool ShutOut(uint player, double now) => remoteShutOut.TryGetValue(player, out var until) && now < until;

        /// <summary>Every CLR function a pack can reach calls this first: CLR calling CLR runs no instruction.</summary>
        public void Charge()
        {
            if (Guard == null) throw new ScriptAbort("unarmed", 0);
            Guard.Charge();
        }

        private DynValue asLua;

        /// <summary>
        /// A built-in such as <c>print</c> as a Lua function that calls it, anything else as it is. For every function a script
        /// hands over to be called later: MoonSharp makes a coroutine of a Lua function only.
        /// </summary>
        public DynValue LuaFunction(DynValue value)
        {
            if (value.Type != DataType.ClrFunction) return value;
            if (asLua == null) asLua = Script.LoadString("local f = ... return function(...) return f(...) end", null, "built-in");
            // In a coroutine of its own, as in Require.RunFile: after a nested Call, MoonSharp lets the outer call yield.
            var co = Scheduler.Take(this, asLua);
            co.Coroutine.AutoYieldCounter = 0;
            var made = co.Coroutine.Resume(value).ToScalar();
            Scheduler.Return(this, co);
            return made;
        }

        /// <summary>
        /// Every CLR function a pack can reach runs through here: Lua calling C#, which may call Lua again. On Windows .NET a
        /// rethrow inside a catch block keeps the stack of everything below it, and MoonSharp rethrows at every level, so an
        /// error crossing nested calls would need far more stack than the calls did. Leaving the catch block before throwing
        /// again frees it: the cost is one level's, however deep the error started.
        /// </summary>
        public DynValue Enter(CallbackFunction cb, ScriptExecutionContext ctx, CallbackArguments a)
        {
            Charge();
            Exception error = null;
            DynValue result = null;
            Nested++;
            try { result = cb.Invoke(ctx, a.GetArray(), a.IsMethodCall); }
            catch (Exception e) { error = e; }      // no throw in here
            Nested--;
            if (error == null) return result;
            if (error is ScriptAbort || error is InterpreterException) throw error;
            ExceptionDispatchInfo.Capture(error).Throw();       // a raw exception is logged with where it came from
            throw error;
        }

        public DynValue ModuleTable(ModuleDef def)
        {
            if (!moduleTables.TryGetValue(def, out var v))
            {
                moduleTables[def] = v = LibraryRef.Make(this, def);
            }
            return v;
        }

        public Scope NewScope(string id)
        {
            var scope = new Scope(id, this) { HostScope = Host.BeginScope(Info.Id + "/" + id) };
            Scopes.Add(scope);
            return scope;
        }

        public void ScriptLog(LogLevel level, string line)
        {
            FlushDroppedLog();
            if (logAllowance < 1)
            {
                if (logDropped++ == 0) logDroppedSince = Host.RealTime;
                return;
            }
            logAllowance--;
            Host.Log(level, line);
        }

        /// <summary>
        /// A module's warning, once per line and text. One that comes too soon after others is dropped and not remembered, so
        /// it can come again: a text with a counter in it would else fill the feed and the memory.
        /// </summary>
        public void Warn(string line, string text)
        {
            var full = Texts.Cut(line == null ? text : line + ": " + text, Limits.ReasonChars);
            if (warned.Contains(full) || !warnBucket.Take(Host.RealTime)) return;
            warned.Add(full);
            ScriptLog(LogLevel.Warning, "[" + Info.Id + "] " + full);
            Host.Feed(full);
        }

        /// <summary>Warns with the script's line, which core learns only before the next instruction.</summary>
        public void WarnAtLine(string text)
        {
            // No guard: the mod's code ended the world, and the pack with it.
            if (Guard == null) Warn(null, text);
            else Guard.AtLine(Script, line => Warn(line, text));
        }

        /// <summary>Gives back the log allowance for the time passed, and says what was dropped, at most once a second.</summary>
        public void FlushDroppedLog()
        {
            double now = Host.RealTime;
            logAllowance = Math.Min(Limits.LogBurstLines, logAllowance + (now - logRefilled) * Limits.LogLinesPerSecond);
            logRefilled = now;
            if (logDropped == 0 || now - logDroppedSince < 1.0) return;
            Host.Log(LogLevel.Warning, "[" + Info.Id + "] " + logDropped + " log lines dropped");
            logDropped = 0;
        }

        // ---- start

        /// <summary>UsesCheck and Grants, read and check again, build the Script, compile, then queue the main chunk. Sets Info's state.</summary>
        public bool Start()
        {
            Info.Reason = null;
            var watch = Stopwatch.StartNew();
            if (!Scheduler.Options.HeapMeterAllowed && Scheduler.MeterKind == MeterKind.Heap)
                return NotStarted(PackState.NotLoaded, "this game version can't measure script memory, so packs are off here (WobblyScript needs game 1.1 or later)");
            var reason = Missing(Info.Manifest);
            if (reason != null) return NotStarted(PackState.NotLoaded, reason);
            Files = PackSource.ReadFiles(Info.Dir, Side);
            if (Files.Error != null) return NotStarted(PackState.Refused, Files.Error);
            Info.Manifest = Files.Manifest;
            // The pack can have changed on disk since it was listed: what runs is what gets checked.
            reason = Missing(Info.Manifest);
            if (reason != null) return NotStarted(PackState.NotLoaded, reason);
            var unnamed = Grants.Unnamed(Info.Manifest, Scheduler.Modules);
            if (unnamed.Count > 0)
                Host.Log(LogLevel.Warning, "[" + Info.Id + "] no installed module names the permission " + string.Join(", ", unnamed) + "; ignored");

            CompileResult compiled;
            try
            {
                Script = Sandbox.NewScript(this);
                compiled = Compiler.CompileAll(Script, Info.Id, Files.Files);
                if (compiled.Error == null) compiled.Error = OldCalls() ?? CompileModules();
            }
            catch (Exception e)
            {
                Script = null;
                Host.Log(LogLevel.Error, "[" + Info.Id + "] couldn't be set up: " + e);
                return NotStarted(PackState.Refused, "internal error: " + e.GetType().Name);
            }
            if (compiled.Error != null)
            {
                Script = null;
                return NotStarted(PackState.Refused, compiled.Error);
            }
            Host.Log(LogLevel.Info, "[" + Info.Id + "] compiled " + Files.Files.Count + " files in " + compiled.Ms + " ms");

            Chunks = compiled.Chunks;
            Guard = new Guard(Clock, Scheduler.Meter);
            Script.AttachDebugger(Guard);
            Storage = Scheduler.Storages.Open(Info.Id);
            if (Scheduler.Stacks.Small) Script.Options.TailCallOptimizationThreshold = Limits.TailCallDepth;
            Info.State = PackState.Loading;
            Phase = Phase.Loading;
            var stacks = Scheduler.Stacks;
            if (!stacks.Small)
                Scheduler.Once.Log(LogLevel.Warning, "stacks", "missing", "scripts can have " + Limits.MaxCoroutines +
                    " paused functions instead of 256: this MoonSharp has no " + stacks.Missing);
            StartedAt = Host.RealTime;
            // The main chunk's scope is the pack's own.
            LoadScope = NewScope("pack");
            var entry = Side == Side.Client ? PackManifest.EntryClient : PackManifest.EntryServer;
            Scheduler.Enqueue(new WorkItem
            {
                Pack = this, Scope = LoadScope, Fn = compiled.Chunks[entry], What = "main chunk " + Info.Id + "/" + entry, IsStart = true,
                IsMain = true, Before = StartModules,
                Done = _ => Loaded(),
                Failed = why => Fault("failed to load: " + why),
            });
            StartMs = watch.Elapsed.TotalMilliseconds;
            return true;
        }

        // The log gets the old names the scan found. Null, or why they stop the pack: the first that does.
        private string OldCalls()
        {
            var finds = OldNameScan.Run(Files.Files);
            for (int i = 0; i < finds.Count && i < Limits.OldNameLines; i++)
                Host.Log(LogLevel.Warning, "[" + Info.Id + "] " + finds[i]);
            if (finds.Count > Limits.OldNameLines)
                Host.Log(LogLevel.Warning, "[" + Info.Id + "] and " + (finds.Count - Limits.OldNameLines) + " more");
            var first = finds.Find(f => f.Stops);
            if (first == null) return null;
            return first + (finds.Count == 1 ? "" : " (and " + (finds.Count - 1) + " more, see the log)");
        }

        // The Lua files of the modules the pack lists, each module with globals of its own. Null, or why the pack is refused.
        private string CompileModules()
        {
            foreach (var def in Scheduler.Modules.All.Where(d => d.Lua.Count > 0 && Lists(d)))
            {
                var files = def.Lua.Select(f => new PackFile { Path = f.Name + ".lua", Source = f.Source }).ToList();
                var compiled = Compiler.CompileAll(Script, def.Name, files, globals: Sandbox.ModuleGlobals(Script));
                if (compiled.Error != null) return compiled.Error;
                LuaChunks[def] = def.Lua.Select(f => (f.Name, compiled.Chunks[f.Name + ".lua"])).ToList();
                foreach (var f in def.Lua) luaFiles[def.Name + "/" + f.Name + ".lua"] = def.Name + "." + f.Name;
            }
            return null;
        }

        /// <summary>
        /// A script error's text. One from a module's Lua function gets the script's own line in front:
        /// <c>football/server/main.lua:87: in utilities.podium: utilities/podium.lua:31: ...</c>
        /// </summary>
        public string ErrorText(InterpreterException e)
        {
            var text = e.DecoratedMessage ?? e.Message;
            if (Script == null || luaFiles.Count == 0 || e.CallStack == null) return text;
            string called = null;
            // Innermost first: the last module function before the script's own file is the one the script called.
            foreach (var frame in e.CallStack)
            {
                var at = frame.Location;
                if (at == null || at.IsClrLocation) continue;
                var file = Script.GetSourceCode(at.SourceIdx).Name;
                if (luaFiles.TryGetValue(file, out var function)) called = function;
                else if (file.StartsWith(Info.Id + "/", StringComparison.Ordinal))
                {
                    // A module file that failed as it first ran left no frame: its own line starts the text.
                    if (called == null) luaFiles.TryGetValue(text.Split(':')[0], out called);
                    return called == null ? text : file + ":" + at.FromLine + ": in " + called + ": " + text;
                }
            }
            return text;
        }

        // A module that isn't here, or a permission the pack doesn't ask for or the host hasn't approved.
        private string Missing(PackManifest m) =>
            UsesCheck.Check(m, Side, Session, Scheduler.Modules)
            ?? Grants.Check(m, Side, Session, Scheduler.Modules, Scheduler.Options.GrantApproved);

        private bool NotStarted(PackState state, string reason)
        {
            reason = Texts.Cut(reason, Limits.ReasonChars);
            Info.State = state;
            Info.Reason = reason;
            var what = (state == PackState.NotLoaded ? "not loaded: " : "refused: ") + reason;
            Scheduler.KeepError(Info.Id, what);
            Host.Log(LogLevel.Warning, "[" + Info.Id + "] " + what);
            Scheduler.News.Moved();
            return false;
        }

        internal void Loaded()
        {
            var lost = Commands.FirstOrDefault(c => c.Mode != null && Modes.All(m => m.Id != c.Mode));
            if (lost != null)
            {
                Fault("failed to load: command " + lost.Name + ": no mode " + lost.Mode);
                return;
            }
            Phase = Phase.Loaded;
            Info.State = PackState.Running;
            Scheduler.News.Moved();
            CheckDeclaredModes();
        }

        // Before the main chunk's first line, since the script uses a module at once.
        private void StartModules()
        {
            foreach (var def in Scheduler.Modules.All.Where(m => Lists(m)).ToList())
            {
                started.Add(def);
                if (def.OnStart != null) RunHook(def.OnStart, def);
                if (Script == null) return;
            }
        }

        // The host window offers what the manifest declares, before any pack has run.
        private void CheckDeclaredModes()
        {
            var declared = Info.Manifest.Modes.Select(m => m.Id).ToList();
            var missing = declared.Except(Modes.Select(m => m.Id)).ToList();
            // modes.register refuses what the manifest doesn't list.
            foreach (var id in missing)
                Host.Log(LogLevel.Warning, "[" + Info.Id + "] wobblyscript.json lists the mode '" + id + "', but no modes.register is for it");
        }

        private void RunHook(Action<ScriptCtx> hook, ModuleDef def)
        {
            try { hook(new ScriptCtx { Pack = this }); }
            catch (Exception e) { Host.Log(LogLevel.Error, "module " + def.Name + " of " + def.Owner + " failed: " + e); }
        }

        // ---- end

        /// <summary>Removes everything a scope holds; for a started mode, after its on_stop when asked.</summary>
        public void EndScope(Scope scope, string why, bool runOnStop)
        {
            if (scope.Ended || scope.Ending) return;
            scope.Ending = true;
            // Ahead of on_stop: the moves that one asks for stay.
            Scheduler.Moves.Drop(scope);
            if (runOnStop && scope.Mode?.OnStop != null && scope.StartItem != null && scope.StartItem.Started && Script != null)
                Scheduler.RunNow(this, scope, scope.Mode.OnStop, new DynValue[0], scope.Id + " on_stop", null);
            scope.Ended = true;
            foreach (var t in scope.Timers.Values) Timers.Remove(t);
            scope.Timers.Clear();
            // Ahead of the ends: what those remove raises events, which this scope's own connections mustn't hear.
            for (int i = scope.Handlers.Count - 1; i >= 0; i--) Listeners.Remove(scope.Handlers[i]);
            scope.Sleepers.Clear();
            Queue.RemoveAll(w => w.Scope == scope);
            // A mode's waiting banners were said while it ran: they still go out, unless the pack stops too.
            if (Stopping || scope.Mode == null) Scheduler.Banners.DropScope(scope);
            var caller = Scheduler.Enter(null, true);
            try
            {
                for (int i = scope.Ends.Count - 1; i >= 0; i--) scope.Run(scope.Ends[i]);
                scope.Ends.Clear();
                scope.Run(scope.HostScope.End);
            }
            finally { Scheduler.Leave(caller); }
            scope.Own.Clear();
            Scopes.Remove(scope);
            // After on_stop: a mode's end is when its results are set.
            if (scope.Mode != null) Storage?.HandOver();
        }

        /// <summary>Ends every scope and drops the Script. Without Lua when the authority is gone or the pack faulted.</summary>
        public void Stop(string why, bool runLua)
        {
            if (Stopping || Script == null) return;
            Stopping = true;
            Scheduler.DropStart(this);
            var active = Scheduler.ActiveMode;
            if (active != null && active.Pack == this)
            {
                Scheduler.ActiveMode = null;
                // A fault tells the end itself, unless it only comes from this on_stop: it found no mode then.
                bool faulted = Info.State == PackState.Faulted;
                EndScope(active.Scope, why, runLua);
                if (!faulted)
                {
                    bool now = Info.State == PackState.Faulted;
                    Scheduler.News.Ended(new ScriptModeEnd
                    {
                        Id = active.Key, Name = active.Mode.Name, Map = active.Map, How = now ? "failed" : "stopped",
                        Why = now ? Info.Reason : why,
                    });
                }
            }
            foreach (var scope in Scopes.Where(s => s != LoadScope).ToList()) EndScope(scope, why, false);
            if (LoadScope != null) EndScope(LoadScope, why, false);
            var caller = Scheduler.Enter(null, true);
            try
            {
                foreach (var def in started)
                    if (def.OnStop != null) RunHook(def.OnStop, def);
            }
            finally { Scheduler.Leave(caller); }
            started.Clear();
            foreach (var context in contexts.Values) context.Drop();
            Queue.Clear();
            Listeners.Clear();
            Storage?.Close();
            Handles.Clear();
            ObjectHandles.Clear();
            Pool.Clear();
            moduleTables.Clear();
            Required.Clear();
            LuaChunks.Clear();
            luaFiles.Clear();
            Script.DetachDebugger();
            Script = null;
            NilParts = null;
            Guard = null;
            if (Info.State != PackState.Faulted) Info.State = PackState.Stopped;
            Scheduler.News.Moved();
            Host.Log(LogLevel.Info, "[" + Info.Id + "] stopped: " + why);
        }

        /// <summary>Drops the pack until the session ends.</summary>
        public void Fault(string reason)
        {
            if (Info.State == PackState.Faulted) return;
            reason = Texts.Cut(reason, Limits.ReasonChars);
            Info.State = PackState.Faulted;
            Info.Reason = reason;
            Scheduler.SessionFaults[Info.Id] = reason;
            Scheduler.KeepError(Info.Id, "faulted: " + reason);
            Host.Log(LogLevel.Error, "[" + Info.Id + "] faulted: " + reason);
            Host.Feed(Name + " stopped: " + reason);
            var mode = Scheduler.ActiveMode?.Pack == this ? Scheduler.ActiveMode : null;
            Stop(reason, false);
            if (mode == null) return;
            Host.ModeChanged("none");
            Scheduler.ModeEnded(mode, "failed", reason);
        }
    }
}
