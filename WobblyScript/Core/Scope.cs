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
        public bool Busy;       // its callback is queued or paused: it doesn't fire again until that ends
        public string What;
    }

    internal sealed class ScriptHandler
    {
        public long Token;
        public Scope Scope;
        public string Event;
        public DynValue Fn;
        /// <summary>The player the script acts for, or null.</summary>
        public uint? Actor;
        public string What;
    }

    /// <summary>
    /// Everything Lua creates belongs to a scope: the pack's load scope, an add-on's (until the session ends) or a
    /// mode's (while it's active).
    /// </summary>
    internal sealed class Scope
    {
        public readonly string Id;
        public readonly PackRuntime Pack;
        public readonly List<ScriptTimer> Timers = new List<ScriptTimer>();
        public readonly List<ScriptHandler> Handlers = new List<ScriptHandler>();
        public readonly List<Coroutine> Coroutines = new List<Coroutine>();
        /// <summary>Tasks in wait, not queued.</summary>
        public readonly List<WorkItem> Sleepers = new List<WorkItem>();
        public int QueuedBanners;
        /// <summary>How many of <see cref="Ends"/> modules added.</summary>
        public int ModuleUndos;
        /// <summary>One of <see cref="Ends"/> takes back this scope's tints.</summary>
        public bool TintUndo;
        /// <summary>One of <see cref="Ends"/> gives back the outfits this scope holds off.</summary>
        public bool OutfitUndo;
        /// <summary>One of <see cref="Ends"/> removes the areas this scope made.</summary>
        public bool AreaUndo;
        /// <summary>One of <see cref="Ends"/> removes the things this scope spawned.</summary>
        public bool ObjectUndo;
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

        public void AddCoroutine(Coroutine c)
        {
            if (!Ended) Coroutines.Add(c);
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
            " coroutines=" + Coroutines.Count + " banners=" + QueuedBanners + " ends=" + Ends.Count;
    }
}
