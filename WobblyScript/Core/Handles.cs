using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>One registered kind of object a module hands to scripts. Objects are compared as their C# type compares them.</summary>
    internal interface IHandleKind
    {
        string Name { get; }
        /// <summary>False when the object is gone, or when asking threw.</summary>
        bool IsValid(object item);
        /// <summary>The mod's own Equals: it may throw.</summary>
        bool Same(object a, object b);
        /// <summary>The mod's own GetHashCode: it may throw.</summary>
        int Hash(object item);
        /// <summary>Whether items of this kind have a place in the world.</summary>
        bool HasPosition { get; }
        /// <summary>Where the item is, for a kind with a position; null when it has no place now.</summary>
        ScriptPosition? Where(object item);
    }

    /// <summary>One object of one kind, as it goes between a module and a script.</summary>
    internal sealed class HandleValue
    {
        public readonly IHandleKind Kind;
        public readonly object Item;

        public HandleValue(IHandleKind kind, object item)
        {
            Kind = kind;
            Item = item;
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (!(obj is HandleValue other) || other.Kind != Kind) return false;
            if (ReferenceEquals(Item, other.Item)) return true;
            try { return Kind.Same(Item, other.Item); }
            catch (Exception) { return false; }
        }

        public override int GetHashCode()
        {
            try { return Kind.Hash(Item); }
            catch (Exception) { return 0; }
        }
    }

    /// <summary>The kind of a mod's thing: a <see cref="ScriptThing{T}"/>.</summary>
    internal interface IThingKind : IHandleKind
    {
        ThingDef Thing { get; }
        ScriptModule Module { get; }
    }

    /// <summary>What a handle's userdata holds.</summary>
    internal sealed class HandleRef
    {
        public readonly HandleValue Value;
        public readonly PackRuntime Pack;
        private readonly long number;
        /// <summary>For a thing: what the mod printed for it last, or null.</summary>
        public string Text;

        public HandleRef(HandleValue value, PackRuntime pack, long number)
        {
            Value = value;
            Pack = pack;
            this.number = number;
        }

        public override string ToString() => Value.Kind.Name + "#" + number.ToString(CultureInfo.InvariantCulture);

        // MoonSharp compares userdata, table keys too, by these: a thing has a new HandleRef at each hand-out.
        // MoonSharp gives every userdata the same hash, so a table compares a key with all the others: the hashes first, which
        // are asked for once, and the mod's Equals only when they are the same.
        public override bool Equals(object obj) => obj is HandleRef h && (ReferenceEquals(this, h) || Hash == h.Hash && Value.Equals(h.Value));
        public override int GetHashCode() => Hash;

        private int? hash;
        internal int Hash => hash ?? (hash = Value.GetHashCode()).Value;
    }

    /// <summary>One pack's handles to modules' objects: the same object gives the same handle, at most 1,024 at a time.</summary>
    internal sealed class ObjectHandles
    {
        private sealed class Items : IEqualityComparer<object>
        {
            private readonly IHandleKind kind;
            public Items(IHandleKind kind) { this.kind = kind; }
            public new bool Equals(object a, object b) => ReferenceEquals(a, b) || kind.Same(a, b);
            public int GetHashCode(object item) => kind.Hash(item);
        }

        private readonly PackRuntime pack;
        private readonly List<DynValue> live = new List<DynValue>();
        private readonly Dictionary<IHandleKind, Dictionary<object, DynValue>> maps = new Dictionary<IHandleKind, Dictionary<object, DynValue>>();
        private long next;
        private double swept = double.NegativeInfinity;

        public ObjectHandles(PackRuntime pack) { this.pack = pack; }

        public DynValue Get(HandleValue value)
        {
            // A mod's things have members and no cache: the number in their name is the object's hash.
            if (value.Kind is IThingKind) return ThingDescriptor.Make(new HandleRef(value, pack, value.GetHashCode()));
            if (value.Kind is PartKind)
            {
                var part = (PartRef)value.Item;
                var thing = part.Thing.Value;
                return PartDescriptor.Make(new PartRef(new HandleRef(thing, pack, thing.GetHashCode()) { Text = part.Thing.Text },
                    part.Part));
            }
            if (!maps.TryGetValue(value.Kind, out var map)) maps[value.Kind] = map = new Dictionary<object, DynValue>(new Items(value.Kind));
            bool cache = true;
            try
            {
                if (map.TryGetValue(value.Item, out var known)) return known;
            }
            catch (Exception) { cache = false; }     // the object can't be compared now: a handle of its own
            if (live.Count >= Limits.MaxHandles) Sweep();
            if (live.Count >= Limits.MaxHandles) throw new ScriptRuntimeException("too many handles (max " + Limits.MaxHandles + ")");
            var handle = UserData.Create(new HandleRef(value, pack, ++next), HandleDescriptor.Instance);
            live.Add(handle);
            if (cache) Remember(handle);
            return handle;
        }

        private void Remember(DynValue handle)
        {
            var value = ((HandleRef)handle.UserData.Object).Value;
            try { maps[value.Kind][value.Item] = handle; }
            catch (Exception) { }
        }

        // Drops the handles whose object is gone, at most once a second.
        private void Sweep()
        {
            double now = pack.Host.RealTime;
            if (now - swept < Limits.HandleSweepSeconds) return;
            swept = now;
            live.RemoveAll(h =>
            {
                var value = ((HandleRef)h.UserData.Object).Value;
                return !value.Kind.IsValid(value.Item);
            });
            foreach (var map in maps.Values) map.Clear();
            foreach (var handle in live) Remember(handle);
        }

        public void Clear()
        {
            live.Clear();
            maps.Clear();
        }
    }

    /// <summary>A handle is opaque: every index is nil, nothing can be set, and it has a name and ==.</summary>
    internal sealed class HandleDescriptor : IUserDataDescriptor
    {
        public static readonly HandleDescriptor Instance = new HandleDescriptor();

        public string Name => "handle";
        public Type Type => typeof(HandleRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing) => DynValue.Nil;

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => obj.ToString();

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var handle = (HandleRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    handle.Pack.Charge();
                    return DynValue.NewString(handle.ToString());
                }, "handle.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    handle.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is HandleRef x && a[1].UserData?.Object is HandleRef y
                        && (x == y || x.Value.Equals(y.Value)));
                }, "handle.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
