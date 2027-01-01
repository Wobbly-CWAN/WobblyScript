using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What <c>storage</c> and <c>player.data</c> do with their block of values.</summary>
    internal static class StoredCalls
    {
        public static DynValue Get(PackRuntime pack, Block block, string key, CallbackArguments args)
        {
            if (!block.Values.TryGetValue(key, out var json)) return args.Count > 1 ? args[1] : DynValue.Nil;
            var value = SavedValue.Read(pack, json);
            pack.Charge();
            return value;
        }

        // library: "storage." or "player.data:", as the script writes its calls.
        public static DynValue Set(PackRuntime pack, Block block, string key, CallbackArguments args, string library)
        {
            if (args.Count < 2 || args[1].IsNil())
                throw new ScriptRuntimeException(library + "set(\"" + key + "\") got nil: check the value first, or use " +
                    library + "remove(\"" + key + "\")");
            var json = SavedValue.Write(args[1], library + "set", key);
            return json != null && pack.Storage.Set(block, key, json)
                ? DynValue.True
                : DynValue.NewTuple(DynValue.False, DynValue.NewString(Reasons.TooMuchData));
        }

        public static DynValue Remove(PackRuntime pack, Block block, string key) =>
            DynValue.NewBoolean(pack.Storage.Remove(block, key));

        public static string Key(CallbackArguments args, string call)
        {
            if (args.Count > 0 && args[0].Type == DataType.String && args[0].String.Length > 0
                    && args[0].String.Length <= Limits.StoredKeyChars)
                return args[0].String;
            throw new ScriptRuntimeException("bad argument #1 to '" + call + "' (a name of 1 to " + Limits.StoredKeyChars + " characters)");
        }

        /// <summary><c>storage</c>: the values of the world.</summary>
        public static ModuleDef Library()
        {
            var def = new ModuleDef { Name = "storage", Major = 1, Owner = ModuleRegistry.CoreOwner };
            def.Facts["is_saved"] = p => DynValue.NewBoolean(p.Storage.Saved(p.Storage.World));
            def.Functions["get"] = new ModuleFn(c =>
            {
                var key = Key(c.Args, c.Name);
                return Get(c.Pack, c.Pack.Storage.World, key, c.Args);
            }, max: 2);
            def.Functions["set"] = new ModuleFn(c =>
            {
                var key = Key(c.Args, c.Name);
                return Set(c.Pack, c.Pack.Storage.World, key, c.Args, "storage.");
            }, max: 2);
            def.Functions["remove"] = new ModuleFn(c =>
            {
                var key = Key(c.Args, c.Name);
                return Remove(c.Pack, c.Pack.Storage.World, key);
            }, max: 1);
            return def;
        }
    }

    /// <summary><c>player.data</c>: the values of one person, also after they left.</summary>
    internal sealed class DataRef
    {
        public readonly PackRuntime Pack;
        public readonly uint Id;

        private DataRef(PackRuntime pack, uint id)
        {
            Pack = pack;
            Id = id;
        }

        public static DynValue Make(PackRuntime pack, uint id)
        {
            pack.Scheduler.People.SeeNew(id);
            return UserData.Create(new DataRef(pack, id), DataDescriptor.Instance);
        }
    }

    /// <summary><c>:get</c>, <c>:set</c>, <c>:remove</c> and <c>is_saved</c>; strict and read-only.</summary>
    internal sealed class DataDescriptor : IUserDataDescriptor
    {
        public static readonly DataDescriptor Instance = new DataDescriptor();

        internal static readonly string[] Names = { "get", "is_saved", "remove", "set" };

        public string Name => "player.data";
        public Type Type => typeof(DataRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var d = (DataRef)obj;
            d.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "get":
                    return Method(d, "get", "player.data:get(key)", 2,
                        (key, args) => StoredCalls.Get(d.Pack, d.Pack.Storage.BlockOf(d.Id), key, args));
                case "set":
                    return Method(d, "set", "player.data:set(key, value)", 2,
                        (key, args) => StoredCalls.Set(d.Pack, d.Pack.Storage.BlockOf(d.Id), key, args, "player.data:"));
                case "remove":
                    return Method(d, "remove", "player.data:remove(key)", 1,
                        (key, args) => StoredCalls.Remove(d.Pack, d.Pack.Storage.BlockOf(d.Id), key));
                case "is_saved": return DynValue.NewBoolean(d.Pack.Storage.Saved(d.Pack.Storage.BlockOf(d.Id)));
                default: throw Members.Unknown(Name, index, Names);
            }
        }

        private static DynValue Method(DataRef d, string name, string example, int max,
            Func<string, CallbackArguments, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                d.Pack.Charge();
                Members.Colon(a, d, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                new CallCtx { Pack = d.Pack, Args = args, Name = "player.data." + name }.NoMore(max);
                return f(StoredCalls.Key(args, "player.data:" + name), args);
            }, "player.data." + name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((DataRef)obj).Pack.Charge();
            throw Members.Set(Name, index, Names);
        }

        public string AsString(object obj) => Name;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var d = (DataRef)obj;
            if (metaname != "__tostring") return null;
            return DynValue.NewCallback((c, a) =>
            {
                d.Pack.Charge();
                return DynValue.NewString(Name);
            }, "player.data.__tostring");
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
