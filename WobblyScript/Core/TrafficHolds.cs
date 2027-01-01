using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// <c>world.set_traffic</c>: which scopes want the game's traffic off. It's off while there is one, and a scope's wish ends
    /// with the scope.
    /// </summary>
    internal sealed class TrafficHolds
    {
        private readonly Scheduler scheduler;
        private readonly HashSet<Scope> holders = new HashSet<Scope>();
        /// <summary>The scopes that have their OnEnd already: one that takes its wish back and asks again needs no second one.</summary>
        private readonly HashSet<Scope> undone = new HashSet<Scope>();
        private double nextLook;
        public TrafficHolds(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        public DynValue Set(CallCtx c)
        {
            if (c.Args[0].Type != DataType.Boolean)
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (boolean expected)");
            bool on = c.Args[0].Boolean;
            if (!Host.IsAuthority) return No(Reasons.NotHost);
            var scope = c.Scope;
            if (scope.Ended) return No(Reasons.Stopped);
            var pack = c.Pack;
            long began = pack.Clock.Ticks();
            try
            {
                if (on) Drop(scope);
                else
                {
                    if (!Host.SetTraffic(false)) return No(Reasons.NotNow);
                    nextLook = Host.RealTime + Limits.TrafficLookSeconds;      // that was a look
                    holders.Add(scope);
                    if (undone.Add(scope))
                        scope.OnEnd(() =>
                        {
                            undone.Remove(scope);
                            Drop(scope);
                        });
                }
                return DynValue.True;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        // The last one out brings the traffic back.
        private void Drop(Scope scope)
        {
            if (holders.Remove(scope) && holders.Count == 0 && Host.IsAuthority) Host.SetTraffic(true);
        }

        /// <summary>While it's off, once in a while again: a car that was on its way, one whose passenger got out, a new world's
        /// traffic.</summary>
        public void Tick()
        {
            if (holders.Count == 0 || Host.RealTime < nextLook) return;
            nextLook = Host.RealTime + Limits.TrafficLookSeconds;
            if (Host.IsAuthority) Host.SetTraffic(false);
        }

        public void Clear()
        {
            holders.Clear();
            undone.Clear();
        }
    }
}
