using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>
    /// What Lua sees of one <c>world.pieces</c>: <c>places</c> and <c>color</c>, which can be set, <c>is_valid</c> and
    /// <c>:remove()</c>. Strict.
    /// </summary>
    internal sealed class PiecesDescriptor : IUserDataDescriptor
    {
        public static readonly PiecesDescriptor Instance = new PiecesDescriptor();

        internal static readonly string[] Names = { "color", "is_valid", "places", "remove" };

        public string Name => "pieces";
        public Type Type => typeof(PiecesRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var set = (PiecesRef)obj;
            set.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "is_valid": return DynValue.NewBoolean(!set.Gone);
                case "color": return set.Color.HasValue ? ColorRef.Make(set.Pack, set.Color.Value) : DynValue.Nil;
                case "places": return Places(script, set);
                case "remove": return Remove(set);
                default: throw Members.Unknown("pieces", index, Names);
            }
        }

        // A copy, in the shape a script gives them.
        private static DynValue Places(Script script, PiecesRef set)
        {
            var list = new Table(script);
            foreach (var at in set.Wanted)
            {
                var place = PositionRef.Make(set.Pack, new ScriptPosition(at.X, at.Y, at.Z, at.Yaw), faces: at.Faces);
                if (at.Roll == 0) list.Append(place);
                else
                {
                    var entry = new Table(script);
                    entry["place"] = place;
                    entry["roll"] = at.Roll;
                    list.Append(DynValue.NewTable(entry));
                }
            }
            return DynValue.NewTable(list);
        }

        private static DynValue Remove(PiecesRef set) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = set.Pack;
                pack.Charge();
                Members.Colon(a, set, "pieces:remove()");
                var args = new CallbackArguments(a.GetArray(1), false);
                new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = "pieces.remove" }.NoMore(0);
                pack.Scheduler.Pieces.Remove(set);
                return DynValue.Nil;
            }, "pieces.remove");

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            var set = (PiecesRef)obj;
            set.Pack.Charge();
            var name = index.Type == DataType.String ? index.String : null;
            if (name != "places" && name != "color") throw Members.Set("pieces", index, Names);
            if (set.Gone) throw new ScriptRuntimeException("these pieces are gone");
            if (name == "color") set.Color = Arguments.PieceColor("pieces.color", value);
            else
            {
                var places = Arguments.PlaceList("pieces.places", value, out var refusal);
                set.Pack.Scheduler.Pieces.SetPlaces(set, script, places, refusal);
            }
            return true;
        }

        public string AsString(object obj) => "pieces";

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var set = (PiecesRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    set.Pack.Charge();
                    return DynValue.NewString(AsString(set));
                }, "pieces.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) => DynValue.NewBoolean(
                    a[0].UserData?.Object is PiecesRef x && x == a[1].UserData?.Object as PiecesRef), "pieces.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
