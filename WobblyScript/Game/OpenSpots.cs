using System.Collections.Generic;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// Free, level places on two rings around a player, inner ring first. Single-hit physics calls only (the array ones fail
    /// on Game Pass), triggers ignored. Water isn't seen.
    /// </summary>
    internal static class OpenSpots
    {
        /// <remarks><paramref name="centre"/> is the body's position, above the feet; each result is where the feet go.</remarks>
        public static List<Vec3> Find(Vector3 centre, int count)
        {
            var spots = new List<Vec3>();
            for (int i = 0; i < 18 && spots.Count < count; i++)
            {
                bool inner = i < 6;
                float angle = (inner ? i * 60 : (i - 6) * 30) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var from = centre + Vector3.up * 0.3f + outward * 0.8f;        // past the player's own body
                var at = centre + outward * (inner ? 3f : 5f);
                // A wall or a slope on the way.
                if (Physics.Linecast(from, at + Vector3.up * 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out RaycastHit ground, 3.5f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) || ground.normal.y < 0.8f) continue;
                var floor = new Vector3(at.x, ground.point.y, at.z);
                if (Physics.CheckCapsule(floor + Vector3.up * 0.6f, floor + Vector3.up * 1.4f, 0.4f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)) continue;
                spots.Add(new Vec3 { X = floor.x, Y = floor.y + 0.1f, Z = floor.z });
            }
            return spots;
        }
    }
}
