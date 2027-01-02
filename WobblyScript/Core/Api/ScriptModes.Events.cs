using System;
using WobblyScript.Core;

namespace WobblyScript
{
    public static partial class ScriptModes
    {
        /// <summary>
        /// After a mode started or ended, a pack loaded or stopped, or the installed packs turned out different. Main thread,
        /// between WobblyScript's updates, after the <see cref="Ended"/> of the same update.
        /// </summary>
        public static event Action Changed;

        /// <summary>
        /// Each time a mode ends or doesn't start, whoever asked for it. Main thread, after the mode's scope has ended, so what
        /// it loaded is gone. A mode that ended because the world was left is told in the next update, as <c>stopped</c>.
        /// </summary>
        public static event Action<ScriptModeEnd> Ended;

        // What a listener causes waits for the next call.
        internal static void Tell(ModeNews news, Action<Exception> failed)
        {
            if (!news.Take(out var ends)) return;
            foreach (var end in ends) ModListeners.Each(Ended, end, failed);
            ModListeners.Each(Changed, failed);
        }
    }
}
