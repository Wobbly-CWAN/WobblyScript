using System;

namespace WobblyScript.Core
{
    /// <summary>Real money. Each done runs once on the main thread, maybe before the call returns.</summary>
    internal interface IMoney
    {
        /// <returns>null, or why this player can't take part: <see cref="Reasons.NeedsMods"/>, NotNow, PlayerLeft.</returns>
        string Ready(uint id);
        /// <summary>Asks the player.</summary>
        /// <returns>Closes the question; done isn't needed after that.</returns>
        Action Ask(uint id, string title, string text, Action<MoneyAnswer> done);
        /// <summary>done with null: all of it was taken, else a reason and nothing was.</summary>
        void Take(uint id, int amount, Action<string> done);
        /// <summary>done as for <see cref="Take"/>.</summary>
        void Give(uint id, int amount, Action<string> done);
    }

    internal enum MoneyAnswer { Yes, No, None, Left, Failed }
}
