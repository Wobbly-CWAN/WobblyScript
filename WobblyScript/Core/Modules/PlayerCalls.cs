using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>players.all</c> and <c>players.find</c>, and the order players come in.</summary>
    internal static class PlayerCalls
    {
        // The host's players first, then by id. 0 is an id like any other: the host's player 1 has it in the first world after the game starts.
        internal static List<PlayerInfo> Sorted(CallCtx c) => Sorted(c.Pack.Host, c.Pack.Host.Players());

        internal static List<PlayerInfo> Sorted(IHost host, IEnumerable<PlayerInfo> players)
        {
            bool authority = host.IsAuthority;
            return players.OrderByDescending(p => authority && p.IsLocal).ThenBy(p => p.Id).ToList();
        }

        internal static DynValue PlayersAll(CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var p in Sorted(c)) list.Append(c.Pack.Handles.Get(p.Id, p));
            return DynValue.NewTable(list);
        }

        // An id, or a name, both as a script reads it and as it is.
        internal static DynValue PlayersNamed(CallCtx c)
        {
            var key = c.ArgString(0);
            var all = Sorted(c);
            foreach (var p in all)
                if (p.Id.ToString(CultureInfo.InvariantCulture) == key) return c.Pack.Handles.Get(p.Id, p);
            var named = all.Where(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Texts.CleanName(p.Name), key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count == 1) return c.Pack.Handles.Get(named[0].Id, named[0]);
            var asked = Texts.Cut(Texts.CleanName(key), Limits.TraceNameChars);
            return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(named.Count == 0
                ? "no player called " + asked : named.Count + " players are called " + asked));
        }
    }
}
