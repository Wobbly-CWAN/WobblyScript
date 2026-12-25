using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What a player handle holds: only the id, resolved on every call.</summary>
    internal sealed class PlayerRef
    {
        public readonly uint Id;
        public readonly IHost Host;
        public PlayerRef(uint id, IHost host) { Id = id; Host = host; }
    }

    /// <summary>One handle per player and Script, so == holds within a script.</summary>
    internal sealed class HandleTable
    {
        private readonly Dictionary<uint, DynValue> handles = new Dictionary<uint, DynValue>();

        public int Count => handles.Count;

        public DynValue Get(uint id, IHost host)
        {
            if (!handles.TryGetValue(id, out var v))
                handles[id] = v = UserData.Create(new PlayerRef(id, host), PlayerDescriptor.Instance);
            return v;
        }

        public void Clear() => handles.Clear();
    }

    /// <summary>What Lua sees of a player: six read-only members.</summary>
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
                case "name": return Of(p, i => DynValue.NewString(i.Name ?? ""));
                case "is_local": return Of(p, i => DynValue.NewBoolean(i.IsLocal));
                case "is_host": return Of(p, i => DynValue.NewBoolean(i.IsLocal && p.Host.IsAuthority));
                case "valid":
                    return DynValue.NewCallback((c, a) => DynValue.NewBoolean(Read(p) != null), "player.valid");
                case "position":
                    return DynValue.NewCallback((c, a) => Of(p, i => i.HasPosition
                        ? DynValue.NewTuple(DynValue.NewNumber(i.X), DynValue.NewNumber(i.Y), DynValue.NewNumber(i.Z))
                        : DynValue.Nil), "player.position");
                default: return DynValue.Nil;
            }
        }

        private static PlayerInfo? Read(PlayerRef p)
        {
            try { return p.Host.PlayerById(p.Id); }
            catch (Exception e)
            {
                p.Host.Log(LogLevel.Warning, "reading player " + p.Id + " failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        private static DynValue Of(PlayerRef p, Func<PlayerInfo, DynValue> read)
        {
            var info = Read(p);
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
