using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>The settable behaviour of a <see cref="Scheduler"/>.</summary>
    internal sealed class Options
    {
        /// <summary>False turns packs off where only the whole-game heap meter is available.</summary>
        public bool HeapMeterAllowed = true;
        /// <summary>How the coroutines of 1.2 packs are made; null is <see cref="CoStacks.Shared"/>.</summary>
        public CoStacks Stacks = null;
        /// <summary>Whether script authors' dev mode is on: the log says more.</summary>
        public Func<bool> DevMode = () => false;
        /// <summary>The allocation meter; null is <see cref="AllocMeter.Now"/>.</summary>
        public Func<long> Meter = null;
        /// <summary>Whether the host approved a pack's permission (pack id, permission). Null approves nothing.</summary>
        public Func<string, string, bool> GrantApproved = null;
        /// <summary>The things packs can spawn; null is none.</summary>
        public Func<IReadOnlyList<SpawnRow>> Spawnables = null;
        /// <summary>Bytes of stack left, or -1 when unknown.</summary>
        public Func<long> StackLeft = StackInfo.Remaining;
        /// <summary>The collection that a pack at its limit of coroutines asks for.</summary>
        public Action Collect = () => GC.Collect();
        /// <summary>The kind of <see cref="Meter"/> when it is forced.</summary>
        public MeterKind? MeterKind = null;
        /// <summary>The managed heap's size, for the retained-memory check.</summary>
        public Func<long> HeapSize = () => GC.GetTotalMemory(false);
        /// <summary>The same after a forced collection, to confirm growth before a pack is blamed for it.</summary>
        public Func<long> HeapSizeCollected = () => GC.GetTotalMemory(true);
    }
}
