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

    public readonly partial struct ScriptPosition
    {
        public Vector3 Vector => new Vector3((float)X, (float)Y, (float)Z);

        public static ScriptPosition From(Vector3 v, float yaw = 0) => new ScriptPosition(v.x, v.y, v.z, yaw);
    }
}
