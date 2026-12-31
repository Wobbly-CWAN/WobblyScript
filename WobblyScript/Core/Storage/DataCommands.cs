using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary><c>ws data</c>: what packs have saved in this world. Everything that changes a file wants "confirm".</summary>
    internal static class DataCommands
    {
        public const string Usage = "data <pack> [reset world|all|<code> | prune <days> | copy-to <new id>]";
        private const string Confirm = "confirm";

        /// <summary><c>words</c> is what followed <c>ws data</c>.</summary>
        public static void Run(Scheduler scheduler, List<string> words, Action<string> reply, Action<string> error)
        {
            bool confirmed = words.Count > 1 && words[words.Count - 1] == Confirm;
            var args = words.Take(words.Count - (confirmed ? 1 : 0)).ToList();
            var verb = args.Count > 1 ? args[1] : null;
            int days = 0;
            bool known = args.Count == 1 && !confirmed
                || args.Count == 3 && (verb == "reset" || verb == "copy-to"
                    || verb == "prune" && int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out days) && days > 0);
            if (!known)
            {
                error("usage: ws " + Usage);
                return;
            }
            var pack = args[0];
            if (verb == "copy-to" && (Running(scheduler, pack) || Running(scheduler, args[2])))
            {
                error("switch both off and load the world again first");
                return;
            }
            var storage = Open(scheduler, pack, error);
            if (storage == null) return;
            var data = storage.Data;
            var people = data.People.Where(b => b.Written).ToList();
            if (!data.World.Written && people.Count == 0)
            {
                error(storage.File.Trouble ?? "no saved data for " + pack);
                return;
            }
            var line = "ws data " + string.Join(" ", args) + " " + Confirm;
            if (verb == null) List(scheduler, storage, people, reply);
            else if (verb == "copy-to") CopyTo(scheduler, storage, args[2], confirmed ? null : line, reply, error);
            else
            {
                var codes = Codes(people);
                var blocks = new List<Block>();
                string what;
                if (verb == "prune")
                {
                    var here = Here(scheduler, storage);
                    // A "pc:" mark: they have played on a host's PC.
                    blocks = people.Where(b => !b.Unreadable && !Hosts(b) && !here.ContainsKey(b) && Age(b.Day) >= days).ToList();
                    what = "the data of " + Count(blocks.Count) + " who weren't here for " + days + " days: " +
                        string.Join(", ", blocks.Select(b => codes[b]));
                }
                else if (args[2] == "world")
                {
                    if (data.World.Written) blocks.Add(data.World);
                    what = "the world's values";
                }
                else if (args[2] == "all")
                {
                    if (data.World.Written) blocks.Add(data.World);
                    blocks.AddRange(people);
                    what = "the world's values and the data of " + Count(people.Count);
                }
                else
                {
                    blocks = people.Where(b => string.Equals(codes[b], args[2], StringComparison.OrdinalIgnoreCase)).ToList();
                    if (blocks.Count == 0)
                    {
                        error("nobody has the code " + args[2] + "; \"ws data " + pack + "\" lists them");
                        return;
                    }
                    what = "the data of " + args[2];
                }
                if (blocks.Count == 0) reply("nothing to remove");
                else if (!confirmed) reply("would remove " + what + ". To do it: " + line);
                else Remove(scheduler, storage, blocks, what, reply, error);
            }
        }

        private static bool Running(Scheduler scheduler, string pack) => scheduler.Get(pack)?.Live == true;

        /// <summary>The running pack's storage, else one for the file alone.</summary>
        /// <returns>null, with the reason said, when the file must not be changed.</returns>
        private static PackStorage Open(Scheduler scheduler, string pack, Action<string> error)
        {
            if (!PackManifest.IdRule.IsMatch(pack))
            {
                error("no saved data for " + pack);
                return null;
            }
            var storage = (Running(scheduler, pack) ? scheduler.Get(pack).Storage : null)
                ?? new PackStorage(scheduler.Storages, scheduler, pack);
            if (!storage.Ready()) error(pack + "'s saved data isn't loaded yet; try again in a few seconds");
            else if (!storage.Persistent) error(storage.File?.Trouble ?? pack + "'s data isn't saved in this world");
            else return storage;
            return null;
        }

        private static void List(Scheduler scheduler, PackStorage storage, List<Block> people, Action<string> reply)
        {
            var world = storage.Data.World;
            var keys = world.Values.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(Quoted);
            reply(storage.Pack + ", the world: " + (world.Unreadable ? "can't be read"
                : world.Values.Count == 0 ? "nothing" : Size(world.Chars) + ": " + string.Join(", ", keys)));
            var codes = Codes(people);
            var here = Here(scheduler, storage);
            foreach (var block in people)
            {
                var text = "  " + (codes[block] ?? "no code") + "  "
                    + (block.Unreadable ? "can't be read" : Size(block.Chars) + "  last here " + block.Day);
                if (here.TryGetValue(block, out var name)) text += "  " + name;
                if (Hosts(block)) text += "  host";
                reply(text);
            }
        }

        private static void Remove(Scheduler scheduler, PackStorage storage, List<Block> blocks, string what,
            Action<string> reply, Action<string> error)
        {
            var name = "copy." + storage.Pack + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var file = "cwan.wobblyscript." + name + ".txt";
            var copy = scheduler.Host.WorldFile(name);
            // Text: a copy of this second is there already, and it stays.
            if (copy.Text != null || !copy.Save(StorageText.Pieces(storage.Data)) || !copy.Flush())
            {
                error("nothing is removed: the copy " + file + " couldn't be written; try again");
                return;
            }
            storage.Drop(blocks);
            if (!storage.WriteNow()) error(NotOnDisk(storage));
            reply("removed " + what + ". " + file + " in this world's Mods folder still holds what was removed; " +
                "delete that file to get rid of it");
        }

        // ask: the line that does it, or null when it was typed.
        private static void CopyTo(Scheduler scheduler, PackStorage from, string to, string ask,
            Action<string> reply, Action<string> error)
        {
            var target = Open(scheduler, to, error);
            if (target == null) return;
            if (target.Data.World.Written || target.Data.People.Any(b => b.Written))
            {
                error(to + " already has saved data in this world");
                return;
            }
            if (ask != null)
            {
                reply("would copy the data of " + from.Pack + " to " + to + ". To do it: " + ask);
                return;
            }
            // The salt goes along: with it people are recognised under the new id.
            var data = from.Data;
            data.Pack = to;
            if (target.File.Save(StorageText.Pieces(data)) && target.File.Flush())
                reply("copied the data of " + from.Pack + " to " + to + "; " + from.Pack + "'s file stays");
            else error(NotOnDisk(target));
        }

        private static string NotOnDisk(PackStorage storage) =>
            storage.File.Trouble ?? storage.Pack + "'s data can't be written to the disk right now";

        /// <summary>The names of those who are here now, by their block.</summary>
        private static Dictionary<Block, string> Here(Scheduler scheduler, PackStorage storage)
        {
            var here = new Dictionary<Block, string>();
            foreach (var player in scheduler.Host.Players())
            {
                var block = storage.BlockHere(player.Id);
                if (block != null) here[block] = player.Name;
            }
            return here;
        }

        /// <summary>The first 6 digits of each one's hash, more when two are alike; null for a block without an id.</summary>
        private static Dictionary<Block, string> Codes(List<Block> people)
        {
            // The account's hash before a host PC's mark: a mark can move to another block.
            var hashes = people.ToDictionary(b => b, b =>
            {
                var id = b.Ids.FirstOrDefault(i => !Mark(i)) ?? b.Ids.FirstOrDefault();
                return id?.Substring(id.IndexOf(':') + 1);
            });
            return people.ToDictionary(b => b, b =>
            {
                var hash = hashes[b];
                if (hash == null) return null;
                int n = Math.Min(6, hash.Length);
                while (n < hash.Length && hashes.Values.Any(o => o != null && o != hash
                    && o.StartsWith(hash.Substring(0, n), StringComparison.Ordinal))) n++;
                return hash.Substring(0, n);
            });
        }

        private static bool Mark(string id) => id.StartsWith("pc:", StringComparison.Ordinal);

        private static bool Hosts(Block block) => block.Ids.Any(Mark);

        // A day nobody can read counts as today.
        private static double Age(string day) =>
            DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? (DateTime.Today - date).TotalDays : 0;

        private static string Count(int people) => people == 1 ? "1 person" : people + " people";

        private static string Size(int chars) =>
            chars < 1024 ? chars + " B"
            : chars < 1048576 ? (chars / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB"
            : (chars / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

        private static string Quoted(string key)
        {
            var b = new System.Text.StringBuilder();
            SavedValue.Quote(b, key);
            return b.ToString();
        }
    }
}
