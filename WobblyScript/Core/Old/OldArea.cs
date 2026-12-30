using System;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What Lua sees of an area: <c>contains(player or object)</c>, <c>players()</c>, <c>remove()</c> and <c>valid()</c>.</summary>
    internal sealed class OldAreaDescriptor : IUserDataDescriptor
    {
        public static readonly OldAreaDescriptor Instance = new OldAreaDescriptor();

        private static readonly string[] Names = { "contains", "players", "remove", "valid" };

        public string Name => "area";
        public Type Type => typeof(AreaRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var area = (AreaRef)obj;
            var name = index.Type == DataType.String ? index.String : null;
            switch (name)
            {
                case "contains": return Method(area, "area.contains", "box:contains(p)", AreaDescriptor.Contains);
                case "players": return Method(area, "area.players", "box:players()", AreaDescriptor.Players);
                case "remove": return Method(area, "area.remove", "box:remove()", AreaDescriptor.Remove);
                case "valid": return Method(area, "area.valid", "box:valid()", (a, c) => DynValue.NewBoolean(!a.Removed));
                default: throw Members.Unknown("area", index, Names, old: true);
            }
        }

        // a:name(...) passes the area first; anything else is an error.
        private static DynValue Method(AreaRef area, string name, string example, Func<AreaRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = area.Pack;
                pack.Charge();
                if (pack.Old && pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, area, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                return f(area, new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => "area#" + ((AreaRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var area = (AreaRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) => DynValue.NewString(AsString(area)), "area.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is AreaRef x && x == a[1].UserData?.Object as AreaRef), "area.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
