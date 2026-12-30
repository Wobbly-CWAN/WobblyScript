using System;

namespace WobblyScript.Core
{
    /// <summary>A token bucket on the host's clock: <c>burst</c> at once, then <c>perSecond</c> more. Starts full.</summary>
    internal sealed class Bucket
    {
        private readonly double burst, perSecond;
        private double tokens;
        private double? at;

        public Bucket(double burst, double perSecond)
        {
            this.burst = burst;
            this.perSecond = perSecond;
            tokens = burst;
        }

        public bool Take(double now)
        {
            if (at.HasValue) tokens = Math.Min(burst, tokens + Math.Max(0, now - at.Value) * perSecond);
            at = now;
            if (tokens < 1) return false;
            tokens--;
            return true;
        }
    }
}
