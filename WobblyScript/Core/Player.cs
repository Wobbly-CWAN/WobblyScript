using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What Lua sees of a player. Strict and read-only; the methods are called with <c>:</c>. After the player
    /// leaves, id, name, is_on_host_pc and is_host stay readable as last seen, is_valid is false, and the states and position
    /// are nil.
    /// </summary>
    internal sealed class PlayerDescriptor : IUserDataDescriptor
    {
        public static readonly PlayerDescriptor Instance = new PlayerDescriptor();

        internal static readonly string[] Names =
        {
            "anchor", "banner", "body_position", "data", "died", "distance_to", "drive", "free_spots", "give_money", "has_permission", "hide_outfit", "id", "is_dead", "is_host",
            "is_in_water", "is_knocked_out", "is_on_host_pc", "is_seated", "is_valid", "left", "name", "position", "release", "respawn", "respawned", "seated",
            "set_camera", "shake", "show_outfit", "status", "take_money", "teleport", "tint", "unseated",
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
                case "name": return Fact(p, i => DynValue.NewString(Texts.CleanName(i.Name)));
                case "is_on_host_pc": return Fact(p, i => DynValue.NewBoolean(i.IsLocal));
                case "is_host": return Fact(p, i => DynValue.NewBoolean(i.IsPrimary && p.Host.IsAuthority));
                case "is_valid": return DynValue.NewBoolean(Read(p) != null);
                case "is_dead": return State(p, PlayerState.Dead);
                case "is_knocked_out": return State(p, PlayerState.KnockedOut);
                case "is_seated": return State(p, PlayerState.Seated);
                case "is_in_water": return State(p, PlayerState.InWater);
                case "died": return EventDescriptor.Make(p.Pack, "players.died", p.Id, "player.died");
                case "respawned": return EventDescriptor.Make(p.Pack, "players.respawned", p.Id, "player.respawned");
                case "seated": return EventDescriptor.Make(p.Pack, "players.seated", p.Id, "player.seated");
                case "unseated": return EventDescriptor.Make(p.Pack, "players.unseated", p.Id, "player.unseated");
                case "left": return EventDescriptor.Make(p.Pack, "players.left", p.Id, "player.left");
                case "position":
                    var at = Places.Feet(p.Pack, p.Id);
                    return at.HasValue ? PositionRef.Make(p.Pack, at.Value, "player") : DynValue.Nil;
                case "body_position":
                    var seen = Read(p);
                    if (!seen.HasValue || !seen.Value.HasPosition) return DynValue.Nil;
                    var body = seen.Value;
                    return PositionRef.Make(p.Pack, new ScriptPosition(body.X, body.Y, body.Z), PositionRef.Body, false);
                case "banner": return Method(p, "player.banner", "player:banner(text)", 2, (to, c) => CoreApi.Send(c, to.Id, 0));
                case "status": return Method(p, "player.status", "player:status(text)", 1, (to, c) => CoreApi.Status(c, to.Id));
                case "teleport": return Method(p, "player.teleport", "player:teleport(...)", ModuleFn.ByReader, NewArguments.Teleport);
                case "free_spots": return Method(p, "player.free_spots", "player:free_spots(n)", 1, NewArguments.FreeSpots);
                case "tint": return Method(p, "player.tint", "player:tint(color)", ModuleFn.ByReader, NewArguments.Tint);
                case "hide_outfit":
                    return Method(p, "player.hide_outfit", "player:hide_outfit()", 0, (t, c) => PlayerActions.OutfitTo(t, c, false));
                case "show_outfit":
                    return Method(p, "player.show_outfit", "player:show_outfit()", 0, (t, c) => PlayerActions.OutfitTo(t, c, true));
                case "anchor": return Method(p, "player.anchor", "player:anchor(position)", 1, NewArguments.Anchor);
                case "drive": return Method(p, "player.drive", "player:drive(kind, place, options)", ModuleFn.ByReader, NewArguments.Drive);
                case "release": return Method(p, "player.release", "player:release()", 0, PlayerActions.Release);
                case "respawn": return Method(p, "player.respawn", "player:respawn()", ModuleFn.ByReader, NewArguments.Respawn);
                case "set_camera":
                    return Method(p, "player.set_camera", "player:set_camera(mode)", ModuleFn.ByReader, NewArguments.SetCamera);
                case "shake": return Method(p, "player.shake", "player:shake(seconds, strength)", 2, PlayerActions.Shake);
                case "has_permission": return Method(p, "player.has_permission", "player:has_permission(name)", 1, HasPerm);
                case "distance_to":
                    return Method(p, "player.distance_to", "player:distance_to(target)", 1, (from, c) =>
                        DynValue.NewNumber(Distance.Between(Places.Feet(from.Pack, from.Id), c.Args[0], "distance_to")));

                case "data": return DataRef.Make(p.Pack, p.Id);
                case "take_money":
                    return Method(p, "player.take_money", "player:take_money(amount)", 1, (t, c) => c.Pack.Money.Call(t, c, true));
                case "give_money":
                    return Method(p, "player.give_money", "player:give_money(amount)", 1, (t, c) => c.Pack.Money.Call(t, c, false));

                default: throw Members.Unknown("player", index, Names);
            }
        }

        // p:name(...) passes the player first; anything else is an error.
        private static DynValue Method(PlayerRef p, string name, string example, int max, Func<PlayerRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = p.Pack;
                pack.Charge();
                Members.Colon(a, p, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (max >= 0) call.NoMore(max);
                return f(p, call);
            }, name);

        private static DynValue HasPerm(PlayerRef p, CallCtx c) => DynValue.NewBoolean(HasPermission(p, c.Args[0], "has_permission"));

        /// <summary>The answer for the capability the script named; <paramref name="call"/> is what the pack calls this.</summary>
        internal static bool HasPermission(PlayerRef p, DynValue cap, string call)
        {
            if (cap.Type != DataType.String || !PackManifest.GrantRule.IsMatch(cap.String))
                throw new ScriptRuntimeException("bad argument #1 to '" + call + "' (1 to 64 characters of a-z, 0-9, '_', '.' and '-')");
            bool has = Has(p, cap.String, call);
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

        private static bool Has(PlayerRef p, string cap, string call)
        {
            var pack = p.Pack;
            if (!pack.PermNames.Contains(cap))
            {
                if (pack.PermNames.Count >= Limits.MaxPermNames)
                {
                    if (!pack.PermCapLogged)
                        p.Host.Log(LogLevel.Warning, "[" + pack.Info.Id + "] " + call + ": more than " + Limits.MaxPermNames +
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
