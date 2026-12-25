using System;

namespace WobblyScript.Core
{
    /// <summary>
    /// The guard stopped a script. Deliberately not an InterpreterException, so pcall, xpcall and coroutine.resume let it
    /// through.
    /// </summary>
    internal sealed class ScriptAbort : Exception
    {
        public string Kind { get; }
        public long Instructions { get; }

        public ScriptAbort(string kind, long instructions) : base(kind + " (after " + instructions + " instructions)")
        {
            Kind = kind;
            Instructions = instructions;
        }
    }
}
