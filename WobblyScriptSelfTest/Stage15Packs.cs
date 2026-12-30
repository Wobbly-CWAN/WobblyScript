// The writers Stage15.cs declares for T1-11 and T1-13. Apart from TestPacks.cs, which the offline gates compile without Unity.
using UnityEngine;

namespace WobblyScriptSelfTest
{
    internal static partial class TestPacks
    {
        static partial void StrictPack(string root, ref string main) => main = WriteStrictPack(root);

        // at stays: the manual's examples place things by the player, who is moved beside at before the pack loads.
        static partial void ExamplePack(string root, string heading, ref Vector3 at) => WriteExamplePack(root, heading);
    }
}
