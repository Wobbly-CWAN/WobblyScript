using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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
        private List<string> problems = new List<string>();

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
        /// <summary>
        /// What was refused, on a module from <see cref="ScriptModules.Offline"/>; empty on any other, whose problems go to
        /// the mod's log.
        /// </summary>
        public IReadOnlyList<string> Problems => problems;

        /// <summary>A module that exists only to say why it can't.</summary>
        internal static ScriptModule Refused(Action<string, Exception> report, string name, string problem)
        {
            var m = new ScriptModule(null, report, name) { Problem = problem };
            m.Complain("script module " + name, problem);
            return m;
        }

        /// <summary>A module that exists only in itself: see <see cref="ScriptModules.Offline"/>.</summary>
        internal static ScriptModule Offline(string name, int major, string grant)
        {
            var problems = new List<string>();
            var m = new ScriptModule(null, (what, e) => problems.Add(what + ": " + e.Message), name) { problems = problems };
            var refused = Check(null, name, grant);
            if (refused == null) m.def = new ModuleDef { Name = name, Major = major, Grant = grant, Report = m.report };
            else
            {
                m.Problem = refused;
                m.Complain("script module " + name, refused);
            }
            return m;
        }

        // Why a module can't have this name or permission, or null.
        private static string Check(string owner, string name, string grant)
        {
            if (name == null || name.Length > Limits.MaxModuleName || !(name.Contains('.') ? ModuleName : MemberName).IsMatch(name))
                return "a module name is one word like mymod (at most 32 characters), or lowercase words with dots like " +
                    "mymod.admin (at most " + Limits.MaxModuleName + ")";
            if (owner == ModuleRegistry.CoreOwner)      // it would count as core: no uses, no permission
                return "a mod can't be called " + ModuleRegistry.CoreOwner;
            var reserved = ModuleRegistry.NameProblem(name);
            if (reserved != null) return reserved;
            return grant == null ? null : CheckPermission(name, grant);
        }

        // Why a module can't name this permission, or null.
        private static string CheckPermission(string module, string permission)
        {
            if (!PackManifest.GrantRule.IsMatch(permission))
                return "a permission name is 1 to 64 characters of a-z, 0-9, '_', '.' and '-'";
            // Packs are approved by the permission's name, so two mods must not share one by accident.
            var prefix = ModuleRegistry.FirstWord(module) + ".";
            if (!permission.StartsWith(prefix, StringComparison.Ordinal))
                return "the permission's name must start with " + prefix + " like the module's";
            return null;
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
            var refused = Check(owner, name, grant);
            if (refused != null) return Refused(report, name, refused);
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
            ModuleFn fn = null;
            fn = new ModuleFn(c => Invoke(c, name, fn.Needs, run), ModuleFn.Any);
            def.Functions[name] = fn;
        }

        /// <summary>
        /// A function written in Lua: <paramref name="source"/> is a file that returns it. It runs inside the script that
        /// uses the module, with that script's permissions, limits, settings and storage, and it can wait. The file is compiled
        /// when the script starts and run at its first <c>use</c>. The module's Lua files have globals of their own; a method
        /// call on a string, such as <c>s:upper()</c>, still goes through the script's <c>string</c> table. A module with a
        /// <c>grant</c> can't have Lua functions.
        /// </summary>
        public void LuaFunction(string name, string source)
        {
            if (!CanAdd(name)) return;
            var problem = def.Grant != null ? "a module with a permission can't have Lua functions: taking the permission back wouldn't stop them"
                : string.IsNullOrEmpty(source) ? "no source was given"
                : Encoding.UTF8.GetByteCount(source) > Limits.MaxFileBytes ? "the source is over " + Limits.MaxFileBytes + " bytes"
                : def.Lua.Count >= Limits.MaxLuaFunctions ? "too many Lua functions (max " + Limits.MaxLuaFunctions + ")"
                : null;
            if (problem != null) Complain("function " + Name + "." + name, problem);
            else def.Lua.Add((name, source.TrimStart('\uFEFF')));
        }

        /// <summary>
        /// A function you declared before, to say more about it: <c>Function("kick").Needs("mymod.kick")</c>. Never null.
        /// </summary>
        public ScriptMember Function(string name)
        {
            if (!Registered || !OnMainThread()) return new ScriptMember(this, null);
            if (name != null && def.Functions.TryGetValue(name, out var fn)) return new ScriptMember(this, name, fn);
            Complain(Name + "." + name, "the module has no such function");
            return new ScriptMember(this, null);
        }

        /// <summary>
        /// A permission that single calls need: see <see cref="ScriptMember.Needs"/>. A pack lists it in its manifest, the host
        /// is asked about it before the game, and the pack loads without the tick. For a permission without which a pack
        /// mustn't use the module at all, give <c>grant</c> to <see cref="ScriptModules.Register"/> instead.
        /// </summary>
        /// <param name="name">Starts like the module's name, as <c>mymod.kick</c> for <c>mymod.admin</c>.</param>
        /// <param name="label">What the host reads when asked; the name when null.</param>
        public void Permission(string name, string label)
        {
            if (!Registered || !OnMainThread()) return;
            var problem = name == null ? "no name was given"
                : CheckPermission(Name, name) ?? (name == def.Grant ? "every call of the module needs it already"
                : def.LabelOf(name) != null ? "it's declared already" : null);
            if (problem != null) Complain(Name + " permission " + name, problem);
            else def.Permissions.Add((name, label ?? name));
        }

        /// <summary>
        /// An event scripts can listen to, as <c>use("name", 1).event:connect(fn)</c>; </summary>
        public void Event(string name)
        {
            if (CanAdd(name)) def.Events.Add(name);
        }

        /// <summary>
        /// Calls the listeners of an event in every running pack that lists this module and major. They run later, never
        /// inside this method. A pack with too much waiting misses it.
        /// <para>Pass the player who caused it: five errors in a row in a handler then stop it for that player only.</para>
        /// </summary>
        public void Raise(string name, params ScriptValue[] args)
        {
            if (!Registered || !OnMainThread()) return;
            if (name == null || !def.Events.Contains(name)) Complain(Name + "." + name, "the module has no such event");
            else scheduler?.Raise(def, name, args ?? new ScriptValue[0]);
        }

        /// <summary>
        /// Runs once for each pack that lists this module and major. It runs before the first line of the
        /// pack's main.lua, also when that then fails.
        /// </summary>
        public void OnScriptStart(Action<ScriptContext> a) => Hook(a, "OnScriptStart", h => def.OnStart += h);

        /// <summary>Runs when a pack that <see cref="OnScriptStart"/> ran for stops, or fails to load.</summary>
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

        /// <summary>Null for a module that isn't offered to scripts.</summary>
        internal PropertyHolds Holds => scheduler?.Holds;

        internal void Report(string what, Exception e) => report?.Invoke(what, e);

        private bool CanAdd(string name)
        {
            if (!Registered || !OnMainThread()) return false;
            string problem = null;
            if (name == null || !MemberName.IsMatch(name)) problem = "the name must match [a-z][a-z0-9_]{0,31}";
            else if (def.Functions.ContainsKey(name) || def.HasLua(name) || def.Events.Contains(name)) problem = "the module already has that name";
            else if (def.Things.Holds(name) != null) problem = ThingTable.Taken(name, def.Things.Holds(name));
            if (problem == null) return true;
            Complain(Name + "." + name, problem);
            return false;
        }

        // Runs inside CoreApi.Boundary, which times it and keeps the module's own exceptions from the script.
        private MoonSharp.Interpreter.DynValue Invoke(CallCtx c, string fn, string needs, Action<ScriptCall> run)
        {
            if (c.Args.IsMethodCall) throw new MoonSharp.Interpreter.ScriptRuntimeException(c.Name + ": call it with '.', not ':'");
            var call = new ScriptCall(this, c, fn, Values.Arguments(c));
            return Finish(call, c, needs, () => run(call));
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
