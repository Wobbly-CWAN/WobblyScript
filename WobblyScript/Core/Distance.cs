using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>distance_to</c> on a position, a player, an object and a thing, and the reader of its target.</summary>
    internal static class Distance
    {
        /// <summary>
        /// From a place to a position, player, object or a mod's thing with a position, in metres; yaw plays no part. A side
        /// without a place is infinitely far: <c>math.huge</c>, which to a script is <see cref="double.MaxValue"/>.
        /// </summary>
        public static double Between(ScriptPosition? from, DynValue target, string name)
        {
            var to = Place(target, name, "a position, player or object");
            if (!from.HasValue || !to.HasValue) return double.MaxValue;
            double x = to.Value.X - from.Value.X, y = to.Value.Y - from.Value.Y, z = to.Value.Z - from.Value.Z;
            double d = Math.Sqrt(x * x + y * y + z * z);
            return d <= double.MaxValue ? d : double.MaxValue;      // NaN and infinity too: no place in the world
        }

        /// <summary>
        /// Where a target is now; null for nil and for one without a place. <paramref name="name"/> and
        /// <paramref name="wanted"/> are for the error on anything that has no places at all.
        /// </summary>
        public static ScriptPosition? Place(DynValue target, string name, string wanted)
        {
            if (target.IsNil()) return null;
            switch (target.UserData?.Object)
            {
                case PositionRef position: return position.At;
                case PlayerRef player: return Places.Feet(player.Pack, player.Id);
                case ObjectRef thing: return thing.Pack.Scheduler.Objects.Place(thing);
                case HandleRef handle:
                    var kind = handle.Value.Kind;
                    if (!kind.HasPosition) throw new ScriptRuntimeException("a " + kind.Name + " has no position");
                    return new ThingAccess(handle).Where();
                case PartRef _:
                    wanted = "a position, player, object or thing; use .thing or .thing.position";
                    break;
            }
            throw new ScriptRuntimeException("bad argument #1 to '" + name + "' (" + wanted + ")");
        }
    }
}
