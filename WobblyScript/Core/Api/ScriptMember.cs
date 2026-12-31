using System.Linq;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>A declared function, property, method, event or fact. One that was refused ignores these calls.</summary>
    public sealed class ScriptMember
    {
        private readonly ScriptModule module;
        private readonly ThingMember member;     // null for a module's function and for one that was refused
        private readonly ModuleFn fn;
        private readonly string function;

        internal ScriptMember(ScriptModule module, ThingMember member)
        {
            this.module = module;
            this.member = member;
        }

        internal ScriptMember(ScriptModule module, string function, ModuleFn fn) : this(module, null)
        {
            this.function = function;
            this.fn = fn;
        }

        /// <summary>
        /// Calling the function or method, or setting the property, then needs a permission that you declared with
        /// <see cref="ScriptModule.Permission"/>. Without the host's OK for it a call answers <c>false, "not allowed"</c> and
        /// your code doesn't run, and setting is an error. Reading a property, setting it to nil, and
        /// <see cref="ScriptThing{T}.SetByScript"/> need nothing.
        /// </summary>
        public ScriptMember Needs(string permission)
        {
            if (fn != null) fn.Needs = Needed(function, permission, fn.Needs);
            else if (member != null)
            {
                var name = member.Owner == null ? member.Name : member.Owner.Name + "." + member.Name;
                if (member.IsMethod || member.CanSet) member.Needs = Needed(name, permission, member.Needs);
                else module.Complain(module.Name + "." + name,
                    "only a function, a method or a property that can be set can need something");
            }
            return this;
        }

        // A name that wasn't declared is kept too: a typo then closes the call instead of opening it.
        private string Needed(string name, string permission, string before)
        {
            var what = module.Name + "." + name;
            if (before != null) module.Complain(what, "it needs " + before + " already");
            if (module.Def.Permissions.All(p => p.Name != permission))
                module.Complain(what, permission + " isn't declared: call Permission first");
            return permission;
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
