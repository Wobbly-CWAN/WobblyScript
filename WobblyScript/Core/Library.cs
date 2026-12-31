using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// A library as a script sees it: core's or a mod's functions and facts. It is strict: a name it doesn't have is a
    /// script error, and nothing in it can be set.
    /// </summary>
    internal sealed class LibraryRef
    {
        public readonly string Name;
        public readonly PackRuntime Pack;
        /// <summary>Made once, so that world.spawn == world.spawn.</summary>
        public readonly Dictionary<string, DynValue> Functions = new Dictionary<string, DynValue>(StringComparer.Ordinal);
        /// <summary>Read on every access.</summary>
        public readonly Dictionary<string, Func<DynValue>> Facts = new Dictionary<string, Func<DynValue>>(StringComparer.Ordinal);
        /// <summary>Every member, for suggestions, sorted.</summary>
        public string[] Names;

        public LibraryRef(string name, PackRuntime pack)
        {
            Name = name;
            Pack = pack;
        }

        public static DynValue Make(PackRuntime pack, ModuleDef def)
        {
            var lib = new LibraryRef(def.Name, pack);
            var functions = new Dictionary<string, ModuleFn>(def.Functions, StringComparer.Ordinal);
            if (def.Owner == ModuleRegistry.CoreOwner)
                foreach (var pair in CoreApi.New.Where(p => p.Key.StartsWith(def.Name + ".", StringComparison.Ordinal)))
                    functions[pair.Key.Substring(def.Name.Length + 1)] = pair.Value;
            foreach (var pair in functions)
            {
                var function = CoreApi.Boundary(pack, def, pair.Key, pair.Value, lib);
                pack.Charged.Add(function.Callback);
                lib.Functions.Add(pair.Key, function);
            }
            if (pack.LuaChunks.TryGetValue(def, out var chunks))
                foreach (var (name, chunk) in chunks)
                {
                    var file = def.Name + "/" + name + ".lua";
                    var function = Require.RunFile(pack, file, chunk, "use");
                    if (pack.Script == null) break;
                    if (function.Type != DataType.Function) throw new ScriptRuntimeException(file + " must return a function");
                    lib.Functions.Add(name, function);
                }
            if (def.Owner == ModuleRegistry.CoreOwner)
                foreach (var pair in CoreApi.NewFacts.Where(p => p.Key.StartsWith(def.Name + ".", StringComparison.Ordinal)))
                {
                    var make = pair.Value;
                    lib.Facts.Add(pair.Key.Substring(def.Name.Length + 1), () => make(pack));
                }
            foreach (var pair in def.Facts)
            {
                var fact = pair.Value;
                lib.Facts.Add(pair.Key, () => fact(pack));
            }
            foreach (var fact in def.Things.Facts)
            {
                var get = fact.Get;
                var name = def.Name + "." + fact.Name;
                lib.Facts.Add(fact.Name, () =>
                {
                    if (!pack.Allowed(def)) throw new ScriptRuntimeException(name + ": the host took back the permission");
                    return CoreApi.ModuleCode(def, pack, name, () => Values.One(pack, name, get(null)));
                });
            }
            if (def.Owner == ModuleRegistry.CoreOwner)
            {
                if (def.Name == "settings")
                    foreach (var setting in pack.Info.Manifest.Settings)
                    {
                        var one = setting;
                        lib.Facts.Add(one.Id, () => CoreApi.SettingValue(pack, one));
                    }
            }
            // Another mod's events, for mod.event:connect(fn). A function or a fact of the name wins.
            if (def.Owner != ModuleRegistry.CoreOwner)
                foreach (var name in def.Events)
                {
                    if (lib.Functions.ContainsKey(name) || lib.Facts.ContainsKey(name)) continue;
                    var full = def.Name + "." + name;
                    lib.Facts.Add(name, () => EventDescriptor.Make(pack, full));
                }
            // Another mod's parts, for mod.part.event:connect(fn) on everything. ThingTable refuses a name used twice.
            if (def.Owner != ModuleRegistry.CoreOwner)
                foreach (var part in def.Things.Parts)
                {
                    var value = PartEventsRef.Make(pack, def, part);
                    lib.Facts.Add(part.Name, () => value);
                }
            lib.Names = lib.Functions.Keys.Concat(lib.Facts.Keys).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            return UserData.Create(lib, LibraryDescriptor.Instance);
        }
    }

    internal sealed class LibraryDescriptor : IUserDataDescriptor
    {
        public static readonly LibraryDescriptor Instance = new LibraryDescriptor();

        public string Name => "library";
        public Type Type => typeof(LibraryRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var lib = (LibraryRef)obj;
            lib.Pack.Charge();
            if (index.Type == DataType.String)
            {
                if (lib.Functions.TryGetValue(index.String, out var function)) return function;
                if (lib.Facts.TryGetValue(index.String, out var fact)) return fact();
            }
            throw Members.Unknown(lib.Name, index, lib.Names,
                lib.Name == "settings" ? () => NoSetting(lib, index) : (Func<string>)null);
        }

        private static string NoSetting(LibraryRef lib, DynValue index)
        {
            var asked = index.Type == DataType.String ? index.String : index.ToPrintString();
            return "this pack has no setting '" + Texts.Cut(asked, Limits.TraceNameChars) + "'" +
                Members.DidYouMean(asked, lib.Pack.Info.Manifest.Settings.Select(s => s.Id));
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var lib = (LibraryRef)obj;
            lib.Pack.Charge();
            if (index.Type == DataType.String && CoreApi.NewFacts.ContainsKey(lib.Name + "." + index.String))
                throw new ScriptRuntimeException(lib.Name + "." + index.String + " can't be set");
            throw new ScriptRuntimeException(lib.Name + " can't be changed");
        }

        public string AsString(object obj) => ((LibraryRef)obj).Name;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var lib = (LibraryRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    lib.Pack.Charge();
                    return DynValue.NewString(lib.Name);
                }, "library.__tostring");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
