using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>What the game side of a change with <c>keep_speed</c> decides, apart from the game.</summary>
    internal static class ChangeRules
    {
        /// <summary>The first of the tries for a new vehicle that counts, or -1. They go place by place, each from its lowest
        /// height (<c>Up</c> 0).</summary>
        /// <param name="tries">Each height and place, in the order to try them.</param>
        /// <param name="mover">A player or vehicle is where this try is: nothing higher at its place counts, or the new one
        /// would come down on them.</param>
        /// <param name="fits">There's room for this try.</param>
        internal static int Room(IReadOnlyList<(float Up, float Along)> tries, Func<int, bool> mover, Func<int, bool> fits)
        {
            float taken = float.NaN;
            for (int i = 0; i < tries.Count; i++)
            {
                var (up, along) = tries[i];
                if (along == taken) continue;
                if (up == 0f && mover(i)) taken = along;
                else if (fits(i)) return i;
            }
            return -1;
        }
    }
}
