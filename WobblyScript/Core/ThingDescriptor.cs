using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// A mod's thing in a script: its built-ins, its members and its parts. Strict. Nothing is kept of the mod's object but
    /// its last printed text: every read asks the mod.
    /// </summary>
    internal sealed class ThingDescriptor : IUserDataDescriptor
    {
        public static readonly ThingDescriptor Instance = new ThingDescriptor();

        public string Name => "thing";
        public Type Type => typeof(HandleRef);

        public static DynValue Make(HandleRef thing) => UserData.Create(thing, Instance);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var h = (HandleRef)obj;
            h.Pack.Charge();
            var at = new ThingAccess(h);
            var name = index.Type == DataType.String ? index.String : null;
            if (name == "is_valid") return DynValue.NewBoolean(at.Valid());
            bool valid = at.Valid();
            if (name == "position" && at.Thing.Position != null) return valid ? at.Position() : DynValue.Nil;
            if (name == "distance_to" && at.Thing.Position != null) return at.DistanceTo(h);
            if (name == "gone")
            {
                if (!valid) throw at.Gone();
                at.Permitted(at.Thing.Name + ".gone");
                at.FirstText();
                return EventDescriptor.Make(h.Pack, at.Thing.GoneKey, at.Thing.Name + ".gone", h.Value);
            }
            var member = at.Thing.Find(name);
            if (!valid)
            {
                if (member == null || !member.WhenGone) throw at.Gone();
            }
            else at.FirstText();
            if (member != null) return at.Read(member, h, h.Value.Item);
            var part = name == null ? null : at.Table.Part(name);
            if (part != null)
            {
                at.Permitted(at.Thing.Name + "." + name);
                var on = at.Thing.Part(name);
                if (on != null && at.Ask(on) != null) return PartDescriptor.Make(new PartRef(h, part));
                return h.Pack.NilParts?.Give(h, part) ?? DynValue.Nil;
            }
            throw at.Unknown(index);
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var h = (HandleRef)obj;
            h.Pack.Charge();
            var at = new ThingAccess(h);
            var name = index.Type == DataType.String ? index.String : null;
            if (name != null && at.Table.Part(name) != null)
                throw new ScriptRuntimeException(name + " is a part and can't be set; set something on it");
            if (!at.Valid()) throw at.Gone();
            var member = at.Thing.Find(name);
            if (member != null)
            {
                at.Write(member, h.Value.Item, value);
                return true;
            }
            if (name == "is_valid" || name == "gone" || (name == "position" || name == "distance_to") && at.Thing.Position != null)
                throw new ScriptRuntimeException(at.Thing.Name + "." + name + " can't be set");
            throw at.Unknown(index);
        }

        public string AsString(object obj) => new ThingAccess((HandleRef)obj).Printed();

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var h = (HandleRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    h.Pack.Charge();
                    return DynValue.NewString(new ThingAccess(h).Printed());
                }, "thing.__tostring");
            return metaname == "__eq" ? HandleDescriptor.Instance.MetaIndex(script, obj, metaname) : null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary>One look at a thing: what its descriptor and its parts' share. Every call into the mod goes through here.</summary>
    internal struct ThingAccess
    {
        public readonly HandleRef Ref;
        public readonly ThingDef Thing;
        public readonly ThingTable Table;
        private readonly ScriptModule module;

        public ThingAccess(HandleRef thing)
        {
            Ref = thing;
            var kind = (IThingKind)thing.Value.Kind;
            Thing = kind.Thing;
            module = kind.Module;
            Table = module.Def.Things;
        }

        private PackRuntime Pack => Ref.Pack;

        // Timed like the mod's other code: a slow one is reported, and isn't the script's time. No delegate: every read asks.
        public bool Valid()
        {
            var pack = Pack;
            long began = pack.Clock.Ticks();
            bool valid = Ref.Value.Kind.IsValid(Ref.Value.Item);
            CoreApi.Timed(module.Def, pack, Thing.ValidName, (pack.Clock.Ticks() - began) / (double)pack.Clock.TicksPerMs);
            return valid;
        }

        /// <summary>Stops when the host took back the module's permission.</summary>
        public void Permitted(string name)
        {
            if (!Pack.Allowed(module.Def)) throw new ScriptRuntimeException(name + ": the host took back the permission");
        }

        private T Code<T>(string name, Func<T> f) => CoreApi.ModuleCode(module.Def, Pack, name, f);

        // ---- texts

        /// <summary>The thing as errors name it: what the mod prints, as last read, else the sort's name.</summary>
        public string Text()
        {
            if (Thing.Print != null && Valid()) ReadText();
            return Ref.Text ?? Thing.Name;
        }

        /// <summary>For tostring: a sort without Print shows as its name and a number.</summary>
        public string Printed() => Thing.Print == null ? Ref.ToString() : Text();

        /// <summary>So that the thing still has a name in the error once it is gone.</summary>
        public void FirstText()
        {
            if (Thing.Print != null && Ref.Text == null) ReadText();
        }

        // A mod that fails here has been reported; the script keeps the last text.
        private void ReadText()
        {
            if (!Pack.Allowed(module.Def)) return;
            var print = Thing.Print;
            var item = Ref.Value.Item;
            try
            {
                var text = Code(Thing.Name + ".print", () => Texts.Cut(print(item), Limits.MaxPrintChars));
                if (text != null) Ref.Text = text;
            }
            catch (InterpreterException) { }
        }

        public ScriptRuntimeException Gone() => new ScriptRuntimeException(Text() + " is gone");

        public ScriptRuntimeException Lost(PartDef part) => new ScriptRuntimeException(Text() + " has no " + part.Name + " any more");

        // ---- setting

        /// <summary>A write to a member of the thing or of one of its parts; on: the thing's object, or the part's.</summary>
        public void Write(ThingMember member, object on, DynValue value)
        {
            var name = member.Owner.Name + "." + member.Name;
            if (!member.CanSet)
                throw new ScriptRuntimeException(name + " can't be set" + (member.Hint == null || member.IsMethod ? "" : ", " + member.Hint));
            Permitted(name);
            var pack = Pack;
            var holds = pack.Scheduler.Holds;
            var scope = pack.CurrentScope;
            var item = Ref.Value;
            if (value.IsNil())
            {
                holds.TakeBack(scope, item, member);        // the setter never sees nil
                pack.Charge();
                return;
            }
            var refusal = member.Needs == null ? null : CorePermissions.Check(pack, member.Needs, name);
            if (refusal != null) throw new ScriptRuntimeException(name + ": " + refusal);
            var v = Values.Arguments(new CallCtx
            {
                Pack = pack, Def = module.Def, Scope = scope, Name = name, Args = new CallbackArguments(new[] { value }, false),
            })[0];
            holds.Room(scope, item, member);
            var look = this;
            var get = member.Get;
            var before = holds.Old(module, item, member, name, () => look.Code(name, () => get(on)));
            var set = new ScriptSet(module, pack, name, v, pack.CurrentActor);
            // Held inside: the check after the mod's code may stop the script, and the change is made by then.
            try
            {
                Code(name, () =>
                {
                    var caller = pack.Scheduler.Enter(scope, false);
                    try { holds.Apply(scope, item, member, on, before, v, set); }
                    finally { pack.Scheduler.Leave(caller); }
                    return true;
                });
            }
            finally { set.TellWarnings(); }
            if (set.Problem != null) throw new ScriptRuntimeException(set.Problem);
        }

        // ---- reading

        /// <summary>The part's object now, or null; a mod that fails has been reported.</summary>
        public object Ask(ThingPart part)
        {
            var get = part.Get;
            var item = Ref.Value.Item;
            try { return Code(Thing.Name + "." + part.Part.Name, () => get(item)); }
            catch (InterpreterException) { return null; }
        }

        /// <summary>The names of the parts the thing has now, without <paramref name="but"/>.</summary>
        public List<string> PartsOf(PartDef but)
        {
            var has = new List<string>();
            foreach (var part in Thing.Parts)
                if (part.Part != but && Ask(part) != null) has.Add(part.Part.Name);
            return has;
        }

        public DynValue Position()
        {
            var name = Thing.Name + ".position";
            Permitted(name);
            var get = Thing.Position;
            var item = Ref.Value.Item;
            var pack = Pack;
            var source = Thing.Name;
            return Code(name, () =>
            {
                var at = get(item);
                return at.HasValue ? PositionRef.Make(pack, at.Value, source) : DynValue.Nil;
            });
        }

        /// <summary>Where a thing with a position is now; null once it is gone.</summary>
        public ScriptPosition? Where()
        {
            if (!Valid()) return null;
            var name = Thing.Name + ".position";
            Permitted(name);
            var kind = Ref.Value.Kind;
            var item = Ref.Value.Item;
            return Code(name, () => kind.Where(item));
        }

        /// <summary>The built-in <c>thing:distance_to(target)</c>; a thing that is gone is infinitely far.</summary>
        public DynValue DistanceTo(HandleRef self)
        {
            var look = this;
            var pack = Pack;
            var name = Thing.Name + ".distance_to";
            return DynValue.NewCallback((exec, args) =>
            {
                pack.Charge();
                if (args.Count == 0 || !self.Equals(args[0].UserData?.Object))
                    throw new ScriptRuntimeException("call it with ':' like ." + look.Thing.Name + ":distance_to()");
                var call = new CallCtx
                {
                    Pack = pack, Scope = pack.CurrentScope, Args = new CallbackArguments(args.GetArray(1), false), Exec = exec,
                    Name = name,
                };
                call.NoMore(1);
                return DynValue.NewNumber(Distance.Between(look.Where(), call.Args[0], "distance_to"));
            }, name);
        }

        /// <summary>A member of the thing or of one of its parts.</summary>
        // self: what a method has to be called on; on: the thing's object, or the part's.
        public DynValue Read(ThingMember member, object self, object on)
        {
            var name = member.Owner.Name + "." + member.Name;
            Permitted(name);
            if (member.IsEvent) return EventDescriptor.Make(Pack, member.EventKey, name, Ref.Value);
            if (member.IsMethod) return Method(member, self, name);
            var pack = Pack;
            var get = member.Get;
            pack.Scheduler.Holds.Saw(Ref.Value, member, on);
            return Code(name, () => Values.One(pack, name, get(on)));
        }

        // The thing and the part are looked at again at each call: the function can be kept in a variable.
        private DynValue Method(ThingMember member, object self, string name)
        {
            var look = this;
            var pack = Pack;
            return DynValue.NewCallback((exec, args) =>
            {
                pack.Charge();
                if (args.Count == 0 || !self.Equals(args[0].UserData?.Object))
                    throw new ScriptRuntimeException("call it with ':' like ." + member.Owner.Name + ":" + member.Name + "()");
                look.Permitted(name);
                var item = look.Ref.Value.Item;
                if (!look.Valid() && !member.WhenGone) throw look.Gone();
                if (member.Owner is PartDef part)
                {
                    item = look.Ask(look.Thing.Part(part.Name));
                    if (item == null) throw look.Lost(part);
                }
                var call = new CallCtx
                {
                    Pack = pack, Def = look.module.Def, Scope = pack.CurrentScope, Exec = exec, Name = name,
                    Args = new CallbackArguments(args.GetArray(1), false),
                };
                return look.Code(name, () => look.module.Method(call, member, item, look.Ref.Value));
            }, name);
        }

        // ---- unknown names

        private static string Brackets(ThingMember m) => m.IsMethod ? "()" : "";
        private static string Path(string of, ThingMember m) => "." + of + (m.IsMethod ? ":" : ".") + m.Name + Brackets(m);

        public ScriptRuntimeException Unknown(DynValue index)
        {
            var look = this;
            var names = Thing.Members.Select(m => m.Name).Concat(Thing.Parts.Select(p => p.Part.Name)).Append("is_valid");
            if (Thing.Position != null) names = names.Append("position").Append("distance_to");
            return Members.Unknown(Thing.Name, index, names.OrderBy(n => n, StringComparer.Ordinal).ToArray(),
                () => look.Elsewhere(index.String));
        }

        // A part this thing has with that name, else one it lacks.
        private string Elsewhere(string asked)
        {
            PartDef lacks = null;
            foreach (var part in Table.Parts)
            {
                var m = part.Find(asked);
                if (m == null) continue;
                var on = Thing.Part(part.Name);
                if (on != null && Ask(on) != null)
                    return Text() + " has no " + asked + Brackets(m) + ", its " + part.Name + " has: " + Path(part.Name, m);
                if (lacks == null) lacks = part;
            }
            return lacks == null ? null : MissingParts.Sentence(Text(), lacks.Name, PartsOf(lacks));
        }

        public ScriptRuntimeException UnknownOnPart(PartDef part, DynValue index)
        {
            var look = this;
            var names = part.Members.Select(m => m.Name).Concat(new[] { "is_valid", "thing" })
                .OrderBy(n => n, StringComparer.Ordinal).ToArray();
            return Members.Unknown(part.Name, index, names, () => look.OffPart(part, index.String));
        }

        // Another part of the thing with that name, else the thing itself.
        private string OffPart(PartDef part, string asked)
        {
            foreach (var other in Thing.Parts)
            {
                var m = other.Part == part ? null : other.Part.Find(asked);
                if (m != null && Ask(other) != null)
                    return part.Name + " has no " + asked + Brackets(m) + ", " + other.Part.Name + " has: " + Path(other.Part.Name, m);
            }
            var own = Thing.Find(asked);
            if (own != null) return part.Name + " has no " + asked + Brackets(own) + ", its thing has: " + Path("thing", own);
            if (asked == "position" && Thing.Position != null) return part.Name + " has no position, its thing has: .thing.position";
            return null;
        }
    }
}
