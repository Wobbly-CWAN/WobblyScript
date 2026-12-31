using System;
using System.Collections.Generic;
using System.Globalization;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The toolkit's store behind an <see cref="IWorldFile"/>.</summary>
    internal sealed class WorldFile : IWorldFile
    {
        // One delegate for every file: the toolkit throws when a file is asked for again with another one.
        private static readonly Func<string, ModWorldStoreVerdict> check = Check;

        private readonly ModWorldStore store;
        private readonly string pack;

        public WorldFile(WobblyScriptPlugin plugin, string name)
        {
            store = ModWorldStore.For(plugin, "cwan.wobblyscript." + name + ".txt", check);
            pack = name.Substring(name.IndexOf('.') + 1);       // the name is "storage.<pack id>"
        }

        private static ModWorldStoreVerdict Check(string text)
        {
            switch (StorageText.Check(text))
            {
                case StorageVerdict.Good: return ModWorldStoreVerdict.Good;
                case StorageVerdict.Newer: return ModWorldStoreVerdict.Newer;
                default: return ModWorldStoreVerdict.Damaged;
            }
        }

        public bool IsLoaded => store.IsLoaded;
        public bool CanSave => store.CanSave;
        public string Text => store.Text;

        public string Trouble
        {
            get
            {
                switch (store.State)
                {
                    case ModWorldStoreState.Ok: return null;
                    case ModWorldStoreState.Recovered:
                        return pack + "'s saved data was damaged; the copy of " +
                            store.RecoveredFrom?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " is used";
                    case ModWorldStoreState.Damaged:
                        return pack + "'s saved data was damaged and there's no copy; it starts empty. The old file is kept as " + store.KeptAs;
                    case ModWorldStoreState.Newer: return pack + "'s data is from a newer WobblyScript; nothing is saved in this world";
                    case ModWorldStoreState.WriteFailing: return pack + "'s data can't be written to the disk right now";
                    // Blocked, and any state a later toolkit adds.
                    default: return pack + "'s saved data can't be read; nothing is saved in this world";
                }
            }
        }

        public bool Save(IReadOnlyList<string> pieces) => store.SaveLines(pieces);

        public bool Flush()
        {
            store.Flush();
            return store.CanSave && store.State != ModWorldStoreState.WriteFailing;
        }
    }
}
