using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal enum SessionNeeds { Any, CustomServers }

    internal sealed class ModuleFn
    {
        public Func<CallCtx, DynValue> Fn;
        /// <summary>Callable while the pack loads.</summary>
        public bool LoadSafe;
        /// <summary>The most arguments a script may pass; Any for as many as it likes, ByReader when the function looks itself.</summary>
        public int Max;

        /// <summary>The permission of its own that a call needs, or null.</summary>
        public string Needs;

        public const int Any = -1, ByReader = -2, Unset = -3;

        public ModuleFn(Func<CallCtx, DynValue> fn, bool loadSafe = false, int max = Unset)
        {
            Fn = fn;
            LoadSafe = loadSafe;
            Max = max;
        }
    }

    internal sealed class ScriptCtx
    {
        public PackRuntime Pack;
    }

    internal sealed class ModuleDef
    {
        public string Name;
        public int Major;
        public int Minor = 0;
        /// <summary>Server, Client or Both.</summary>
        public Side Side = Side.Server;
        public SessionNeeds Needs = SessionNeeds.Any;
        public string Grant = null;
        public string Label = null;
        /// <summary>What single calls can need, beside <see cref="Grant"/>.</summary>
        public readonly List<(string Name, string Label)> Permissions = new List<(string, string)>();
        public string Owner;
        /// <summary>Logs under the owning mod, once per "what"; null for modules without one.</summary>
        public Action<string, Exception> Report = null;
        public Dictionary<string, ModuleFn> Functions = new Dictionary<string, ModuleFn>(StringComparer.Ordinal);
        /// <summary>Values read on every access; only core's libraries have them. Setting one says that it can't be set.</summary>
        public Dictionary<string, Func<PackRuntime, DynValue>> Facts = new Dictionary<string, Func<PackRuntime, DynValue>>(StringComparer.Ordinal);
        /// <summary>Values that never change, made anew on every access: color.red and the others.</summary>
        public readonly Dictionary<string, Func<PackRuntime, DynValue>> Constants = new Dictionary<string, Func<PackRuntime, DynValue>>(StringComparer.Ordinal);
        public List<string> Events = new List<string>();
        /// <summary>Functions written in Lua: each source is a file that returns one.</summary>
        public readonly List<(string Name, string Source)> Lua = new List<(string, string)>();
        public bool HasLua(string name) => Lua.Exists(f => f.Name == name);
        public readonly ThingTable Things = new ThingTable();
        public Action<ScriptCtx> OnStart = null, OnStop = null;

        /// <summary>What the host reads for this permission, or null when the module doesn't name it.</summary>
        public string LabelOf(string permission) =>
            permission == Grant ? Label : Permissions.Find(p => p.Name == permission).Label;

        public bool Fits(Side side, SessionKind session) =>
            (Side == Side.Both || Side == side) && (Needs == SessionNeeds.Any || session == SessionKind.CustomServers);
    }

    /// <summary>One function call from Lua.</summary>
    internal sealed class CallCtx
    {
        public PackRuntime Pack;
        public ModuleDef Def;
        public Scope Scope;
        public CallbackArguments Args;
        public ScriptExecutionContext Exec;
        public string Name;     // "module.fn", for messages

        /// <summary>A script error when there are more arguments than the call takes; nils at the end don't count.</summary>
        public void NoMore(int max, bool place = false)
        {
            int given = Args.Count;
            while (given > max && Args[given - 1].IsNil()) given--;
            if (given <= max) return;
            var extra = Args[max];
            if (place && extra.Type == DataType.Table && !extra.Table.Get("yaw").IsNil()) throw NewArguments.Yaw(this);
            throw new ScriptRuntimeException(Name + " takes " + (max == 0 ? "no arguments" : max == 1 ? "1 argument" : max + " arguments") +
                ", got " + given + (extra.Type == DataType.String ? "; the extra one is \"" + Texts.Cut(extra.String, Limits.TraceNameChars) + "\"" : ""));
        }

        public string ArgString(int i) => Args.AsType(i, Name, DataType.String, false).String;
        public double ArgNumber(int i) => Args.AsType(i, Name, DataType.Number, false).Number;
        public string OptString(int i, string fallback) => Args[i].IsNil() ? fallback : ArgString(i);
        public DynValue ArgFunction(int i)
        {
            var fn = Pack.LuaFunction(Args[i]);
            return fn.Type == DataType.Function ? fn : Args.AsType(i, Name, DataType.Function, false);    // throws
        }
        public Table ArgTable(int i) => Args.AsType(i, Name, DataType.Table, false).Table;

        public PlayerRef ArgPlayer(int i)
        {
            var v = Args.AsType(i, Name, DataType.UserData, false);
            return v.UserData.Object as PlayerRef
                ?? throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + Name + "' (player expected)");
        }

        public ObjectRef ArgObject(int i)
        {
            var v = Args.AsType(i, Name, DataType.UserData, false);
            return v.UserData.Object as ObjectRef
                ?? throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + Name + "' (object expected)");
        }
    }

    internal sealed class ModuleRegistry
    {
        public const string CoreOwner = "wobblyscript";

        /// <summary>Core's names, reserved now, slice 2's included: other owners add modules, never change core calls.</summary>
        public static readonly string[] Reserved =
        {
            "log", "events", "timer", "players", "notify", "time", "use", "addons", "modes", "commands", "settings",
            "require", "net", "teleport", "task", "wait", "position", "color", "areas", "world", "storage", "print", "warn",
            "core", "wobblyscript", "player", "player_data", "area", "object", "event", "connection", "part", "names",
            "thing", "any", "ui", "sound", "camera", "teams", "items", "chat", "game", "server", "client",
        };

        // Lua's own globals and keywords, its type names, and what the sandbox leaves out.
        public static readonly HashSet<string> LuaNames = new HashSet<string>(Allowlist.Lua.Where(n => !n.Contains('.'))
            .Concat(PackManifest.LuaKeywords).Concat(new[]
            {
                "string", "number", "boolean", "function", "table", "os", "io", "debug", "package", "load", "loadstring",
                "loadfile", "dofile", "collectgarbage", "setfenv", "getfenv", "json", "module", "dynamic",
            }), StringComparer.Ordinal);

        /// <returns>null, or why no mod's module can have this name.</returns>
        public static string NameProblem(string name) =>
            Reserved.Contains(name) ? name + " is a core name"
            : Reserved.Contains(FirstWord(name)) ? "names starting with " + FirstWord(name) + ". are WobblyScript's own"
            : LuaNames.Contains(name) ? name + " is one of Lua's own names"
            : null;

        /// <summary>The word a module's permissions start with.</summary>
        public static string FirstWord(string name) => name.Split('.')[0];

        /// <summary>Host Tools' modules of WobblyScript 1.1: one module "hosttools" since 1.2. Host Tools 0.3.0 still asks for these.</summary>
        public static readonly string[] OldHostTools = { "hosttools.info", "hosttools.emotes", "hosttools.kick", "hosttools.ban" };

        /// <summary>The names of <see cref="OldHostTools"/> that Host Tools asked for.</summary>
        public readonly HashSet<string> Refused = new HashSet<string>(StringComparer.Ordinal);

        private readonly List<ModuleDef> modules = new List<ModuleDef>();

        public IReadOnlyList<ModuleDef> All => modules;

        /// <returns>null, or why it was refused.</returns>
        public string Register(ModuleDef def)
        {
            var problem = def.Owner == CoreOwner ? null : NameProblem(def.Name);
            if (problem != null) return problem;
            if (def.Owner == "Host Tools" && OldHostTools.Contains(def.Name))
            {
                Refused.Add(def.Name);
                return "Host Tools' script calls are for WobblyScript 1.1: update Host Tools to 0.4.0 or newer";
            }
            var same = modules.FirstOrDefault(m => m.Name == def.Name && m.Major == def.Major);
            if (same != null) return def.Name + " " + def.Major + " is already registered by " + same.Owner;
            // A one-word name and all names under it are one mod's: its permissions start with that word.
            var first = FirstWord(def.Name);
            var other = modules.FirstOrDefault(m => m.Owner != def.Owner && m.Owner != CoreOwner && FirstWord(m.Name) == first &&
                (m.Name == first || def.Name == first));
            if (other != null)
                return first + " and the names that start with " + first + ". belong to " + other.Owner + ": use your own mod's name";
            modules.Add(def);
            return null;
        }

        /// <summary>The module, only when the side and the session fit.</summary>
        public ModuleDef Find(string name, int major, Side side, SessionKind session) =>
            modules.FirstOrDefault(m => m.Name == name && m.Major == major && m.Fits(side, session));

        public IEnumerable<ModuleDef> Named(string name) => modules.Where(m => m.Name == name);
    }
}
