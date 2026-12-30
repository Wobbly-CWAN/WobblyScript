using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// The error for <c>chair.light.color</c> when the chair has no light. A missing part is a nil of its own, and MoonSharp
    /// hands that very value to the metatable of nil when it is indexed. A copy, as in <c>local l = chair.light</c>, is a
    /// different value: that gets Lua's own words. One per pack of 1.2.
    /// </summary>
    internal sealed class MissingParts
    {
        private sealed class Miss
        {
            public DynValue Value;
            public HandleRef Thing;
            public PartDef Part;
        }

        private Miss last;

        public static MissingParts Install(Script s, PackRuntime pack)
        {
            var missing = new MissingParts();
            var meta = new Table(s);
            meta.Set("__index", DynValue.NewCallback((c, a) => missing.Fail(pack, a, "reading"), "nil.__index"));
            meta.Set("__newindex", DynValue.NewCallback((c, a) => missing.Fail(pack, a, "setting"), "nil.__newindex"));
            meta.Set("__metatable", DynValue.False);
            s.SetTypeMetatable(DataType.Nil, meta);
            return missing;
        }

        // thing: as errors name it; has: the parts it has now.
        public static string Sentence(string thing, string part, IReadOnlyList<string> has) =>
            thing + " has no " + part + (has.Count == 0 ? ". It has no parts" : ". It has: " + string.Join(", ", has));

        /// <summary>
        /// The nil for a part that isn't there. The mod is asked for the texts only when a script trips over it: most looks are
        /// an <c>if chair.light</c>.
        /// </summary>
        public DynValue Give(HandleRef thing, PartDef part)
        {
            last = new Miss { Value = DynValue.NewNil().AsReadOnly(), Thing = thing, Part = part };
            return last.Value;
        }

        private DynValue Fail(PackRuntime pack, CallbackArguments a, string doing)
        {
            pack.Charge();
            if (last != null && ReferenceEquals(a[0], last.Value))
            {
                var at = new ThingAccess(last.Thing);
                throw new ScriptRuntimeException(Sentence(at.Text(), last.Part.Name, at.PartsOf(last.Part)));
            }
            var key = a[1].Type == DataType.String ? a[1].String : null;
            var text = "attempt to index a nil value";
            if (key != null) text += " (" + doing + " '" + Texts.Cut(key, Limits.TraceNameChars) + "')";
            if (last != null && last.Part.Find(key) != null)
                text += " The last part that wasn't there: " + last.Part.Name + " on " + new ThingAccess(last.Thing).Text() + ".";
            throw new ScriptRuntimeException(text);
        }
    }
}
