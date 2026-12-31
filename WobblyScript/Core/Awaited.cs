using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>A call that waits inside for its answer, as <c>task.wait</c> waits for its time.</summary>
    internal static class Awaited
    {
        /// <summary>
        /// <c>start</c> gets what takes the answer, once, maybe before it returns; and whether the calling function still waits for
        /// it: its mode or script may have ended, or it was cancelled.
        /// </summary>
        public static DynValue For(CallCtx c, Action<Action<DynValue[]>, Func<bool>> start)
        {
            // First, so that nothing is asked or done where a function can't wait.
            var item = TaskLibrary.CanWait(c);
            var host = c.Pack.Host;
            var scheduler = c.Pack.Scheduler;
            DynValue[] answer = null;
            bool asleep = false;
            Func<bool> waits = () => !item.Scope.Ended && !item.Cancelled;
            start(values =>
            {
                if (!asleep) answer = values;
                else if (waits())
                {
                    item.Answer = values;
                    item.WakeAt = host.RealTime;
                }
            }, waits);
            if (answer != null) return DynValue.NewTuple(answer);
            asleep = true;
            item.WakeAt = double.PositiveInfinity;
            item.SleptAt = host.RealTime;
            item.SleepSeq = scheduler.NextToken();
            item.Waited = true;
            return DynValue.NewYieldReq(new DynValue[0]);
        }
    }
}
