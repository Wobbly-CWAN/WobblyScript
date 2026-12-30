using System;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// A module one mod offers to script packs, as <c>use("name", major)</c>. A module that didn't register
    /// (<see cref="Registered"/>) ignores every call.
    /// </summary>
    public sealed partial class ScriptModule
    {
        private static readonly Regex ModuleName = new Regex("^[a-z0-9_]+(\\.[a-z0-9_]+)+\\z");
        private static readonly Regex MemberName = new Regex("^[a-z][a-z0-9_]{0,31}\\z");

        private readonly Scheduler scheduler;
        private readonly Action<string, Exception> report;
        private ModuleDef def;

        internal readonly string Name;

        private ScriptModule(Scheduler scheduler, Action<string, Exception> report, string name)
        {
            this.scheduler = scheduler;
            this.report = report;
            Name = name;
        }

        public bool Registered => def != null;
        /// <summary>Why it didn't register, or null.</summary>
        public string Problem { get; private set; }

        /// <summary>A module that exists only to say why it can't.</summary>
        internal static ScriptModule Refused(Action<string, Exception> report, string name, string problem)
        {
            var m = new ScriptModule(null, report, name) { Problem = problem };
            m.Complain("script module " + name, problem);
            return m;
        }

        internal static ScriptModule Create(Scheduler scheduler, string owner, Action<string, Exception> report, string name,
            int major, int minor, ScriptSide side, ScriptSession needs, string grant, string grantLabel)
        {
            var m = new ScriptModule(scheduler, report, name);
            if (!m.OnMainThread())
            {
                m.Problem = "not registered on the main thread";
                return m;
            }
            if (name == null || name.Length > Limits.MaxModuleName || !ModuleName.IsMatch(name))
                return Refused(report, name, "a module name is lowercase words with a dot between them, like mymod.admin, at most " +
                    Limits.MaxModuleName + " characters");
            if (owner == ModuleRegistry.CoreOwner)      // it would count as core: no uses, no permission
                return Refused(report, name, "a mod can't be called " + ModuleRegistry.CoreOwner);
            if (grant != null && !PackManifest.GrantRule.IsMatch(grant))
                return Refused(report, name, "a permission name is 1 to 64 characters of a-z, 0-9, '_', '.' and '-'");
            // Packs are approved by the permission's name, so two mods must not share one by accident.
            var prefix = name.Substring(0, name.IndexOf('.') + 1);
            if (grant != null && !grant.StartsWith(prefix, StringComparison.Ordinal))
                return Refused(report, name, "the permission's name must start with " + prefix + " like the module's");
            if (grant != null && CorePermissions.IsCore(grant))
                return Refused(report, name, "the permission " + grant + " is WobblyScript's own");
            if (name.StartsWith(ModuleRegistry.CoreOwner + ".", StringComparison.Ordinal))
                return Refused(report, name, "names starting with " + ModuleRegistry.CoreOwner + ". are WobblyScript's own");
            var def = new ModuleDef
            {
                Name = name, Major = major, Minor = minor, Owner = owner, Report = report, Grant = grant,
                Label = grant == null ? null : grantLabel ?? grant,
                Side = side == ScriptSide.Client ? Core.Side.Client : side == ScriptSide.Both ? Core.Side.Both : Core.Side.Server,
                Needs = needs == ScriptSession.CustomServers ? SessionNeeds.CustomServers : SessionNeeds.Any,
            };
            var problem = scheduler.Modules.Register(def);
            if (problem != null) return Refused(report, name, problem);
            m.def = def;
            return m;
        }

        /// <summary>A function scripts can call. Its arguments and return values are copies.</summary>
        public void Function(string name, Action<ScriptCall> run)
        {
            if (!CanAdd(name)) return;
            if (run == null)
            {
                Complain("function " + Name + "." + name, "no function was given");
                return;
            }
            def.Functions[name] = new ModuleFn(c => Invoke(c, name, run));
        }

        /// <summary>An event scripts can listen to, as <c>events.on("name.event", fn)</c>.</summary>
        public void Event(string name)
        {
            if (CanAdd(name)) def.Events.Add(name);
        }

        /// <summary>
        /// Calls the listeners of an event in every running pack that lists this module and major. They run later, never
        /// inside this method. A pack with too much waiting misses it.
        /// </summary>
        public void Raise(string name, params ScriptValue[] args)
        {
            if (!Registered || !OnMainThread()) return;
            if (name == null || !def.Events.Contains(name)) Complain(Name + "." + name, "the module has no such event");
            else scheduler.Raise(def, name, args ?? new ScriptValue[0]);
        }

        /// <summary>Runs when a pack that lists this module and major has loaded.</summary>
        public void OnScriptStart(Action<ScriptContext> a) => Hook(a, "OnScriptStart", h => def.OnStart += h);

        /// <summary>Runs when a pack that <see cref="OnScriptStart"/> ran for stops.</summary>
        public void OnScriptStop(Action<ScriptContext> a) => Hook(a, "OnScriptStop", h => def.OnStop += h);

        private void Hook(Action<ScriptContext> a, string kind, Action<Action<ScriptCtx>> add)
        {
            if (!Registered || !OnMainThread()) return;
            if (a == null)
            {
                Complain(kind + " of " + Name, "no action was given");
                return;
            }
            add(c =>
            {
                try { a(c.Pack.ContextFor(def)); }
                catch (Exception e) { Report(kind + " of " + Name, e); }
            });
        }

        internal ModuleDef Def => def;

        internal void Report(string what, Exception e) => report?.Invoke(what, e);

        private bool CanAdd(string name)
        {
            if (!Registered || !OnMainThread()) return false;
            string problem = null;
            if (name == null || !MemberName.IsMatch(name)) problem = "the name must match [a-z][a-z0-9_]{0,31}";
            else if (def.Functions.ContainsKey(name) || def.Events.Contains(name)) problem = "the module already has that name";
            else if (def.Things.Holds(name) != null) problem = ThingTable.Taken(name, def.Things.Holds(name));
            if (problem == null) return true;
            Complain(Name + "." + name, problem);
            return false;
        }

        // Runs inside CoreApi.Boundary, which times it and keeps the module's own exceptions from the script.
        private MoonSharp.Interpreter.DynValue Invoke(CallCtx c, string fn, Action<ScriptCall> run)
        {
            if (c.Args.IsMethodCall) throw new MoonSharp.Interpreter.ScriptRuntimeException(c.Name + ": call it with '.', not ':'");
            var values = Values.Arguments(c);
            var call = new ScriptCall(this, c, fn, values);
            Exception foreign = null;
            try { run(call); }
            // ScriptArgs recorded its own; any other one is the module's, and its text isn't for the script.
            catch (MoonSharp.Interpreter.InterpreterException e) { if (call.Problem == null && !(e is NoPosition)) foreign = e; }
            finally { call.Ended = true; }
            if (foreign != null) throw new InvalidOperationException("a script engine error of the module's own", foreign);
            if (call.Problem != null) throw new MoonSharp.Interpreter.ScriptRuntimeException(call.Problem);
            if (call.Refusal != null)
            {
                CoreApi.LogRefusal(c, call.Refusal);
                return MoonSharp.Interpreter.DynValue.NewTuple(MoonSharp.Interpreter.DynValue.Nil,
                    MoonSharp.Interpreter.DynValue.NewString(call.Refusal));
            }
            return Values.Returns(c, call.Returns);
        }

        internal bool OnMainThread()
        {
            if (scheduler == null || scheduler.OnMainThread) return true;
            Complain("script module " + Name + " used from another thread", "only the game's main thread may use it");
            return false;
        }

        // The mod's log prints each "what" once.
        internal void Complain(string what, string why) => report?.Invoke(what, new InvalidOperationException(why));
    }
}
