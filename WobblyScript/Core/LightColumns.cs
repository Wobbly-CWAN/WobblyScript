using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>One light column that a scope put up.</summary>
    internal sealed class LightColumnRef
    {
        public PackRuntime Pack;
        public Scope Scope;
        /// <summary>The host's name for it.</summary>
        public long Key;
        public DynValue Handle;
        /// <summary>When each player last got this column's ding; null before the first.</summary>
        public Dictionary<uint, double> Dinged;
        /// <summary>The joined player whose cmd made it, or null.</summary>
        public uint? RemoteFrom;
        public bool Gone;
    }

    /// <summary>
    /// The light columns of every pack, on the host. The host's side keeps them standing and shows each player their look;
    /// here is who made which, so that they go with the scope.
    /// </summary>
    internal sealed class LightColumnTable
    {
        private readonly Scheduler scheduler;
        private readonly List<LightColumnRef> columns = new List<LightColumnRef>();

        public LightColumnTable(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        public int Count => columns.Count;

        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));
        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        /// <summary><paramref name="refusal"/> is why the place can't be used, or null.</summary>
        internal DynValue Make(CallCtx c, ScriptPosition at, string refusal, ColumnLook look)
        {
            var pack = c.Pack;
            var scope = c.Scope;
            var denied = CorePermissions.Check(pack, CorePermissions.Spawn, c.Name);
            if (denied != null) return None(denied);
            if (refusal != null) return None(refusal);
            if (!Host.IsAuthority) return None(Reasons.NotHost);
            if (scope.Ended) return None(Reasons.Stopped);
            uint? remote = pack.CurrentRemote;
            if (remote.HasValue && scheduler.Objects.CountRemote(pack, remote.Value) >= Limits.RemoteObjects)
                return None(Reasons.TooMany);

            var column = new LightColumnRef { Pack = pack, Scope = scope, RemoteFrom = remote };
            var place = new Vec3 { X = (float)at.X, Y = (float)at.Y, Z = (float)at.Z };
            string why = null;
            long began = pack.Clock.Ticks();
            try { column.Key = Host.AddColumn(place, look, result => Ended(column, result), out why); }
            catch (Exception e)
            {
                Failed(pack, "world.light_column", e);
                return None(Reasons.NotNow);
            }
            finally { PlayerActions.Excuse(pack, began); }
            if (column.Key == 0) return None(Reasons.FromMarker(why));

            column.Handle = UserData.Create(column, LightColumnDescriptor.Instance);
            columns.Add(column);
            if (!scope.ColumnUndo)
            {
                scope.ColumnUndo = true;      // one undo per scope, however many columns it makes
                scope.OnEnd(() => Drop(scope));
            }
            return column.Handle;
        }

        /// <summary>For everybody (<paramref name="player"/> null) or one player; a null look is everybody's again.</summary>
        internal DynValue SetLook(LightColumnRef column, ColumnLook? look, PlayerRef player)
        {
            if (column.Gone) return No(Reasons.Gone);
            if (column.Scope.Ended) return No(Reasons.Stopped);
            var pack = column.Pack;
            long began = pack.Clock.Ticks();
            try
            {
                if (player != null && !Host.InSession(player.Id).HasValue) return No(Reasons.PlayerLeft);
                if (Host.SetColumnLook(column.Key, player?.Id, look)) return DynValue.True;
                return No(column.Gone ? Reasons.Gone : Reasons.NotNow);
            }
            catch (Exception e)
            {
                Failed(pack, "light_column:set_look", e);
                return No(Reasons.NotNow);
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        /// <summary>That player hears the game's checkpoint sound. The column keeps its look.</summary>
        internal DynValue Ding(LightColumnRef column, PlayerRef player)
        {
            if (column.Gone) return No(Reasons.Gone);
            if (column.Scope.Ended) return No(Reasons.Stopped);
            var pack = column.Pack;
            long began = pack.Clock.Ticks();
            try
            {
                if (!Host.InSession(player.Id).HasValue) return No(Reasons.PlayerLeft);
                double now = Host.RealTime;
                if (column.Dinged != null && column.Dinged.TryGetValue(player.Id, out var last) && now - last < Limits.DingSeconds)
                    return No(Reasons.TooSoon);
                if (!Host.DingColumn(column.Key, player.Id)) return No(column.Gone ? Reasons.Gone : Reasons.NotNow);
                (column.Dinged ??= new Dictionary<uint, double>())[player.Id] = now;     // only a ding that was sent counts
                return DynValue.True;
            }
            catch (Exception e)
            {
                Failed(pack, "light_column:ding", e);
                return No(Reasons.NotNow);
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        /// <summary>How many more there can be now.</summary>
        internal DynValue Free(PackRuntime pack)
        {
            long began = pack.Clock.Ticks();
            try { return DynValue.NewNumber(Host.ColumnsFree); }
            catch (Exception e)
            {
                Failed(pack, "world.light_columns_free", e);
                return DynValue.NewNumber(0);
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        public void Remove(LightColumnRef column)
        {
            if (column.Gone) return;
            column.Gone = true;
            columns.Remove(column);
            TakeDown(column);
        }

        private void TakeDown(LightColumnRef column)
        {
            var pack = column.Pack;
            long began = pack.Clock.Ticks();
            try { Host.RemoveColumn(column.Key); }
            catch (Exception e) { Failed(pack, "light_column:remove", e); }
            finally { PlayerActions.Excuse(pack, began); }
        }

        // The scope ended: its columns go.
        private void Drop(Scope scope)
        {
            foreach (var column in columns.Where(x => x.Scope == scope).ToList()) Remove(column);
        }

        // The game took it for good.
        private void Ended(LightColumnRef column, string result)
        {
            if (column.Gone) return;
            column.Gone = true;
            columns.Remove(column);
            var pack = column.Pack;
            scheduler.Once.Log(LogLevel.Warning, "light_column ended " + pack.Info.Id, result,
                "[" + pack.Info.Id + "] a light column ended by itself: " + Reasons.FromMarker(result));
        }

        public void Clear()
        {
            foreach (var column in columns.ToList()) Remove(column);
        }

        internal int CountRemote(PackRuntime pack, uint player) => columns.Count(x => x.Pack == pack && x.RemoteFrom == player);

        private void Failed(PackRuntime pack, string what, Exception e) =>
            scheduler.Once.Log(LogLevel.Warning, "light_column " + what, e.GetType().Name,
                "[" + pack.Info.Id + "] " + what + " failed: " + e);
    }
}
