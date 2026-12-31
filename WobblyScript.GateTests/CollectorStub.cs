using System;

// Unity's collector switch as far as CollectorSwitch.Mono.cs uses it, so D9 runs the mod's own file. The type can't sit in
// its real namespace: with any UnityEngine type around, MoonSharp takes it that it runs in Unity.
namespace UnityEngine.Scripting { }     // for that file's using

namespace WobblyScript
{
    internal static class GarbageCollector
    {
        public enum Mode { Disabled = 0, Enabled = 1, Manual = 2 }

        private static Mode mode = Mode.Enabled;
        /// <summary>Collections the runtime had made when the mode was last set.</summary>
        public static int CollectionsAtSet;

        public static Mode GCMode
        {
            get => mode;
            set
            {
                CollectionsAtSet = GC.CollectionCount(GC.MaxGeneration);
                mode = value;
            }
        }
    }
}
