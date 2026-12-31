using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>The saved data of the packs in this world.</summary>
    internal sealed class Storages
    {
        private readonly Scheduler scheduler;
        private readonly List<PackStorage> open = new List<PackStorage>();
        private readonly HashSet<string> said = new HashSet<string>(StringComparer.Ordinal);
        private double nextLook;

        public Storages(Scheduler scheduler) => this.scheduler = scheduler;

        public PackStorage Open(string pack)
        {
            open.RemoveAll(s => s.Pack == pack);        // closed: the pack is starting again
            var storage = new PackStorage(this, scheduler, pack);
            open.Add(storage);
            return storage;
        }

        public void Tick()
        {
            foreach (var storage in open) storage.Write();
            double now = scheduler.Host.RealTime;
            if (now < nextLook) return;
            nextLook = now + 1;
            foreach (var storage in open) storage.Look();
        }

        /// <summary>To the log, and with <paramref name="feed"/> to the host, once per world and <paramref name="key"/>.</summary>
        /// <returns>False when it was said before.</returns>
        public bool Say(string key, string log, string feed)
        {
            if (!said.Add(key)) return false;
            scheduler.Host.Log(LogLevel.Warning, log);
            if (feed != null) scheduler.Host.Feed(feed);
            return true;
        }

        public void Clear()
        {
            open.Clear();
            said.Clear();
            nextLook = 0;
        }
    }
}
