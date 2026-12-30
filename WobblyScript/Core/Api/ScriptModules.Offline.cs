namespace WobblyScript
{
    public static partial class ScriptModules
    {
        /// <summary>
        /// A module that isn't offered to any script and touches nothing outside itself: for a mod's test without the game.
        /// Keep your declarations in one method that takes a <see cref="ScriptModule"/>, call it with this one and look at
        /// <see cref="ScriptModule.Declared"/> and <see cref="ScriptModule.Problems"/>.
        /// </summary>
        public static ScriptModule Offline(string name, int major, string grant = null) => ScriptModule.Offline(name, major, grant);
    }
}
