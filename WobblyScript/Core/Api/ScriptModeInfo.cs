using System.Collections.Generic;

namespace WobblyScript
{
    /// <summary>That a game mode ended, or didn't start. See <c>ScriptModes.Ended</c>.</summary>
    public sealed class ScriptModeEnd
    {
        /// <summary>The full id, like <c>race:race</c>.</summary>
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        /// <summary>The map it was started with, or null.</summary>
        public string Map { get; internal set; }
        /// <summary>As in a script's <c>modes.ended</c>: finished, refused, failed, switched or stopped.</summary>
        public string How { get; internal set; }
        /// <summary>For the host to read, or null.</summary>
        public string Why { get; internal set; }
    }

    /// <summary>A game mode of an installed pack, as its manifest has it. A copy: changing it changes nothing.</summary>
    public sealed class ScriptModeInfo
    {
        /// <summary>The full id, like <c>race:race</c>.</summary>
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        /// <summary>Null without one.</summary>
        public string ShortName { get; internal set; }
        /// <summary>The pack's id.</summary>
        public string Pack { get; internal set; }
        public int? PlayersFrom { get; internal set; }
        public int? PlayersTo { get; internal set; }
        public bool WithoutMap { get; internal set; }
        /// <summary>The manifest lists maps for it.</summary>
        public bool HasMaps { get; internal set; }
        /// <summary>Its pack runs in this world, so <c>ScriptModes.Start</c> can work.</summary>
        public bool IsOn { get; internal set; }
        /// <summary>What a map for it has to have; null: the pack doesn't say.</summary>
        public IReadOnlyList<ScriptModeNeed> Needs { get; internal set; }
    }

    /// <summary>One thing a mode's map has to have. One of <see cref="Tag"/> and <see cref="Name"/> is set.</summary>
    public sealed class ScriptModeNeed
    {
        public string Tag { get; internal set; }
        public string Name { get; internal set; }
        public string Part { get; internal set; }
        public string Kind { get; internal set; }
        public string About { get; internal set; }
        public string Inside { get; internal set; }
        public int Least { get; internal set; }
        public int? Most { get; internal set; }
        public bool Numbered { get; internal set; }
        /// <summary>May be null.</summary>
        public IReadOnlyList<ScriptModeValue> Values { get; internal set; }
    }

    /// <summary>A data field of the things a need asks for.</summary>
    public sealed class ScriptModeValue
    {
        public string Name { get; internal set; }
        public string Type { get; internal set; }
        public string About { get; internal set; }
        /// <summary>A string, a double or a bool, as <see cref="Type"/> says; null without one.</summary>
        public object Default { get; internal set; }
    }
}
