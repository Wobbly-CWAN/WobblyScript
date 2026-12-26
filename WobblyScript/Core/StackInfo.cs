using System;
using System.Runtime.InteropServices;

namespace WobblyScript.Core
{
    /// <summary>How much of the current thread's stack is left (Windows only).</summary>
    internal static unsafe class StackInfo
    {
        [DllImport("kernel32")]
        private static extern void GetCurrentThreadStackLimits(out IntPtr low, out IntPtr high);

        private static bool absent;

        public static bool TryLimits(out long low, out long high)
        {
            low = high = 0;
            if (absent) return false;
            try
            {
                GetCurrentThreadStackLimits(out var l, out var h);
                low = l.ToInt64();
                high = h.ToInt64();
                return true;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            absent = true;      // asked before every resume: throw only once
            return false;
        }

        /// <summary>Bytes left below the caller's frame, or -1 when the limits are unknown.</summary>
        public static long Remaining()
        {
            int x;
            return TryLimits(out long low, out _) ? (long)&x - low : -1;
        }
    }
}
