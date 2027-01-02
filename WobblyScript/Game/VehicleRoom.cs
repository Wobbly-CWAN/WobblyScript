using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// Where a vehicle can appear without being inside anything: its own solid colliders, tried at the wanted place and,
    /// if something is there, higher up, ahead and back.
    /// </summary>
    internal static class VehicleRoom
    {
        private const float Deep = 0.02f, Air = 0.3f;
        // Over the height asked for; the first is where the caller already put it.
        private static readonly float[] Ups = { 0f, 0.4f, 0.9f, 1.4f };
        // Along the way they came: positive is ahead.
        private static readonly float[] Alongs = { 0f, 1.5f, -1.5f, -3f, -5f };

        internal struct Spot
        {
            public Vector3 At;
            public Quaternion Turn;
        }

        internal struct Point
        {
            public Vector3 At;
            public float Radius;
        }

        internal sealed class Part
        {
            public Collider Collider;
            public Vector3 At;
            public Quaternion Turn;
            public readonly List<Point> Points = new List<Point>();
        }

        /// <summary>A vehicle's solid colliders and wheels, as seen from the vehicle.</summary>
        internal sealed class Shape
        {
            internal readonly List<Collider> Solid = new List<Collider>();
            internal readonly List<Part> Parts = new List<Part>();
            internal readonly HashSet<int> Ids = new HashSet<int>();
            /// <summary>The lowest point in the vehicle's own up direction, and the middle of its colliders.</summary>
            public float Bottom = float.MaxValue;
            public Vector3 Middle;
            internal readonly List<(Vector3 At, float Radius)> Points = new List<(Vector3, float)>();

            /// <summary>How far along <paramref name="up"/> its lowest point is when it stands as given.</summary>
            public float Low(Vector3 at, Quaternion turn, Vector3 up)
            {
                float low = float.MaxValue;
                foreach (var p in Points) low = Mathf.Min(low, Vector3.Dot(at + turn * p.At, up) - p.Radius);
                return low;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Shape Of(GameObject vehicle)
        {
            var shape = new Shape();
            var root = vehicle.transform;
            var turnBack = Quaternion.Inverse(root.rotation);
            var from = root.position;
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = -min;
            var colliders = vehicle.GetComponentsInChildren<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                var c = colliders[i];
                shape.Ids.Add(c.GetInstanceID());
                if (!c.enabled || c.isTrigger) continue;
                var t = c.transform;
                var part = new Part { Collider = c, At = turnBack * (t.position - from), Turn = turnBack * t.rotation };
                bool wheel = false;
                var scale = t.lossyScale;
                Vector3 Local(Vector3 p) => turnBack * (t.TransformPoint(p) - from);
                void Box(Vector3 center, Vector3 half)
                {
                    for (int k = 0; k < 8; k++)
                        part.Points.Add(new Point
                        {
                            At = Local(center + Vector3.Scale(half, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1))),
                        });
                }
                var box = ModInterop.As<BoxCollider>(c);
                var sphere = ModInterop.As<SphereCollider>(c);
                var capsule = ModInterop.As<CapsuleCollider>(c);
                var mesh = ModInterop.As<MeshCollider>(c);
                var round = ModInterop.As<WheelCollider>(c);
                if (box) Box(box.center, box.size / 2f);
                else if (sphere)
                    part.Points.Add(new Point { At = Local(sphere.center), Radius = sphere.radius * Largest(scale) });
                else if (capsule)
                {
                    var axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                    float along = Mathf.Abs(Vector3.Dot(scale, axis));
                    float radius = capsule.radius * Largest(scale - axis * Vector3.Dot(scale, axis));
                    float half = Mathf.Max(0f, capsule.height * along / 2f - radius);
                    var middle = Local(capsule.center);
                    var way = part.Turn * axis * half;
                    part.Points.Add(new Point { At = middle + way, Radius = radius });
                    part.Points.Add(new Point { At = middle - way, Radius = radius });
                }
                else if (mesh && mesh.sharedMesh) Box(mesh.sharedMesh.bounds.center, mesh.sharedMesh.bounds.extents);
                else if (round)
                {
                    wheel = true;
                    part.Points.Add(new Point { At = Local(round.center), Radius = round.radius * Mathf.Abs(scale.y) });
                }
                if (part.Points.Count == 0) continue;
                foreach (var p in part.Points)
                {
                    shape.Points.Add((p.At, p.Radius));
                    shape.Bottom = Mathf.Min(shape.Bottom, p.At.y - p.Radius);
                }
                // A wheel counts for the height only.
                if (wheel) continue;
                foreach (var p in part.Points)
                {
                    min = Vector3.Min(min, p.At - Vector3.one * p.Radius);
                    max = Vector3.Max(max, p.At + Vector3.one * p.Radius);
                }
                shape.Parts.Add(part);
                shape.Solid.Add(c);
            }
            if (shape.Parts.Count > 0) shape.Middle = (min + max) / 2f;
            return shape;
        }

        private static float Largest(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>
        /// The first free spot in the order: each height at the wanted place, then ahead and back along
        /// <paramref name="way"/>. With <paramref name="from"/> null only the heights are tried; else a spot counts only if
        /// nothing solid lies between that point and the vehicle's middle. Colliders whose instance id is in
        /// <paramref name="ignored"/> don't count; with <paramref name="room"/> other vehicles and players need 0.3 m of air.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Find(Shape shape, Spot wanted, Vector3 way, Vector3? from, HashSet<int> ignored, bool room,
            out Spot spot, out float higher, out float along)
        {
            var tries = new List<(float Up, float Along)>();
            foreach (float a in Alongs)
            {
                if (a != 0f && !from.HasValue) continue;
                foreach (float up in Ups) tries.Add((up, a));
            }
            Vector3 At(float up, float a) => wanted.At + Vector3.up * up + way * a;

            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = -min;
            foreach (var (up, a) in tries)
                foreach (var p in shape.Points)
                {
                    var world = At(up, a) + wanted.Turn * p.At;
                    min = Vector3.Min(min, world - Vector3.one * (p.Radius + Air));
                    max = Vector3.Max(max, world + Vector3.one * (p.Radius + Air));
                }
            var near = Physics.OverlapBox((min + max) / 2f, (max - min) / 2f, Quaternion.identity, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            var others = new List<(Collider Collider, bool Mover)>();
            var movers = new List<(Collider Collider, bool Mover)>();
            for (int i = 0; i < near.Length; i++)
            {
                var c = near[i];
                if (ignored.Contains(c.GetInstanceID()) || ModInterop.As<WheelCollider>(c)) continue;
                bool mover = c.GetComponentInParent<PlayerVehicle>() || c.GetComponentInParent<PlayerCharacter>();
                others.Add((c, mover));
                if (mover) movers.Add((c, mover));
            }

            Spot Try(int i) => new Spot { At = At(tries[i].Up, tries[i].Along), Turn = wanted.Turn };
            int found = ChangeRules.Room(tries, i => Touches(shape, Try(i), movers, room), i =>
            {
                var here = Try(i);
                return !(from.HasValue && Between(from.Value, here.At + here.Turn * shape.Middle, ignored)) &&
                    !Touches(shape, here, others, room);
            });
            if (found >= 0)
            {
                spot = Try(found);
                higher = tries[found].Up;
                along = tries[found].Along;
                return true;
            }
            spot = wanted;
            higher = along = 0f;
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Touches(Shape shape, Spot spot, List<(Collider Collider, bool Mover)> others, bool room)
        {
            foreach (var part in shape.Parts)
            {
                var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var max = -min;
                foreach (var p in part.Points)
                {
                    var world = spot.At + spot.Turn * p.At;
                    min = Vector3.Min(min, world - Vector3.one * p.Radius);
                    max = Vector3.Max(max, world + Vector3.one * p.Radius);
                }
                var box = new Bounds((min + max) / 2f, max - min);
                var wide = new Bounds(box.center, box.size + Vector3.one * (2f * Air));
                var at = spot.At + spot.Turn * part.At;
                var turn = spot.Turn * part.Turn;
                int layer = part.Collider.gameObject.layer;
                foreach (var (other, mover) in others)
                {
                    bool gap = room && mover;
                    if (Physics.GetIgnoreLayerCollision(layer, other.gameObject.layer)) continue;
                    if (!(gap ? wide : box).Intersects(other.bounds)) continue;
                    if (Inside(part.Collider, at, turn, other)) return true;
                    if (!gap) continue;
                    for (int k = 0; k < 6; k++)
                    {
                        var axis = k < 2 ? Vector3.right : k < 4 ? Vector3.up : Vector3.forward;
                        if (Inside(part.Collider, at + spot.Turn * axis * (k % 2 == 0 ? Air : -Air), turn, other)) return true;
                    }
                }
            }
            return false;
        }

        // The other one where its body is: an interpolated transform lags behind.
        private static bool Inside(Collider ours, Vector3 at, Quaternion turn, Collider other)
        {
            var at2 = other.transform.position;
            var turn2 = other.transform.rotation;
            var body = other.attachedRigidbody;
            if (body)
            {
                var d = body.rotation * Quaternion.Inverse(body.transform.rotation);
                at2 = body.position + d * (at2 - body.transform.position);
                turn2 = d * turn2;
            }
            return Physics.ComputePenetration(ours, at, turn, other, at2, turn2, out _, out float depth) && depth > Deep;
        }

        private static bool Between(Vector3 from, Vector3 to, HashSet<int> ignored)
        {
            var way = to - from;
            float far = way.magnitude;
            if (far < 0.01f) return false;
            var hits = Physics.RaycastAll(from, way / far, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
                if (!ignored.Contains(hits[i].collider.GetInstanceID())) return true;
            return false;
        }

        /// <summary>Nothing but players, and what's ignored, within so far below the point.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool HighUp(Vector3 at, float metres, HashSet<int> ignored)
        {
            var hits = Physics.RaycastAll(at, Vector3.down, metres, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i].collider;
                if (ignored != null && ignored.Contains(hit.GetInstanceID())) continue;
                if (!hit.GetComponentInParent<PlayerCharacter>()) return false;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool InWater(GameObject vehicle)
        {
            var movement = vehicle.GetComponent<PlayerVehicleMovement>();
            return movement && movement.IsInWater();
        }

        /// <summary>How far under the surface; only meant while <see cref="InWater"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static float Depth(GameObject vehicle)
        {
            var movement = vehicle.GetComponent<PlayerVehicleMovement>();
            return movement ? movement.GetDeepInWater() : 0f;
        }

        /// <summary>The instance ids of the colliders of everything under it.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Ids(GameObject go, HashSet<int> into)
        {
            var colliders = go.GetComponentsInChildren<Collider>();
            for (int i = 0; i < colliders.Length; i++) into.Add(colliders[i].GetInstanceID());
        }
    }
}
