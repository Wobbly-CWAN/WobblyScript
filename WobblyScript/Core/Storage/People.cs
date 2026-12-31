using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>Who each player of this world is, for their saved data. Kept after they left.</summary>
    internal sealed class People
    {
        private sealed class Person
        {
            public Account Account;
            public double Next;
            /// <summary>The account is known, or a pack has asked for this player's data: it stays as it is.</summary>
            public bool Settled;
        }

        private readonly IHost host;
        private readonly Dictionary<uint, Person> people = new Dictionary<uint, Person>();

        public People(IHost host) => this.host = host;

        /// <summary>
        /// For a player who is here. The game may not know an account right after they connect, so it's read again, at most
        /// once a second.
        /// </summary>
        public void See(uint id)
        {
            if (!people.TryGetValue(id, out var person)) people[id] = person = new Person();
            if (person.Settled || host.RealTime < person.Next) return;
            person.Next = host.RealTime + 1;
            try { person.Account = host.AccountOf(id); }
            catch (Exception e) { host.Log(LogLevel.Warning, "reading a player's account failed: " + e.GetType().Name); }
            person.Settled = person.Account.Kind != null;
        }

        /// <summary>Somebody the look at the players hasn't come to yet. Never reads again: they may have left.</summary>
        public void SeeNew(uint id)
        {
            if (!people.ContainsKey(id)) See(id);
        }

        /// <summary>The account as last read.</summary>
        public Account Of(uint id) => people.TryGetValue(id, out var person) ? person.Account : default;

        /// <summary>The account, which from now on doesn't change.</summary>
        public Account Settle(uint id)
        {
            SeeNew(id);
            var person = people[id];
            person.Settled = true;
            return person.Account;
        }

        public void Clear() => people.Clear();
    }
}
