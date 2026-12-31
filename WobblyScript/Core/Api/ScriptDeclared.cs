using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>What a module has declared, in the order declared: for a mod's own test of its docs.</summary>
    public sealed class ScriptDeclared
    {
        public sealed class Member
        {
            internal Member(ThingMember m)
            {
                Name = m.Name;
                CanSet = m.CanSet;
                HasReset = m.Reset != null;
                WhenGone = m.WhenGone;
                Hint = m.Hint;
                IsMethod = m.IsMethod;
            }

            public string Name { get; }
            public bool CanSet { get; }
            /// <summary>It was given a reset, which core calls once no script's value is left.</summary>
            public bool HasReset { get; }
            public bool WhenGone { get; }
            public string Hint { get; }
            public bool IsMethod { get; }
        }

        public sealed class Need
        {
            internal Need(string path, string permission)
            {
                Path = path;
                Permission = permission;
            }

            /// <summary><c>kick</c> for a function, <c>door.open</c> for a method or property of a thing or part.</summary>
            public string Path { get; }
            public string Permission { get; }
        }

        public sealed class Permission
        {
            internal Permission(string name, string label)
            {
                Name = name;
                Label = label;
            }

            public string Name { get; }
            public string Label { get; }
        }

        public sealed class PartInfo
        {
            internal PartInfo(PartDef part)
            {
                Name = part.Name;
                Members = MembersOf(part);
                Events = EventsOf(part);
            }

            public string Name { get; }
            public IReadOnlyList<Member> Members { get; }
            public IReadOnlyList<string> Events { get; }
        }

        public sealed class ThingInfo
        {
            internal ThingInfo(ThingDef thing)
            {
                Name = thing.Name;
                Members = MembersOf(thing);
                Events = EventsOf(thing);
                Parts = thing.Parts.Select(p => p.Part.Name).ToList();
                HasPosition = thing.Position != null;
            }

            public string Name { get; }
            public IReadOnlyList<Member> Members { get; }
            public IReadOnlyList<string> Events { get; }
            public IReadOnlyList<string> Parts { get; }
            public bool HasPosition { get; }
        }

        internal ScriptDeclared(ModuleDef def)
        {
            Name = def?.Name;
            Major = def?.Major ?? 0;
            Grant = def?.Grant;
            Functions = def == null ? new List<string>() : def.Functions.Keys.Concat(def.Lua.Select(f => f.Name)).ToList();
            Events = def == null ? new List<string>() : def.Events.ToList();
            var things = def?.Things ?? new ThingTable();
            Facts = things.Facts.Select(f => new Member(f)).ToList();
            Things = things.Things.Select(t => new ThingInfo(t)).ToList();
            Parts = things.Parts.Select(p => new PartInfo(p)).ToList();
            var functions = def?.Functions.Where(f => f.Value.Needs != null).Select(f => new Need(f.Key, f.Value.Needs))
                ?? Enumerable.Empty<Need>();
            Needs = functions.Concat(things.Things.Concat<MemberSet>(things.Parts).SelectMany(set => set.Members
                .Where(m => m.Needs != null).Select(m => new Need(set.Name + "." + m.Name, m.Needs)))).ToList();
            Permissions = def == null ? new List<Permission>() : def.Permissions.Select(p => new Permission(p.Name, p.Label)).ToList();
        }

        public string Name { get; }
        public int Major { get; }
        public string Grant { get; }
        /// <summary>The C# functions, then the Lua ones.</summary>
        public IReadOnlyList<string> Functions { get; }
        public IReadOnlyList<string> Events { get; }
        public IReadOnlyList<Member> Facts { get; }
        public IReadOnlyList<ThingInfo> Things { get; }
        public IReadOnlyList<PartInfo> Parts { get; }
        /// <summary>What needs a permission of its own: functions first, then things, then parts.</summary>
        public IReadOnlyList<Need> Needs { get; }
        public IReadOnlyList<Permission> Permissions { get; }

        private static IReadOnlyList<Member> MembersOf(MemberSet set) =>
            set.Members.Where(m => !m.IsEvent).Select(m => new Member(m)).ToList();

        private static IReadOnlyList<string> EventsOf(MemberSet set) =>
            set.Members.Where(m => m.IsEvent).Select(m => m.Name).ToList();
    }
}
