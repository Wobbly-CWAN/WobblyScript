using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

namespace WobblyScript.Core
{
    /// <summary>
    /// MoonSharp's debugger hook, called before every instruction, coroutines and CLR callbacks included. It counts
    /// instructions and stops a resume that goes over its budget, stack, memory or time, each looked at every time.
    /// </summary>
    internal sealed unsafe class Guard : IDebugger
    {
        public long Count;
        public long Budget;
        public long StartTicks;
        public long DeadlineTicks;
        public long SpBase;
        public long MaxStack;
        public long AllocBase;
        public long MaxAlloc;
        public Clock Clock;
        public Func<long> Meter;
        /// <summary>The latch: once tripped, every further instruction throws again until disarmed.</summary>
        public ScriptAbort Tripped;
        public bool Armed;
        private double excused;
        private List<(Script Script, Action<string> Tell)> lineWanted;

        public Guard(Clock clock, Func<long> meter)
        {
            Clock = clock;
            Meter = meter;
        }

        /// <summary>Instructions counted since the last <see cref="Arm"/>.</summary>
        public long Used => Count;

        /// <summary>Call in the same method that resumes, right before the resume: the stack is measured from here.</summary>
        public void Arm(long budgetLeft, double ms, long maxStack, long maxAlloc)
        {
            int x;
            SpBase = (long)&x;
            Budget = budgetLeft;
            MaxStack = maxStack;
            MaxAlloc = maxAlloc;
            Count = 0;
            Tripped = null;
            Armed = true;
            excused = 0;
            AllocBase = Meter();
            StartTicks = Clock.Ticks();
            DeadlineTicks = (long)(ms * Clock.TicksPerMs);
        }

        /// <summary>
        /// <paramref name="tell"/> gets the script's line, as <c>main.lua:12</c>, before the next instruction runs: a
        /// property write has no other way to it. Null when the run ends first.
        /// </summary>
        public void AtLine(Script script, Action<string> tell) =>
            (lineWanted ?? (lineWanted = new List<(Script, Action<string>)>())).Add((script, tell));

        // Inside MoonSharp's loop: nothing may get out of here.
        private void TellLine(Func<Script, string> line)
        {
            var wanted = lineWanted;
            if (wanted == null) return;
            lineWanted = null;
            foreach (var w in wanted)
            {
                try { w.Tell(line(w.Script)); }
                catch (Exception) { }
            }
        }

        public void Disarm()
        {
            TellLine(_ => null);
            Armed = false;
            Tripped = null;
        }

        /// <summary>A module call's time isn't the script's: the longest one of a resume is added to the deadline.</summary>
        public void Excuse(double ms)
        {
            ms = Math.Min(ms, Limits.MaxExcusedMs);
            if (ms <= excused) return;
            DeadlineTicks += (long)((ms - excused) * Clock.TicksPerMs);
            excused = ms;
        }

        /// <summary>Time that isn't the script's at all: a collection made for it.</summary>
        public void Forgive(long ticks) => DeadlineTicks += ticks;

        private ScriptAbort Trip(string kind)
        {
            Tripped = new ScriptAbort(kind, Count);
            return Tripped;
        }

        public bool IsPauseRequested()
        {
            if (!Armed) throw Trip("unarmed");
            if (Tripped != null) throw Tripped;
            if (++Count > Budget) throw Trip("budget");
            int y;
            if (SpBase - (long)&y > MaxStack) throw Trip("stack");
            if (Meter() - AllocBase > MaxAlloc) throw Trip("memory");
            // Every instruction: one can take ms by itself (two long strings compared, #t recounted), and a short resume
            // would end before any sparser look.
            if (Clock.Ticks() - StartTicks > DeadlineTicks) throw Trip("deadline");
            return lineWanted != null;      // true has MoonSharp call GetAction with where it is
        }

        /// <summary>A check from C#: one budget unit, and stack, memory and deadline on every call.</summary>
        public void Charge()
        {
            if (!Armed) throw Trip("unarmed");
            if (Tripped != null) throw Tripped;
            if (++Count > Budget) throw Trip("budget");
            int y;
            if (SpBase - (long)&y > MaxStack) throw Trip("stack");
            if (Meter() - AllocBase > MaxAlloc) throw Trip("memory");
            if (Clock.Ticks() - StartTicks > DeadlineTicks) throw Trip("deadline");
        }

        public DebuggerCaps GetDebuggerCaps() => 0;
        public void SetDebugService(DebugService debugService) { }
        public void SetSourceCode(SourceCode sourceCode) { }
        public void SetByteCode(string[] byteCode) { }

        /// <summary>
        /// MoonSharp calls this at every level a script error crosses. PackRuntime.Enter keeps that cheap; levels without a
        /// CLR function (the __iterator metamethod) still pile up on Windows .NET. Past the allowance the error becomes an
        /// abort, which MoonSharp doesn't catch and rethrow there.
        /// </summary>
        public bool SignalRuntimeException(ScriptRuntimeException ex)
        {
            int y;
            if (Armed && SpBase - (long)&y - Limits.UnwindBytes > MaxStack) throw Tripped ?? Trip("stack");
            // A failing write leaves no next instruction of its own: the line is in front of the message. Nothing is made of
            // the message unless a line is waited for: this runs at every level, and a message can be long.
            if (lineWanted != null)
            {
                var full = ex.DecoratedMessage;
                var end = ": " + ex.Message;
                TellLine(_ => full != null && full.EndsWith(end, StringComparison.Ordinal) ? full.Substring(0, full.Length - end.Length) : null);
            }
            return false;
        }

        public DebuggerAction GetAction(int ip, SourceRef sourceref)
        {
            TellLine(script => sourceref?.FormatLocation(script, true));
            return new DebuggerAction { Action = DebuggerAction.ActionType.Run };
        }
        public void SignalExecutionEnded() { }
        public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
        public List<DynamicExpression> GetWatchItems() => new List<DynamicExpression>();
        public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
    }
}
