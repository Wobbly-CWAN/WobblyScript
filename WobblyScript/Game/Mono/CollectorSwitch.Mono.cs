using System;
using UnityEngine.Scripting;

namespace WobblyScript
{
    internal static partial class CollectorSwitch
    {
        private static GarbageCollector.Mode before;

        static partial void Set() => Core.CompileHold.Switch = on =>
        {
            if (!on)
            {
                GarbageCollector.GCMode = before;
                return;
            }
            before = GarbageCollector.GCMode;
            // Ends a collection that is already under way: the compile thread would carry it on when it ends, even when
            // collections are off. It has to come first, since it does nothing once they are.
            GC.Collect();
            GarbageCollector.GCMode = GarbageCollector.Mode.Disabled;
        };
    }
}
