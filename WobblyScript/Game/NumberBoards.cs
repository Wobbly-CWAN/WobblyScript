using System.Linq;
using UnityEngine;

namespace WobblyScript
{
    /// <summary>
    /// The game's observatory machine as a number board. Its number travels in the game's own message, so players without
    /// mods see it, and so does whoever joins later.
    /// </summary>
    internal static class NumberBoards
    {
        /// <summary>Switches off the two pads that count up and down: only the host counts a step on them.</summary>
        public static void PadsOff(GameObject board)
        {
            foreach (var trigger in board.GetComponentsInChildren<StandButton>(true)
                         .SelectMany(pad => pad.GetComponentsInChildren<Collider>(true)).Where(c => c.isTrigger))
                trigger.enabled = false;
        }

        /// <summary>False while the board isn't on the network yet: the game would drop the number.</summary>
        public static bool Show(GameObject board, sbyte number)
        {
            var machine = board.GetComponentInChildren<ObservatoryMachine>();
            if (!machine || machine.networkObject == null) return false;
            machine.SetNumber(number);
            return true;
        }
    }
}
