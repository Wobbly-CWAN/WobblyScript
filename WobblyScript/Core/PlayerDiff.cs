using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>Raises player_joined and player_left by comparing the player ids with the last look.</summary>
    internal sealed class PlayerDiff
    {
        private HashSet<uint> known;

        /// <summary>Forget who was there; the next poll only records.</summary>
        public void Reset() => known = null;

        public void Poll(Scheduler scheduler, IHost host)
        {
            var now = new HashSet<uint>();
            foreach (var p in host.Players())
                if (p.Id != 0) now.Add(p.Id);
            var before = known;
            known = now;
            if (before == null) return;
            foreach (var id in now)
                if (!before.Contains(id)) scheduler.RaisePlayer("player_joined", id);
            foreach (var id in before)
                if (!now.Contains(id)) scheduler.RaisePlayer("player_left", id);
        }
    }
}
