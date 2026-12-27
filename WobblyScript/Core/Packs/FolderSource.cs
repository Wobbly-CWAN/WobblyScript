using System;
using System.Collections.Generic;
using System.IO;

namespace WobblyScript.Core
{
    /// <summary>The script packs that are folders under one root, &lt;root&gt;/&lt;id&gt;/.</summary>
    internal sealed class FolderSource : IPackSource
    {
        private readonly string root;
        private readonly Func<bool> on;

        public FolderSource(string root, Func<bool> on = null)
        {
            this.root = root;
            this.on = on;
        }

        /// <summary>
        /// The installed packs: in dev mode CWAN/scripts-dev/ first, so its copy of a pack wins, then CWAN/scripts/, then
        /// the bundled ones, so a player's own copy wins over ours.
        /// </summary>
        public static IPackSource[] Installed(string gameRoot, Func<bool> devMode) => new IPackSource[]
        {
            new FolderSource(Path.Combine(gameRoot, "CWAN", "scripts-dev"), devMode),
            new FolderSource(Path.Combine(gameRoot, "CWAN", "scripts")),
            new BundledSource(),
        };

        public string Describe => root;

        public IEnumerable<PackDir> List()
        {
            var folder = new DirectoryInfo(root);
            if (on != null && !on() || !folder.Exists) yield break;
            foreach (var dir in folder.EnumerateDirectories())
            {
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                yield return new PackDir { Id = dir.Name, Folder = dir.FullName, Where = dir.FullName };
            }
        }
    }
}
