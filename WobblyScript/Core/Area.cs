using System;
using System.Globalization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What a pack of 1.2 sees of an area: <c>is_valid</c>, its four events, <c>:contains(position, player, object or thing)</c>, <c>:players()</c> and
    /// <c>:remove()</c>. Strict and read-only. The calls it shares with <see cref="OldAreaDescriptor"/> are here too.
    /// </summary>
    internal sealed class AreaDescriptor : IUserDataDescriptor
    {
        public static readonly AreaDescriptor Instance = new AreaDescriptor();

        internal static readonly string[] Names = { "contains", "entered", "is_valid", "left", "object_entered", "object_left", "players", "remove" };

        public string Name => "area";
        public Type Type => typeof(AreaRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var area = (AreaRef)obj;
            area.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "is_valid": return DynValue.NewBoolean(!area.Removed);
                case "entered": return EventDescriptor.Make(area.Pack, "area_entered", "area.entered", area);
                case "left": return EventDescriptor.Make(area.Pack, "area_left", "area.left", area);
                case "object_entered": return EventDescriptor.Make(area.Pack, "area_object_entered", "area.object_entered", area);
                case "object_left": return EventDescriptor.Make(area.Pack, "area_object_left", "area.object_left", area);
                case "contains": return Method(area, "area.contains", "area:contains(p)", 1, ContainsPlace);
                case "players": return Method(area, "area.players", "area:players()", 0, Players);
                case "remove": return Method(area, "area.remove", "area:remove()", 0, Remove);
                default: throw Members.Unknown("area", index, Names);
            }
        }

        // a:name(...) passes the area first; anything else is an error.
        private static DynValue Method(AreaRef area, string name, string example, int max, Func<AreaRef, CallCtx, DynValue> f) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = area.Pack;
                pack.Charge();
                if (pack.Old && pack.Phase == Phase.Loading) throw new ScriptRuntimeException(name + " can't be called while the pack loads");
                Members.Colon(a, area, example);
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = name };
                if (max >= 0) call.NoMore(max);
                return f(area, call);
            }, name);

        // A player is still taken by the body and an object by where it is, as before; no place, nil too, is outside.
        private static DynValue ContainsPlace(AreaRef area, CallCtx c)
        {
            var target = c.Args[0];
            var what = target.UserData?.Object;
            if (what is PlayerRef || what is ObjectRef) return Contains(area, c);
            var at = Distance.Place(target, "area:contains", "a position, player, object or thing");
            return DynValue.NewBoolean(at.HasValue && !area.Removed && area.Contains(at.Value.X, at.Value.Y, at.Value.Z));
        }

        /// <summary>The 1.1 form: a player or an object.</summary>
        internal static DynValue Contains(AreaRef area, CallCtx c)
        {
            var kind = c.Args.AsType(0, c.Name, DataType.UserData, false).UserData.Object;
            if (kind is ObjectRef) return DynValue.NewBoolean(c.Pack.Scheduler.Areas.Holds(area, c.ArgObject(0)));
            if (!(kind is PlayerRef)) throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (player or object expected)");
            var player = c.ArgPlayer(0);
            var info = player.Host.PlayerById(player.Id);
            return DynValue.NewBoolean(info.HasValue && c.Pack.Scheduler.Areas.Holds(area, info.Value));
        }

        internal static DynValue Players(AreaRef area, CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var p in CoreApi.Sorted(c))
                if (c.Pack.Scheduler.Areas.Holds(area, p)) list.Append(c.Pack.Handles.Get(p.Id, p));
            return DynValue.NewTable(list);
        }

        internal static DynValue Remove(AreaRef area, CallCtx c)
        {
            c.Pack.Scheduler.Areas.Remove(area);
            return DynValue.Nil;
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((AreaRef)obj).Pack.Charge();
            throw Members.Set("area", index, Names);
        }

        public string AsString(object obj) => "area#" + ((AreaRef)obj).Number.ToString(CultureInfo.InvariantCulture);

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var area = (AreaRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    area.Pack.Charge();
                    return DynValue.NewString(AsString(area));
                }, "area.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is AreaRef x && x == a[1].UserData?.Object as AreaRef), "area.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
