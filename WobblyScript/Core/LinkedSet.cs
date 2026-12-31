using System;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// A change that follows from a script's call, such as a door its press opens: held for the script's mode or pack like a
    /// value it set itself. What goes wrong leaves this one change out; the mod's call goes on.
    /// </summary>
    internal static class LinkedSet
    {
        public static void Run(Scheduler scheduler, ScriptModule module, ThingDef def, HandleValue item, ThingMember member,
            ScriptValue value)
        {
            var scope = scheduler.Caller;
            var pack = scope.Pack;
            var holds = scheduler.Holds;
            var name = member.Owner.Name + "." + member.Name;
            // The call itself ended its mode or pack: the value would go back at once.
            if (scope.Ended) return;
            if (value.Type == ScriptValueType.Nil)
            {
                holds.TakeBack(scope, item, member);
                return;
            }
            object on;
            try { on = item.Kind.IsValid(item.Item) ? def.On(member, item.Item) : null; }
            catch (Exception e)
            {
                module.Report(name, e);
                return;
            }
            if (on == null) return;

            string Named() => def.Shown(module, item.Item) + " " + name;
            if (holds.IsRunning(item, member))
            {
                pack.WarnAtLine(Named() + ": left out, this change set itself off in a circle");
                return;
            }
            if (holds.RunningCount >= Limits.MaxLinkDepth)
            {
                pack.WarnAtLine(Named() + ": left out, more than " + Limits.MaxLinkDepth + " changes set each other off");
                return;
            }
            if (++scheduler.LinkedSets > Limits.MaxLinkedSets)
            {
                pack.WarnAtLine(name + ": left out, one call changed more than " + Limits.MaxLinkedSets + " things");
                return;
            }
            try { holds.Room(scope, item, member); }
            catch (ScriptRuntimeException e)
            {
                pack.WarnAtLine(def.Shown(module, item.Item) + " " + e.Message);
                return;
            }

            ScriptValue before;
            try { before = holds.Old(module, item, member, name, () => member.Get(on)); }
            catch (Exception e)
            {
                module.Report(name, e);
                return;
            }
            var set = new ScriptSet(module, pack, name, value, pack.CurrentActor);
            try { holds.Apply(scope, item, member, on, before, value, set); }
            // A setter that refused and threw on top of it has said what the script should hear.
            catch (Exception e)
            {
                if (set.Problem == null) module.Report(name, e);
            }
            finally { set.TellWarnings(); }
            if (set.Problem != null) pack.WarnAtLine(def.Shown(module, item.Item) + " " + set.Problem);
        }
    }
}
