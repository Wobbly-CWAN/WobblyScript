using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript
{
    public sealed partial class ScriptArgs
    {
        /// <summary>
        /// The name of one of the parts things of this kind can have, or null when left out. Any other word is a script error.
        /// </summary>
        public string OptPart<T>(int i, ScriptThing<T> thing) where T : class
        {
            if (!call.Usable() || Missing(i)) return null;
            var name = Text(i);
            var def = ((IThingKind)thing).Thing;
            if (def?.Part(name) != null) return name;
            var parts = def == null ? new string[0] : def.Parts.Select(p => p.Part.Name).ToArray();
            throw Bad(i, Members.Unknown(((IHandleKind)thing).Name, DynValue.NewString(name), parts).Message);
        }
    }
}
