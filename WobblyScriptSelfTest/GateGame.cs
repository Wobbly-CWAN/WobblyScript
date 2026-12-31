using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What the in-game self-test needs on top of the offline cases.
    internal static partial class GateCases
    {
        /// <summary>C4's code under the given options; "memory", "budget" or "none: ...".</summary>
        internal static string DoublingOutcome(Options options)
        {
            var rig = new Rig(options: options);
            Case12(rig, Doubling);
            return Outcome(rig);
        }
    }
}
