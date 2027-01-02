using System;
using System.Globalization;

namespace WobblyScript.Core
{
    /// <summary>The time of a status clock as the banners say it. The clock on the toolkit's display counts by itself.</summary>
    internal static class StatusClock
    {
        // A moment worked out from a time may miss the whole second by a hair.
        private const double Slack = 1e-6;

        /// <summary>The whole seconds the clock shows: counting down rounds up, counting up down, never below 0.</summary>
        public static long Seconds(double time, bool down) =>
            Math.Max(0L, (long)(down ? Math.Ceiling(time - Slack) : Math.Floor(time + Slack)));

        /// <summary>The time left as a banner says it.</summary>
        public static string InWords(double left)
        {
            long n = Seconds(left, true);
            var inv = CultureInfo.InvariantCulture;
            if (n >= 90) return ((n + 30) / 60).ToString(inv) + " minutes left";
            if (n >= 50) return "1 minute left";
            return n == 1 ? "1 second left" : n.ToString(inv) + " seconds left";
        }
    }
}
