using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>task.spawn(fn)</c> and <c>wait(seconds)</c>: a queued function that may pause itself.</summary>
    internal static class Tasks
    {
        public static DynValue Spawn(CallCtx c)
        {
            var pack = c.Pack;
            var fn = c.ArgFunction(0);
            if (pack.LiveCoroutines() >= Limits.MaxCoroutines)
                throw new ScriptRuntimeException("too many live coroutines (max " + Limits.MaxCoroutines + ")");
            uint? remote = pack.CurrentRemote;
            if (remote.HasValue && pack.Queue.Count(w => w.IsTask && w.RemoteFrom.HasValue)
                + pack.Scopes.Sum(s => s.Sleepers.Count(w => w.RemoteFrom.HasValue)) >= Limits.RemoteTasks)
                throw new ScriptRuntimeException(c.Name + ": joined players' commands have too many tasks (max " + Limits.RemoteTasks + ")");
            if (pack.Queue.Capped >= Limits.MaxQueue) throw new ScriptRuntimeException(c.Name + ": too much waiting");
            if (!c.Scope.Ended)
                pack.Scheduler.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = c.Scope, Fn = fn, IsTask = true, Actor = pack.CurrentActor, RemoteFrom = remote, FromRemote = pack.FromRemote, About = pack.CurrentAbout,
                    Token = pack.Scheduler.NextToken(), What = c.Name + CoreApi.Where(c),
                });
            return DynValue.Nil;
        }

        public static DynValue Wait(CallCtx c)
        {
            double seconds = c.ArgNumber(0);
            var item = c.Pack.CurrentItem;
            // A required file and a coroutine the task made are not the task's own coroutine: they can't put it to sleep.
            if (item == null || !item.IsTask || c.Exec.GetCallingCoroutine() != item.Co.Coroutine)
                throw new ScriptRuntimeException(c.Name + " only works in a task's own function (task.spawn)");
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            item.WakeAt = c.Pack.Host.RealTime + seconds;
            return DynValue.NewYieldReq(new DynValue[0]);
        }
    }
}
