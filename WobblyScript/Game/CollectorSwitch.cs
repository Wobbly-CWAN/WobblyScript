namespace WobblyScript
{
    /// <summary>Sets <see cref="Core.CompileHold.Switch"/> on Steam. On Game Pass mods run on .NET, whose collector has no such stall.</summary>
    internal static partial class CollectorSwitch
    {
        static partial void Set();
        public static void Init() => Set();
    }
}
