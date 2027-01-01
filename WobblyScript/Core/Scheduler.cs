using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>One thing to run: the main chunk, a start, an event or timer callback.</summary>
    internal sealed class WorkItem
    {
        public PackRuntime Pack;
        public Scope Scope;
        public DynValue Fn;
        public DynValue[] Args = new DynValue[0];
        public string What;
        /// <summary>The timer whose callback it is, or null.</summary>
        public ScriptTimer Timer;
        /// <summary>The handler it is a run of, or null.</summary>
        public ScriptHandler Handler;
        /// <summary>The timer or handler it came from, or 0.</summary>
        public long Token;
        /// <summary>The player it acts for, or 0: copied from whatever created the timer, handler or function.</summary>
        public uint? Actor;
        /// <summary>
        /// The player this run is about, or null: the one in its event, else the one the function that raised it was about.
        /// A connection counts its errors by it.
        /// </summary>
        public uint? About;
        /// <summary>
        /// How many events in a row led to this run without a wait: handlers that set each other off count up, see
        /// <see cref="Limits.MaxEventChain"/>.
        /// </summary>
        public int Chain;
        /// <summary>Null until the first resume.</summary>
        public DynValue Co;
        /// <summary>Instructions over all resumes.</summary>
        public long Used;
        public bool Started;
        /// <summary>A task (task.spawn): the only item that may wait.</summary>
        public bool IsTask;
        /// <summary>A pack command (cmd): a joined player has at most one in a pack's queue.</summary>
        public bool IsCommand;
        /// <summary>A pack's main chunk or a mode's on_start: it gets <see cref="Limits.StartResumeMs"/>.</summary>
        public bool IsStart;
        /// <summary>A pack's main chunk: at its first wait the pack is loaded.</summary>
        public bool IsMain;
        /// <summary>Runs ahead of the first resume, outside the pack's time.</summary>
        public Action Before;
        /// <summary>Set by wait in the running resume: when the task goes on.</summary>
        public double? WakeAt;
        /// <summary>
        /// The joined player whose <c>cmd</c> it comes from, or 0: what goes wrong in it doesn't count against the pack. Kept by the
        /// tasks and <c>timer.after</c> calls it makes, which end with their first error; not by <c>timer.every</c> or a handler.
        /// </summary>
        public uint? RemoteFrom;
        /// <summary>
        /// A joined player's cmd, or made while one of those ran, however indirectly: what counts against their share of the
        /// paused functions. <see cref="RemoteFrom"/> says who gets the blame.
        /// </summary>
        public bool FromRemote;
        /// <summary>Back in the queue after a wait, not yet resumed.</summary>
        public bool Woken;
        /// <summary>It has waited in <c>task.wait</c>.</summary>
        public bool Waited;
        /// <summary>When and in what order it last went to sleep in <c>task.wait</c>.</summary>
        public double SleptAt;
        public long SleepSeq;
        /// <summary>What a call that waits for an answer returns, set when it has come (<see cref="Awaited"/>).</summary>
        public DynValue[] Answer;
        /// <summary>Taken out of its wait by <c>task:cancel()</c>: it never goes on.</summary>
        public bool Cancelled;
        public Action<DynValue> Done;
        public Action<string> Failed;
    }

    /// <summary>A pack's queue, run from the front: taking the first item off takes the same time however long the queue is.</summary>
    internal sealed class WorkQueue : IEnumerable<WorkItem>
    {
        private readonly List<WorkItem> items = new List<WorkItem>();
        private int head;       // the places before it are empty
        private int uncapped;       // timer callbacks and woken functions

        public int Count => items.Count - head;
        /// <summary>
        /// What <see cref="Limits.MaxQueue"/> counts: all but timer callbacks and woken functions, however many came due at once.
        /// </summary>
        public int Capped => Count - uncapped;
        /// <summary>The woken functions, and those of them from a joined player's cmd: still paused until they resume.</summary>
        public int Woken { get; private set; }
        public int WokenRemote { get; private set; }
        /// <summary>Fired <c>timer.after</c> callbacks: no longer among the scopes' timers, so the backstop adds them.</summary>
        public int Fired { get; private set; }
        /// <summary>Queued runs of a "once": no longer among the connections, so their limit adds them.</summary>
        public int Onces { get; private set; }
        public WorkItem this[int i] => items[head + i];

        public void Add(WorkItem w)
        {
            items.Add(w);
            Tally(w, 1);
        }

        private void Tally(WorkItem w, int by)
        {
            if (w.Timer != null || w.Woken) uncapped += by;
            if (w.Woken)
            {
                Woken += by;
                if (w.FromRemote) WokenRemote += by;
            }
            if (w.Timer != null && !w.Timer.Repeat) Fired += by;
            if (w.Handler != null && w.Handler.Once) Onces += by;
        }

        /// <summary>A woken item of this queue is about to resume.</summary>
        public void Unwoke(WorkItem w)
        {
            Tally(w, -1);
            w.Woken = false;
            Tally(w, 1);
        }

        public void Remove(WorkItem w)
        {
            int i = items.IndexOf(w, head);
            if (i < 0) return;
            Tally(w, -1);
            if (i != head)
            {
                items.RemoveAt(i);
                return;
            }
            items[head++] = null;
            if (head >= Count) Compact();
        }

        public void Clear()
        {
            items.Clear();
            head = uncapped = Woken = WokenRemote = Fired = Onces = 0;
        }

        public void RemoveAll(Predicate<WorkItem> match)
        {
            Compact();
            items.RemoveAll(w =>
            {
                if (!match(w)) return false;
                Tally(w, -1);
                return true;
            });
        }

        private void Compact()
        {
            items.RemoveRange(0, head);
            head = 0;
        }

        public IEnumerator<WorkItem> GetEnumerator()
        {
            for (int i = head; i < items.Count; i++) yield return items[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal sealed class ActiveMode
    {
        public PackRuntime Pack;
        public ModeDef Mode;
        public Scope Scope;
        /// <summary>What <c>modes.stop</c> was given, "" without a text, null while nobody asked.</summary>
        public string StopText;
        /// <summary>The run that asked.</summary>
        public WorkItem StopItem;
        public string Key => Pack.Info.Id + ":" + Mode.Id;
    }

    /// <summary>A mode a script asked for with <c>modes.start</c>, until it is switched on.</summary>
    internal sealed class PendingStart
    {
        public string Key;
        public PackRuntime Pack;
        public double At;
    }

    /// <summary>How a run ended, for the count of errors in a row. Skipped: an abort or <see cref="PausedFull"/>.</summary>
    internal enum RunEnd { Ended, Error, Skipped }

    /// <summary>The only place Lua runs.</summary>
    internal sealed class Scheduler
    {
        public readonly IHost Host;
        public readonly Clock Clock;
        private readonly int thread = Thread.CurrentThread.ManagedThreadId;
        public readonly Options Options;
        public CoStacks Stacks => Options.Stacks ?? CoStacks.Shared;
        public readonly ModuleRegistry Modules = new ModuleRegistry();
        public readonly BannerLimiter Banners;
        public readonly Tints Tints;
        public readonly StatusLines Statuses;
        public readonly Outfits Outfits;
        public readonly MoveQueue Moves;
        public readonly Drives Drives;
        public readonly Anchors Anchors;
        public readonly Cameras Cameras;
        public readonly AreaTable Areas;
        public readonly ObjectTable Objects;
        public readonly WorldChanges World;
        public readonly PropertyHolds Holds;
        /// <summary>The methods of mods' things that run now.</summary>
        public readonly List<ScriptCall> Methods = new List<ScriptCall>();
        public readonly LogOnce Once;
        public readonly PackCommands Commands;
        public readonly Func<long> Meter;
        public readonly MeterKind MeterKind;
        public readonly List<PackRuntime> Packs = new List<PackRuntime>();
        public ActiveMode ActiveMode;
        /// <summary>Why a mode refused or ended itself, by its key: shown behind its name until it starts again.</summary>
        public readonly Dictionary<string, string> ModeNotes = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>How far below the resume point a script may take the stack.</summary>
        public long StackCap = Limits.StackBytes;

        // Saved data.
        public readonly People People;
        public readonly Storages Storages;

        /// <summary>The mode to switch on once every started pack has loaded.</summary>
        public string StartingMode;
        /// <summary>
        /// The item being resumed, of whichever pack, or null: one pack's call can raise an event that another hears.
        /// </summary>
        public WorkItem Running;
        /// <summary>What knows who is there; null: nobody is known.</summary>
        public PlayerDiff Diff;
        /// <summary>Runs before a mode switch changes anything.</summary>
        public Action BeforeModeSwitch;
        /// <summary>Pack id to why it faulted: it stays dropped until the session ends.</summary>
        public readonly Dictionary<string, string> SessionFaults = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Each pack's last errors with their time, oldest first: <c>ws errors</c>. Kept until the game closes.</summary>
        public readonly Dictionary<string, Queue<string>> Errors = new Dictionary<string, Queue<string>>(StringComparer.Ordinal);

        private readonly Dictionary<string, PackInfo> asked = new Dictionary<string, PackInfo>(StringComparer.Ordinal);
        private string pendingMode;
        private PendingStart pendingStart;
        private double lastScriptStart = double.NegativeInfinity;
        private bool noStack;
        private long token;
        private readonly List<ScriptTimer> fired = new List<ScriptTimer>();
        private readonly List<WorkItem> woken = new List<WorkItem>();
        /// <summary>How often a waiting timer's time was looked at, for the gates.</summary>
        public long TimerLooks;
        private int first;
        private long heapBase = -1;
        private double lastHeapCheck;
        private long allocAtCheck;
        private double lastForced = double.NegativeInfinity;
        private bool forcedLogged;

        /// <summary>The mode or pack whose script called the mod's code that runs now; null: no script did.</summary>
        internal Scope Caller { get; private set; }
        /// <summary>Values are being put back or undone now.</summary>
        internal bool GoingBack { get; private set; }
        /// <summary>The linked changes since a script made its call.</summary>
        internal int LinkedSets;

        /// <summary>Says who is calling from now on; give what it returns to <see cref="Leave"/>, in a finally.</summary>
        internal (Scope, bool) Enter(Scope caller, bool goingBack)
        {
            var was = (Caller, GoingBack);
            if (Caller == null) LinkedSets = 0;
            Caller = caller;
            GoingBack = goingBack;
            return was;
        }

        internal void Leave((Scope, bool) was) => (Caller, GoingBack) = was;

        public Scheduler(IHost host, Clock clock, Options options)
        {
            Host = host;
            Holds = new PropertyHolds(this);
            Clock = clock;
            Options = options;
            MeterKind = options.MeterKind ?? AllocMeter.Kind;
            Meter = options.Meter ?? (options.MeterKind.HasValue ? AllocMeter.For(MeterKind) : AllocMeter.Now);
            Once = new LogOnce(host);
            Banners = new BannerLimiter(host, Once);
            Tints = new Tints(host, Once);
            Statuses = new StatusLines(host, Banners, Once);
            Outfits = new Outfits(host, Once);
            Moves = new MoveQueue(host);
            Areas = new AreaTable(this);
            Anchors = new Anchors(host, Once, Moves);
            Cameras = new Cameras(host);
            Drives = Moves.Drives = new Drives(this);
            Moves.Starting += (id, move) =>
            {
                Anchors.Starting(id, move);
                Areas.Moved(id);
            };
            Moves.Finished += (id, move, why) =>
            {
                Anchors.Finished(id, move, why);
                Areas.Moved(id);
            };
            Objects = new ObjectTable(this);
            World = new WorldChanges(this);
            host.BeforeSave += World.Saving;
            Commands = new PackCommands(this);
            CoreApi.Register(Modules);

            People = new People(host);
            Storages = new Storages(this);
        }

        /// <summary>Whether this is the thread the scheduler was made on.</summary>
        public bool OnMainThread => Thread.CurrentThread.ManagedThreadId == thread;

        /// <summary>Measures the stack left at the resume point and lowers the cap when it's short.</summary>
        public void Init()
        {
            long left = Options.StackLeft();
            if (left < 0 || left >= Limits.StackBytes + Limits.StackReserveBytes) return;
            StackCap = left - Limits.StackReserveBytes;
            if (StackCap < Limits.MinStackBytes)
            {
                noStack = true;
                Host.Log(LogLevel.Error, "only " + left / 1024 + " KB of stack left: no script pack is started");
                return;
            }
            Host.Log(LogLevel.Warning, "stack cap lowered to " + StackCap / 1024 + " KB (" + left / 1024 + " KB left)");
        }

        // Measured before every resume: a stop can come from deep in the game's or another mod's code. At or below 0 the call is
        // aborted on its first instruction.
        private long CapNow()
        {
            long left = Options.StackLeft();
            return left < 0 ? StackCap : Math.Min(StackCap, left - Limits.StackReserveBytes);
        }

        public long NextToken() => ++token;

        private double collected = double.NegativeInfinity;

        /// <summary>So that a pack at its limit of coroutines gets back those nobody uses.</summary>
        public void CollectCoroutines(PackRuntime pack)
        {
            double now = Host.RealTime;
            if (now - collected < Limits.CoroutineCollectSeconds || now < pack.CollectAfter) return;
            collected = now;
            long began = Clock.Ticks();
            Options.Collect();
            pack.Guard?.Forgive(Clock.Ticks() - began);      // the whole game's heap, not the script's time
            if (pack.OwnCoroutines() >= Limits.MaxOwnCoroutines) pack.CollectAfter = now + Limits.CoroutineHeldSeconds;
        }

        public PackRuntime Get(string id) => Packs.FirstOrDefault(p => p.Info.Id == id);

        /// <returns>The pack's runtime, or null when nothing started (the reason is on <paramref name="info"/>).</returns>
        public PackRuntime StartPack(PackInfo info, Side side, SessionKind session)
        {
            if (info.State != PackState.Duplicate) asked[info.Id] = info;
            if (noStack || info.State == PackState.Refused || info.State == PackState.Duplicate) return null;
            var old = Get(info.Id);
            if (old != null)
            {
                if (old.Live) return old;
                Packs.Remove(old);
            }
            if (SessionFaults.TryGetValue(info.Id, out var fault))
            {
                info.State = PackState.Faulted;
                info.Reason = Texts.Cut("stopped earlier in this session: " + fault, Limits.ReasonChars);
                return null;
            }
            var pack = new PackRuntime(this, info, side, session);
            if (!pack.Start()) return null;
            Packs.Add(pack);
            if (heapBase < 0)
            {
                heapBase = Options.HeapSize();
                lastHeapCheck = Host.RealTime;
                allocAtCheck = LiveAlloc();
            }
            return pack;
        }

        /// <summary>Stops every pack, the one with the active mode first.</summary>
        public void StopAll(string why, bool runLua)
        {
            foreach (var p in Packs.OrderByDescending(p => ActiveMode?.Pack == p).ToList()) p.Stop(why, runLua);
            Banners.Clear();
            Tints.Clear();
            Statuses.Clear();
            Outfits.Clear();
            Anchors.Clear();
            Cameras.Clear();
            Moves.Clear();
            Areas.Clear();
            Drives.Clear();
            Objects.Clear();
            World.Clear();
            Holds.Clear();

            Storages.Clear();
            People.Clear();

            pendingMode = null;
            pendingStart = null;
            lastScriptStart = double.NegativeInfinity;
            StartingMode = null;
            ModeNotes.Clear();
            heapBase = -1;
            lastForced = double.NegativeInfinity;
            forcedLogged = false;
            Once.Clear();
        }

        /// <summary>
        /// A reload in dev mode: every pack stops, with its Lua, and the faults are forgotten. The caller reads the packs
        /// anew and starts them with <see cref="StartPack"/>, which checks every module and permission again.
        /// </summary>
        public void UnloadAll(string why)
        {
            StopAll(why, true);
            SessionFaults.Clear();
            Packs.Clear();
        }

        public void KeepError(string pack, string text)
        {
            if (!Errors.TryGetValue(pack, out var kept)) Errors[pack] = kept = new Queue<string>();
            kept.Enqueue(DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " " + text);
            while (kept.Count > Limits.KeptErrors) kept.Dequeue();
        }

        public void Enqueue(WorkItem w) => w.Pack.Queue.Add(w);

        public void Tick()
        {
            if (StartingMode != null && !Packs.Any(p => p.Live && p.Info.State == PackState.Loading))
            {
                var key = StartingMode;
                StartingMode = null;
                if (key != "none") SwitchMode(key);
            }
            if (pendingMode != null)
            {
                var key = pendingMode;
                pendingMode = null;
                SwitchMode(key);
            }
            StartNoted();
            WakeTasks();       // due sleepers go before timers
            FireTimers();

            foreach (var p in Packs)
            {
                p.FrameMs = 0;
                p.FrameAlloc = 0;
                p.FrameInstructions = 0;
                p.FlushDroppedLog();
            }
            double allMs = 0;
            var order = Packs.Where(p => p.Live).ToList();
            if (order.Count > 0)
            {
                int start = first++ % order.Count;
                for (int i = 0; i < order.Count; i++)
                {
                    var pack = order[(start + i) % order.Count];
                    if (pack.Storage != null && !pack.Storage.Ready()) continue;
                    while (pack.Live && pack.Queue.Count > 0 && pack.FrameMs < Limits.PackFrameMs && allMs < Limits.AllFrameMs
                        && pack.FrameAlloc < Limits.PackFrameAllocBytes)
                    {
                        double before = pack.FrameMs;
                        bool done = RunOne(pack.Queue[0]);
                        allMs += pack.FrameMs - before;
                        if (!done) break;       // paused: the pack is done for this frame
                    }
                }
            }

            Banners.Tick();
            Tints.Tick();
            Statuses.Tick();
            Outfits.Tick();
            Moves.Tick();
            Drives.Tick();
            Anchors.Tick();
            Cameras.Tick();
            Objects.Tick();
            Areas.Tick();
            World.Tick();
            Storages.Tick();
            Once.Tick(Host.RealTime);
            CheckHeap();
        }

        // Both run every frame: nothing is allocated while nothing is due.
        private void WakeTasks()
        {
            double now = Host.RealTime;
            foreach (var pack in Packs)
            {
                if (!pack.Live) continue;
                foreach (var scope in pack.Scopes)
                    for (int i = scope.Sleepers.Count - 1; i >= 0; i--)      // a pack has at most MaxPaused
                    {
                        if (!(now >= scope.Sleepers[i].WakeAt)) continue;
                        woken.Add(scope.Sleepers[i]);
                        scope.Sleepers.RemoveAt(i);
                    }
                if (woken.Count == 0) continue;
                // The one due first, and of two due at once the one that went to sleep first.
                woken.Sort((a, b) => a.WakeAt != b.WakeAt ? a.WakeAt.Value.CompareTo(b.WakeAt.Value) : a.SleepSeq.CompareTo(b.SleepSeq));
                foreach (var w in woken)
                {
                    w.Used = 0;
                    w.Woken = true;
                    Enqueue(w);
                }
                woken.Clear();
            }
        }

        private void FireTimers()
        {
            double now = Host.RealTime;
            foreach (var pack in Packs)
            {
                if (!pack.Live) continue;
                var waiting = pack.Timers;
                while (waiting.Count > 0)
                {
                    TimerLooks++;
                    var first = waiting.First;
                    if (!(now >= first.Due)) break;
                    waiting.Remove(first);
                    fired.Add(first);
                }
                if (fired.Count == 0) continue;
                fired.Sort((a, b) => a.Token.CompareTo(b.Token));
                foreach (var t in fired) Fire(pack, t, now);
                fired.Clear();
            }
        }

        // A repeating timer is out of the heap until its callback ends, so it can't fire again before that.
        private void Fire(PackRuntime pack, ScriptTimer t, double now)
        {
            var item = new WorkItem
            {
                Pack = pack, Scope = t.Scope, Fn = t.Fn, What = t.What, Token = t.Token, Actor = t.Actor, Timer = t,
                RemoteFrom = t.Repeat ? null : t.RemoteFrom, FromRemote = t.FromRemote, About = t.About,
            };
            if (t.Repeat)
            {
                t.Due += t.Interval;
                if (t.Due <= now) t.Due = now + t.Interval;   // fell behind: once now, then on from here
                Action again = () =>
                {
                    if (t.Scope.Timers.ContainsKey(t.Token)) pack.Timers.Add(t);      // not cancelled or ended meanwhile
                };
                item.Done = _ => again();
                item.Failed = _ => again();
            }
            else t.Scope.Timers.Remove(t.Token);
            Enqueue(item);
        }

        /// <summary>
        /// <c>player_joined</c> and <c>player_left</c>: never dropped, however much is waiting.
        /// </summary>
        public void RaisePlayer(string name, uint id, PlayerInfo info)
        {
            // Nobody joins "a player": player_joined has the library's form only.
            object target = name == "players.joined" ? null : (object)id;
            RaiseCore(name, target, id, null, pack => new DynValue[0], pack => new[] { pack.Handles.Get(id, info) }, false);
        }

        /// <summary>
        /// One of core's events, for one pack's connections or (with <c>only</c> null) every pack's: first those to
        /// <c>target</c> with <c>own</c>, then the library's with <c>any</c>. Each makes a connection's own arguments; null
        /// leaves that form out. With <c>capped</c>, a pack with too much waiting misses it, as with a module's event.
        /// <c>about</c> is the player the event is about, or null: then the player the running function is about.
        /// </summary>
        public void RaiseCore(string name, object target, uint? about, PackRuntime only,
            Func<PackRuntime, DynValue[]> own, Func<PackRuntime, DynValue[]> any, bool capped)
        {
            about = about ?? Running?.About;
            foreach (var pack in Packs)
            {
                if (only != null && pack != only || !pack.Live) continue;
                if (target != null && own != null && !Deliver(pack, new EventKey(name, target), about, own, capped)) continue;
                if (any != null) Deliver(pack, new EventKey(name), about, any, capped);
            }
        }

        // False once the pack has too much waiting.
        private bool Deliver(PackRuntime pack, EventKey key, uint? about, Func<PackRuntime, DynValue[]> args, bool capped)
        {
            foreach (var h in pack.Listeners.For(key))
            {
                if (StoppedFor(h, about)) continue;
                if (capped && QueueFull(pack, key.Name)) return false;
                Queue1(pack, h, args(pack), about);
            }
            return true;
        }

        // Five errors in a row with this player: it doesn't run for them any more, and uses no place in the queue.
        private static bool StoppedFor(ScriptHandler h, uint? about) =>
            about.HasValue && h.Fails != null && h.Fails.TryGetValue(about.Value, out var n) && n >= Limits.ErrorsInARow;

        /// <summary>A player left the game: their connections end, and what was counted for them goes.</summary>
        public void PlayerGone(uint id)
        {
            foreach (var pack in Packs)
            {
                pack.Listeners.EndTarget(id);
                foreach (var h in pack.Scopes.SelectMany(s => s.Handlers)) h.Fails?.Remove(id);
                pack.ForgetRemote(id);
                pack.Money.Left(id);
            }
            Drives.Left(id);
            Moves.Left(id);
            Anchors.Left(id);
            Cameras.Left(id);
            Statuses.Left(id);
        }

        /// <summary>
        /// A mod says its thing is gone: the handlers of its <c>gone</c> are queued with why, then <see cref="Forget"/>. Never
        /// dropped on a full queue: the connections end right after, and there are at most <see cref="Limits.MaxConnections"/>.
        /// </summary>
        public void GoneThing(ModuleDef def, string key, HandleValue item, string why)
        {
            uint? about = Running?.About;
            foreach (var pack in Packs)
            {
                if (!pack.Live || !pack.Listeners.Hears(key) || !pack.Lists(def) || !pack.Allowed(def)) continue;
                foreach (var h in pack.Listeners.For(new EventKey(key, item)))
                    if (!StoppedFor(h, about)) Queue1(pack, h, new[] { DynValue.NewString(why) }, about);
            }
            Forget(item);
        }

        /// <summary>
        /// A mod's thing is gone. In every pack: its connections end, what scripts had set on it is forgotten and the undos
        /// kept by key for it are cancelled. No setter, reset or undo runs.
        /// </summary>
        public void Forget(HandleValue item)
        {
            foreach (var call in Methods)
                if (call.Thing.Equals(item)) call.ThingGone = true;
            // A map can lose thousands of things in one frame, and mostly no script has anything to do with them.
            bool connected = false, keyed = false;
            foreach (var pack in Packs)
            {
                if (!pack.Live) continue;
                connected |= pack.Listeners.Targets > 0;
                foreach (var scope in pack.Scopes) keyed |= scope.KeyedThings.Count > 0;
            }
            if (connected)
                foreach (var pack in Packs)
                    if (pack.Live) pack.Listeners.EndTarget(item);
            Holds.Forget(item);
            if (!keyed) return;
            foreach (var pack in Packs.Where(p => p.Live).ToList())
                foreach (var scope in pack.Scopes.ToList()) scope.DropKeyed(item);
        }

        /// <summary>
        /// A connection to players.joined gets one run for each player who is there already, the host's first. These are never
        /// dropped, and a "once" takes only the first.
        /// </summary>
        public void JoinedAlready(PackRuntime pack, ScriptHandler h)
        {
            var known = Diff?.Known;
            if (known == null) return;
            foreach (var p in PlayerCalls.Sorted(Host, known.Values))
            {
                Queue1(pack, h, new[] { pack.Handles.Get(p.Id, p) }, p.Id);
                if (h.Once) break;
            }
        }

        // One run of a connection. A "once" leaves the table only here, so an event dropped before leaves it connected.
        private void Queue1(PackRuntime pack, ScriptHandler h, DynValue[] args, uint? about)
        {
            if (h.Once) pack.Listeners.Remove(h);
            Enqueue(new WorkItem
            {
                Pack = pack, Scope = h.Scope, Fn = h.Fn, Args = args, What = h.What, Token = h.Token, Actor = h.Actor, Handler = h,
                FromRemote = h.FromRemote, About = about, Chain = Running == null ? 0 : Running.Chain + 1,
            });
        }

        // An event dropped on a full queue is logged once per pack; further ones are counted and summed up.
        private bool QueueFull(PackRuntime pack, string name)
        {
            if (pack.Queue.Capped < Limits.MaxQueue) return false;
            var text = "[" + pack.Info.Id + "] too much waiting: event " + name + " dropped";
            Once.Log(LogLevel.Warning, pack.Info.Id + " queue", name, text);
            return true;
        }

        /// <summary>A module's event: queued for every listener in the running packs that list the module and major.</summary>
        public void Raise(ModuleDef def, string name, ScriptValue[] args)
        {
            var full = def.Name + "." + name;
            uint? about = args.Select(a => a.PlayerId).FirstOrDefault(id => id.HasValue) ?? Running?.About;
            foreach (var pack in Packs)
            {
                if (!pack.Live || !pack.Lists(def) || !pack.Allowed(def)) continue;
                if (!args.All(a => Values.Reaches(pack, a))) continue;
                if (!DeliverMod(pack, def, new EventKey(full), full, args, about)) return;
            }
        }

        /// <summary>Whether any pack has a connection to the event of this name. It allocates nothing.</summary>
        public bool Heard(string name)
        {
            foreach (var pack in Packs)
                if (pack.Live && pack.Listeners.Hears(name)) return true;
            return false;
        }

        /// <summary>Whether RaiseThing would reach anybody: one connected to this item, or for a part to everything.</summary>
        public bool Listens(ModuleDef def, ThingMember e, HandleValue item)
        {
            foreach (var pack in Packs)
            {
                if (!Reaches(pack, def, e)) continue;
                if (pack.Listeners.Any(new EventKey(e.EventKey, item))) return true;
                if (e.Owner is PartDef && pack.Listeners.Any(new EventKey(e.EventKey))) return true;
            }
            return false;
        }

        // The cheap question first.
        private static bool Reaches(PackRuntime pack, ModuleDef def, ThingMember e) =>
            pack.Live && pack.Listeners.Hears(e.EventKey) && pack.Lists(def) && pack.Allowed(def);

        /// <summary>
        /// An event of a mod's thing: first those connected to this one, with <c>args</c>, then for a part those connected to it
        /// on everything, with the thing ahead of them.
        /// </summary>
        public void RaiseThing(ModuleDef def, ThingMember e, HandleValue item, ScriptValue[] args)
        {
            uint? about = null;
            foreach (var a in args)
            {
                about = a.PlayerId;
                if (about.HasValue) break;
            }
            about = about ?? Running?.About;
            var shown = def.Name + "." + e.Owner.Name + "." + e.Name;
            ScriptValue[] withThing = null;
            foreach (var pack in Packs)
            {
                if (!Reaches(pack, def, e)) continue;
                if (!args.All(a => Values.Reaches(pack, a))) continue;
                if (!DeliverMod(pack, def, new EventKey(e.EventKey, item), shown, args, about)) return;
                if (!(e.Owner is PartDef)) continue;
                if (withThing == null)
                {
                    withThing = new ScriptValue[args.Length + 1];
                    withThing[0] = ScriptValue.OfHandle(item);
                    args.CopyTo(withThing, 1);
                }
                if (!DeliverMod(pack, def, new EventKey(e.EventKey), shown, withThing, about)) return;
            }
        }

        // One pack's connections to one key. False: the mod's value is bad, reported; nobody else gets it.
        private bool DeliverMod(PackRuntime pack, ModuleDef def, EventKey key, string shown, ScriptValue[] args, uint? about)
        {
            foreach (var h in pack.Listeners.For(key))
            {
                if (StoppedFor(h, about)) continue;
                if ((Running?.Chain ?? 0) >= Limits.MaxEventChain)
                {
                    // Said to the pack whose call goes round, with that call's line: another's handler may only listen.
                    Running.Pack.WarnAtLine(shown + ": left out, " +
                        Limits.MaxEventChain.ToString(CultureInfo.InvariantCulture) +
                        " events in a row set each other off. A task.wait before this call lets it go on");
                    continue;
                }
                if (QueueFull(pack, shown)) break;
                DynValue[] converted;
                try { converted = Values.Queued(pack, shown, args); }      // a copy of its own for each listener
                catch (Values.ForeignFunction) { break; }                  // only the function's own pack gets it
                catch (InvalidOperationException e)
                {
                    def.Report?.Invoke(shown, e);
                    return false;
                }
                catch (InterpreterException e)
                {
                    Once.Log(LogLevel.Warning, pack.Info.Id + " " + shown, e.Message,
                        "[" + pack.Info.Id + "] event " + shown + " dropped: " + e.Message);
                    break;
                }
                Queue1(pack, h, converted, about);
            }
            return true;
        }

        // false when the item paused.
        private bool RunOne(WorkItem w)
        {
            var pack = w.Pack;
            if (w.Before != null)
            {
                var before = w.Before;
                w.Before = null;
                before();
                if (pack.Script == null) return true;
            }
            var guard = pack.Guard;
            DynValue result = null;
            ScriptAbort abort = null;
            InterpreterException error = null;
            Exception raw = null;
            long alloc = 0, began = 0;
            uint? previousActor = pack.CurrentActor;
            var previousItem = pack.CurrentItem;
            var previousRunning = Running;
            int nested = pack.Nested;
            try
            {
                pack.CurrentActor = w.Actor;
                pack.CurrentItem = w;
                Running = w;
                pack.Nested = 0;
                bool woken = w.Woken;
                if (woken) pack.Queue.Unwoke(w);
                w.WakeAt = null;
                var answer = w.Answer;
                w.Answer = null;
                alloc = Meter();        // making a coroutine is on the pack's time
                began = Clock.Ticks();
                if (w.Co == null) w.Co = Take(pack, w.Fn);
                w.Co.Coroutine.AutoYieldCounter = Limits.SliceInstructions;
                pack.CurrentScope = w.Scope;
                guard.Arm(Limits.CallInstructions - w.Used, w.IsStart ? Limits.StartResumeMs : Limits.ResumeMs, CapNow(), Limits.ResumeAllocBytes);
                // task.wait answers how long it was; a paused slice goes on in the middle of its code and gets nothing.
                result = !w.Started ? w.Co.Coroutine.Resume(w.Args)
                    : answer != null ? w.Co.Coroutine.Resume(answer)
                    : woken && w.Waited ? w.Co.Coroutine.Resume(DynValue.NewNumber(Host.RealTime - w.SleptAt))
                    : w.Co.Coroutine.Resume();
            }
            catch (ScriptAbort e) { abort = e; }
            catch (InterpreterException e) { error = e; }
            catch (Exception e) { raw = e; }
            finally
            {
                w.Started = true;
                long used = guard.Used;
                guard.Disarm();
                pack.CurrentScope = null;
                pack.CurrentActor = previousActor;
                pack.CurrentItem = previousItem;
                Running = previousRunning;
                pack.Nested = nested;
                w.Used += used;
                pack.FrameMs += (Clock.Ticks() - began) / (double)Clock.TicksPerMs;
                long grown = Math.Max(0, Meter() - alloc);
                pack.FrameAlloc += grown;
                pack.TotalAlloc += grown;
                pack.FrameInstructions += used;
                pack.PeakInstructions = Math.Max(pack.PeakInstructions, pack.FrameInstructions);
                pack.PeakMs = Math.Max(pack.PeakMs, pack.FrameMs);
                pack.PeakAlloc = Math.Max(pack.PeakAlloc, pack.FrameAlloc);
            }

            // A module call can end the world inside the pack's own resume: the pack is stopped, nothing more to judge.
            if (pack.Script == null) return true;

            if (raw != null && w.Co != null)
            {
                var overflow = Stacks.Overflow(w.Co.Coroutine, raw);
                if (overflow != null)
                {
                    error = pack.StackOverflow(overflow, w.RemoteFrom);
                    raw = null;
                }
            }

            if (pack.PendingFault != null)
            {
                pack.Queue.Remove(w);
                pack.Fault(pack.PendingFault);
                return true;
            }

            // Also after an error, and before Done and Failed: those find the mode's scope ended.
            if (ActiveMode?.StopItem == w && (abort != null || error != null || raw != null
                    || w.Co.Coroutine.State != CoroutineState.ForceSuspended))
            {
                EndMode(ActiveMode, ActiveMode.StopText, false);
                if (pack.Script == null) return true;      // on_stop ended the pack or the session
            }

            if (abort == null && error == null && raw == null)
            {
                switch (w.Co.Coroutine.State)
                {
                    case CoroutineState.ForceSuspended:
                        pack.Pauses++;
                        return false;
                    case CoroutineState.Suspended:
                        if (w.WakeAt != null)
                        {
                            pack.Queue.Remove(w);
                            // A main chunk or an on_start is starting until it first waits.
                            if (w.IsStart)
                            {
                                w.IsStart = false;
                                if (w.IsMain)
                                {
                                    w.Failed = null;       // a later error is one of any function
                                    w.Done = null;
                                    pack.Loaded();
                                    if (!pack.Live) return true;
                                }
                            }
                            w.Chain = 0;      // a wait ends a row of events
                            if (!w.Scope.Ended) w.Scope.Sleepers.Add(w);
                            return true;
                        }
                        error = new ScriptRuntimeException("attempt to yield out of a handler");
                        break;
                    default:
                        pack.Queue.Remove(w);
                        Return(pack, w.Co);
                        Ran(w, RunEnd.Ended, null);
                        w.Done?.Invoke(result);
                        return true;
                }
            }
            pack.Queue.Remove(w);
            Failure(pack, w.What, w.Failed, abort, error, raw, w.RemoteFrom, w);
            return true;
        }

        /// <summary>One armed resume outside the queue, with no pause: a mode's on_stop.</summary>
        public void RunNow(PackRuntime pack, Scope scope, DynValue fn, DynValue[] args, string what, uint? actor)
        {
            var guard = pack.Guard;
            var caller = Enter(null, false);
            var previous = pack.CurrentScope;
            uint? previousActor = pack.CurrentActor;
            var previousItem = pack.CurrentItem;
            var previousRunning = Running;
            int nested = pack.Nested;
            DynValue co = null;
            ScriptAbort abort = null;
            InterpreterException error = null;
            Exception raw = null;
            try
            {
                co = Take(pack, fn);
                co.Coroutine.AutoYieldCounter = 0;     // no pause: the guard's whole call budget, or 100 ms
                pack.CurrentScope = scope;
                pack.CurrentActor = actor;
                pack.CurrentItem = null;
                Running = null;
                pack.Nested = 0;
                guard.Arm(Limits.CallInstructions, Limits.ResumeMs, CapNow(), Limits.ResumeAllocBytes);
                co.Coroutine.Resume(args);
            }
            catch (ScriptAbort e) { abort = e; }
            catch (InterpreterException e) { error = e; }
            catch (Exception e) { raw = e; }
            finally
            {
                guard.Disarm();
                pack.CurrentScope = previous;
                pack.CurrentActor = previousActor;
                pack.CurrentItem = previousItem;
                Running = previousRunning;
                pack.Nested = nested;
                Leave(caller);
            }

            if (pack.Script == null) return;
            if (raw != null && co != null)
            {
                var overflow = Stacks.Overflow(co.Coroutine, raw);
                if (overflow != null)
                {
                    error = pack.StackOverflow(overflow, null);
                    raw = null;
                }
            }
            if (pack.PendingFault != null)
            {
                pack.Fault(pack.PendingFault);
                return;
            }

            if (abort == null && error == null && raw == null)
            {
                switch (co.Coroutine.State)
                {
                    case CoroutineState.ForceSuspended: abort = new ScriptAbort("budget", Limits.SliceInstructions); break;
                    case CoroutineState.Suspended: error = new ScriptRuntimeException("attempt to yield out of a handler"); break;
                    default: Return(pack, co); return;
                }
            }
            Failure(pack, what, null, abort, error, raw, null, null);
        }

        // Only coroutines that ended cleanly are in the pool.
        internal static DynValue Take(PackRuntime pack, DynValue fn) =>
            pack.Pool.Count > 0 ? pack.Script.RecycleCoroutine(pack.Pool.Pop().Coroutine, fn)
                : pack.Scheduler.Stacks.Create(pack.Script, fn);

        internal static void Return(PackRuntime pack, DynValue co)
        {
            if (pack.Pool.Count < Limits.PoolSize) pack.Pool.Push(co);
        }

        // An abort, a script error or a raw CLR exception: the coroutine is discarded.
        private void Failure(PackRuntime pack, string what, Action<string> failed, ScriptAbort abort, InterpreterException error, Exception raw,
            uint? remote, WorkItem run)
        {
            string head = "[" + pack.Info.Id + "] ";
            if (raw != null)
            {
                Once.Log(LogLevel.Error, what, raw.GetType().Name, head + "raw exception in " + what + ": " + raw);
                KeepError(pack.Info.Id, "raw exception in " + what + ": " + Texts.Cut(raw.ToString(), Limits.LogLineChars));
                if (remote.HasValue)
                {
                    pack.RemoteFailed(remote.Value, Host.RealTime);       // recursion on a number they typed is enough to get here
                    failed?.Invoke("internal error: " + raw.GetType().Name);
                    return;
                }
                pack.Fault("internal error in the script engine: " + raw.GetType().Name);
                return;
            }
            string message;
            bool limit = false, stalled = false, full = false;
            double now = Host.RealTime;
            if (abort != null)
            {
                // The clock ran out with hardly anything done: a first-time compile, a collection or the game's own call.
                stalled = abort.Kind == "deadline" && abort.Instructions < Limits.StallInstructions;
                string note = stalled ? "; counted as a stall" : "";
                message = "aborted: " + abort.Kind;
                Once.Log(LogLevel.Error, pack.Info.Id + " " + what, message, head + what + " aborted: " + abort.Message + note);
                KeepError(pack.Info.Id, what + " aborted: " + abort.Message + note);
                limit = !remote.HasValue && (stalled ? pack.Faults.Stall(now) : pack.Faults.Abort(now));
            }
            else
            {
                message = Texts.Cut(pack.ErrorText(error), Limits.LogLineChars);   // script text
                var trace = Traceback(error);
                Once.Log(LogLevel.Error, pack.Info.Id + " " + what, pack.ErrorKey(what, message), head + what + ": " + message + trace);
                KeepError(pack.Info.Id, what + ": " + message + trace);
                // Too many functions waiting already is no mistake of this run: it counts against nobody.
                full = error is PausedFull;
                // A pack isn't dropped for errors: Ran stops the one timer or connection.
            }
            // A joined player can't kill a pack: what their cmd does wrong can only shut that player out for a while.
            // A script's mistake shuts nobody out; what slows the game down does.
            if (remote.HasValue && !full && (abort != null || error is OutOfStack)) pack.RemoteFailed(remote.Value, now);
            // A load failure has its own reason, so it goes to the callback first.
            if (limit && pack.Phase == Phase.Loaded)
                pack.Fault((stalled ? Limits.FaultStalls + " stalled calls" : Limits.FaultAborts + " aborts")
                    + " in " + Limits.FaultWindowSeconds + " s, last: " + message);
            if (run != null) Ran(run, abort != null || full ? RunEnd.Skipped : RunEnd.Error, message);
            failed?.Invoke(message);
        }

        // A repeating timer or a connection that fails ErrorsInARow times in a row is stopped. Counted as the runs end.
        private void Ran(WorkItem w, RunEnd how, string message)
        {
            var pack = w.Pack;
            if (pack.Script == null || how == RunEnd.Skipped) return;
            string where, only = "";
            var t = w.Timer;
            var h = w.Handler;
            if (t != null && t.Repeat)
            {
                t.Failures = how == RunEnd.Ended ? 0 : t.Failures + 1;
                // Not there: cancelled meanwhile, or stopped already.
                if (t.Failures < Limits.ErrorsInARow || !w.Scope.Timers.Remove(t.Token)) return;
                pack.Timers.Remove(t);
                pack.Queue.RemoveAll(x => x.Token == w.Token && !x.Started);      // paused ones go on
                where = t.Where;
            }
            else if (h != null && w.About.HasValue)
            {
                // Counted for each player by themselves, so that one player can't switch it off for the others, and in one row
                // over all of them, so that what fails for everybody ends too.
                uint id = w.About.Value;
                // A run that was paused when they left would bring back a count that was just let go.
                if (Diff != null && Diff.HasLeft(id) || StoppedFor(h, id)) return;
                if (how == RunEnd.Ended)
                {
                    h.Fails?.Remove(id);
                    h.Row = 0;
                    h.RowOf = null;
                    return;
                }
                if (h.Fails == null) h.Fails = new Dictionary<uint, int>();
                h.Fails.TryGetValue(id, out int failed);
                h.Fails[id] = ++failed;
                h.Row++;
                (h.RowOf ?? (h.RowOf = new HashSet<uint>())).Add(id);
                if (h.Row >= Limits.ErrorsInARow && h.RowOf.Count >= Limits.ErrorPlayers)
                {
                    if (!pack.Listeners.Remove(h)) return;
                    pack.Queue.RemoveAll(x => x.Handler == h && !x.Started);
                }
                else
                {
                    if (failed < Limits.ErrorsInARow || !pack.Listeners.Has(h)) return;
                    pack.Queue.RemoveAll(x => x.Handler == h && x.About == id && !x.Started);      // paused ones go on
                    var name = pack.Handles.LastName(id);
                    only = ", only for " + (string.IsNullOrEmpty(name) ? "player " + id : Texts.Cut(name, Limits.TraceNameChars));
                }
                where = h.Where;
            }
            else if (h != null)
            {
                h.Failures = how == RunEnd.Ended ? 0 : h.Failures + 1;
                if (h.Failures < Limits.ErrorsInARow || !pack.Listeners.Remove(h)) return;
                pack.Queue.RemoveAll(x => x.Token == w.Token && !x.Started);
                where = h.Where;
            }
            else return;
            if (where.Length == 0) where = w.What;
            // Most messages start with the line that made it: not twice.
            if (message.StartsWith(where + ": ", StringComparison.Ordinal)) message = message.Substring(where.Length + 2);
            var text = where + ": stopped after " + Limits.ErrorsInARow + " errors in a row" + only + ": " + message;
            // A script can keep making new ones that fail: the log counts them, the feed says it once a minute.
            Once.Log(LogLevel.Error, pack.Info.Id + " " + w.What, "stopped after errors", "[" + pack.Info.Id + "] " + text);
            if (pack.FeedStopped(w.What, Host.RealTime)) Host.Feed(Texts.Cut(pack.Name + " " + text, Limits.ReasonChars));
        }

        private static string Traceback(InterpreterException e)
        {
            if (e.CallStack == null) return "";
            return string.Concat(e.CallStack.Take(12).Select(f => "\n    at " + Texts.Cut(f.Name ?? "?", Limits.TraceNameChars)));
        }

        // ---- game modes

        /// <summary>From the page or the console; applied at the start of the next Tick.</summary>
        public void RequestMode(string key)
        {
            pendingMode = key;
            pendingStart = null;
            StartingMode = null;
        }

        /// <summary>
        /// A script's <c>modes.start</c>: <paramref name="id"/> is a mode of the pack itself, else what
        /// <see cref="ResolveModeKey"/> finds. It's switched on in a later Tick.
        /// </summary>
        /// <returns>null, or why not.</returns>
        public string RequestStart(PackRuntime pack, string id)
        {
            if (pendingStart != null && pendingStart.Pack != pack) return Reasons.Busy;
            var key = pack.Info.Id + ":" + id;
            if (!ModeKeys().Contains(key))
            {
                key = ResolveModeKey(id, out var error);
                if (key == null) return Texts.Cut(error, Limits.ReasonChars);
                if (key == "none") return "unknown game mode none";
            }
            if (key == ActiveMode?.Key) return Reasons.ModeRunning;
            pendingStart = new PendingStart
            {
                Key = key, Pack = pack, At = Math.Max(Host.RealTime, lastScriptStart + Limits.ModeStartSeconds),
            };
            return null;
        }

        /// <summary>A stopped pack's wish goes with it.</summary>
        public void DropStart(PackRuntime pack)
        {
            if (pendingStart?.Pack == pack) pendingStart = null;
        }

        private void StartNoted()
        {
            var noted = pendingStart;
            if (noted == null || Host.RealTime < noted.At) return;
            pendingStart = null;
            lastScriptStart = Host.RealTime;
            SwitchMode(noted.Key);
            if (ActiveMode?.Key == noted.Key) Host.Feed(noted.Pack.Name + " started " + ActiveMode.Mode.Name);
        }

        /// <summary>Every mode in a Running pack.</summary>
        public IEnumerable<(PackRuntime Pack, ModeDef Mode)> RunningModes() =>
            Packs.Where(p => p.Live && p.Info.State == PackState.Running)
                .SelectMany(p => p.Modes.Select(m => (p, m)));

        public void ModeEnded(ActiveMode ended, string how, string why) =>
            ModeEnded(ended.Key, ended.Mode.Name, ended.Pack.Info.Id, how, why);

        // Raises modes.ended. Call it once the mode's scope has ended, so that its own connections don't hear it.
        private void ModeEnded(string key, string name, string pack, string how, string why) =>
            RaiseCore("modes.ended", null, null, null, null, listener => new[]
            {
                ModeCalls.ModeEntry(listener.Script, key, name, pack, false),
                DynValue.NewString(how),
                why == null ? DynValue.Nil : DynValue.NewString(why),
            }, false);

        /// <summary>The keys of every mode in a Running pack.</summary>
        public IEnumerable<string> ModeKeys() => RunningModes().Select(m => m.Pack.Info.Id + ":" + m.Mode.Id);

        /// <summary>A full key, "none", or a bare mode id that exactly one Running pack has.</summary>
        /// <returns>The key, or null with why not.</returns>
        public string ResolveModeKey(string text, out string error)
        {
            error = null;
            var keys = ModeKeys().ToList();
            if (text == "none" || keys.Contains(text)) return text;
            var matches = keys.Where(k => k.Substring(k.IndexOf(':') + 1) == text).ToList();
            if (matches.Count == 1) return matches[0];
            error = matches.Count == 0 ? "unknown game mode " + text : "more than one pack has " + text + ": " + string.Join(", ", matches);
            return null;
        }

        /// <summary>The note of <see cref="ModeNotes"/> in brackets, or nothing.</summary>
        public string ModeNote(string key) => ModeNotes.TryGetValue(key, out var why) ? " (" + why + ")" : "";

        public void SwitchMode(string key)
        {
            string activeKey = ActiveMode?.Key ?? "none";
            if (key == activeKey) return;
            BeforeModeSwitch?.Invoke();
            PackRuntime pack = null;
            ModeDef mode = null;
            if (key != "none")
            {
                (pack, mode) = FindMode(key);
                if (mode == null)
                {
                    Unknown(key);
                    return;
                }
            }
            if (ActiveMode != null)
            {
                var old = ActiveMode;
                old.Pack.EndScope(old.Scope, "mode switch", true);
                // Not when its on_stop got the pack faulted: that has told already.
                if (ActiveMode == old)
                {
                    ActiveMode = null;
                    ModeEnded(old, key == "none" ? "stopped" : "switched", null);
                }
            }
            if (mode != null)
            {
                // The old mode's on_stop may have faulted this pack.
                if (!pack.Live)
                {
                    Unknown(key);
                    return;
                }
                StartMode(pack, mode);
            }
            Host.ModeChanged(ActiveMode?.Key ?? "none");
        }

        private (PackRuntime, ModeDef) FindMode(string key) =>
            RunningModes().FirstOrDefault(m => m.Pack.Info.Id + ":" + m.Mode.Id == key);

        private void Unknown(string key)
        {
            int colon = key.IndexOf(':');
            var reason = "unknown";
            var packId = colon > 0 ? key.Substring(0, colon) : "";
            if (asked.TryGetValue(packId, out var info)) reason = info.Reason ?? "the pack has no such mode";
            var text = "game mode " + key + " can't start: " + reason;
            Host.Log(LogLevel.Warning, text);
            Host.Feed(text);
            Host.ModeChanged(ActiveMode?.Key ?? "none");
            // With a mode still on, nothing ended: a script would take this for the end of that one.
            if (ActiveMode != null) return;
            var name = info?.Manifest?.Modes.Find(m => packId + ":" + m.Id == key)?.Name ?? key;
            ModeEnded(key, name, packId, "refused", reason);
        }

        private void StartMode(PackRuntime pack, ModeDef mode)
        {
            var scope = pack.NewScope("mode:" + mode.Id);
            scope.Mode = mode;
            var active = new ActiveMode { Pack = pack, Mode = mode, Scope = scope };
            ActiveMode = active;
            ModeNotes.Remove(active.Key);
            pack.Money.Reset();
            scope.StartItem = new WorkItem
            {
                Pack = pack, Scope = scope, Fn = mode.OnStart, What = "mode:" + mode.Id + " on_start", IsStart = true,
                Failed = message =>
                {
                    if (scope.Ended) return;
                    // A mode that had waited was running, so it gets its on_stop.
                    pack.EndScope(scope, "on_start failed", scope.StartItem.Waited);
                    // Not the active one any more when on_stop got the pack faulted: that has told already.
                    if (ActiveMode == active)
                    {
                        ActiveMode = null;
                        ModeEnded(active, "failed", Texts.Cut(message, Limits.ReasonChars));
                    }
                    Host.ModeChanged("none");
                    Host.Feed(Texts.Cut(mode.Name + " stopped: " + message, Limits.ReasonChars));
                },
            };
            scope.StartItem.Done = result => Answered(active, result);
            Enqueue(scope.StartItem);
        }

        // on_start refuses to start with "false, why" before its first wait. Anything else than false goes on.
        private void Answered(ActiveMode active, DynValue result)
        {
            var scope = active.Scope;
            if (scope.Ended) return;
            var values = result.Type == DataType.Tuple ? result.Tuple : new[] { result };
            var first = values.Length > 0 ? values[0].ToScalar() : DynValue.Nil;
            if (first.Type != DataType.Boolean || first.Boolean) return;
            var pack = active.Pack;
            if (scope.StartItem.Waited)
            {
                Once.Log(LogLevel.Warning, pack.Info.Id + " on_start", active.Mode.Id, "[" + pack.Info.Id +
                    "] on_start answered false after a wait, which does nothing: use modes.stop(\"why\")");
                return;
            }
            var second = values.Length > 1 ? values[1].ToScalar() : DynValue.Nil;
            var why = second.Type == DataType.String ? Texts.Cut(second.String, Limits.ReasonChars) : "the mode didn't start";
            EndMode(active, why, true);
        }

        // The script ends its own mode, or keeps it from starting. An empty text leaves no note and no ": why".
        private void EndMode(ActiveMode active, string text, bool refused)
        {
            var verb = refused ? "didn't start" : "ended";
            active.Pack.EndScope(active.Scope, verb, !refused);
            if (active.Pack.Script == null) return;      // on_stop ended the pack or the session
            if (ActiveMode == active) ActiveMode = null;
            ModeEnded(active, refused ? "refused" : "finished", text.Length > 0 ? text : null);
            Host.ModeChanged("none");
            var line = active.Mode.Name + " " + verb;
            if (text.Length > 0)
            {
                ModeNotes[active.Key] = text;
                line += ": " + text;
            }
            Host.Log(LogLevel.Info, "[" + active.Pack.Info.Id + "] " + line);
            Host.Feed(line);
        }

        // ---- retained memory

        private long LiveAlloc() => Packs.Where(p => p.Live).Sum(p => p.TotalAlloc);

        // Every 5 s, or sooner when the packs allocated a lot: retained memory can grow by gigabytes in 5 s.
        private void CheckHeap()
        {
            if (heapBase < 0) return;
            long alloc = LiveAlloc();
            if (Host.RealTime - lastHeapCheck < Limits.HeapCheckSeconds && alloc - allocAtCheck < Limits.HeapCheckAllocBytes) return;
            lastHeapCheck = Host.RealTime;
            allocAtCheck = alloc;
            if (Options.HeapSize() - heapBase <= Limits.HeapGrowthBytes) return;
            // It may be garbage: only what survives a collection counts, and one is forced at most once a second.
            if (Host.RealTime - lastForced < Limits.HeapForcedGapSeconds) return;
            lastForced = Host.RealTime;
            long size = Options.HeapSizeCollected();
            long grown = size - heapBase;
            if (!forcedLogged)
            {
                forcedLogged = true;
                Host.Log(LogLevel.Info, "memory check: " + grown / 1048576 + " MB more than at the start after a collection");
            }
            if (grown <= Limits.HeapGrowthBytes) return;
            var worst = Packs.Where(p => p.Live).OrderByDescending(p => p.TotalAlloc).FirstOrDefault();
            worst?.Fault("the game's memory grew by " + grown / 1048576 + " MB while it ran (best guess: it allocated most)");
            heapBase = size;
        }
    }
}
