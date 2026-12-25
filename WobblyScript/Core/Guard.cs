using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

namespace WobblyScript.Core
{
    /// <summary>
    /// MoonSharp's debugger hook, called before every instruction, coroutines and CLR callbacks included. It counts
    /// instructions and stops a resume that goes over its budget, stack, memory or time.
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
            AllocBase = Meter();
            StartTicks = Clock.Ticks();
            DeadlineTicks = (long)(ms * Clock.TicksPerMs);
        }

        public void Disarm()
        {
            Armed = false;
            Tripped = null;
        }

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
            if ((Count & 1023) == 0 && Clock.Ticks() - StartTicks > DeadlineTicks) throw Trip("deadline");
            return false;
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
        public bool SignalRuntimeException(ScriptRuntimeException ex) => false;
        public DebuggerAction GetAction(int ip, SourceRef sourceref) => new DebuggerAction { Action = DebuggerAction.ActionType.Run };
        public void SignalExecutionEnded() { }
        public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
        public List<DynamicExpression> GetWatchItems() => new List<DynamicExpression>();
        public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
    }
}
