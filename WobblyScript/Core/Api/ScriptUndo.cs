using System;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// What <see cref="ScriptCall.OnEnd(Action)"/> and <see cref="ScriptCall.Quota(string, int, out ScriptUndo)"/> hold until the add-on
    /// or game mode ends. Use it when the thing is gone before that; it then holds nothing any more.
    /// </summary>
    public sealed class ScriptUndo
    {
        internal static readonly ScriptUndo Nothing = new ScriptUndo();

        private readonly ScriptModule module;
        private readonly Scope scope;
        private readonly Action entry;
        private Action undo;
        /// <summary>Takes it out of the keyed ones when it is run or cancelled early.</summary>
        internal Action Forget;

        private ScriptUndo() { }

        internal ScriptUndo(ScriptModule module, Scope scope, Action undo)
        {
            this.module = module;
            this.scope = scope;
            this.undo = undo;
            entry = Fire;
            if (!scope.Ended) scope.ModuleUndos++;
            scope.OnEnd(entry);
        }

        /// <summary>Runs the undo now, once.</summary>
        public void Run()
        {
            if (Drop()) Fire();
        }

        /// <summary>Forgets the undo without running it.</summary>
        public void Cancel()
        {
            if (Drop()) undo = null;
        }

        private void Fire()
        {
            var action = undo;
            undo = null;
            action?.Invoke();
        }

        // While the scope ends, its list is being walked: the entry stays and finds nothing to do.
        private bool Drop()
        {
            if (undo == null || !module.OnMainThread()) return false;
            if (!scope.Ended && scope.Ends.Remove(entry)) scope.ModuleUndos--;
            Forget?.Invoke();
            return true;
        }
    }
}
