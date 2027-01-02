using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>What happened to game modes since other mods were last told: they are told between updates, never inside a switch.</summary>
    internal sealed class ModeNews
    {
        private List<ScriptModeEnd> ends = new List<ScriptModeEnd>();
        private bool moved;

        /// <summary>A mode ended, or one that was accepted won't start.</summary>
        public void Ended(ScriptModeEnd end)
        {
            ends.Add(end);
            moved = true;
        }

        /// <summary>Something else changed: a mode started, a pack loaded or stopped, the packs were read again.</summary>
        public void Moved() => moved = true;

        /// <summary>How many ends wait to be told, for the gates.</summary>
        public int Waiting => ends.Count;

        /// <summary>The ends so far; empties itself.</summary>
        /// <returns>Whether anything happened.</returns>
        public bool Take(out List<ScriptModeEnd> taken)
        {
            taken = ends;
            bool any = moved;
            ends = new List<ScriptModeEnd>();
            moved = false;
            return any;
        }
    }
}
