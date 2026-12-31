using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// The signs that fixed cameras look from: one per pair of places, shared by everyone who looks from there, and gone a
    /// moment after its last user got another camera. Removed any earlier, the picture freezes.
    /// </summary>
    internal sealed class SharedSigns<T>
    {
        internal sealed class Sign
        {
            public string Key;
            public T Thing;
            public int Users;
            public double FreeSince;
        }

        private readonly Dictionary<string, Sign> signs = new Dictionary<string, Sign>(StringComparer.Ordinal);
        private readonly Func<T, bool> remove;

        /// <param name="remove">False to be asked again.</param>
        public SharedSigns(Func<T, bool> remove) { this.remove = remove; }

        public Sign Take(View view, Func<View, T> make)
        {
            var key = view.Key;
            if (!signs.TryGetValue(key, out var sign)) signs.Add(key, sign = new Sign { Key = key, Thing = make(view) });
            sign.Users++;
            return sign;
        }

        public void Give(Sign sign, double now)
        {
            if (--sign.Users == 0) sign.FreeSince = now;
        }

        public void Pump(double now)
        {
            if (signs.Count == 0) return;
            foreach (var sign in signs.Values.ToList())
                if (sign.Users == 0 && now - sign.FreeSince >= Limits.CameraSignStaysSeconds && remove(sign.Thing))
                    signs.Remove(sign.Key);
        }

        /// <summary>The world is going, and everything in it.</summary>
        public void Clear() => signs.Clear();
    }
}
