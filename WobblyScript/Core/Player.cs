using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What a pack of 1.2 sees of a player. Strict and read-only; the methods are called with <c>:</c>. After the player
    /// leaves, id, name, is_local and is_host stay readable as last seen, is_valid is false, and the states and position
    /// are nil. The reads it shares with <see cref="OldPlayerDescriptor"/> are here too.
    /// </summary>
    internal sealed class PlayerDescriptor : IUserDataDescriptor
    {
        public static readonly PlayerDescriptor Instance = new PlayerDescriptor();

        private static readonly string[] Names =
        {
            "banner", "died", "distance_to", "free_spots", "has_perm", "id", "is_dead", "is_host", "is_in_water", "is_knocked_out", "is_local",
            "is_seated", "is_valid", "left", "name", "outfit", "position", "respawn", "respawned", "seated", "shake", "teleport", "tint",
            "unseated",
        };

        public string Name => "player";
        public Type Type => typeof(PlayerRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var p = (PlayerRef)obj;
            p.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "id": return DynValue.NewString(p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                case "name": return Fact(p, i => DynValue.NewString(i.Name ?? ""));
                case "is_local": return Fact(p, i => DynValue.NewBoolean(i.IsLocal));
                case "is_host": return Fact(p, i => DynValue.NewBoolean(i.IsPrimary && p.Host.IsAuthority));
                case "is_valid": return DynValue.NewBoolean(Read(p) != null);
                case "is_dead": return State(p, PlayerState.Dead);
                case "is_knocked_out": return State(p, PlayerState.KnockedOut);
                case "is_seated": return State(p, PlayerState.Seated);
                case "is_in_water": return State(p, PlayerState.InWater);
                case "died": return EventDescriptor.Make(p.Pack, "player_died", "player.died", p.Id);
                case "respawned": return EventDescriptor.Make(p.Pack, "player_respawned", "player.respawned", p.Id);
                case "seated": return EventDescriptor.Make(p.Pack, "player_seated", "player.seated", p.Id);
                case "unseated": return EventDescriptor.Make(p.Pack, "player_unseated", "player.unseated", p.Id);
                case "left": return EventDescriptor.Make(p.Pack, "player_left", "player.left", p.Id);
                case "position":
                    var at = Places.Feet(p.Pack, p.Id);
                    return at.HasValue ? PositionRef.Make(p.Pack, at.Value, "player") : DynValue.Nil;
                case "banner": return Method(p, "player.banner", "player:banner(text)", 2, (to, c) => CoreApi.Send(c, to.Id, 0));
                case "teleport": return Method(p, "player.teleport", "player:teleport(...)", ModuleFn.ByReader, NewArguments.Teleport);
                case "free_spots": return Method(p, "player.free_spots", "player:free_spots(n)", 1, NewArguments.FreeSpots);
                case "tint": return Method(p, "player.tint", "player:tint(color)", ModuleFn.ByReader, NewArguments.Tint);
                case "outfit": return Method(p, "player.outfit", "player:outfit(false)", 1, PlayerActions.Outfit);
                case "respawn": return Method(p, "player.respawn", "player:respawn()", ModuleFn.ByReader, NewArguments.Respawn);
                case "shake": return Method(p, "player.shake", "player:shake(seconds, strength)", 2, PlayerActions.Shake);
                case "has_perm": return Method(p, "player.has_perm", "player:has_perm(name)", 1, HasPerm);
                case "distance_to":
                    return Method(p, "player.distance_to", "player:distance_to(target)", 1, (from, c) =>
                        DynValue.NewNumber(Distance.Between(Places.Feet(from.Pack, from.Id), c.Args[0], "distance_to")));
                default: throw Members.Unknown("player", index, Names);
            }
        }

        // p:name(...) passes the player first; anything else is an error.
        private static DynValue Method(PlayerRef p, string name, string example, int max, Func<PlayerRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = p.Pack;
                pack.Charge();
                if (pack.Old && pack.Phase == Phase.Loading && name != "player.has_perm")
                    throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, p, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (max >= 0) call.NoMore(max);
                return f(p, call);
            }, name);

        private static DynValue HasPerm(PlayerRef p, CallCtx c) => DynValue.NewBoolean(HasPermission(p, c.Args[0]));

        /// <summary>has_perm's answer for the capability the script named.</summary>
        internal static bool HasPermission(PlayerRef p, DynValue cap)
        {
            if (cap.Type != DataType.String || !PackManifest.GrantRule.IsMatch(cap.String))
                throw new ScriptRuntimeException("bad argument #1 to 'has_perm' (1 to 64 characters of a-z, 0-9, '_', '.' and '-')");
            bool has = Has(p, cap.String);
            p.Pack.Charge();        // other mods' policies ran: they may have been slow, or ended the world
            return has;
        }

        internal static DynValue State(PlayerRef p, PlayerState what)
        {
            if (Read(p) == null) return DynValue.Nil;
            try
            {
                var value = p.Host.State(p.Id, what);
                return value.HasValue ? DynValue.NewBoolean(value.Value) : DynValue.Nil;
            }
            catch (Exception e)
            {
                p.Host.Log(LogLevel.Warning, "reading player " + p.Id + " failed: " + e.GetType().Name + ": " + e.Message);
                return DynValue.Nil;
            }
        }

        internal static PlayerInfo? Read(PlayerRef p)
        {
            try
            {
                var info = p.Host.PlayerById(p.Id);
                if (info.HasValue) p.Last = info;
                return info;
            }
            catch (Exception e)
            {
                p.Host.Log(LogLevel.Warning, "reading player " + p.Id + " failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        private static bool Has(PlayerRef p, string cap)
        {
            var pack = p.Pack;
            if (!pack.PermNames.Contains(cap))
            {
                if (pack.PermNames.Count >= Limits.MaxPermNames)
                {
                    if (!pack.PermCapLogged)
                        p.Host.Log(LogLevel.Warning, "[" + pack.Info.Id + "] has_perm: more than " + Limits.MaxPermNames +
                            " different names; further new ones are false");
                    pack.PermCapLogged = true;
                    return false;
                }
                pack.PermNames.Add(cap);
            }
            if (Read(p) == null) return false;
            try { return p.Host.HasPermission(p.Id, cap); }
            catch (Exception e)
            {
                p.Host.Log(LogLevel.Warning, "checking " + cap + " for player " + p.Id + " failed: " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        // Identity: the live value, else the last one seen.
        internal static DynValue Fact(PlayerRef p, Func<PlayerInfo, DynValue> read)
        {
            var info = Read(p) ?? p.Last;
            return info.HasValue ? read(info.Value) : DynValue.Nil;
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((PlayerRef)obj).Pack.Charge();
            throw Members.Set("player", index, Names);
        }

        public string AsString(object obj) => "player#" + ((PlayerRef)obj).Id;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var p = (PlayerRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    return DynValue.NewString(AsString(p));
                }, "player.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is PlayerRef x && a[1].UserData?.Object is PlayerRef y && x.Id == y.Id), "player.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
