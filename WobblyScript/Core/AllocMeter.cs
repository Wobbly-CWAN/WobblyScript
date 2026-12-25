using System;
using System.Reflection;

namespace WobblyScript.Core
{
    internal enum MeterKind { Thread, Heap }

    /// <summary>
    /// How much memory a resume allocates. The thread counter where the runtime has a working one; otherwise the whole
    /// process's managed heap, which is coarser.
    /// Heap: net growth of the managed heap over the window; garbage the GC frees inside it isn't counted, memory a
    /// script keeps is.
    /// </summary>
    internal static class AllocMeter
    {
        private static Func<long> thread;
        private static bool initDone;

        public static MeterKind Kind { get; private set; } = MeterKind.Heap;
        /// <summary>Why the kind is Heap: "absent" or "flat". Null for Thread.</summary>
        public static string Reason { get; private set; } = "not measured";
        public static Func<long> Now { get; private set; } = HeapBytes;
        /// <summary>The thread counter bound, whether or not it works.</summary>
        public static bool ThreadBound => thread != null;

        private static long HeapBytes() => GC.GetTotalMemory(false);

        public static void Init()
        {
            if (initDone) return;
            initDone = true;
            var mi = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            if (mi != null)
            {
                try { thread = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), mi); }
                catch (ArgumentException) { thread = null; }
            }
            if (thread == null)
            {
                Kind = MeterKind.Heap;
                Reason = "absent";
                Now = HeapBytes;
                return;
            }
            long before = thread();
            var block = new byte[Limits.MeterProbeBytes];
            long after = thread();
            GC.KeepAlive(block);
            bool works = after - before >= Limits.MeterProbeBytes;
            Kind = works ? MeterKind.Thread : MeterKind.Heap;
            Reason = works ? null : "flat";
            Now = works ? thread : HeapBytes;
        }

        /// <summary>The meter of one kind, for tests that force it. Thread only when it bound.</summary>
        public static Func<long> For(MeterKind kind)
        {
            if (kind == MeterKind.Heap) return HeapBytes;
            return thread ?? throw new InvalidOperationException("this runtime has no thread allocation counter");
        }
    }
}
