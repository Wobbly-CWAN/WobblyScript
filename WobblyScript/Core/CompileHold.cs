using System;

namespace WobblyScript.Core
{
    /// <summary>
    /// Keeps garbage collections away from the compile thread. On Windows, Unity's collector takes 2.4 s to measure a new
    /// thread's 64 MB stack, and all of the game waits. One collection comes first and the rest are held off until the
    /// thread is gone. A group of packs that uses a lot of memory gets
    /// another collection between two of them. Main thread only.
    /// </summary>
    internal static class CompileHold
    {
        /// <summary>True collects and then switches collections off, false puts them back. Null where it isn't needed.</summary>
        public static Action<bool> Switch;

        /// <summary>The game's memory in use, for <see cref="Limits.CompileRecollectBytes"/>.</summary>
        public static Func<long> UsedBytes = () => GC.GetTotalMemory(false);

        private static int depth;
        private static bool held;
        private static long usedAtCollect;

        /// <summary>Several compiles share the collection that the first of them makes. Ends with <see cref="Leave"/>.</summary>
        public static void Open() => depth++;

        /// <summary>Before a compile thread starts. Ends with <see cref="Leave"/>.</summary>
        public static void Enter()
        {
            if (Switch != null)
            {
                if (held && UsedBytes() - usedAtCollect > Limits.CompileRecollectBytes) Release();
                if (!held)
                {
                    Switch(true);
                    held = true;
                    usedAtCollect = UsedBytes();
                }
            }
            depth++;
        }

        public static void Leave()
        {
            if (--depth > 0 || !held) return;
            Release();
        }

        private static void Release()
        {
            held = false;
            Switch(false);
        }
    }
}
