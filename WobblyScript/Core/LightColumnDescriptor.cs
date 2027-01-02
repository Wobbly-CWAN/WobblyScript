using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What Lua sees of one <c>world.light_column</c>: <c>is_valid</c>, <c>:remove()</c>, <c>:set_look()</c> and <c>:ding()</c>. Strict.</summary>
    internal sealed class LightColumnDescriptor : IUserDataDescriptor
    {
        public static readonly LightColumnDescriptor Instance = new LightColumnDescriptor();

        internal static readonly string[] Names = { "is_valid", "remove", "set_look", "ding" };

        public string Name => "light_column";
        public Type Type => typeof(LightColumnRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var column = (LightColumnRef)obj;
            column.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "is_valid": return DynValue.NewBoolean(!column.Gone);
                case "remove":
                    return Method(column, "light_column.remove", "light_column:remove()", 0, (t, c) =>
                    {
                        c.Pack.Scheduler.Columns.Remove(t);
                        return DynValue.Nil;
                    });
                case "set_look":
                    return Method(column, "light_column.set_look", "light_column:set_look(look)", 2, Arguments.SetColumnLook);
                case "ding":
                    return Method(column, "light_column.ding", "light_column:ding(player)", 1, Arguments.DingColumn);
                default: throw Members.Unknown("light_column", index, Names);
            }
        }

        private static DynValue Method(LightColumnRef column, string name, string example, int max,
            Func<LightColumnRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = column.Pack;
                pack.Charge();
                Members.Colon(a, column, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                call.NoMore(max);
                return f(column, call);
            }, name);

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((LightColumnRef)obj).Pack.Charge();
            throw Members.Set("light_column", index, Names);
        }

        public string AsString(object obj) => "light_column";

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var column = (LightColumnRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    column.Pack.Charge();
                    return DynValue.NewString(AsString(column));
                }, "light_column.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is LightColumnRef x && x == a[1].UserData?.Object as LightColumnRef), "light_column.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
