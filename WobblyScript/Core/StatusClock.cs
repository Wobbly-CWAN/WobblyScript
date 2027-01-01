using System;
using System.Globalization;

namespace WobblyScript.Core
{
    /// <summary>The clock of a status line: how it reads, and when a line with it is written again.</summary>
    internal static class StatusClock
    {
        // A moment worked out from a time may miss the whole second by a hair.
        private const double Slack = 1e-6;

        /// <summary>The whole seconds the clock shows: counting down rounds up, counting up down, never below 0.</summary>
        public static long Seconds(double time, bool down) =>
            Math.Max(0L, (long)(down ? Math.Ceiling(time - Slack) : Math.Floor(time + Slack)));

        /// <summary><c>m:ss</c>, from an hour on <c>h:mm:ss</c>.</summary>
        public static string Clock(double time, bool down)
        {
            long n = Seconds(time, down);
            var inv = CultureInfo.InvariantCulture;
            return n < 3600
                ? (n / 60).ToString(inv) + ":" + (n % 60).ToString("00", inv)
                : (n / 3600).ToString(inv) + ":" + (n / 60 % 60).ToString("00", inv) + ":" + (n % 60).ToString("00", inv);
        }

        /// <summary>
        /// The schedule: the time left, or passed, at which the line is written next. Every message writes a log line on
        /// both PCs, so the clock moves in steps. Counting down: each multiple of 10 s, in the last minute of 5 s, in the
        /// last 10 s each second. Counting up: each multiple of 10 s. Null once a countdown is at 0.
        /// </summary>
        public static long? NextStep(double time, bool down)
        {
            if (!down) return ((long)Math.Floor((Math.Max(0, time) + Slack) / 10) + 1) * 10;
            if (time <= Slack) return null;
            if (time <= 10 + Slack) return Seconds(time, true) - 1;
            int step = time <= 60 + Slack ? 5 : 10;
            return (long)Math.Floor((time - Slack) / step) * step;
        }

        /// <summary>The time left as a banner says it.</summary>
        public static string InWords(double left)
        {
            long n = Seconds(left, true);
            var inv = CultureInfo.InvariantCulture;
            if (n >= 90) return ((n + 30) / 60).ToString(inv) + " minutes left";
            if (n >= 50) return "1 minute left";
            return n == 1 ? "1 second left" : n.ToString(inv) + " seconds left";
        }

        /// <summary>What the toolkit's line shows: the clock before the text, the details below.</summary>
        public static string Line(string text, string details, double? endsAt, double? startedAt, double now)
        {
            if (endsAt.HasValue) text = Clock(endsAt.Value - now, true) + " left   " + text;
            else if (startedAt.HasValue) text = Clock(now - startedAt.Value, false) + "   " + text;
            return details == null ? text : text + "\n" + details;
        }
    }
}
