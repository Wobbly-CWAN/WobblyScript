using System;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// A Lua function a script passed to a module. It belongs to that pack, and to the add-on or game mode that passed it.
    /// </summary>
    public sealed class ScriptFunction
    {
        internal readonly PackRuntime Pack;
        internal readonly DynValue Fn;
        private readonly Scope scope;
        private readonly uint? actor;
        private readonly bool fromRemote;
        private readonly uint? about;
        private readonly string what;
        private readonly ModuleDef def;

        internal ScriptFunction(CallCtx c, DynValue fn)
        {
            Pack = c.Pack;
            Fn = fn;
            scope = c.Scope;
            actor = c.Pack.CurrentActor;
            fromRemote = c.Pack.FromRemote;
            about = c.Pack.CurrentAbout;
            what = c.Name + " callback" + CoreApi.Where(c);
            def = c.Def;
        }

        /// <summary>Whether <see cref="Call"/> still reaches the script.</summary>
        public bool Alive => OnMainThread() && !scope.Ended && Pack.Live;

        /// <summary>
        /// Queues the call; the script runs it later, never inside this method. <see cref="ScriptCallResult.Stopped"/> once
        /// the add-on, mode or pack that passed the function is gone; <see cref="ScriptCallResult.Busy"/> when the
        /// pack has too much waiting; <see cref="ScriptCallResult.Refused"/> when an argument can't be passed (logged), so
        /// that trying again is no use. Only Queued means it was queued.
        /// </summary>
        public ScriptCallResult Call(params ScriptValue[] args)
        {
            if (!Alive) return ScriptCallResult.Stopped;
            if (Pack.Queue.Capped >= Limits.MaxQueue) return ScriptCallResult.Busy;
            DynValue[] converted;
            try { converted = Values.Queued(Pack, what, args ?? new ScriptValue[0]); }
            catch (InvalidOperationException e)
            {
                def.Report?.Invoke(what, e);
                return ScriptCallResult.Refused;
            }
            catch (InterpreterException e)
            {
                Pack.Scheduler.Once.Log(LogLevel.Warning, Pack.Info.Id + " " + what, e.Message, "[" + Pack.Info.Id + "] " + what + " not queued: " + e.Message);
                return ScriptCallResult.Refused;
            }
            Pack.Scheduler.Enqueue(new WorkItem { Pack = Pack, Scope = scope, Fn = Fn, Args = converted, What = what, Actor = actor, FromRemote = fromRemote, About = about,
                Chain = Pack.Scheduler.Running?.Chain ?? 0 });
            return ScriptCallResult.Queued;
        }

        private bool OnMainThread()
        {
            if (Pack.Scheduler.OnMainThread) return true;
            def.Report?.Invoke(what + " used from another thread", new InvalidOperationException("only the game's main thread may use it"));
            return false;
        }
    }
}
