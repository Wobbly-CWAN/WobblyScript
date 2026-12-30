using System;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// A part that things of a module can have, such as a light or a door. A script reaches it through its thing, as in
    /// <c>lamp.light.color</c>. One that didn't register (<see cref="Registered"/>) ignores every call.
    /// </summary>
    public sealed class ScriptPart<P> where P : class
    {
        private readonly ScriptModule module;
        internal readonly PartDef Def;

        internal ScriptPart(ScriptModule module, string name, PartDef def, string problem)
        {
            this.module = module;
            Name = name;
            Def = def;
            Problem = problem;
        }

        public string Name { get; }
        public bool Registered => Def != null;
        /// <summary>Why it didn't register, or null.</summary>
        public string Problem { get; }
        internal ScriptModule Module => module;

        /// <summary>See <see cref="ScriptThing{T}.Property"/>.</summary>
        public ScriptMember Property(string name, Func<P, ScriptValue> get, Action<P, ScriptSet> set = null, Action<P> reset = null) =>
            module.AddProperty(Def, name, get == null ? (Func<object, ScriptValue>)null : o => get((P)o),
                set == null ? (Action<object, ScriptSet>)null : (o, s) => set((P)o, s),
                reset == null ? (Action<object>)null : o => reset((P)o));

        /// <summary>See <see cref="ScriptThing{T}.Method"/>.</summary>
        public ScriptMember Method(string name, Action<P, ScriptCall> run) =>
            module.AddMethod(Def, name, run == null ? (Action<object, ScriptCall>)null : (o, c) => run((P)o, c));

        /// <summary>Declares an event of the part.</summary>
        public ScriptMember Event(string name) => module.AddEvent(Def, name);
    }
}
