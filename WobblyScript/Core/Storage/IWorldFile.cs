using System.Collections.Generic;

namespace WobblyScript.Core
{
    internal enum StorageVerdict { Damaged, Good, Newer }

    /// <summary>One of the toolkit's per-world files (ModWorldStore).</summary>
    internal interface IWorldFile
    {
        bool IsLoaded { get; }
        bool CanSave { get; }
        /// <summary>null: no file yet.</summary>
        string Text { get; }
        /// <returns>null when fine, else a sentence for the host.</returns>
        string Trouble { get; }
        /// <returns>True when the pieces were taken over, which isn't yet on disk.</returns>
        bool Save(IReadOnlyList<string> pieces);
        /// <returns>Whether it's on disk now.</returns>
        bool Flush();
    }

    /// <summary>Who a player is, for their saved data. Never logged.</summary>
    internal struct Account
    {
        /// <summary>"steam", "epic", or null: nobody we'd recognise again.</summary>
        public string Kind;
        /// <summary>The account's id, lower case.</summary>
        public string Key;
        public int Seat;
        public uint Connection;
        /// <summary>A player on the host's PC.</summary>
        public bool Local;

        public override string ToString() => "account";
    }
}
