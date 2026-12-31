using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// Who has set which property of a mod's thing. Each scope has at most one value per thing and property and the newest
    /// shows; when a scope ends its value goes: the next newest shows, or what was there before any script.
    /// </summary>
    internal sealed class PropertyHolds
    {
        private sealed class Entry
        {
            public Scope Scope;
            public ScriptValue Value;
            public Action Hook;
            /// <summary>The write whose setter made this change, or null: a door its lever moved goes back with the lever.</summary>
            public Write By;
            /// <summary>The write this value comes from.</summary>
            public Write From;
        }

        private sealed class Hold
        {
            /// <summary>The thing as core last saw it: a mod may make an equal object anew, and the old one is then no use.</summary>
            public HandleValue Item;
            /// <summary>What the getter gave before the first write; nil for a property with a reset.</summary>
            public ScriptValue Before;
            /// <summary>The part's object at the last write or read; for a thing's own property the item.</summary>
            public object Part;
            public readonly List<Entry> Entries = new List<Entry>();      // the newest last
        }

        /// <summary>A setter or a reset that runs now.</summary>
        private sealed class Write
        {
            public HandleValue Item;
            public ThingMember Member;
            /// <summary>Its thing was gone while it ran.</summary>
            public bool Forgotten;
            /// <summary>What its setter changed with it, in order; null for none.</summary>
            public List<(HandleValue Item, ThingMember Member)> Linked;
        }

        // A ThingMember belongs to one part or thing, so the part is in the key by itself.
        private readonly Dictionary<(HandleValue Item, ThingMember Member), Hold> holds =
            new Dictionary<(HandleValue, ThingMember), Hold>();
        private readonly Dictionary<PackRuntime, int> counts = new Dictionary<PackRuntime, int>();

        /// <summary>Whose setter or reset core is running now, the innermost last.</summary>
        private readonly List<Write> running = new List<Write>();

        private readonly Scheduler scheduler;
        private double swept = double.NegativeInfinity;

        public PropertyHolds(Scheduler scheduler) => this.scheduler = scheduler;

        /// <summary>How many setters and resets run now, one inside another.</summary>
        public int RunningCount => running.Count;

        /// <summary>Whether the setter or reset of this property of this one runs now.</summary>
        public bool IsRunning(HandleValue item, ThingMember member) =>
            running.Exists(w => w.Member == member && w.Item.Equals(item));

        /// <summary>
        /// Runs a setter or a reset: what it does to its own property is no change by hand. False when the thing was gone while
        /// it ran.
        /// </summary>
        public bool Running(HandleValue item, ThingMember member, Action run) => Running(new Write { Item = item, Member = member }, run);

        private bool Running(Write write, Action run)
        {
            running.Add(write);
            try { run(); }
            finally { running.RemoveAt(running.Count - 1); }
            return !write.Forgotten;
        }

        /// <summary>A script's write: the setter runs, and the value is held when the mod took it and the thing is still there.</summary>
        public void Apply(Scope scope, HandleValue item, ThingMember member, object on, ScriptValue before, ScriptValue value,
            ScriptSet set)
        {
            bool there;
            var by = running.Count == 0 ? null : running[running.Count - 1];
            var write = new Write { Item = item, Member = member };
            try { there = Running(write, () => member.Set(on, set)); }
            finally { set.Ended = true; }
            if (set.Problem != null || !there) return;
            if (by != null) (by.Linked ?? (by.Linked = new List<(HandleValue, ThingMember)>())).Add((item, member));
            Set(scope, item, member, on, before, value, by, write);
        }

        /// <summary>
        /// Somebody else changed the property: no script's value counts any more, and nothing is put back. The mod's code
        /// isn't called.
        /// </summary>
        public void ByHand(HandleValue item, ThingMember member)
        {
            var key = (item, member);
            if (IsRunning(item, member) || !holds.TryGetValue(key, out var hold)) return;
            DropAll(key, hold);
        }

        /// <summary>What was there before any script; false when nothing is held yet.</summary>
        public bool Before(HandleValue item, ThingMember member, out ScriptValue before)
        {
            bool held = holds.TryGetValue((item, member), out var hold);
            before = held ? hold.Before : ScriptValue.Nil;
            return held;
        }

        /// <summary>
        /// Before a write: what to put back once no script's value is left. Nil for a property with a reset.
        /// <paramref name="get"/> calls the getter, when nothing is held yet.
        /// </summary>
        public ScriptValue Old(ScriptModule module, HandleValue item, ThingMember member, string name, Func<ScriptValue> get)
        {
            if (Before(item, member, out var before) || member.Reset != null) return before;
            before = get();
            if (before.Type == ScriptValueType.Nil)
                module.Complain(name + " can't be put back", "its getter gave nil, which a setter never gets: give it a reset");
            return before;
        }

        /// <summary>A script read the property from this object.</summary>
        public void Saw(HandleValue item, ThingMember member, object on)
        {
            if (holds.Count == 0 || !member.CanSet || !holds.TryGetValue((item, member), out var hold)) return;
            hold.Item = item;
            hold.Part = on;
        }

        /// <summary>Before a write: stops the script when its pack can't hold one more.</summary>
        public void Room(Scope scope, HandleValue item, ThingMember member)
        {
            if (holds.TryGetValue((item, member), out var hold) && hold.Entries.Any(e => e.Scope == scope)) return;
            var pack = scope.Pack;
            if (Count(pack) < Limits.MaxHolds) return;
            // It asks the mods about every held thing: at most once a second, as for the connections.
            double now = pack.Host.RealTime;
            if (now - swept >= Limits.HandleSweepSeconds)
            {
                swept = now;
                DropGone();
            }
            if (Count(pack) >= Limits.MaxHolds)
                throw new ScriptRuntimeException("too many changed things (max " + Limits.MaxHolds + ")");
        }

        /// <summary>The setter took the value. <paramref name="before"/> counts only when nothing is held.</summary>
        private void Set(Scope scope, HandleValue item, ThingMember member, object part, ScriptValue before, ScriptValue value,
            Write by, Write from)
        {
            if (!holds.TryGetValue((item, member), out var hold)) holds[(item, member)] = hold = new Hold { Before = before };
            hold.Item = item;
            hold.Part = part;
            int i = hold.Entries.FindIndex(e => e.Scope == scope);
            if (i >= 0)
            {
                var moved = hold.Entries[i];
                hold.Entries.RemoveAt(i);
                var old = moved.From;
                moved.Value = value;
                moved.By = by;
                moved.From = from;
                hold.Entries.Add(moved);
                Carry(scope, old, from);
                return;
            }
            var entry = new Entry { Scope = scope, Value = value, By = by, From = from, Hook = () => TakeBack(scope, item, member) };
            hold.Entries.Add(entry);
            counts[scope.Pack] = Count(scope.Pack) + 1;
            scope.OnEnd(entry.Hook);        // on an ended scope it takes the value back at once
        }

        // The newer write takes over what the older one had changed along with it: a setter needn't write an unchanged thing
        // again for it to go back with this one. What the newer write changed itself, or somebody set since, has another By.
        private void Carry(Scope scope, Write old, Write from)
        {
            if (old.Linked == null) return;
            var carried = new List<(HandleValue Item, ThingMember Member)>();
            foreach (var linked in old.Linked)
            {
                var entry = EntryOf(scope, linked.Item, linked.Member);
                if (entry?.By != old) continue;
                entry.By = from;
                carried.Add(linked);
            }
            if (from.Linked == null) from.Linked = carried;
            else from.Linked.InsertRange(0, carried);
        }

        /// <summary>A script gave nil: its value goes, and with it what the setter had changed along with it.</summary>
        public void Release(Scope scope, HandleValue item, ThingMember member)
        {
            var from = EntryOf(scope, item, member)?.From;
            TakeBack(scope, item, member);
            if (from?.Linked == null) return;
            for (int i = from.Linked.Count - 1; i >= 0; i--)
            {
                var linked = from.Linked[i];
                // Not when something else changed it since.
                if (EntryOf(scope, linked.Item, linked.Member)?.By == from) Release(scope, linked.Item, linked.Member);
            }
        }

        private Entry EntryOf(Scope scope, HandleValue item, ThingMember member) =>
            holds.TryGetValue((item, member), out var hold) ? hold.Entries.Find(e => e.Scope == scope) : null;

        /// <summary>The scope's value goes. Nothing happens when it has none.</summary>
        public void TakeBack(Scope scope, HandleValue item, ThingMember member)
        {
            if (!holds.TryGetValue((item, member), out var hold)) return;
            int i = hold.Entries.FindIndex(e => e.Scope == scope);
            if (i < 0) return;
            bool newest = i == hold.Entries.Count - 1;
            Drop(hold, i);
            if (hold.Entries.Count == 0) holds.Remove((item, member));
            if (newest) Show(scope.Pack, member, hold);
        }

        /// <summary>
        /// The thing is gone: every value set on it or on a part of it is forgotten. No setter and no reset runs.
        /// </summary>
        public void Forget(HandleValue item)
        {
            // Ahead of the rest: what a setter of it is writing right now isn't held either.
            foreach (var write in running)
                if (write.Item.Equals(item)) write.Forgotten = true;
            if (holds.Count == 0 || !(item.Kind is IThingKind kind)) return;
            // By what is declared, not by going through all holds: a map can lose thousands of things at once.
            Forget(item, kind.Thing);
            foreach (var part in kind.Thing.Parts) Forget(item, part.Part);
        }

        private void Forget(HandleValue item, MemberSet set)
        {
            foreach (var member in set.Members)
            {
                if (member.CanSet && holds.TryGetValue((item, member), out var hold)) DropAll((item, member), hold);
            }
        }

        private void DropAll((HandleValue, ThingMember) key, Hold hold)
        {
            while (hold.Entries.Count > 0) Drop(hold, hold.Entries.Count - 1);
            holds.Remove(key);
        }

        private int Count(PackRuntime pack) => counts.TryGetValue(pack, out int n) ? n : 0;

        // A scope that is ending walks its list: the hook stays there and finds nothing to do.
        private void Drop(Hold hold, int i)
        {
            var entry = hold.Entries[i];
            hold.Entries.RemoveAt(i);
            counts[entry.Scope.Pack]--;
            if (!entry.Scope.Ended) entry.Scope.Ends.Remove(entry.Hook);
        }

        private void DropGone()
        {
            foreach (var pair in holds.ToList())
            {
                var hold = pair.Value;
                if (hold.Item.Kind.IsValid(hold.Item.Item)) continue;
                while (hold.Entries.Count > 0) Drop(hold, hold.Entries.Count - 1);
                holds.Remove(pair.Key);
            }
        }

        // pack: whose mode or code ended. What goes wrong here is the mod's, and the other undos go on.
        private void Show(PackRuntime pack, ThingMember member, Hold hold)
        {
            var caller = scheduler.Enter(null, true);
            var item = hold.Item;
            var kind = (IThingKind)item.Kind;
            var module = kind.Module;
            var what = member.Owner.Name + "." + member.Name;
            long began = pack.Clock.Ticks();
            try
            {
                // Null: the thing isn't valid or hasn't the part now.
                object on = null;
                if (kind.IsValid(item.Item))
                {
                    try { on = kind.Thing.On(member, item.Item); }
                    catch (Exception e) { module.Report(what + " put back", e); }
                }
                if (on != null) hold.Part = on;
                bool empty = hold.Entries.Count == 0;
                if (on != null && (!empty || member.Reset == null))
                {
                    var value = empty ? hold.Before : hold.Entries[hold.Entries.Count - 1].Value;
                    var set = new ScriptSet(module, pack, what, value, null, putBack: true);
                    try { Running(item, member, () => member.Set(on, set)); }
                    finally { set.Ended = true; }
                    if (set.Problem != null) module.Report(what + " put back", new InvalidOperationException(set.Problem));
                }
                else if (member.Reset != null) Running(item, member, () => member.Reset(on ?? hold.Part));      // away, it can come back and must not bring the ended value
            }
            catch (Exception e) { module.Report(what + " put back", e); }
            finally
            {
                PlayerActions.Excuse(pack, began);
                scheduler.Leave(caller);
            }
        }

        public void Clear()
        {
            holds.Clear();
            counts.Clear();
            swept = double.NegativeInfinity;
        }
    }
}
