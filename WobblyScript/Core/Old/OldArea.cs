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
                case "contains": return Method(area, "area.contains", "box:contains(p)", Contains);
                case "players": return Method(area, "area.players", "box:players()", Players);
                case "remove": return Method(area, "area.remove", "box:remove()", Remove);
                case "valid": return Method(area, "area.valid", "box:valid()", (a, c) => DynValue.NewBoolean(!a.Removed));
                default: throw Members.Unknown("area", index, Names);
            }
        }

        // a:name(...) passes the area first; anything else is an error.
        private static DynValue Method(AreaRef area, string name, string example, Func<AreaRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = area.Pack;
                pack.Charge();
                if (pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, area, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                return f(area, new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name });
            }, name);

        private static DynValue Contains(AreaRef area, CallCtx c)
        {
            var kind = c.Args.AsType(0, c.Name, DataType.UserData, false).UserData.Object;
            if (kind is ObjectRef) return DynValue.NewBoolean(c.Pack.Scheduler.Areas.Holds(area, c.ArgObject(0)));
            if (!(kind is PlayerRef)) throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (player or object expected)");
            var player = c.ArgPlayer(0);
            var info = player.Host.PlayerById(player.Id);
            return DynValue.NewBoolean(info.HasValue && c.Pack.Scheduler.Areas.Holds(area, info.Value));
        }

        private static DynValue Players(AreaRef area, CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var p in CoreApi.Sorted(c))
                if (c.Pack.Scheduler.Areas.Holds(area, p)) list.Append(c.Pack.Handles.Get(p.Id, p));
            return DynValue.NewTable(list);
        }

        private static DynValue Remove(AreaRef area, CallCtx c)
        {
            c.Pack.Scheduler.Areas.Remove(area);
            return DynValue.Nil;
        }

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
