using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What a player handle holds: the id, resolved on every call, and the last info seen.</summary>
    internal sealed class PlayerRef
    {
        public readonly uint Id;
        public readonly PackRuntime Pack;
        /// <summary>The player as last seen, so their identity stays readable after they leave.</summary>
        public PlayerInfo? Last;
        public PlayerRef(PackRuntime pack, uint id) { Pack = pack; Id = id; }
        public IHost Host => Pack.Host;
    }

    /// <summary>One handle per player and Script, so == holds within a script.</summary>
    internal sealed class HandleTable
    {
        private readonly Dictionary<uint, DynValue> handles = new Dictionary<uint, DynValue>();

        private readonly PackRuntime pack;

        public HandleTable(PackRuntime pack) { this.pack = pack; }

        public int Count => handles.Count;

        public DynValue Get(uint id, PlayerInfo? seen = null)
        {
            if (!handles.TryGetValue(id, out var v))
                handles[id] = v = UserData.Create(new PlayerRef(pack, id), PlayerDescriptor.Instance);
            if (seen.HasValue) ((PlayerRef)v.UserData.Object).Last = seen;
            return v;
        }

        public void Clear() => handles.Clear();
    }

    /// <summary>
    /// What Lua sees of a player, all read-only:
    /// <list type="bullet">
    /// <item><c>id</c>: the NetworkId as a string; "0" is a player too.</item>
    /// <item><c>name</c>.</item>
    /// <item><c>is_local</c>: plays on this PC. On the host, that means the host's PC, split-screen guests included.</item>
    /// <item><c>is_host</c>: the host's player 1 only, the one who sets host rules (D106); split-screen guests are false.</item>
    /// <item><c>valid()</c>, <c>position()</c>.</item>
    /// <item><c>has_perm(name)</c>: whether the player definitely has the capability.</item>
    /// <item><c>is_dead</c>, <c>is_knocked_out</c>, <c>is_seated</c>, <c>is_in_water</c>: nil when the game can't say or the player left.</item>
    /// <item><c>teleport(x, y, z, options)</c>, <c>free_spots(count)</c>, <c>tint(r, g, b)</c>, <c>outfit(wear)</c>,
    /// <c>respawn(options)</c>, <c>shake(seconds, strength)</c>: see <see cref="PlayerActions"/>.</item>
    /// </list>
    /// After the player leaves, id, name, is_local and is_host stay readable as last seen; position() is nil, and valid() and has_perm() false.
    /// The methods charge the guard: each of them runs the game's or other mods' code.
    /// </summary>
    internal sealed class PlayerDescriptor : IUserDataDescriptor
    {
        public static readonly PlayerDescriptor Instance = new PlayerDescriptor();

        public string Name => "player";
        public Type Type => typeof(PlayerRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var p = (PlayerRef)obj;
            var name = index.Type == DataType.String ? index.String : null;
            switch (name)
            {
                case "id": return DynValue.NewString(p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                case "name": return Fact(p, i => DynValue.NewString(i.Name ?? ""));
                case "is_local": return Fact(p, i => DynValue.NewBoolean(i.IsLocal));
                case "is_host": return Fact(p, i => DynValue.NewBoolean(i.IsPrimary && p.Host.IsAuthority));
                case "is_dead": return State(p, PlayerState.Dead);
                case "is_knocked_out": return State(p, PlayerState.KnockedOut);
                case "is_seated": return State(p, PlayerState.Seated);
                case "is_in_water": return State(p, PlayerState.InWater);
                case "teleport": return Method(p, "player.teleport", PlayerActions.Teleport);
                case "free_spots": return Method(p, "player.free_spots", PlayerActions.FreeSpots);
                case "tint": return Method(p, "player.tint", PlayerActions.Tint);
                case "outfit": return Method(p, "player.outfit", PlayerActions.Outfit);
                case "respawn": return Method(p, "player.respawn", PlayerActions.Respawn);
                case "shake": return Method(p, "player.shake", PlayerActions.Shake);
                case "valid":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        return DynValue.NewBoolean(Read(p) != null);
                    }, "player.valid");
                case "position":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        return Of(p, i => i.HasPosition
                            ? DynValue.NewTuple(DynValue.NewNumber(i.X), DynValue.NewNumber(i.Y), DynValue.NewNumber(i.Z))
                            : DynValue.Nil);
                    }, "player.position");
                case "has_perm":
                    return DynValue.NewCallback((c, a) =>
                    {
                        p.Pack.Charge();
                        // p:has_perm(x) passes the player first, p.has_perm(x) doesn't; either way it asks about p.
                        var cap = a.Count > 0 && a[0].UserData?.Object is PlayerRef ? a[1] : a[0];
                        if (cap.Type != DataType.String || !PackManifest.GrantRule.IsMatch(cap.String))
                            throw new ScriptRuntimeException("bad argument #1 to 'has_perm' (1 to 64 characters of a-z, 0-9, '_', '.' and '-')");
                        bool has = Has(p, cap.String);
                        p.Pack.Charge();        // other mods' policies ran: they may have been slow, or ended the world
                        return DynValue.NewBoolean(has);
                    }, "player.has_perm");
                default: return DynValue.Nil;
            }
        }

        private static DynValue State(PlayerRef p, PlayerState what)
        {
            p.Pack.Charge();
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

        // p:name(...) passes the player first, p.name(...) doesn't; either way it acts on p.
        private static DynValue Method(PlayerRef p, string name, Func<PlayerRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = p.Pack;
                pack.Charge();
                if (pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                bool self = a.Count > 0 && a[0].UserData?.Object is PlayerRef;
                var args = self ? new CallbackArguments(a.GetArray(1), false) : a;
                return f(p, new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        private static PlayerInfo? Read(PlayerRef p)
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

        private static DynValue Of(PlayerRef p, Func<PlayerInfo, DynValue> read)
        {
            var info = Read(p);
            return info.HasValue ? read(info.Value) : DynValue.Nil;
        }

        // Identity: the live value, else the last one seen.
        private static DynValue Fact(PlayerRef p, Func<PlayerInfo, DynValue> read)
        {
            var info = Read(p) ?? p.Last;
            return info.HasValue ? read(info.Value) : DynValue.Nil;
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => "player#" + ((PlayerRef)obj).Id;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var p = (PlayerRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) => DynValue.NewString(AsString(p)), "player.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is PlayerRef x && a[1].UserData?.Object is PlayerRef y && x.Id == y.Id), "player.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
