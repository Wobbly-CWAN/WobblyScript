using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WobblyScript.Core
{
    internal sealed class PackDir
    {
        public string Id;
        public string Folder;
        /// <summary>Where it is, for messages.</summary>
        public string Where;
        /// <summary>A pack held in memory (bundled, tests): pack-relative path to bytes. Null reads <see cref="Folder"/>.</summary>
        public Dictionary<string, byte[]> Memory;
        public bool Bundled;
    }

    internal interface IPackSource
    {
        string Describe { get; }
        IEnumerable<PackDir> List();
    }

    internal sealed class PackFiles
    {
        public PackManifest Manifest;
        public readonly List<PackFile> Files = new List<PackFile>();
        /// <summary>Why the pack is refused, or null.</summary>
        public string Error;
    }

    internal static class PackSource
    {
        /// <summary>The manifest alone, for the pack list.</summary>
        public static PackManifest ReadManifest(PackDir d, out string error)
        {
            try
            {
                byte[] bytes;
                if (d.Memory != null)
                {
                    if (!d.Memory.TryGetValue(PackManifest.FileName, out bytes)) bytes = null;
                }
                else
                {
                    var path = Path.Combine(d.Folder, PackManifest.FileName);
                    var info = new FileInfo(path);
                    if (info.Exists && IsLink(info.Attributes)) { error = PackManifest.FileName + " is a link"; return null; }
                    bytes = info.Exists ? ReadCapped(path, Limits.MaxManifestBytes) : null;
                    if (info.Exists && bytes == null) { error = "the manifest is too big"; return null; }
                }
                if (bytes == null) { error = "no " + PackManifest.FileName; return null; }
                if (bytes.Length > Limits.MaxManifestBytes) { error = "the manifest is too big"; return null; }
                return PackManifest.Parse(Encoding.UTF8.GetString(bytes), d.Id, out error);
            }
            catch (IOException e) { error = "can't be read: " + e.Message; return null; }
            catch (UnauthorizedAccessException e) { error = "can't be read: " + e.Message; return null; }
        }

        /// <summary>The manifest and the .lua files of one side and of shared/, hashed as they're read.</summary>
        public static PackFiles ReadFiles(PackDir d, Side side)
        {
            var result = new PackFiles();
            result.Manifest = ReadManifest(d, out result.Error);
            if (result.Error != null) return result;
            var own = side == Side.Client ? "client" : "server";
            try
            {
                var paths = new List<string>();
                if (d.Memory != null)
                    paths.AddRange(d.Memory.Keys.Where(p => (p.StartsWith(own + "/", StringComparison.Ordinal) ||
                        p.StartsWith("shared/", StringComparison.Ordinal)) && p.EndsWith(".lua", StringComparison.Ordinal)));
                else
                    foreach (var folder in new[] { own, "shared" })
                        Walk(new DirectoryInfo(Path.Combine(d.Folder, folder)), folder, paths, 0);
                paths.Sort(StringComparer.Ordinal);

                if (paths.Count > Limits.MaxFiles) return Fail(result, "too many files (max " + Limits.MaxFiles + ")");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long total = 0;
                foreach (var path in paths)
                {
                    if (!seen.Add(path)) return Fail(result, "two files differ only in case: " + path);
                    byte[] bytes = d.Memory != null ? d.Memory[path] : ReadCapped(Path.Combine(d.Folder, path), Limits.MaxFileBytes);
                    if (bytes == null || bytes.Length > Limits.MaxFileBytes) return Fail(result, path + ": file too big");
                    total += bytes.Length;
                    if (total > Limits.MaxPackBytes) return Fail(result, "pack too big (max " + Limits.MaxPackBytes + " bytes)");
                    result.Files.Add(new PackFile
                    {
                        Path = path,
                        Side = path.StartsWith("shared/", StringComparison.Ordinal) ? Side.Shared : side,
                        Sha256 = Hash(bytes),
                        Bytes = bytes.Length,
                        Source = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'),
                        Origin = PackOrigin.Local,
                    });
                }
            }
            catch (IOException e) { return Fail(result, "can't be read: " + e.Message); }
            catch (UnauthorizedAccessException e) { return Fail(result, "can't be read: " + e.Message); }

            var entry = side == Side.Client ? result.Manifest.EntryClient : result.Manifest.EntryServer;
            if (!result.Files.Any(f => f.Path == entry && f.Side == side))
                return Fail(result, "entry '" + entry + "' isn't one of the pack's " + own + " files");
            return result;
        }

        /// <summary>
        /// What a reload would read of a pack held in a folder: the path, length and write time of the manifest and of the
        /// server's and shared .lua files. Nothing for a pack held in memory.
        /// </summary>
        public static void Stamp(PackDir d, StringBuilder into)
        {
            if (d.Memory != null) return;
            into.Append(' ').Append(d.Folder);
            try
            {
                var paths = new List<string> { PackManifest.FileName };
                foreach (var folder in new[] { "server", "shared" })
                    Walk(new DirectoryInfo(Path.Combine(d.Folder, folder)), folder, paths, 0);
                paths.Sort(StringComparer.Ordinal);
                foreach (var path in paths)
                {
                    var file = new FileInfo(Path.Combine(d.Folder, path));
                    if (file.Exists) into.Append('\n').Append(path).Append(' ').Append(file.Length).Append(' ').Append(file.LastWriteTimeUtc.Ticks);
                }
            }
            catch (IOException) { into.Append(" unreadable"); }
            catch (UnauthorizedAccessException) { into.Append(" unreadable"); }
        }

        private static PackFiles Fail(PackFiles f, string error)
        {
            f.Error = error;
            f.Files.Clear();
            return f;
        }

        private static bool IsLink(FileAttributes a) => (a & FileAttributes.ReparsePoint) != 0;

        private static void Walk(DirectoryInfo dir, string relative, List<string> paths, int depth)
        {
            if (!dir.Exists || IsLink(dir.Attributes) || depth > 8) return;
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (IsLink(entry.Attributes) || paths.Count > Limits.MaxFiles) continue;
                var path = relative + "/" + entry.Name;
                if (entry is DirectoryInfo sub) Walk(sub, path, paths, depth + 1);
                else if (entry.Name.EndsWith(".lua", StringComparison.Ordinal)) paths.Add(path);
            }
        }

        // null when the file is over the cap.
        private static byte[] ReadCapped(string path, int max)
        {
            using (var stream = File.OpenRead(path))
            {
                var buffer = new byte[max + 1];
                int n = 0, got;
                while (n < buffer.Length && (got = stream.Read(buffer, n, buffer.Length - n)) > 0) n += got;
                if (n > max) return null;
                Array.Resize(ref buffer, n);
                return buffer;
            }
        }

        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var b = new StringBuilder(64);
                foreach (var x in sha.ComputeHash(bytes)) b.Append(x.ToString("x2"));
                return b.ToString();
            }
        }
    }
}
