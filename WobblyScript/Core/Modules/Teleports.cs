using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>players.teleport(places, who?)</c>: everybody, or the players listed, each to a place of their own.</summary>
    internal static class Teleports
    {
        public static DynValue Run(CallCtx c)
        {
            var places = c.Args[0];
            var who = c.Args[1];
            if (places.Type != DataType.Table)
                throw new ScriptRuntimeException(c.Name + ": places is a list, like {spot} or things.named(\"Start\")");
            if (!who.IsNil() && who.Type != DataType.Table)
                throw new ScriptRuntimeException(c.Name + ": who is a list of players, like {player}");
            c.NoMore(2);

            var spots = new List<ScriptPosition?>();
            for (int i = 1, n = places.Table.Length; i <= n; i++)
                spots.Add(Places.Spot(c, places.Table.Get(i), "places: item " + i.ToString(CultureInfo.InvariantCulture)));
            if (spots.Count == 0) throw new ScriptRuntimeException(c.Name + ": places is an empty list");
            var players = who.IsNil() ? Everybody(c) : Listed(c, who.Table);

            var host = c.Pack.Host;
            if (!host.IsAuthority) return No(Reasons.NotHost);
            players.RemoveAll(p => host.PlayerById(p.Id) == null);
            if (players.Count == 0) return DynValue.True;
            var found = spots.Where(s => s.HasValue && s.Value.InRange).Select(s => s.Value).ToList();
            if (found.Count == 0)
            {
                var none = spots.Any(s => !s.HasValue) ? Reasons.NoPosition : Reasons.OutOfRange;
                CoreApi.LogRefusal(c, none);
                return No(none);
            }

            var targets = Targets(c, found, players.Count);
            string why = null;
            for (int i = 0; i < players.Count; i++)
            {
                var refused = PlayerActions.Move(players[i], c, targets[i], (float)targets[i].Yaw, null);
                why = why ?? refused;
            }
            return why == null ? DynValue.True : No(why);
        }

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        private static List<PlayerRef> Everybody(CallCtx c) =>
            CoreApi.Sorted(c).Select(p => (PlayerRef)c.Pack.Handles.Get(p.Id, p).UserData.Object).ToList();

        // A player who is listed twice is moved once.
        private static List<PlayerRef> Listed(CallCtx c, Table who)
        {
            var players = new List<PlayerRef>();
            for (int i = 1, n = who.Length; i <= n; i++)
            {
                var player = who.Get(i).UserData?.Object as PlayerRef
                    ?? throw new ScriptRuntimeException(c.Name + ": who: item " + i.ToString(CultureInfo.InvariantCulture) + " isn't a player");
                if (players.All(p => p.Id != player.Id)) players.Add(player);
            }
            return players;
        }

        // The places in turn. From the second round on, a free spot beside the place, facing the same way.
        private static ScriptPosition[] Targets(CallCtx c, List<ScriptPosition> places, int count)
        {
            var targets = new ScriptPosition[count];
            for (int i = 0; i < count; i++) targets[i] = places[i % places.Count];
            for (int k = 0; k < places.Count; k++)
            {
                // The players after the first round who go to place k.
                int first = places.Count + k;
                if (first >= count) break;
                var beside = Beside(c, places[k], (count - first - 1) / places.Count + 1);
                for (int i = first, s = 0; i < count && s < beside.Count; i += places.Count, s++)
                    targets[i] = new ScriptPosition(beside[s].X, beside[s].Y, beside[s].Z, places[k].Yaw);
            }
            return targets;
        }

        // None when the game can't say: the players then go to the place itself.
        private static List<Vec3> Beside(CallCtx c, ScriptPosition place, int count)
        {
            var pack = c.Pack;
            long began = pack.Clock.Ticks();
            try { return pack.Host.SpotsNear(new Vec3 { X = (float)place.X, Y = (float)place.Y, Z = (float)place.Z }, count); }
            catch (Exception e)
            {
                PlayerActions.Failed(pack, c.Name, e);
                return new List<Vec3>();
            }
            finally { PlayerActions.Excuse(pack, began); }
        }
    }
}
