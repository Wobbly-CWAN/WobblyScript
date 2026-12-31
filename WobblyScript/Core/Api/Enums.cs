namespace WobblyScript
{
    /// <summary>Where a module's functions exist.</summary>
    public enum ScriptSide { Server, Client, Both }

    /// <summary>Which sessions have a module.</summary>
    public enum ScriptSession { Any, CustomServers }

    /// <summary>What a <see cref="ScriptValue"/> holds.</summary>
    public enum ScriptValueType { Nil, Boolean, Number, Text, Table, Function, Player, Handle, Color, Position, Object }

    /// <summary>What happened to a call into a script.</summary>
    public enum ScriptCallResult { Queued, Stopped, Busy, Refused }
}
