using System;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>A part of another mod's things as a library has it: its events, for those of every thing at once.</summary>
    internal sealed class PartEventsRef
    {
        public PackRuntime Pack;
        public ModuleDef Def;
        public PartDef Part;
        /// <summary>&lt;module&gt;.&lt;part&gt;</summary>
        public string Text;

        public static DynValue Make(PackRuntime pack, ModuleDef def, PartDef part) => UserData.Create(
            new PartEventsRef { Pack = pack, Def = def, Part = part, Text = def.Name + "." + part.Name }, PartEventsDescriptor.Instance);
    }

    /// <summary>Strict and read-only, like a library.</summary>
    internal sealed class PartEventsDescriptor : IUserDataDescriptor
    {
        public static readonly PartEventsDescriptor Instance = new PartEventsDescriptor();

        public string Name => "part";
        public Type Type => typeof(PartEventsRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var p = (PartEventsRef)obj;
            p.Pack.Charge();
            var e = Event(p, index);
            if (e == null) throw Unknown(p);
            if (!p.Pack.Allowed(p.Def)) throw new ScriptRuntimeException(p.Text + ": the host took back the permission");
            return EventDescriptor.Make(p.Pack, e.EventKey, text: p.Text + "." + e.Name);
        }

        private static ThingMember Event(PartEventsRef p, DynValue index)
        {
            var member = index.Type == DataType.String ? p.Part.Find(index.String) : null;
            return member != null && member.IsEvent ? member : null;
        }

        private static ScriptRuntimeException Unknown(PartEventsRef p)
        {
            var events = string.Join(", ", p.Part.Members.Where(m => m.IsEvent).Select(m => m.Name));
            return new ScriptRuntimeException(p.Text + (events.Length == 0 ? " has no events" : " has only events: " + events));
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var p = (PartEventsRef)obj;
            p.Pack.Charge();
            var e = Event(p, index);
            if (e != null) throw new ScriptRuntimeException(p.Text + "." + e.Name + " can't be set");
            throw Unknown(p);
        }

        public string AsString(object obj) => ((PartEventsRef)obj).Text;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var p = (PartEventsRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Pack.Charge();
                    return DynValue.NewString(p.Text);
                }, "part.__tostring");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
