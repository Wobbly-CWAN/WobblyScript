using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WobblyScript.Core
{
    /// <summary>
    /// Dev mode: looks once a second at the files of every pack picked for this session, running or not, and says when a
    /// change has held still for one look. It polls; a FileSystemWatcher is unreliable under Proton.
    /// </summary>
    internal sealed class DevWatch
    {
        private readonly IPackSource[] sources;
        private List<string> ids = new List<string>();
        /// <summary>The files as the packs were last read; null when not looked at yet.</summary>
        private string loaded;
        /// <summary>The files at the last look.</summary>
        private string seen;
        private double next;

        public DevWatch(params IPackSource[] sources) { this.sources = sources; }

        /// <summary>The packs about to be read; call before they are. Without <paramref name="look"/> the first poll looks.</summary>
        public void Watch(IEnumerable<string> picked, double now, bool look)
        {
            ids = picked.OrderBy(id => id, StringComparer.Ordinal).ToList();
            loaded = seen = look ? Stamp() : null;
            next = now + Limits.DevPollSeconds;
        }

        /// <returns>Whether to reload now.</returns>
        public bool Poll(double now)
        {
            if (ids.Count == 0 || now < next) return false;
            next = now + Limits.DevPollSeconds;
            var stamp = Stamp();
            if (loaded == null)
            {
                loaded = seen = stamp;
                return false;
            }
            bool settled = stamp == seen;       // a file half written isn't the same at the next look
            seen = stamp;
            if (!settled || stamp == loaded) return false;
            loaded = stamp;
            return true;
        }

        // Each picked pack's folder, the copy that counts, with every file's path, length and time.
        private string Stamp()
        {
            var dirs = new Dictionary<string, PackDir>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                try
                {
                    foreach (var dir in source.List())
                        if (!dirs.ContainsKey(dir.Id)) dirs[dir.Id] = dir;
                }
                catch (Exception) { }       // the registry's scan says why
            }
            var stamp = new StringBuilder();
            foreach (var id in ids)
            {
                stamp.Append('\n').Append(id);
                if (dirs.TryGetValue(id, out var dir)) PackSource.Stamp(dir, stamp);
            }
            return stamp.ToString();
        }
    }
}
