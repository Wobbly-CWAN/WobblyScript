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
            {
                IUserDataDescriptor descriptor = PlayerDescriptor.Instance;
                if (pack.Old) descriptor = OldPlayerDescriptor.Instance;
                handles[id] = v = UserData.Create(new PlayerRef(pack, id), descriptor);
            }
            if (seen.HasValue) ((PlayerRef)v.UserData.Object).Last = seen;
            return v;
        }

        /// <summary>The player's name as last seen, or null.</summary>
        public string LastName(uint id) => handles.TryGetValue(id, out var v) ? ((PlayerRef)v.UserData.Object).Last?.Name : null;

        public void Clear() => handles.Clear();
    }
}
