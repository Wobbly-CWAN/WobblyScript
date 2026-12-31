using System;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// A kind of a mod's objects that scripts hold and use: it has members, and parts. <typeparamref name="T"/> is your own
    /// class with a sound <c>Equals</c>, never a game object's wrapper. Two values with equal objects are equal in a script.
    /// It is a <see cref="ScriptHandleKind{T}"/>, so <see cref="ScriptValue.Of{T}(ScriptHandleKind{T}, T)"/> and
    /// <see cref="ScriptArgs.Handle"/> take it. One that didn't register ignores every call.
    /// </summary>
    public sealed class ScriptThing<T> : ScriptHandleKind<T>, IThingKind where T : class
    {
        private readonly ScriptModule module;
        private readonly ThingDef def;

        internal ScriptThing(ScriptModule module, Action<string, Exception> report, string name, Func<T, bool> isValid,
            ThingDef def, string problem) : base(report, name, isValid, problem)
        {
            this.module = module;
            this.def = def;
        }

        ThingDef IThingKind.Thing => def;
        ScriptModule IThingKind.Module => module;
        bool IHandleKind.HasPosition => def?.Position != null;
        ScriptPosition? IHandleKind.Where(object item) => def?.Position?.Invoke(item);

        /// <summary>What a script prints for one, such as <c>"Main gate"</c> with its quotes. At most 100 characters.</summary>
        public void Print(Func<T, string> text)
        {
            if (module.CanDeclare(def, "print", text != null)) def.Print = o => text((T)o);
        }

        /// <summary>Where one is, or null. Scripts then have <c>.position</c>.</summary>
        public void Position(Func<T, ScriptPosition?> get)
        {
            if (module.CanDeclare(def, "position", get != null)) def.Position = o => get((T)o);
        }

        /// <summary>
        /// A value scripts read without brackets. With <paramref name="set"/> scripts can set it too. The setter must take
        /// whatever the getter gives, because core uses it to put the old value back; or give <paramref name="reset"/>. A getter
        /// that can give nil needs a <paramref name="reset"/>. Look at the value first and change things last: what a setter
        /// changed before it failed isn't put back.
        /// <paramref name="reset"/> may be called with a part whose thing isn't built. What should stay after a mode is a
        /// method, not a property. When a player or anything else can change it too, call <see cref="Forget"/> then, or an
        /// older script's value comes back over it.
        /// </summary>
        public ScriptMember Property(string name, Func<T, ScriptValue> get, Action<T, ScriptSet> set = null, Action<T> reset = null) =>
            module.AddProperty(def, name, get == null ? (Func<object, ScriptValue>)null : o => get((T)o),
                set == null ? (Action<object, ScriptSet>)null : (o, s) => set((T)o, s),
                reset == null ? (Action<object>)null : o => reset((T)o));

        /// <summary>A function of the thing, called as <c>gate:open()</c>.</summary>
        public ScriptMember Method(string name, Action<T, ScriptCall> run) =>
            module.AddMethod(def, name, run == null ? (Action<object, ScriptCall>)null : (o, c) => run((T)o, c));

        /// <summary>Declares an event of the thing.</summary>
        public ScriptMember Event(string name) => module.AddEvent(def, name);

        /// <summary>Says that things of this kind can have the part. <paramref name="get"/> gives null when this one doesn't.</summary>
        public void Add<P>(ScriptPart<P> part, Func<T, P> get) where P : class
        {
            if (!module.CanDeclare(def, "part", get != null)) return;
            var what = module.Name + "." + def.Name + "." + part?.Name;
            if (part == null || !part.Registered || part.Module != module)
                module.Complain(what, (part?.Name ?? "it") + " isn't a part of this module");
            else if (def.Part(part.Name) != null) module.Complain(what, def.Name + " already has " + part.Name);
            else def.Parts.Add(new ThingPart { Part = part.Def, Get = o => get((T)o) });
        }

        /// <summary>
        /// Call it when anything but the property's own setter or reset changed what it says, such as a player who closed the
        /// door by hand. No script's value counts any more: nothing is put back when a mode or pack ends. What a script sets
        /// after that counts again. <paramref name="property"/> is <c>"door.is_open"</c>, or <c>"name"</c> for one of the thing
        /// itself. It calls none of your functions, and inside the property's own setter or reset it does nothing.
        /// </summary>
        public void Forget(T item, string property)
        {
            if (def == null || item == null || !module.OnMainThread()) return;
            var what = module.Name + "." + def.Name + " Forget";
            int dot = property?.IndexOf('.') ?? -1;
            var set = dot < 0 ? def : (MemberSet)def.Part(property.Substring(0, dot))?.Part;
            var member = set?.Find(dot < 0 ? property : property.Substring(dot + 1));
            if (member == null) module.Complain(what, def.Name + " has no property '" + property + "'");
            else if (!member.CanSet) module.Complain(what, property + " can't be set by scripts");
            else module.Holds?.ByHand(new HandleValue(this, item), member);
        }

        /// <summary>
        /// Why this one can't be used for the part, as scripts get it from core: <c>"Main gate" has no light. It has: door</c>.
        /// Null when it has the part, or when <paramref name="part"/> is null.
        /// </summary>
        public string Missing(T item, string part)
        {
            if (def == null || item == null || part == null || Has(item, part)) return null;
            if (!module.OnMainThread()) return null;
            if (!((IHandleKind)this).IsValid(item)) return def.Name + " is gone";
            string text = null;
            try { text = def.Print?.Invoke(item); }
            catch (Exception e) { module.Report(def.Name + ".print", e); }
            text = text == null ? def.Name : Texts.Cut(text, Limits.MaxPrintChars);
            return MissingParts.Sentence(text, part, def.Parts.Select(p => p.Part.Name).Where(p => p != part && Has(item, p)).ToList());
        }

        /// <summary>Whether this one has the part now.</summary>
        public bool Has(T item, string part)
        {
            if (def == null || item == null || !module.OnMainThread()) return false;
            var found = def.Part(part);
            if (found == null) return false;
            try { return ((IHandleKind)this).IsValid(item) && found.Get(item) != null; }
            catch (Exception e)
            {
                module.Report(def.Name + "." + part, e);
                return false;
            }
        }
    }
}
