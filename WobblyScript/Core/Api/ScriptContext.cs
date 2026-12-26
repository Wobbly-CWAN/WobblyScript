using System;
using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The running script pack a call comes from, as one module sees it.</summary>
    public sealed class ScriptContext
    {
        internal readonly PackRuntime Pack;
        private readonly ModuleDef module;
        private readonly Dictionary<Type, object> state = new Dictionary<Type, object>();
        private bool dropped, complained;

        internal ScriptContext(PackRuntime pack, ModuleDef module)
        {
            Pack = pack;
            this.module = module;
        }

        public string PackId => Pack.Info.Id;
        public string PackName => Pack.Name;

        /// <summary>
        /// Your module's own data for this pack, one per type, made on first use. It is dropped after
        /// <c>OnScriptStop</c>: later calls get a fresh object that isn't kept.
        /// </summary>
        public T State<T>() where T : class, new()
        {
            bool here = Pack.Scheduler.OnMainThread;
            if (here && !dropped)
            {
                if (!state.TryGetValue(typeof(T), out var kept)) state[typeof(T)] = kept = new T();
                return (T)kept;
            }
            if (!complained)
            {
                complained = true;
                module.Report?.Invoke("State of " + module.Name + " for " + PackId, new InvalidOperationException(
                    here ? "used after the pack stopped" : "only the game's main thread may use it"));
            }
            return new T();
        }

        internal void Drop()
        {
            dropped = true;
            state.Clear();
        }
    }
}
