using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>What one look tells about a player who is in the session.</summary>
    internal struct ArrivalLook
    {
        public uint Id;
        public bool IsPrimary, IsLocal, HasBody;
        /// <summary>This game version's input can't be read.</summary>
        public bool InputUnknown;
        /// <summary>When the host last got walking input from their PC; 0 before the first.</summary>
        public float InputAt;
    }

    /// <summary>
    /// Who has appeared in the world. A joined player's PC sends walking input only once its loading picture is gone and
    /// they have their body. Whoever has appeared stays so until they leave.
    /// </summary>
    internal sealed class Arrivals
    {
        private sealed class Arrival
        {
            public double FirstSeen;
            public float Last;
            public int Times;
            public bool There;
        }

        private readonly Dictionary<uint, Arrival> players = new Dictionary<uint, Arrival>();

        /// <summary>Takes everyone in the session.</summary>
        /// <returns>Who has appeared since the last look, how long after they were first seen, and by which sign.</returns>
        public List<(uint Id, double After, string By)> Look(IReadOnlyList<ArrivalLook> all, double now)
        {
            foreach (var id in players.Keys.Where(id => all.All(p => p.Id != id)).ToList())
                players.Remove(id);
            var appeared = new List<(uint, double, string)>();
            foreach (var p in all)
            {
                if (!players.TryGetValue(p.Id, out var a)) players[p.Id] = a = new Arrival { FirstSeen = now };
                if (a.There) continue;
                if (p.InputAt > 0 && p.InputAt != a.Last)
                {
                    a.Last = p.InputAt;
                    a.Times++;
                }
                var by = Sign(p, a, now);
                if (by == null) continue;
                a.There = true;
                appeared.Add((p.Id, now - a.FirstSeen, by));
            }
            return appeared;
        }

        private static string Sign(ArrivalLook p, Arrival a, double now)
        {
            // Packs start while the host is still loading, and a mode may start then.
            if (p.IsPrimary) return "host";
            // A second player on the host's PC sends no input while a menu or the console is open.
            if (p.HasBody && (p.IsLocal || p.InputUnknown)) return "body";
            if (p.HasBody && a.Times >= Limits.ArrivedInputs) return "input";
            return now - a.FirstSeen >= Limits.ArrivedAtLatestSeconds ? "time" : null;
        }

        public bool Has(uint id) => players.TryGetValue(id, out var a) && a.There;

        public void Clear() => players.Clear();
    }
}
