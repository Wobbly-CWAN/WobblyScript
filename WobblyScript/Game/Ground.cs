using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace WobblyScript
{
    /// <summary>The ground under a place, for <c>world.ground</c>.</summary>
    internal static class Ground
    {
        private const float Above = 20f, Depth = 50f, WaterMargin = 0.5f;

        /// <returns>null with the height, or "loading", "water", "no ground".</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Find(Vector3 at, out float height)
        {
            height = 0f;
            if (ModWorld.AreaAt(at) == null) return "loading";
            var from = at + Vector3.up * Above;
            bool found = ModWorldObjects.Ground(from, Depth, out float ground);
            // The sea's trigger box lies under the whole island, so the heights are compared.
            var water = WaterTop(from);
            if (water.HasValue && (!found || water.Value > ground + WaterMargin)) return "water";
            if (!found) return "no ground";
            height = ground;
            return null;
        }

        private static float? WaterTop(Vector3 from)
        {
            var hits = Physics.RaycastAll(from, Vector3.down, Depth, ~0, QueryTriggerInteraction.Collide);
            float? highest = null;
            for (int i = 0; i < hits.Length; i++)
            {
                if (!hits[i].collider.GetComponentInParent<Water>()) continue;
                if (highest == null || hits[i].point.y > highest) highest = hits[i].point.y;
            }
            return highest;
        }
    }
}
