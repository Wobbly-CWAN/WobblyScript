using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary><c>distance_to</c> on a position, a player and an object.</summary>
    internal static class Distance
    {
        /// <summary>
        /// From a place to a position, player, object or a mod's item with a position, in metres; yaw plays no part. A side
        /// without a place is infinitely far: <c>math.huge</c>, which to a script is <see cref="double.MaxValue"/>.
        /// </summary>
        public static double Between(ScriptPosition? from, DynValue target, string name)
        {
            ScriptPosition? to = null;
            if (!target.IsNil())
                switch (target.UserData?.Object)
                {
                    case PositionRef position: to = position.At; break;
                    case PlayerRef player: to = Places.Feet(player.Pack, player.Id); break;
                    case ObjectRef thing: to = thing.Pack.Scheduler.Objects.Place(thing); break;
                    case HandleRef handle:
                        var kind = handle.Value.Kind;
                        if (!kind.HasPosition) throw new ScriptRuntimeException("a " + kind.Name + " has no position");
                        to = kind.Where(handle.Value.Item);
                        break;
                    default:
                        throw new ScriptRuntimeException("bad argument #1 to '" + name + "' (a position, player or object)");
                }
            if (!from.HasValue || !to.HasValue) return double.MaxValue;
            double x = to.Value.X - from.Value.X, y = to.Value.Y - from.Value.Y, z = to.Value.Z - from.Value.Z;
            double d = Math.Sqrt(x * x + y * y + z * z);
            return d <= double.MaxValue ? d : double.MaxValue;      // NaN and infinity too: no place in the world
        }
    }
}
