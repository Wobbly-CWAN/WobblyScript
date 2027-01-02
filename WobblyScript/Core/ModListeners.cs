using System;

namespace WobblyScript.Core
{
    /// <summary>The listeners other mods added to a public event.</summary>
    internal static class ModListeners
    {
        /// <summary>Calls each one; what one throws goes to <paramref name="failed"/>, and the next is still called.</summary>
        public static void Each<T>(Action<T> listeners, T value, Action<Exception> failed)
        {
            if (listeners == null) return;
            foreach (Action<T> listener in listeners.GetInvocationList())
            {
                try { listener(value); }
                catch (Exception e) { failed(e); }
            }
        }

        public static void Each(Action listeners, Action<Exception> failed)
        {
            if (listeners == null) return;
            foreach (Action listener in listeners.GetInvocationList())
            {
                try { listener(); }
                catch (Exception e) { failed(e); }
            }
        }
    }
}
