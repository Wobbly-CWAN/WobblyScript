using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WobblyScript.Core
{
    /// <summary>One property, method or event of a thing or a part, or one fact of a module.</summary>
    internal sealed class ThingMember
    {
        public string Name;
        /// <summary>The thing or part it belongs to; null for a module's fact.</summary>
        public MemberSet Owner;
        public bool IsMethod, IsEvent, WhenGone;
        /// <summary>For an event of a thing or part: <c>&lt;module&gt;/&lt;owner&gt;.&lt;event&gt;</c>, what its connections listen to.</summary>
        public string EventKey;
        public string Hint;
        /// <summary>The permission a method or a setter needs, or null.</summary>
        public string Needs;
        public Func<object, ScriptValue> Get;
        public Action<object, ScriptSet> Set;
        public Action<object> Reset;
        public Action<object, ScriptCall> Run;
        public bool CanSet => Set != null;
    }

    /// <summary>What a thing and a part have in common: a name and members, in the order declared.</summary>
    internal abstract class MemberSet
    {
        public readonly string Name;
        public readonly List<ThingMember> Members = new List<ThingMember>();
        private readonly Dictionary<string, ThingMember> byName = new Dictionary<string, ThingMember>(StringComparer.Ordinal);

        protected MemberSet(string name) { Name = name; }

        public ThingMember Find(string name) => name != null && byName.TryGetValue(name, out var m) ? m : null;

        public void Add(ThingMember m)
        {
            m.Owner = this;
            Members.Add(m);
            byName.Add(m.Name, m);
        }
    }

    internal sealed class PartDef : MemberSet
    {
        /// <summary>The kind of its parts as values that go to a module.</summary>
        public readonly PartKind Kind;

        public PartDef(string name) : base(name) { Kind = new PartKind(name); }
    }

    /// <summary>A part one sort of thing can have, and the mod's function that gives it, or null.</summary>
    internal sealed class ThingPart
    {
        public PartDef Part;
        public Func<object, object> Get;
    }

    internal sealed class ThingDef : MemberSet
    {
        public Func<object, string> Print;
        public Func<object, ScriptPosition?> Position;
        public readonly List<ThingPart> Parts = new List<ThingPart>();
        /// <summary>The members found by their path, "moved" or "door.is_open".</summary>
        public readonly Dictionary<string, ThingMember> Paths = new Dictionary<string, ThingMember>(StringComparer.Ordinal);
        /// <summary>What <c>gone</c> listens to, and what the log calls a slow <c>isValid</c>.</summary>
        public string GoneKey, ValidName;

        public ThingDef(string name) : base(name) { }

        public ThingPart Part(string name) => Parts.Find(p => p.Part.Name == name);

        /// <summary>What the member's getter and setter are given: the thing's object, or its part's, which can be null.</summary>
        public object On(ThingMember member, object item) => member.Owner is PartDef part ? Part(part.Name).Get(item) : item;

        /// <summary>One as errors and warnings name it: what the mod prints, else the sort's name.</summary>
        public string Shown(ScriptModule module, object item)
        {
            string text = null;
            try { text = Print?.Invoke(item); }
            catch (Exception e) { module.Report(Name + ".print", e); }
            return text == null ? Name : Texts.Cut(text, Limits.MaxPrintChars);
        }
    }

    /// <summary>
    /// The things, parts and facts of one module, and the rules their names follow. Every method that takes a name returns
    /// null when it is fine, else why it is refused.
    /// </summary>
    internal sealed class ThingTable
    {
        private static readonly Regex MemberName = new Regex("^[a-z][a-z0-9_]{0,31}\\z");

        /// <summary>Type words and values of core.</summary>
        private static readonly string[] Words =
        {
            "player", "player_data", "object", "position", "color", "task", "string", "number", "boolean", "table",
            "function", "any", "nil", "event", "connection", "part", "names",
        };

        private static readonly string[] BuiltIn = { "is_valid", "thing", "position", "distance_to", "gone" };

        public readonly List<ThingDef> Things = new List<ThingDef>();
        public readonly List<PartDef> Parts = new List<PartDef>();
        public readonly List<ThingMember> Facts = new List<ThingMember>();

        public PartDef Part(string name) => Parts.Find(p => p.Name == name);

        public ThingMember Fact(string name) => Facts.Find(f => f.Name == name);

        /// <summary>What the module's name belongs to already, as in "a thing"; null when it is free.</summary>
        public string Holds(string name)
        {
            if (Things.Any(t => t.Name == name)) return "a thing";
            if (Part(name) != null) return "a part";
            return Fact(name) != null ? "a fact" : null;
        }

        public static string Taken(string name, string by) => "the module already has " + name + ", " + by;

        public static string BadName(string name) =>
            name == null || !MemberName.IsMatch(name) ? "the name must match [a-z][a-z0-9_]{0,31}" : null;

        /// <summary>A new thing or part. <paramref name="function"/>: what the module's functions and events make of the name.</summary>
        public string Add(MemberSet set, string function)
        {
            var name = set.Name;
            var problem = BadName(name);
            if (problem != null) return problem;
            var part = set as PartDef;
            if (Words.Contains(name))
                return "a " + (part != null ? "part" : "thing") + " can't be called " + name + ": scripts have that already";
            if (part != null && BuiltIn.Contains(name)) return name + " is built in";
            var held = Holds(name) ?? function;
            if (held != null) return Taken(name, held);
            if (part != null)
            {
                var thing = Things.Find(t => t.Find(name) != null);
                if (thing != null) return thing.Name + " already has " + name;
                if (Parts.Count >= Limits.MaxParts) return "too many parts (max " + Limits.MaxParts + ")";
                Parts.Add(part);
            }
            else Things.Add((ThingDef)set);
            return null;
        }

        /// <summary>A new property, method or event of a thing or part.</summary>
        public string Add(MemberSet set, ThingMember member)
        {
            var name = member.Name;
            var problem = BadName(name);
            if (problem != null) return problem;
            if (BuiltIn.Contains(name)) return name + " is built in";
            if (set.Find(name) != null || set is ThingDef && Part(name) != null) return set.Name + " already has " + name;
            if (set.Members.Count >= Limits.MaxMembers) return "too many members (max " + Limits.MaxMembers + ")";
            set.Add(member);
            return null;
        }
    }
}
