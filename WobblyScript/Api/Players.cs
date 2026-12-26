using ModdingToolkit;

namespace WobblyScript
{
    public partial struct ScriptValue
    {
        /// <summary>Nil for null or for a player without a network id.</summary>
        public static ScriptValue Of(ModPlayer player) => player == null ? Nil : PlayerWithId(player.NetworkId);

        /// <summary>null unless the value is a player who is still here.</summary>
        public ModPlayer AsPlayer => ById(PlayerId);

        internal static ModPlayer ById(uint id)
        {
            var p = id == 0 ? null : Net.PlayerById(id);
            return p != null && p.IsValid ? p : null;
        }
    }

    public sealed partial class ScriptArgs
    {
        /// <summary>A player who left is a script error.</summary>
        public ModPlayer Player(int i)
        {
            uint id = PlayerId(i);
            return id == 0 ? null : ScriptValue.ById(id) ?? throw Gone(i);
        }

        public ModPlayer OptPlayer(int i, ModPlayer fallback) => OptPlayerId(i, out _) ? Player(i) : fallback;
    }

    public sealed partial class ScriptCall
    {
        /// <summary>
        /// The player the script is acting for. null when it acts for no player, or when that player has left
        /// (<see cref="Require"/> then says no). Never read null as "the pack itself may": ask <see cref="ForPlayer"/>.
        /// </summary>
        public ModPlayer Actor => ScriptValue.ById(ActorId);
    }
}
