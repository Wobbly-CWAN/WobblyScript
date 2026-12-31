using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>Where players stand, and the readers for a position or a place that a call of 1.2 takes.</summary>
    internal static class Places
    {
        /// <summary>
        /// The position in argument <paramref name="i"/>. False with why not for nil, which is also logged once per line, and
        /// for one out of range; anything else that isn't a position is a script error.
        /// </summary>
        public static bool Read(CallCtx c, int i, out ScriptPosition at, out string refusal)
        {
            var v = c.Args[i];
            at = default;
            refusal = null;
            if (v.IsNil())
            {
                refusal = Reasons.NoPosition;
                CoreApi.LogRefusal(c, refusal);
                return false;
            }
            var what = v.UserData?.Object;
            if (what is PositionRef position)
            {
                at = position.At;
                if (at.InRange) return true;
                refusal = "position out of range";
                return false;
            }
            var expected = what is PlayerRef ? "a position, not a player: use player.position"
                : what is ObjectRef ? "a position, not an object: use object.position"
                : "a position like player.position or position.new(x, y, z)";
            throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + c.Name + "' (" + expected + ")");
        }

        /// <summary>
        /// Where a position or a thing is now; null for a thing without a place. Anything else is a script error, which names
        /// the call and <paramref name="where"/> in its arguments.
        /// </summary>
        public static ScriptPosition? Spot(CallCtx c, DynValue v, string where)
        {
            string wanted;
            switch (v.UserData?.Object)
            {
                case PositionRef position: return position.At;
                case ObjectRef thing: return thing.Pack.Scheduler.Objects.Place(thing);
                case HandleRef handle:
                    var kind = handle.Value.Kind;
                    if (!kind.HasPosition) throw new ScriptRuntimeException("a " + kind.Name + " has no position");
                    return new ThingAccess(handle).Where();
                case PlayerRef _: wanted = "a position, not a player: use player.position"; break;
                case PartRef _: wanted = "use .thing"; break;
                default: wanted = "a position or a thing, got " + ColorDescriptor.What(v); break;
            }
            throw new ScriptRuntimeException(c.Name + ": " + where + ": " + wanted);
        }

        /// <summary>A player's feet and the way they face; null without a body, or when the game can't be read.</summary>
        public static ScriptPosition? Feet(PackRuntime pack, uint id)
        {
            long began = pack.Clock.Ticks();
            try { return pack.Host.Feet(id); }
            catch (Exception e)
            {
                pack.Scheduler.Once.Log(LogLevel.Warning, "feet", e.GetType().Name,
                    "reading where a player stands failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }
    }
}
