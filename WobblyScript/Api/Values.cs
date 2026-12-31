using UnityEngine;

namespace WobblyScript
{
    public readonly partial struct ScriptColor
    {
        /// <summary>Alpha 1.</summary>
        public static implicit operator Color(ScriptColor c) => new Color(c.R / 255f, c.G / 255f, c.B / 255f, 1f);

        /// <summary>Alpha 255.</summary>
        public static implicit operator Color32(ScriptColor c) => new Color32(c.R, c.G, c.B, 255);

        /// <summary>Alpha is dropped.</summary>
        public static explicit operator ScriptColor(Color c) => FromFloats(c.r, c.g, c.b);

        /// <summary>Alpha is dropped.</summary>
        public static explicit operator ScriptColor(Color32 c) => new ScriptColor(c.r, c.g, c.b);
    }

    public partial struct ScriptValue
    {
        /// <summary>
        /// A spawned thing, for the pack that spawned it only, as its own <c>object</c>. Other packs don't hear an event with it;
        /// anywhere else they get nil.
        /// <para>Give the <c>GameObject</c> of the toolkit's <c>ModWorldObject</c>, not one of its children. Make the value when
        /// you raise the event or answer the call. An object that is gone belongs to no pack, and so does null.</para>
        /// </summary>
        public static ScriptValue Of(GameObject gameObject) => OfObject(KeyOf(gameObject));

        /// <summary>
        /// The pack that spawned it gets its own <c>object</c>, every other pack gets <paramref name="otherwise"/>, and so does
        /// everybody for an object that nobody spawned or that is gone.
        /// </summary>
        public static ScriptValue Of(GameObject gameObject, ScriptValue otherwise) => OfObject(KeyOf(gameObject), otherwise);

        /// <summary>null unless the value is a spawned thing that is still there.</summary>
        public GameObject AsObject => type == ScriptValueType.Object ? GameObjectOf(ObjectKey) : null;

        // Null off the game's main thread, and without the plugin.
        private static WorldObjects Spawned
        {
            get
            {
                var plugin = WobblyScriptPlugin.Instance;
                return plugin?.Scheduler != null && plugin.Scheduler.OnMainThread ? plugin.Host.Objects : null;
            }
        }

        private static long KeyOf(GameObject gameObject) => gameObject == null ? 0 : Spawned?.KeyOf(gameObject) ?? 0;

        internal static GameObject GameObjectOf(long key) => Spawned?.GameObjectOf(key);
    }

    public sealed partial class ScriptArgs
    {
        /// <summary>
        /// A thing the script spawned; one that is gone is a script error. For one that is still on its way the function ends and
        /// the script gets <c>nil, why</c>. Like every argument, read it before you change anything.
        /// </summary>
        public GameObject Object(int i)
        {
            if (!call.Usable()) return null;
            var found = ScriptValue.GameObjectOf(ObjectKey(i));
            return found != null ? found : throw Bad(i, "object is gone");
        }

        public GameObject OptObject(int i, GameObject fallback) => call.Usable() && !Missing(i) ? Object(i) : fallback;
    }

    public readonly partial struct ScriptPosition
    {
        public Vector3 Vector => new Vector3((float)X, (float)Y, (float)Z);

        public static ScriptPosition From(Vector3 v, float yaw = 0) => new ScriptPosition(v.x, v.y, v.z, yaw);
    }
}
