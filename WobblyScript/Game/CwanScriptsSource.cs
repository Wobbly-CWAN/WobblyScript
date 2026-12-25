using System.Collections.Generic;
using System.IO;
using BepInEx;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The script packs installed in the game folder, CWAN/scripts/&lt;id&gt;/.</summary>
    internal sealed class CwanScriptsSource : IPackSource
    {
        private static string Root => Path.Combine(Paths.GameRootPath, "CWAN", "scripts");

        public string Describe => Root;

        public IEnumerable<PackDir> List()
        {
            var root = new DirectoryInfo(Root);
            if (!root.Exists) yield break;
            foreach (var dir in root.EnumerateDirectories())
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                yield return new PackDir { Id = dir.Name, Folder = dir.FullName, Where = dir.FullName };
            }
        }
    }
}
