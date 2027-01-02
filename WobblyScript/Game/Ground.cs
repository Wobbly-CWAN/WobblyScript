using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The ground under a place, for <c>world.ground</c>.</summary>
    internal static class Ground
    {
        private const float WaterMargin = 0.5f;
        private static int mask;

        /// <returns>null with the height, or "loading", "water", "no ground".</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Find(Vector3 at, List<ModWorldObject> spawned, out float height)
        {
            height = 0f;
            if (ModWorld.AreaAt(at) == null) return "loading";
            // The layers the toolkit's own looks use.
            if (mask == 0) mask = ~LayerMask.GetMask("Audio", "Ragdoll", "OnlyRagdoll", "Tunnel") & ~(1 << 2);
            return GroundSearch.Find(at.y, (from, depth) => Top(new Vector3(at.x, from, at.z), depth, spawned),
                (from, ground) => Wet(new Vector3(at.x, from, at.z), ground), out height);
        }

        private static float? Top(Vector3 from, float depth, List<ModWorldObject> spawned)
        {
            var hits = Physics.RaycastAll(from, Vector3.down, depth, mask, QueryTriggerInteraction.Ignore);
            float? top = null;
            for (int i = 0; i < hits.Length; i++)
            {
                var c = hits[i].collider;
                var point = hits[i].point;
                if (c == null || top.HasValue && point.y <= top.Value) continue;
                bool body = c.attachedRigidbody != null;
                if (GroundSearch.Counts(c.GetComponentInParent<PlayerCharacter>(), c.GetComponentInParent<PlayerVehicle>(),
                    Ours(c.transform, spawned), body, body && Held(c, point))) top = point.y;
            }
            return top;
        }

        private static bool Ours(Transform t, List<ModWorldObject> spawned)
        {
            foreach (var o in spawned)
            {
                var g = o.GameObject;
                if (g && t.IsChildOf(g.transform)) return true;
            }
            return false;
        }

        // The toolkit has no question for a collider, so it's pointed at where the ray hit, and the answer has to be its owner.
        private static bool Held(Collider c, Vector3 point)
        {
            var o = ModWorldObjects.At(new Ray(point + Vector3.up * 0.02f, Vector3.down), 0.05f);
            var g = o?.GameObject;
            return g && c.transform.IsChildOf(g.transform) && (o.IsFixed || o.IsStanding && !o.IsVehicle);
        }

        private static bool Wet(Vector3 from, float ground)
        {
            // A ray that starts inside a box doesn't hit it.
            var around = Physics.OverlapSphere(from, 0.01f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < around.Length; i++)
                if (around[i].GetComponentInParent<Water>()) return true;
            var hits = Physics.RaycastAll(from, Vector3.down, from.y - ground, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
                if (hits[i].point.y > ground + WaterMargin && hits[i].collider.GetComponentInParent<Water>()) return true;
            return false;
        }
    }
}
