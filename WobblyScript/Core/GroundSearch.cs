using System;

namespace WobblyScript.Core
{
    /// <summary>Which ground <c>world.ground</c> answers with, and what counts as ground.</summary>
    internal static class GroundSearch
    {
        internal const float Above = 1.5f, Under = 3f, Slope = 4f, High = 20f, Down = 30f;

        /// <param name="y">The place's height.</param>
        /// <param name="look">The highest ground from a height down, over so many metres; null for none.</param>
        /// <param name="wet">Whether water lies between a height and the ground under it.</param>
        /// <param name="height">The ground's height.</param>
        /// <returns>null with the height, or "water", "no ground".</returns>
        internal static string Find(float y, Func<float, float, float?> look, Func<float, float, bool> wet, out float height)
        {
            float from = y + Above;
            var ground = look(from, Above + Down);
            if (!(ground >= y - Under))
            {
                var slope = look(y + Slope, Slope - Above);
                if (slope.HasValue)
                {
                    ground = slope;
                    from = y + Slope;
                }
                else if (!ground.HasValue)
                {
                    ground = look(y + High, High - Slope);
                    if (ground.HasValue) from = y + High;
                }
            }
            height = ground ?? 0f;
            if (wet(from, ground ?? y - Down)) return "water";
            return ground.HasValue ? null : "no ground";
        }

        /// <summary>Whether what a ray hit counts as ground.</summary>
        /// <param name="player">It belongs to a player.</param>
        /// <param name="vehicle">It belongs to a player's vehicle.</param>
        /// <param name="spawned">It came from <c>world.spawn</c>.</param>
        /// <param name="body">It has a Rigidbody, so it may be loose.</param>
        /// <param name="held">The toolkit holds it in place.</param>
        internal static bool Counts(bool player, bool vehicle, bool spawned, bool body, bool held) =>
            !player && !vehicle && !spawned && (!body || held);
    }
}
