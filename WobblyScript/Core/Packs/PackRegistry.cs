using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    internal enum PackState { Off, Refused, Duplicate, NotLoaded, Loading, Running, Faulted, Stopped }

    internal sealed class PackInfo
    {
        public string Id;
        public PackManifest Manifest;
        public PackDir Dir;
        public PackState State;
        public string Reason;
        public bool Enabled;
    }

    internal sealed class PackRegistry
    {
        private readonly IHost host;
        private readonly IPackSource[] sources;
        private List<PackInfo> packs = new List<PackInfo>();
        private readonly HashSet<string> duplicatesLogged = new HashSet<string>(StringComparer.Ordinal);

        public PackRegistry(IHost host, params IPackSource[] sources)
        {
            this.host = host;
            this.sources = sources;
        }

        /// <summary>By id; a skipped second copy follows the one that counts.</summary>
        public IReadOnlyList<PackInfo> Packs => packs;

        /// <summary>The copy of a pack that counts.</summary>
        public PackInfo Get(string id) => packs.FirstOrDefault(p => p.Id == id && p.State != PackState.Duplicate);

        private PackInfo Skip(PackDir skipped, PackDir kept, string reason)
        {
            if (duplicatesLogged.Add(skipped.Id + "|" + skipped.Where))
                host.Log(LogLevel.Warning, "pack '" + skipped.Id + "' is in " + kept.Where + " and in " + skipped.Where + "; the second copy is skipped");
            return new PackInfo
            {
                Id = skipped.Id, Dir = skipped, Manifest = PackSource.ReadManifest(skipped, out _), State = PackState.Duplicate,
                Reason = reason,
            };
        }

        /// <summary>
        /// Looks at the sources again, in order; an id seen before is a Duplicate. What a pack did this world (loading,
        /// running, faulted, not loaded) is kept, unless this is a new world.
        /// </summary>
        public void Scan(bool newWorld = false)
        {
            var found = new Dictionary<string, PackInfo>(StringComparer.Ordinal);
            var duplicates = new List<PackInfo>();
            foreach (var source in sources)
            {
                List<PackDir> dirs;
                try { dirs = source.List().ToList(); }
                catch (Exception e)
                {
                    host.Log(LogLevel.Warning, "can't list " + source.Describe + ": " + e.Message);
                    continue;
                }
                foreach (var dir in dirs.OrderBy(d => d.Id, StringComparer.Ordinal))
                {
                    if (found.TryGetValue(dir.Id, out var first))
                    {
                        // A player's old copy mustn't hide the one that ships with WobblyScript.
                        if (dir.Bundled && first.State == PackState.Refused && first.Reason.StartsWith(PackManifest.TooOld, StringComparison.Ordinal))
                        {
                            var bundled = PackSource.ReadManifest(dir, out var problem);
                            if (problem == null)
                            {
                                found[dir.Id] = new PackInfo { Id = dir.Id, Dir = dir, Manifest = bundled, State = PackState.Off };
                                duplicates.Add(Skip(first.Dir, dir, first.Reason + "; the copy that comes with WobblyScript is used instead"));
                                continue;
                            }
                        }
                        duplicates.Add(Skip(dir, first.Dir, "Also installed at " + first.Dir.Where + "; this copy is skipped"));
                        continue;
                    }
                    var info = new PackInfo { Id = dir.Id, Dir = dir, State = PackState.Off };
                    info.Manifest = PackSource.ReadManifest(dir, out var error);
                    if (error != null)
                    {
                        info.State = PackState.Refused;
                        info.Reason = error;
                        if (error.StartsWith(PackManifest.TooOld, StringComparison.Ordinal))
                            host.Log(LogLevel.Info, "[" + dir.Id + "] Authors: what changed is at " + Limits.ChangesUrl);
                    }
                    found[dir.Id] = info;
                }
            }

            foreach (var old in packs.Where(p => p.State != PackState.Duplicate))
            {
                bool live = old.State == PackState.Loading || old.State == PackState.Running;
                bool kept = !newWorld && (old.State == PackState.Faulted || old.State == PackState.NotLoaded);
                if (live || kept) found[old.Id] = old;
                else if (found.TryGetValue(old.Id, out var fresh)) fresh.Enabled = old.Enabled;
            }
            packs = found.Values.Concat(duplicates)
                .OrderBy(p => p.Id, StringComparer.Ordinal).ThenBy(p => p.State == PackState.Duplicate).ToList();
        }
    }
}
