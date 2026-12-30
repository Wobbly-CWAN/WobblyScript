using System;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What Lua sees of a spawned thing: <c>kind</c>, <c>is_vehicle</c>, <c>valid()</c>, <c>position()</c>, <c>yaw()</c>,
    /// <c>move(x, y, z, options)</c>, <c>fix()</c>, <c>loosen()</c> and <c>remove()</c>.
    /// </summary>
    internal sealed class OldObjectDescriptor : IUserDataDescriptor
    {
        public static readonly OldObjectDescriptor Instance = new OldObjectDescriptor();

        private static readonly string[] Names =
            { "kind", "is_vehicle", "valid", "position", "yaw", "move", "fix", "loosen", "remove" };

        public string Name => "object";
        public Type Type => typeof(ObjectRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var o = (ObjectRef)obj;
            var name = index.Type == DataType.String ? index.String : null;
            switch (name)
            {
                case "kind": return DynValue.NewString(o.Row.Id);
                case "is_vehicle": return DynValue.NewBoolean(o.Vehicle);
                case "valid": return Method(o, "object.valid", "thing:valid()", (t, a, c) => DynValue.NewBoolean(a.State == ObjectRef.Life.Live));
                case "position": return Method(o, "object.position", "thing:position()", (t, a, c) => t.Position(a, c));
                case "yaw": return Method(o, "object.yaw", "thing:yaw()", (t, a, c) => t.Yaw(a, c));
                case "move": return Method(o, "object.move", "thing:move(x, y, z)", (t, a, c) => OldArguments.Move(t, a, c));
                case "fix": return Method(o, "object.fix", "thing:fix()", (t, a, c) => t.Fix(a, c, true));
                case "loosen": return Method(o, "object.loosen", "thing:loosen()", (t, a, c) => t.Fix(a, c, false));
                case "remove": return Method(o, "object.remove", "thing:remove()", (t, a, c) => t.Remove(a, c));
                default: throw Members.Unknown("object", index, Names, old: true);
            }
        }

        // o:name(...) passes the object first; anything else is an error.
        private static DynValue Method(ObjectRef o, string name, string example, Func<ObjectTable, ObjectRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = o.Pack;
                pack.Charge();
                if (pack.Old && pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, o, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                return f(pack.Scheduler.Objects, o,
                    new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing) => false;

        public string AsString(object obj) => "object#" + ((ObjectRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var o = (ObjectRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) => DynValue.NewString(AsString(o)), "object.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is ObjectRef x && x == a[1].UserData?.Object as ObjectRef), "object.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
