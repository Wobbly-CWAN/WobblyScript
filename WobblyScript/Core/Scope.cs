using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal sealed class ScriptTimer
    {
        public long Token;
        public Scope Scope;
        public DynValue Fn;
        public double Interval;
        public double Due;
        public bool Repeat;
        /// <summary>The player the script acts for, or null.</summary>
        public uint? Actor;
        /// <summary>The joined player whose cmd made it, or null.</summary>
        public uint? RemoteFrom;
        /// <summary>Made, however indirectly, by a joined player's cmd.</summary>
        public bool FromRemote;
        /// <summary>See <see cref="WorkItem.About"/>.</summary>
        public uint? About;
        public string What;
        /// <summary>A repeating one: how many runs in a row ended in an error.</summary>
        public int Failures;
        /// <summary>The script's line that made it, or empty.</summary>
        public string Where;
        /// <summary>Its place in the pack's <see cref="TimerHeap"/>, or -1: fired (not to fire again until that ends) or removed.</summary>
        public int Slot = -1;
    }

    /// <summary>The timers of a pack that wait for their time, the next one first: a frame with nothing due looks at one.</summary>
    internal sealed class TimerHeap
    {
        private readonly List<ScriptTimer> items = new List<ScriptTimer>();
        public int Count => items.Count;
        public ScriptTimer First => items[0];

        public void Add(ScriptTimer t)
        {
            items.Add(t);
            Sift(items.Count - 1, t);
        }

        public void Remove(ScriptTimer t)
        {
            int i = t.Slot;
            if (i < 0) return;
            t.Slot = -1;
            var last = items[items.Count - 1];
            items.RemoveAt(items.Count - 1);
            if (last != t) Sift(i, last);
        }

        // Puts t where it belongs, starting from the free place i.
        private void Sift(int i, ScriptTimer t)
        {
            for (int up; i > 0 && t.Due < items[up = (i - 1) / 2].Due; i = up) Set(i, items[up]);
            for (int down; (down = 2 * i + 1) < items.Count; i = down)
            {
                if (down + 1 < items.Count && items[down + 1].Due < items[down].Due) down++;
                if (!(items[down].Due < t.Due)) break;
                Set(i, items[down]);
            }
            Set(i, t);
        }

        private void Set(int i, ScriptTimer t)
        {
            items[i] = t;
            t.Slot = i;
        }
    }

    internal sealed class ScriptHandler
    {
        public long Token;
        public Scope Scope;
        public EventKey Key;
        /// <summary>Taken out as soon as one run is queued.</summary>
        public bool Once;
        public DynValue Fn;
        /// <summary>The player the script acts for, or null.</summary>
        public uint? Actor;
        /// <summary>See <see cref="ScriptTimer.FromRemote"/>.</summary>
        public bool FromRemote;
        public string What;
        /// <summary>See <see cref="ScriptTimer.Failures"/> and <see cref="ScriptTimer.Where"/>: for runs about nobody.</summary>
        public int Failures;
        /// <summary>The errors in a row of the runs about each player; null until one fails.</summary>
        public Dictionary<uint, int> Fails;
        /// <summary>The errors in a row whoever they were about, and who they were about.</summary>
        public int Row;
        public HashSet<uint> RowOf;
        public string Where;
    }

    /// <summary>
    /// Everything Lua creates belongs to a scope: the pack's own scope (until it stops) or a mode's (while it's
    /// active).
    /// </summary>
    internal sealed class Scope
    {
        public readonly string Id;
        public readonly PackRuntime Pack;
        public readonly Dictionary<long, ScriptTimer> Timers = new Dictionary<long, ScriptTimer>();
        public readonly List<ScriptHandler> Handlers = new List<ScriptHandler>();
        /// <summary>
        /// The coroutines the script made, held weakly: an unfinished one that nobody uses can be collected. With each, whether a
        /// joined player's cmd made it.
        /// </summary>
        public readonly List<(WeakReference<Coroutine> Ref, bool Remote)> Own = new List<(WeakReference<Coroutine>, bool)>();
        /// <summary>Tasks in wait, not queued.</summary>
        public readonly List<WorkItem> Sleepers = new List<WorkItem>();
        public int QueuedBanners;
        /// <summary>How many of <see cref="Ends"/> modules added.</summary>
        public int ModuleUndos;
        /// <summary>The module undos registered under a key: module, major, thing, part and the module's key.</summary>
        public readonly Dictionary<(string, int, HandleValue, PartDef, string), ScriptUndo> Keyed =
            new Dictionary<(string, int, HandleValue, PartDef, string), ScriptUndo>();
        /// <summary>Those of <see cref="Keyed"/> that are about a thing, by the thing.</summary>
        public readonly Dictionary<HandleValue, List<ScriptUndo>> KeyedThings = new Dictionary<HandleValue, List<ScriptUndo>>();
        /// <summary>One of <see cref="Ends"/> takes back this scope's tints.</summary>
        public bool TintUndo;
        /// <summary>One of <see cref="Ends"/> takes back this scope's status texts.</summary>
        public bool StatusUndo;
        /// <summary>One of <see cref="Ends"/> gives back the outfits this scope holds off.</summary>
        public bool OutfitUndo;
        /// <summary>One of <see cref="Ends"/> shows the icons this scope hides.</summary>
        public bool IconUndo;
        /// <summary>One of <see cref="Ends"/> lets go of the players this scope holds.</summary>
        public bool AnchorUndo;
        /// <summary>The host was told that this scope has held players for a minute.</summary>
        public bool HoldTold;
        /// <summary>One of <see cref="Ends"/> gives back the cameras this scope set.</summary>
        public bool CameraUndo;
        /// <summary>One of <see cref="Ends"/> removes the areas this scope made.</summary>
        public bool AreaUndo;
        /// <summary>One of <see cref="Ends"/> removes the things this scope spawned.</summary>
        public bool ObjectUndo;
        /// <summary>One of <see cref="Ends"/> removes the pieces this scope built.</summary>
        public bool PieceUndo;
        /// <summary>One of <see cref="Ends"/> removes the light columns this scope put up.</summary>
        public bool ColumnUndo;
        /// <summary>One of <see cref="Ends"/> ends the drives this scope asked for.</summary>
        public bool DriveUndo;
        /// <summary>Undo actions, run newest first.</summary>
        public readonly List<Action> Ends = new List<Action>();
        public IHostScope HostScope;
        public bool Ended;
        /// <summary>Set while the scope is being ended (its on_stop may run).</summary>
        public bool Ending;
        /// <summary>A mode scope's on_start work item: on_stop runs only if it has started.</summary>
        public WorkItem StartItem;
        public ModeDef Mode;

        public Scope(string id, PackRuntime pack)
        {
            Id = id;
            Pack = pack;
        }

        /// <summary>The seam for what a module creates. On an ended scope it is undone at once.</summary>
        public void OnEnd(Action a)
        {
            if (Ended) Run(a);
            else Ends.Add(a);
        }

        public void Run(Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                Pack.Scheduler.Once.Log(LogLevel.Error, "cleanup " + Pack.Info.Id + " " + Id, e.GetType().Name + ": " + e.Message,
                    "[" + Pack.Info.Id + "] cleanup of " + Id + " failed: " + e);
            }
        }

        /// <summary>The thing is gone: its keyed undos are cancelled, not run.</summary>
        public void DropKeyed(HandleValue item)
        {
            if (!KeyedThings.TryGetValue(item, out var undos)) return;
            foreach (var undo in undos.ToArray()) undo.Cancel();        // each takes itself out of the list
        }

        public void AddCoroutine(Coroutine c)
        {
            if (Ended) return;
            Own.Add((new WeakReference<Coroutine>(c), Pack.FromRemote));
        }

        public bool Holds(Coroutine c) => Own.Exists(o => o.Ref.TryGetTarget(out var x) && x == c);

        /// <summary>Drops the finished and the collected coroutines.</summary>
        public void Prune()
        {
            Own.RemoveAll(o => !o.Ref.TryGetTarget(out var c) || c.State == CoroutineState.Dead);
        }

        /// <summary>Queue items of this scope, paused ones included.</summary>
        public int Items
        {
            get
            {
                int n = 0;
                foreach (var w in Pack.Queue)
                    if (w.Scope == this) n++;
                return n;
            }
        }

        public override string ToString() =>
            "scope=" + Id + " timers=" + Timers.Count + " handlers=" + Handlers.Count + " items=" + Items +
            " sleepers=" + Sleepers.Count +
            " coroutines=" + Own.Count + " banners=" + QueuedBanners + " ends=" + Ends.Count;
    }
}
