using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>A declared property, method or fact. One that was refused ignores these calls.</summary>
    public sealed class ScriptMember
    {
        private readonly ScriptModule module;
        private readonly ThingMember member;

        internal ScriptMember(ScriptModule module, ThingMember member)
        {
            this.module = module;
            this.member = member;
        }

        /// <summary>The thing's member still answers once the thing is gone.</summary>
        public ScriptMember WhenGone()
        {
            if (member == null) return this;
            if (member.Owner is PartDef)
                module.Complain(module.Name + "." + member.Owner.Name + "." + member.Name,
                    "a part's members can't be read once the thing is gone");
            else member.WhenGone = true;
            return this;
        }

        /// <summary>What to use instead of setting it, as in <c>use gate.door:open()</c>: the text a script gets.</summary>
        public ScriptMember Hint(string text)
        {
            if (member != null) member.Hint = text;
            return this;
        }
    }
}
