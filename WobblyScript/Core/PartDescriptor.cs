using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>One part of one thing, as a script holds it. The part's object is asked for at each use, never kept.</summary>
    internal sealed class PartRef
    {
        public readonly HandleRef Thing;
        public readonly PartDef Part;

        public PartRef(HandleRef thing, PartDef part)
        {
            Thing = thing;
            Part = part;
        }

        public override bool Equals(object obj) => obj is PartRef p && p.Part == Part && Thing.Equals(p.Thing);
        public override int GetHashCode() => (Thing.Hash * 397) ^ Part.Name.GetHashCode();
        public override string ToString() => Part.Name + " of " + Thing;
    }

    /// <summary>A part as a value that goes to a module and back: no module function takes one, but it can be kept.</summary>
    internal sealed class PartKind : IHandleKind
    {
        private readonly string name;

        public PartKind(string name) { this.name = name; }

        public string Name => name;
        public bool IsValid(object item) => ((PartRef)item).Thing.Value.Kind.IsValid(((PartRef)item).Thing.Value.Item);
        public bool Same(object a, object b) => a.Equals(b);
        public int Hash(object item) => item.GetHashCode();
        public bool HasPosition => false;           // a part has no place; its thing may
        public ScriptPosition? Where(object item) => null;
    }

    internal sealed class PartDescriptor : IUserDataDescriptor
    {
        public static readonly PartDescriptor Instance = new PartDescriptor();

        public string Name => "part";
        public Type Type => typeof(PartRef);

        public static DynValue Make(PartRef part) => UserData.Create(part, Instance);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var p = (PartRef)obj;
            p.Thing.Pack.Charge();
            var name = index.Type == DataType.String ? index.String : null;
            if (name == "thing") return ThingDescriptor.Make(p.Thing);
            var at = new ThingAccess(p.Thing);
            if (name == "is_valid") return DynValue.NewBoolean(at.Valid() && at.Ask(at.Thing.Part(p.Part.Name)) != null);
            var on = Object(at, p);
            var member = p.Part.Find(name);
            if (member != null) return at.Read(member, p, on);
            throw at.UnknownOnPart(p.Part, index);
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var p = (PartRef)obj;
            p.Thing.Pack.Charge();
            var at = new ThingAccess(p.Thing);
            var on = Object(at, p);
            var name = index.Type == DataType.String ? index.String : null;
            var member = p.Part.Find(name);
            if (member != null)
            {
                at.Write(member, on, value);
                return true;
            }
            if (name == "thing" || name == "is_valid") throw new ScriptRuntimeException(p.Part.Name + "." + name + " can't be set");
            throw at.UnknownOnPart(p.Part, index);
        }

        // The part's object now; a gone thing or a lost part is the script's error.
        private static object Object(ThingAccess at, PartRef p)
        {
            if (!at.Valid()) throw at.Gone();
            at.FirstText();
            return at.Ask(at.Thing.Part(p.Part.Name)) ?? throw at.Lost(p.Part);
        }

        public string AsString(object obj) => Shown((PartRef)obj);

        private static string Shown(PartRef p) => p.Part.Name + " of " + new ThingAccess(p.Thing).Printed();

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var p = (PartRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Thing.Pack.Charge();
                    return DynValue.NewString(Shown(p));
                }, "part.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    p.Thing.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is PartRef x && x.Equals(a[1].UserData?.Object));
                }, "part.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
