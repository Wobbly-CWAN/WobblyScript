using System;

namespace WobblyScript.Core
{
    /// <summary>The listeners other mods added to a public event.</summary>
    internal static class ModListeners
    {
        /// <summary>Calls each one; what one throws goes to <paramref name="failed"/>, and the next is still called.</summary>
        public static void Each(Action<uint> listeners, uint value, Action<Exception> failed)
        {
            if (listeners == null) return;
            foreach (Action<uint> listener in listeners.GetInvocationList())
            {
                try { listener(value); }
                catch (Exception e) { failed(e); }
            }
        }
    }
}
