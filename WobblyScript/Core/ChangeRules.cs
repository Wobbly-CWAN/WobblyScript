using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>What the game side of a change with <c>keep_speed</c> decides, apart from the game.</summary>
    internal static class ChangeRules
    {
        private const float HighMeters = 10f, DeepMeters = 0.7f;

        /// <summary>Where the new kind can be, by where the old vehicle is now: true, it changes there; false, at the asked
        /// place.</summary>
        /// <param name="was">The old vehicle's kind.</param>
        /// <param name="next">The new one's.</param>
        /// <param name="inWater">The game says the old one is in water.</param>
        /// <param name="depth">How far the old one is under the surface, in metres.</param>
        /// <param name="high">Nothing within so many metres below the old one.</param>
        /// <param name="placeHigh">The same for the asked place; null without one.</param>
        /// <param name="overWater">Water lies under the old one.</param>
        internal static bool Here(SpawnRow was, SpawnRow next, bool inWater, Func<float> depth, Func<float, bool> high,
            Func<float, bool> placeHigh, Func<bool> overWater)
        {
            bool air = next.Group == "air vehicles", flying = false, here;
            // A boat is on the water also while it's over a wave. Else a splash, as on a ford, doesn't count.
            bool sea = was.Group == "sea vehicles", wet = sea || inWater;
            if (wet && !sea && was.Group != "air vehicles" && depth() < DeepMeters) wet = false;
            if (wet)
                here = next.Group == "sea vehicles" || next.Id == "sea_plane" || next.Id == "hover_craft" ||
                    next.Id == "flying_car" || next.Id == "hamster_ball";
            else
            {
                flying = was.Group == "air vehicles" && high(HighMeters);
                here = flying ? air || next.Id == "flying_car" : next.Group != "sea vehicles";
                // Low over water an air vehicle may have nothing under it that a land vehicle can drive on.
                if (!flying && was.Group == "air vehicles" && next.Group == "land vehicles" && next.Id != "hover_craft" &&
                    next.Id != "flying_car" && next.Id != "hamster_ball" && overWater())
                    here = false;
            }
            // From land or water up into the air: where the place is, if that is high.
            if (here && air && !flying && placeHigh != null) here = !placeHigh(HighMeters);
            return here;
        }

        // More speed than this missing: it hit something, or the game caps this kind.
        private const float Lost = 4f;

        /// <summary>Whether the missing speed is still given back to a changed vehicle.</summary>
        /// <param name="missing">How much of it is missing now.</param>
        /// <param name="given">What it has been given so far, which this adds to.</param>
        internal static bool GiveBack(float missing, ref float given)
        {
            if (missing > Lost || given + missing > Lost) return false;
            if (missing > 0.01f) given += missing;
            return true;
        }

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
