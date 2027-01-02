using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The toolkit's switch, for <see cref="ModeHold"/>.</summary>
    internal sealed class ToolkitControl : IControl
    {
        private readonly WobblyScriptPlugin plugin;
        private ModGameModeHold hold;

        public ToolkitControl(WobblyScriptPlugin plugin) => this.plugin = plugin;

        public bool Available => ModGameMode.Available;

        public bool Active => hold != null && hold.Active;

        public bool Begin(ModeDecl mode, string pack)
        {
            hold = ModGameMode.Begin(plugin, Options(mode, pack), out _);       // the toolkit logs why not
            return hold != null;
        }

        public void Change(ModeDecl mode, string pack) => hold?.Change(Options(mode, pack));

        public void End()
        {
            var ending = hold;
            hold = null;
            ending?.Dispose();
        }

        public string Holder
        {
            get
            {
                var current = ModGameMode.Current;
                if (current == null) return null;
                return string.IsNullOrEmpty(current.OwnerName) ? current.Owner : current.OwnerName;
            }
        }

        private static ModGameModeOptions Options(ModeDecl mode, string pack) =>
            new ModGameModeOptions { Pack = pack, Mode = mode.Id, Name = mode.Name, LeaveOn = mode.LeaveOn };
    }
}
