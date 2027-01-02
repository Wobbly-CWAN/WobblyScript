using System;

namespace WobblyScript.Core
{
    /// <summary>The toolkit's switch between free roam and a game mode.</summary>
    internal interface IControl
    {
        /// <summary>False: it can't work in this game.</summary>
        bool Available { get; }
        /// <summary>Our hold is there and hasn't ended.</summary>
        bool Active { get; }
        bool Begin(ModeDecl mode, string pack);
        void Change(ModeDecl mode, string pack);
        void End();
        /// <summary>The mod that has control now, or null.</summary>
        string Holder { get; }
    }

    /// <summary>When to take the switch, move it on and let it go. Told every frame which mode has control.</summary>
    internal sealed class ModeHold
    {
        private readonly IControl control;
        private readonly Action<string> feed;
        private readonly Func<double> now;
        private string held;        // the key the hold is for, null without a hold
        private string tried;       // the key of the last Begin
        private double triedAt;
        private bool heard, toldHolder, toldFailed;

        public ModeHold(IControl control, Action<string> feed, Func<double> now)
        {
            this.control = control;
            this.feed = feed;
            this.now = now;
        }

        /// <summary>The switch changed: a refused Begin is worth another try.</summary>
        public void Heard() => heard = true;

        public void Want(ModeDecl mode, string pack)
        {
            if (mode == null)
            {
                tried = null;
                toldHolder = toldFailed = false;
                if (held == null) return;
                held = null;
                control.End();
                return;
            }
            var key = pack + ":" + mode.Id;
            if (control.Active)
            {
                if (key == held) return;
                held = key;
                control.Change(mode, pack);
                return;
            }
            if (held != null) held = tried = null;      // the toolkit ended our hold: at once again
            if (key == tried && !heard && now() - triedAt < Limits.ControlRetrySeconds) return;
            if (key != tried) toldHolder = toldFailed = false;
            tried = key;
            triedAt = now();
            heard = false;      // before the call: what changes during it counts
            if (control.Begin(mode, pack))
            {
                held = key;
                return;
            }
            var holder = control.Holder;
            if (holder != null)
            {
                if (!toldHolder) feed(mode.Name + " is running, but " + holder + " already has control. Its rules for cheats and disasters count.");
                toldHolder = true;
            }
            else if (!control.Available)
            {
                if (!toldFailed) feed(mode.Name + " is running, but cheats and disasters couldn't be turned off. The log says why.");
                toldFailed = true;
            }
        }
    }
}
