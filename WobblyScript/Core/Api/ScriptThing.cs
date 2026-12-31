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
            var member = Settable(property, "Forget");
            if (member != null) module.Holds?.ByHand(new HandleValue(this, item), member);
        }

        /// <summary>
        /// For a change that follows from another, such as a button that opens doors: call it for each one, in the same call.
        /// True: a script is calling, and core has dealt with it: your setter ran and the value is held for that script's pack or
        /// mode, and goes back when that ends, as if the script had set the property itself. Don't change or save anything
        /// yourself then, and don't call Forget. False: no script is calling. Nothing was done; make the change your own way, as
        /// for a press by hand. Give the resulting value, never 'the other way round'. ScriptValue.Nil takes the script's value
        /// back.
        /// </summary>
        public bool SetByScript(T item, string property, ScriptValue value)
        {
            if (def == null || !module.OnMainThread()) return false;
            var member = Settable(property, "SetByScript");
            var scheduler = module.Scheduler;
            if (scheduler == null) return false;
            if (scheduler.GoingBack) return true;
            if (scheduler.Caller == null) return false;
            if (member == null) return true;
            if (item == null) module.Complain(module.Name + "." + def.Name + " SetByScript", "no item was given");
            else LinkedSet.Run(scheduler, module, def, new HandleValue(this, item), member, value);
            return true;
        }

        // The property scripts can set; else null, with the mod told why in the name of the call.
        private ThingMember Settable(string property, string call)
        {
            string What() => module.Name + "." + def.Name + " " + call;      // only made when something is wrong
            var member = Find(property);
            if (member == null) module.Complain(What(), def.Name + " has no property '" + property + "'");
            else if (!member.CanSet) module.Complain(What(), property + " can't be set by scripts");
            else return member;
            return null;
        }

        /// <summary>
        /// Tells the scripts that listen to this event of this one, and those that listen to it on everything. They run later,
        /// never inside this method. Call it when the change has been made, whoever made it: a player, a script (give nil for the
        /// player) or your own code, and only when something really changed. Pass the player who caused it: five errors in a row
        /// in a handler then stop it for that player only. Nothing happens when the thing isn't valid or lacks the part. When
        /// nobody listens it costs next to nothing.
        /// </summary>
        public void Raise(T item, string path, params ScriptValue[] args)
        {
            if (def == null || !module.OnMainThread()) return;
            var member = Find(path);
            if (member == null || !member.IsEvent)
                module.Complain(module.Name + "." + def.Name + " Raise", def.Name + " has no event '" + path + "'");
            else if (item == null) module.Complain(module.Name + "." + def.Name + " Raise", "no item was given");
            else
            {
                var scheduler = module.Scheduler;
                if (scheduler == null || !scheduler.Heard(member.EventKey)) return;
                var part = member.Owner as PartDef;
                if (part != null ? !Has(item, part.Name) : !((IHandleKind)this).IsValid(item)) return;
                scheduler.RaiseThing(module.Def, member, new HandleValue(this, item), args ?? new ScriptValue[0]);
            }
        }

        /// <summary>
        /// Whether any script would hear this event of this one now. Ask at each look, don't keep the answer: scripts connect and
        /// disconnect at any time. It doesn't know the values: an event with <c>ScriptValue.Of(gameObject)</c> can still reach
        /// nobody. False is certain, true means it's worth looking. It is meant for work that only an event needs. When it turns
        /// true, take what you see first as the state from before; don't raise for it.
        /// </summary>
        public bool Listens(T item, string path)
        {
            if (def == null || !module.OnMainThread()) return false;
            var member = Find(path);
            if (member == null || !member.IsEvent)
                module.Complain(module.Name + "." + def.Name + " Listens", def.Name + " has no event '" + path + "'");
            else if (item == null) module.Complain(module.Name + "." + def.Name + " Listens", "no item was given");
            else return module.Scheduler?.Listens(module.Def, member, new HandleValue(this, item)) ?? false;
            return false;
        }

        /// <summary>
        /// Call it once when the thing is gone for good or until an undo brings it back. Its <c>gone</c> handlers hear why, then
        /// every connection to it and its parts ends, and what scripts had set on it is forgotten: no setter, reset or keyed undo
        /// runs. Make isValid answer false first: core doesn't remember that a thing was gone, because an undo may bring back an
        /// equal one, and a script could connect to it again. Not for a thing that is only not built or not loaded now.
        /// </summary>
        public void Gone(T item, string why)
        {
            if (def == null || !module.OnMainThread()) return;
            if (item == null) module.Complain(module.Name + "." + def.Name + " Gone", "no item was given");
            else module.Scheduler?.GoneThing(module.Def, def.GoneKey, new HandleValue(this, item),
                Texts.Cut(why ?? "gone", Limits.ReasonChars));
        }

        // "door.is_open", or "name" for one of the thing itself. Only what is found is kept.
        private ThingMember Find(string path)
        {
            if (path == null) return null;
            if (def.Paths.TryGetValue(path, out var member)) return member;
            int dot = path.IndexOf('.');
            var set = dot < 0 ? def : (MemberSet)def.Part(path.Substring(0, dot))?.Part;
            member = set?.Find(dot < 0 ? path : path.Substring(dot + 1));
            if (member != null) def.Paths[path] = member;
            return member;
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
            return MissingParts.Sentence(def.Shown(module, item), part,
                def.Parts.Select(p => p.Part.Name).Where(p => p != part && Has(item, p)).ToList());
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
