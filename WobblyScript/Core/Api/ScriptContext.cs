using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The running script pack a call comes from.</summary>
    public sealed class ScriptContext
    {
        internal readonly PackRuntime Pack;

        internal ScriptContext(PackRuntime pack) { Pack = pack; }

        public string PackId => Pack.Info.Id;
        public string PackName => Pack.Name;
    }
}
