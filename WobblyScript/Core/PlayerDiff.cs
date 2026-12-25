using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>Raises player_joined and player_left by comparing the player ids with the last look.</summary>
    internal sealed class PlayerDiff
    {
        private Dictionary<uint, PlayerInfo> known;

        /// <summary>Forget who was there; the next poll only records.</summary>
        public void Reset() => known = null;

        public void Poll(Scheduler scheduler, IHost host)
        {
            var now = new Dictionary<uint, PlayerInfo>();
            foreach (var p in host.Players())
                if (p.Id != 0) now[p.Id] = p;
            var before = known;
            known = now;
            if (before == null) return;
            foreach (var id in now.Keys)
                if (!before.ContainsKey(id)) scheduler.RaisePlayer("player_joined", id, now[id]);
            foreach (var id in before.Keys)
                if (!now.ContainsKey(id)) scheduler.RaisePlayer("player_left", id, before[id]);
        }
    }
}
