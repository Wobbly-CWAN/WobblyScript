using System;

namespace WobblyScript.Core
{
    /// <summary>Where players stand, for scripts of 1.2.</summary>
    internal static class Places
    {
        /// <summary>A player's feet and the way they face; null without a body, or when the game can't be read.</summary>
        public static ScriptPosition? Feet(PackRuntime pack, uint id)
        {
            long began = pack.Clock.Ticks();
            try { return pack.Host.Feet(id); }
            catch (Exception e)
            {
                pack.Scheduler.Once.Log(LogLevel.Warning, "feet", e.GetType().Name,
                    "reading where a player stands failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }
    }
}
