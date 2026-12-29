using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>A pack's errors, aborts, stalls and slow module calls of the last 60 s, across all its scopes.</summary>
    internal sealed class FaultCounter
    {
        private readonly List<double> errors = new List<double>();
        private readonly List<double> aborts = new List<double>();
        private readonly List<double> slow = new List<double>();
        private readonly List<double> stalls = new List<double>();

        /// <returns>true when the pack has reached a limit.</returns>
        public bool Error(double now) => Add(errors, now, Limits.FaultErrors);

        public bool Abort(double now) => Add(aborts, now, Limits.FaultAborts);

        public bool Stall(double now) => Add(stalls, now, Limits.FaultStalls);

        public bool Slow(double now) => Add(slow, now, Limits.FaultSlowCalls);

        private static bool Add(List<double> list, double now, int limit)
        {
            list.RemoveAll(t => now - t > Limits.FaultWindowSeconds);
            list.Add(now);
            return list.Count >= limit;
        }
    }
}
