using System;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript
{
    public sealed partial class ScriptModule
    {
        /// <summary>
        /// A kind of your objects that scripts use: see <see cref="ScriptThing{T}"/>. <typeparamref name="T"/> is your own
        /// class with a sound <c>Equals</c> and <c>GetHashCode</c>, never a game object's wrapper. Scripts and core keep the
        /// object they got: when you make an equal one anew, <paramref name="isValid"/> and your functions must answer the same
        /// for both, so look things up by their id. <paramref name="isValid"/> runs at every use: keep it fast. Never null,
        /// never throws.
        /// </summary>
        public ScriptThing<T> Thing<T>(string name, Func<T, bool> isValid) where T : class
        {
            var thing = new ThingDef(name);
            string problem = "the module isn't registered";
            if (Registered && OnMainThread())
            {
                problem = isValid == null ? "no isValid function was given" : def.Things.Add(thing, CallOrEvent(name));
                if (problem != null) Complain(Name + "." + name, problem);
                else
                {
                    thing.GoneKey = Name + "/" + name + ".gone";
                    thing.ValidName = name + ".isValid";
                }
            }
            return new ScriptThing<T>(this, (what, e) => Report(what, e), name, isValid, problem == null ? thing : null, problem);
        }

        /// <summary>A part that things of this module can have; give it to a thing with <see cref="ScriptThing{T}.Add"/>.</summary>
        public ScriptPart<P> Part<P>(string name) where P : class
        {
            var part = new PartDef(name);
            string problem = "the module isn't registered";
            if (Registered && OnMainThread())
            {
                problem = def.Things.Add(part, CallOrEvent(name));
                if (problem != null) Complain(Name + "." + name, problem);
            }
            return new ScriptPart<P>(this, name, problem == null ? part : null, problem);
        }

        /// <summary>A fact of the module itself: read-only, without brackets, read anew each time.</summary>
        public ScriptMember Property(string name, Func<ScriptValue> get)
        {
            if (!Registered || !OnMainThread()) return new ScriptMember(this, null);
            var held = def.Things.Holds(name) ?? CallOrEvent(name);
            var problem = ThingTable.BadName(name) ?? (held != null ? ThingTable.Taken(name, held) : get == null ? NoFunction : null);
            if (problem != null)
            {
                Complain(Name + "." + name, problem);
                return new ScriptMember(this, null);
            }
            var member = new ThingMember { Name = name, Get = _ => get() };
            def.Things.Facts.Add(member);
            return new ScriptMember(this, member);
        }

        /// <summary>What this module has declared. Empty lists for one that didn't register.</summary>
        public ScriptDeclared Declared() => new ScriptDeclared(def);

        // Runs inside CoreApi.ModuleCode, like Invoke: a method of a thing or part.
        internal DynValue Method(CallCtx c, ThingMember member, object item, HandleValue thing)
        {
            var call = new ScriptCall(this, c, member.Name, Values.Arguments(c), c.Name, thing, member.Owner as PartDef);
            return Finish(call, c, member.Needs, () => member.Run(item, call));
        }

        // What a module's function and a method share: run the mod's code, then give the script what it came to.
        private DynValue Finish(ScriptCall call, CallCtx c, string needs, Action run)
        {
            var refusal = needs == null ? null : CorePermissions.Check(c.Pack, needs, c.Name);
            if (refusal != null)
            {
                c.Pack.Refused(c.Name + ":", refusal, CoreApi.Where(c));
                return DynValue.NewTuple(DynValue.False, DynValue.NewString(refusal));
            }
            Exception foreign = null;
            // So that Gone of its thing can reach it.
            bool method = call.Thing != null && scheduler != null;
            if (method) scheduler.Methods.Add(call);
            var caller = c.Pack.Scheduler.Enter(c.Scope, false);
            try { run(); }
            // ScriptArgs recorded its own; any other one is the module's, and its text isn't for the script.
            catch (InterpreterException e) { if (call.Problem == null && !(e is NoPosition)) foreign = e; }
            finally
            {
                call.Ended = true;
                c.Pack.Scheduler.Leave(caller);
                if (method) scheduler.Methods.RemoveAt(scheduler.Methods.Count - 1);
            }
            if (foreign != null) throw new InvalidOperationException("a script engine error of the module's own", foreign);
            if (call.Problem != null) throw new ScriptRuntimeException(call.Problem);
            if (call.Refusal != null)
            {
                CoreApi.LogRefusal(c, call.Refusal);
                return DynValue.NewTuple(DynValue.Nil, DynValue.NewString(call.Refusal));
            }
            var given = Values.Returns(c, call.Returns);
            // "nil, why" and "false, why" are how every call refuses, a mod's too.
            if (call.Returns?.Length > 1 && call.Returns[1].Type == ScriptValueType.Text && !call.Returns[0].AsBool
                && (call.Returns[0].Type == ScriptValueType.Nil || call.Returns[0].Type == ScriptValueType.Boolean))
                c.Pack.Refused(c.Name + ":", call.Returns[1].AsText, CoreApi.Where(c));
            return given;
        }

        private const string NoFunction = "no function was given";

        // What the module's functions and events make of a name.
        private string CallOrEvent(string name) =>
            name == null ? null : def.Functions.ContainsKey(name) || def.HasLua(name) ? "a function" : def.Events.Contains(name) ? "an event" : null;

        internal bool CanDeclare(MemberSet set, string what, bool given)
        {
            if (set == null || !OnMainThread()) return false;
            if (!given) Complain(Name + "." + set.Name + "." + what, NoFunction);
            return given;
        }

        internal ScriptMember AddProperty(MemberSet set, string name, Func<object, ScriptValue> get, Action<object, ScriptSet> setter,
            Action<object> reset)
        {
            var member = new ThingMember { Name = name, Get = get, Set = setter, Reset = reset };
            return AddMember(set, member, get == null ? NoFunction : reset != null && setter == null ? name + " has a reset but can't be set" : null);
        }

        internal ScriptMember AddMethod(MemberSet set, string name, Action<object, ScriptCall> run) =>
            AddMember(set, new ThingMember { Name = name, IsMethod = true, Run = run }, run == null ? NoFunction : null);

        internal ScriptMember AddEvent(MemberSet set, string name)
        {
            var member = new ThingMember { Name = name, IsEvent = true };
            var added = AddMember(set, member, null);
            // Only a member that was accepted has an owner.
            if (member.Owner != null) member.EventKey = Name + "/" + member.Owner.Name + "." + name;
            return added;
        }

        internal Scheduler Scheduler => scheduler;

        // A null set: the thing or part didn't register, and said why.
        private ScriptMember AddMember(MemberSet set, ThingMember member, string problem)
        {
            if (set == null || !OnMainThread()) return new ScriptMember(this, null);
            problem = problem ?? def.Things.Add(set, member);
            if (problem == null) return new ScriptMember(this, member);
            Complain(Name + "." + set.Name + "." + member.Name, problem);
            return new ScriptMember(this, null);
        }
    }
}
