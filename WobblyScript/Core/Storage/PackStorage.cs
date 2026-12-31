using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WobblyScript.Core
{
    /// <summary>One pack's saved data in one world.</summary>
    internal sealed class PackStorage
    {
        public readonly string Pack;

        private readonly Storages storages;
        private readonly Scheduler scheduler;
        private readonly IWorldFile file;
        private readonly double openedAt;
        private StoredPack data;        // null until Ready
        private readonly Dictionary<uint, Block> of = new Dictionary<uint, Block>();
        /// <summary>Blocks of people we wouldn't recognise again: never written.</summary>
        private readonly HashSet<Block> passing = new HashSet<Block>();
        /// <summary>Blocks of players on the host's PC that still have to get this PC's mark.</summary>
        private readonly Dictionary<Block, string> marks = new Dictionary<Block, string>();
        private bool persistent, dirty, closed, troubled;
        private double dirtySince, retryAt;
        private int chars;

        public PackStorage(Storages storages, Scheduler scheduler, string pack)
        {
            this.storages = storages;
            this.scheduler = scheduler;
            Pack = pack;
            file = Host.WorldFile("storage." + pack);
            openedAt = Host.RealTime;
        }

        private IHost Host => scheduler.Host;
        private static string Today => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public IWorldFile File => file;
        /// <summary>False: the file is never written. Not before <see cref="Ready"/>, as all below.</summary>
        public bool Persistent => persistent;
        public StoredPack Data => data;
        /// <summary>The world's values. Not before <see cref="Ready"/>, as all below.</summary>
        public Block World => data.World;

        /// <returns>False while the pack has to wait for its file.</returns>
        public bool Ready()
        {
            if (data != null) return true;
            if (file != null && !file.IsLoaded && Host.RealTime - openedAt < Limits.StorageReadySeconds) return false;
            Open();
            return true;
        }

        // A file that isn't loaded is never taken for an empty one: then nothing is written for as long as the pack runs.
        private void Open()
        {
            StoredPack stored = null;
            if (file != null && file.IsLoaded && file.CanSave)
            {
                var text = file.Text;
                if (text == null) stored = new StoredPack { Pack = Pack, Salt = Guid.NewGuid().ToString("N") };
                else stored = Read(text);
            }
            if (file != null && !file.IsLoaded)
            {
                var unloaded = Pack + "'s saved data didn't load; nothing is saved in this world";
                storages.Say("not loaded " + Pack, unloaded, unloaded);
            }
            persistent = stored != null;
            data = stored ?? new StoredPack { Pack = Pack };
            chars = data.World.Chars + data.People.Sum(b => b.Chars);
        }

        private StoredPack Read(string text)
        {
            var stored = StorageText.Read(text, Pack);
            if (stored.Foreign)
            {
                var foreign = Pack + "'s data file belongs to another pack; nothing is saved in this world";
                storages.Say("foreign " + Pack, foreign, foreign);
                return null;
            }
            if (stored.WrongCount) storages.Say("count " + Pack, Pack + "'s data file doesn't have the number of blocks it says", null);
            if (stored.World.Unreadable)
            {
                var unreadable = Pack + "'s saved values of the world can't be read; they stay in the file, and storage isn't saved";
                storages.Say("world " + Pack, unreadable, unreadable);
            }
            for (int i = 0; i < stored.People.Count; i++)
                if (stored.People[i].Unreadable)
                {
                    var unreadable = Pack + "'s saved values of one person can't be read; they stay in the file, and that person starts new";
                    storages.Say("person " + i + " " + Pack, unreadable + " (person block " + (i + 1) + ")", unreadable);
                }
            return stored;
        }

        // ---- who has which block

        public Block BlockOf(uint id) => Find(id, true);

        // make: false to look only, as for the day somebody was here, which is noted without a script asking.
        private Block Find(uint id, bool make)
        {
            if (of.TryGetValue(id, out var block)) return block;
            if (!persistent) return make ? of[id] = Passing() : null;

            var account = make ? scheduler.People.Settle(id) : scheduler.People.Of(id);
            string mine = Mine(account), mark = Mark(account);
            block = Lookup(account.Kind, mine, mark);
            bool adds = block != null && mine != null && !block.Ids.Contains(mine);
            if (block != null && Taken(block, id, account.Connection))
            {
                if (!make) return null;
                storages.Say("seats " + Pack, Pack + ": two players of one PC can't be told apart; the second one's data isn't saved", null);
                return of[id] = Passing();
            }
            if (block == null)
            {
                if (!make) return null;
                if (mine == null && mark == null) return of[id] = Passing();
                data.People.Add(block = new Block { Day = Today });
                block.Ids.Add(mine ?? mark);
            }
            of[id] = block;
            if (adds)
            {
                block.Ids.Add(mine);
                Rewrite(block);
            }
            if (block.Day != Today)
            {
                block.Day = Today;
                Rewrite(block);
            }
            if (mark != null)
            {
                marks[block] = mark;
                Claim(block);
            }
            return block;
        }

        private string Mine(Account account) =>
            account.Kind == null ? null : account.Kind + ":" + Hash(account.Kind, account.Key, account.Seat);

        private string Mark(Account account) => account.Local ? "pc:" + Hash("pc", Host.PcKey, account.Seat) : null;

        // Their own block, or on the host's PC the one with its mark. Another account of this kind has its own data.
        private Block Lookup(string kind, string mine, string mark)
        {
            var block = mine == null ? null : Readable(mine);
            if (block != null || mark == null) return block;
            var marked = Readable(mark);
            return marked != null && (mine == null || !marked.Ids.Any(i => i.StartsWith(kind + ":", StringComparison.Ordinal)))
                ? marked : null;
        }

        /// <summary>The block of a player who is here, or null. Only looks.</summary>
        public Block BlockHere(uint id)
        {
            if (of.TryGetValue(id, out var block)) return block;
            scheduler.People.See(id);
            var account = scheduler.People.Of(id);
            return Lookup(account.Kind, Mine(account), Mark(account));
        }

        private Block Passing()
        {
            var block = new Block();
            passing.Add(block);
            return block;
        }

        private Block Readable(string id) => data.People.FirstOrDefault(b => !b.Unreadable && b.Ids.Contains(id));

        // By somebody else who is here, on the same connection. On another one it's who they were before, still going away.
        private bool Taken(Block block, uint id, uint connection) =>
            Host.PlayerById(id).HasValue && of.Any(e => e.Value == block && e.Key != id
                && scheduler.People.Of(e.Key).Connection == connection && Host.PlayerById(e.Key).HasValue);

        // Once the block has a value it is the one of this PC's seat, and no other is.
        private void Claim(Block block)
        {
            if (block.Values.Count == 0 || !marks.TryGetValue(block, out var mark)) return;
            marks.Remove(block);
            if (!block.Ids.Contains(mark))
            {
                block.Ids.Add(mark);
                Changed(block);
            }
            foreach (var other in data.People)
                if (other != block && !other.Unreadable && other.Ids.Remove(mark)) Rewrite(other);
        }

        private string Hash(string kind, string key, int seat)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(data.Salt + "|" + kind + "|" + key + "|" + seat.ToString(CultureInfo.InvariantCulture)));
                return BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant();
            }
        }

        // ---- values

        /// <summary>Whether what is set in this block is written to the file.</summary>
        public bool Saved(Block block) => persistent && !block.Unreadable && !passing.Contains(block);

        /// <returns>False when the person or the pack would have too much.</returns>
        public bool Set(Block block, string key, string json)
        {
            int more = block.Values.TryGetValue(key, out var old) ? json.Length - old.Length : key.Length + json.Length;
            if (more > 0 && (block != data.World && block.Chars + more > Limits.StoredPersonChars || chars + more > Limits.StoredPackChars))
                return false;
            block.Values[key] = json;
            block.Chars += more;
            chars += more;
            Changed(block);
            Claim(block);
            if (Saved(block)) WarnWhenFull(block);
            return true;
        }

        public bool Remove(Block block, string key)
        {
            if (!block.Values.TryGetValue(key, out var old)) return false;
            block.Values.Remove(key);
            block.Chars -= key.Length + old.Length;
            chars -= key.Length + old.Length;
            Changed(block);
            return true;
        }

        /// <summary>
        /// Removes what these blocks hold, unreadable lines too. A readable block stays where it is: somebody may be using it.
        /// </summary>
        public void Drop(IEnumerable<Block> blocks)
        {
            foreach (var block in blocks)
            {
                chars -= block.Chars;
                // Nobody has an unreadable block of a person, and emptied it would hide their new one.
                if (block.Unreadable) data.People.Remove(block);
                block.Values.Clear();
                block.Chars = 0;
                block.Unreadable = false;
                block.Text = null;
            }
            dirty = true;
            dirtySince = Host.RealTime;
        }

        /// <returns>Whether all changes are on disk now.</returns>
        public bool WriteNow()
        {
            HandOver();
            return !dirty && file.Flush();
        }

        private void WarnWhenFull(Block block)
        {
            if (chars >= Limits.StoredPackChars * Limits.StoredWarnShare)
            {
                var text = Pack + " has stored " + (chars / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " of " +
                    Limits.StoredPackChars / 1048576 + " MB in this world. \"ws data " + Pack +
                    " prune 90\" removes people who weren't here for 90 days";
                storages.Say("full " + Pack, text, text);
            }
            if (block != data.World && block.Chars >= Limits.StoredPersonChars * Limits.StoredWarnShare)
            {
                var text = Pack + " has stored " + block.Chars / 1024 + " of " + Limits.StoredPersonChars / 1024 + " KB for one person";
                storages.Say("full person " + Pack, text, text);
            }
        }

        // ---- writing

        // A change of who a block belongs to, or of its day, matters only for a block that is in the file.
        private void Rewrite(Block block)
        {
            if (block.Values.Count > 0) Changed(block);
        }

        private void Changed(Block block)
        {
            // An unreadable block keeps its text.
            if (!Saved(block)) return;
            block.Text = null;
            if (dirty) return;
            dirty = true;
            dirtySince = Host.RealTime;
        }

        /// <summary>Every frame: hands the changes over when they are old enough. Bigger files less often.</summary>
        public void Write()
        {
            double wait = chars > 1048576 ? 30 : chars > 262144 ? 10 : 1;
            if (dirty && Host.RealTime >= retryAt && Host.RealTime - dirtySince >= wait) HandOver();
        }

        public void HandOver()
        {
            if (closed || !dirty) return;
            if (file.Save(StorageText.Pieces(data)))
            {
                dirty = false;
                return;
            }
            retryAt = Host.RealTime + 5;
            storages.Say("save " + Pack, Pack + "'s data wasn't taken for writing; it's tried again", null);
        }

        /// <summary>The pack stopped. Nothing is written after this: by then the file can be another world's.</summary>
        public void Close()
        {
            HandOver();
            closed = true;
        }

        /// <summary>Once a second: what the toolkit says about the file, and who is here today.</summary>
        public void Look()
        {
            if (closed || data == null) return;
            var trouble = file?.Trouble;
            if (trouble != null) troubled |= storages.Say(trouble, trouble, trouble);
            else if (troubled)
            {
                troubled = false;
                var text = Pack + "'s data is saved again";
                Host.Log(LogLevel.Info, text);
                Host.Feed(text);
            }
            var here = scheduler.Diff?.Known;
            if (here == null) return;
            foreach (var id in here.Keys)
                if (scheduler.People.Of(id).Kind != null) Find(id, false);
        }
    }
}
