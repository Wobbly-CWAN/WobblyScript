using System;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What a pack of 1.2 sees of a spawned thing: <c>id</c>, <c>kind</c>, <c>is_vehicle</c>, <c>is_valid</c>, <c>position</c>,
    /// <c>:teleport</c>, <c>:distance_to</c>, <c>:remove()</c>, <c>:anchor()</c> and <c>:release()</c>. Strict and read-only.
    /// </summary>
    internal sealed class ObjectDescriptor : IUserDataDescriptor
    {
        public static readonly ObjectDescriptor Instance = new ObjectDescriptor();

        internal static readonly string[] Names =
            { "anchor", "distance_to", "gone", "id", "is_valid", "is_vehicle", "kind", "number", "position", "release", "remove", "teleport" };

        public string Name => "object";
        public Type Type => typeof(ObjectRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var o = (ObjectRef)obj;
            o.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "id": return DynValue.NewString(o.Id);
                case "kind": return DynValue.NewString(o.Row.Id);
                case "is_vehicle": return DynValue.NewBoolean(o.Vehicle);
                case "is_valid": return DynValue.NewBoolean(o.State == ObjectRef.Life.Live);
                case "number": return o.Pack.Scheduler.Objects.Number(o);
                case "gone": return EventDescriptor.Make(o.Pack, "object_gone", "object.gone", o);
                case "position":
                    var at = o.Pack.Scheduler.Objects.Place(o);
                    return at.HasValue ? PositionRef.Make(o.Pack, at.Value, "object") : DynValue.Nil;
                case "teleport": return Method(o, "object.teleport", "object:teleport(position)", ModuleFn.ByReader, NewArguments.Move);
                case "anchor": return Method(o, "object.anchor", "object:anchor()", 0, (t, a, c) => t.Fix(a, c, true));
                case "release": return Method(o, "object.release", "object:release()", 0, (t, a, c) => t.Fix(a, c, false));
                case "remove": return Method(o, "object.remove", "object:remove()", 0, (t, a, c) =>
                {
                    t.Remove(a, c);
                    return DynValue.Void;       // it never failed
                });
                case "distance_to":
                    return Method(o, "object.distance_to", "object:distance_to(target)", 1,
                        (t, a, c) => DynValue.NewNumber(Distance.Between(t.Place(a), c.Args[0], "distance_to")));
                default: throw Members.Unknown("object", index, Names);
            }
        }

        // o:name(...) passes the object first; anything else is an error.
        private static DynValue Method(ObjectRef o, string name, string example, int max, Func<ObjectTable, ObjectRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = o.Pack;
                pack.Charge();
                if (pack.Old && pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, o, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (max >= 0) call.NoMore(max);
                return f(pack.Scheduler.Objects, o, call);
            }, name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var o = (ObjectRef)obj;
            o.Pack.Charge();
            if (index.Type != DataType.String || index.String != "number") throw Members.Set("object", index, Names);
            o.Pack.Scheduler.Objects.SetNumber(o, script, value);
            return true;
        }

        public string AsString(object obj) => "object#" + ((ObjectRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var o = (ObjectRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    o.Pack.Charge();
                    return DynValue.NewString(AsString(o));
                }, "object.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is ObjectRef x && x == a[1].UserData?.Object as ObjectRef), "object.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
