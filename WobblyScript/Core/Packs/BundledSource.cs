using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace WobblyScript.Core
{
    /// <summary>
    /// The packs inside the DLL: resources named packs/&lt;id&gt;/&lt;path&gt;, with forward slashes. A pack folder can't be
    /// shipped beside the DLL, where the files of a mod are copied flat.
    /// </summary>
    internal sealed class BundledSource : IPackSource
    {
        /// <summary>
        /// Whether a bundled pack is on before the player chooses: per world offline, and ticked in the host window. A changed
        /// value reaches new installs and new worlds only, since existing config files keep the old one.
        /// </summary>
        public const bool OnByDefault = false;

        private const string Prefix = "packs/";
        private List<PackDir> packs;

        /// <summary>The host window's picks on a PC that never hosted.</summary>
        public static string DefaultHostPacks => OnByDefault ? "tag" : "";

        /// <summary>Whether a pack's offline switch starts on.</summary>
        public static bool DefaultOn(PackInfo info) => OnByDefault && info.Dir.Bundled;

        public string Describe => "the packs bundled with WobblyScript";

        public IEnumerable<PackDir> List() => packs ?? (packs = Read(typeof(BundledSource).Assembly));

        private static List<PackDir> Read(Assembly assembly)
        {
            var found = new Dictionary<string, PackDir>(StringComparer.Ordinal);
            foreach (var name in assembly.GetManifestResourceNames())
            {
                int slash = name.StartsWith(Prefix, StringComparison.Ordinal) ? name.IndexOf('/', Prefix.Length) : -1;
                if (slash < 0) continue;
                var id = name.Substring(Prefix.Length, slash - Prefix.Length);
                if (!found.TryGetValue(id, out var dir))
                    found[id] = dir = new PackDir
                    {
                        Id = id, Folder = id, Where = "WobblyScript itself", Bundled = true,
                        Memory = new Dictionary<string, byte[]>(StringComparer.Ordinal),
                    };
                using (var stream = assembly.GetManifestResourceStream(name))
                using (var bytes = new MemoryStream())
                {
                    stream.CopyTo(bytes);
                    dir.Memory[name.Substring(slash + 1)] = bytes.ToArray();
                }
            }
            return new List<PackDir>(found.Values);
        }
    }
}
