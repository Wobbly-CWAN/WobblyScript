using System;
using System.Diagnostics;

namespace WobblyScript.Core
{
    /// <summary>Time for the guard and the scheduler: the real clock in the game, a hand-moved one in tests.</summary>
    internal sealed class Clock
    {
        public Func<long> Ticks;
        public long TicksPerMs;
        /// <summary>The fake clock's time, moved only by <see cref="Advance"/>.</summary>
        public long Now;

        public static Clock Real() => new Clock { Ticks = Stopwatch.GetTimestamp, TicksPerMs = Stopwatch.Frequency / 1000 };

        public static Clock Fake()
        {
            var c = new Clock { TicksPerMs = 10_000 };
            c.Ticks = () => c.Now;
            return c;
        }

        public void Advance(double ms) => Now += (long)(ms * TicksPerMs);
    }
}
