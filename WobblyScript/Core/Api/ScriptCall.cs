using System;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>One call of a module function. It is over when the function returns.</summary>
    public sealed partial class ScriptCall
    {
        private readonly ScriptModule module;
        private readonly string name;       // "module.fn"
        private readonly ScriptArgs args;
        internal readonly string Function;
        internal ScriptValue[] Returns;
        internal string Problem;
        internal bool Ended;

        internal ScriptCall(ScriptModule module, ScriptContext script, string function, ScriptValue[] values)
        {
            this.module = module;
            Script = script;
            Function = function;
            name = module.Name + "." + function;
            args = new ScriptArgs(this, values);
        }

        public ScriptContext Script { get; }
        public ScriptArgs Args => args;

        /// <summary>What the script gets back; the last call wins.</summary>
        public void Return(params ScriptValue[] v)
        {
            if (Usable()) Returns = v ?? new ScriptValue[0];
        }

        /// <summary>The script gets this error once the function returns. The first one wins.</summary>
        public void Error(string text)
        {
            if (Usable() && Problem == null) Problem = Texts.Cut(text ?? name + " failed", Limits.ReasonChars);
        }

        internal bool Usable()
        {
            if (!module.OnMainThread()) return false;
            if (!Ended) return true;
            module.Complain(name + " used after it returned", "keep the values, not the call");
            return false;
        }
    }
}
