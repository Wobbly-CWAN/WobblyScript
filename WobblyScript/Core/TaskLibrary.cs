using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What <c>task.spawn</c>, <c>delay</c> and <c>every</c> give a 1.2 pack: the function they made, to cancel it.</summary>
    internal sealed class TaskRef
    {
        public PackRuntime Pack;
        /// <summary>On its timer and on each of its runs.</summary>
        public long Token;
        private DynValue cancel;

        public DynValue CancelMethod => cancel ?? (cancel = DynValue.NewCallback((exec, a) =>
        {
            Pack.Charge();
            Members.Colon(a, this, "task:cancel()");
            Cancel();
            return DynValue.Nil;
        }, "task.cancel"));

        // Called from inside its own run, that run goes on to its end, waits included.
        private void Cancel()
        {
            foreach (var scope in Pack.Scopes)
            {
                if (scope.Timers.TryGetValue(Token, out var t))
                {
                    Pack.Timers.Remove(t);
                    scope.Timers.Remove(Token);
                }
                scope.Sleepers.RemoveAll(w => w.Token == Token && (w.Cancelled = true));
            }
            var current = Pack.CurrentItem;
            Pack.Queue.RemoveAll(w => w.Token == Token && w != current && (!w.Started || w.Woken));
        }
    }

    internal sealed class TaskDescriptor : IUserDataDescriptor
    {
        public static readonly TaskDescriptor Instance = new TaskDescriptor();

        internal static readonly string[] Names = { "cancel" };

        public string Name => "task";
        public Type Type => typeof(TaskRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var task = (TaskRef)obj;
            task.Pack.Charge();
            if (index.Type == DataType.String && index.String == "cancel") return task.CancelMethod;
            throw Members.Unknown("task", index, Names);
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((TaskRef)obj).Pack.Charge();
            throw new ScriptRuntimeException("task can't be changed");
        }

        public string AsString(object obj) => "task";

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var task = (TaskRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    task.Pack.Charge();
                    return DynValue.NewString("task");
                }, "task.__tostring");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary>
    /// A <c>task.wait</c> refused because too many functions are waiting already, or a joined player's coroutine because of
    /// what others left: no mistake of this run, so it counts against nobody.
    /// </summary>
    internal sealed class PausedFull : ScriptRuntimeException
    {
        public PausedFull(string message) : base(message) { }
    }

    /// <summary>A stack overflow: unlike other errors it counts against the joined player whose cmd ran into it.</summary>
    internal sealed class OutOfStack : ScriptRuntimeException
    {
        public OutOfStack(string message) : base(message) { }
    }

    /// <summary>The <c>task</c> library of a 1.2 pack; <see cref="Tasks"/> has the one of older packs.</summary>
    internal static class TaskLibrary
    {
        private static DynValue Handle(PackRuntime pack, long token) =>
            UserData.Create(new TaskRef { Pack = pack, Token = token }, TaskDescriptor.Instance);

        public static DynValue Spawn(CallCtx c)
        {
            var pack = c.Pack;
            var fn = c.ArgFunction(0);
            if (pack.Queue.Capped >= Limits.MaxQueue) throw new ScriptRuntimeException(c.Name + ": too much waiting");
            long token = pack.Scheduler.NextToken();
            if (!c.Scope.Ended)
                pack.Scheduler.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = c.Scope, Fn = fn, IsTask = true, Actor = pack.CurrentActor, RemoteFrom = pack.CurrentRemote,
                    FromRemote = pack.FromRemote, About = pack.CurrentAbout, Token = token, What = c.Name + CoreApi.Where(c),
                    Chain = pack.Scheduler.Running?.Chain ?? 0,
                });
            return Handle(pack, token);
        }

        public static DynValue Delay(CallCtx c) => Timed(c, false);
        public static DynValue Every(CallCtx c) => Timed(c, true);

        private static DynValue Timed(CallCtx c, bool repeat)
        {
            double seconds = c.ArgNumber(0);
            var fn = c.ArgFunction(1);
            return Handle(c.Pack, CoreApi.AddTimer(c, seconds, fn, repeat).Token);
        }

        public static DynValue Wait(CallCtx c)
        {
            var pack = c.Pack;
            double seconds = c.Args[0].IsNil() ? 0 : c.ArgNumber(0);
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            var item = CanWait(c);
            double now = pack.Host.RealTime;
            item.WakeAt = now + seconds;
            item.SleptAt = now;
            item.SleepSeq = pack.Scheduler.NextToken();
            item.Waited = true;
            return DynValue.NewYieldReq(new DynValue[0]);
        }

        /// <returns>The running function, which may wait; throws where it can't.</returns>
        public static WorkItem CanWait(CallCtx c)
        {
            var pack = c.Pack;
            var item = pack.CurrentItem;
            if (item == null) throw new ScriptRuntimeException(c.Name + " doesn't work here: the mode or the world is ending");
            if (c.Exec.GetCallingCoroutine() != item.Co.Coroutine)
                throw new ScriptRuntimeException(c.Name + (pack.Requiring.Count > 0
                    ? " doesn't work at the top of a required file; put it in a function and call that from main.lua"
                    : " doesn't work in a coroutine the script made; use task.spawn(fn) for a function that waits"));
            if (pack.Nested > 0 || pack.Scheduler.Stacks.Entered(item.Co.Coroutine)) throw new ScriptRuntimeException(c.Name + " doesn't work inside table.sort, string.gsub or __tostring");
            Room(c, item);
            return item;
        }

        private static void Room(CallCtx c, WorkItem item)
        {
            // A main chunk or an on_start before its first wait: failing here would drop the pack, or stop the mode, for what others do.
            if (item.IsStart) return;
            var pack = c.Pack;
            bool small = pack.Scheduler.Stacks.Small;
            int max = small ? Limits.MaxPaused : Limits.FallbackPaused;
            int all = small ? Limits.MaxPausedAll : Limits.FallbackPausedAll;
            int remote = small ? Limits.RemotePaused : Limits.FallbackRemotePaused;
            if (pack.Paused >= max)
                Full(c, max + " functions of this script are waiting already", pack.PausedItems);
            if (pack.Scheduler.Packs.Sum(p => p.Paused) >= all)
                Full(c, all + " functions of all scripts are waiting already", pack.Scheduler.Packs.SelectMany(p => p.PausedItems));
            if (item.FromRemote && pack.PausedRemote >= remote)
                Full(c, "joined players' commands have " + remote + " functions waiting already", pack.PausedItems.Where(w => w.FromRemote));
        }

        private static void Full(CallCtx c, string why, IEnumerable<WorkItem> paused)
        {
            var pack = c.Pack;
            if (pack.Scheduler.Options.DevMode())
            {
                var most = paused.GroupBy(w => w.What).OrderByDescending(g => g.Count()).First();
                pack.Scheduler.Once.Log(LogLevel.Info, "paused " + pack.Info.Id, CoreApi.Where(c),
                    "[" + pack.Info.Id + "] most of them come from " + most.Key + " (" + most.Count() + ")");
            }
            throw new PausedFull(c.Name + ": " + why);
        }
    }
}
