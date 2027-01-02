namespace WobblyScript.Core
{
    /// <summary>Which mode has control of the game now; no mode: free roam.</summary>
    internal sealed class ControlRule
    {
        private double until;
        public ModeDecl Mode { get; private set; }
        public string Pack { get; private set; }
        /// <summary>The last answer.</summary>
        public bool InControl => Mode != null;

        /// <summary>A mode that runs or waits takes control. A noted start only keeps it, never takes it.</summary>
        public void Update(ActiveMode active, WaitingStart waiting, bool noted, double now)
        {
            if (active != null) Take(active.Mode.Decl, active.Pack.Info.Id, now);
            else if (waiting != null) Take(waiting.Mode, waiting.PackId, now);
            else if (Mode == null) return;
            else if (noted) until = now + Limits.ControlGapSeconds;
            else if (now >= until) LetGo();
        }

        public void LetGo()
        {
            Mode = null;
            Pack = null;
        }

        private void Take(ModeDecl mode, string pack, double now)
        {
            Mode = mode;
            Pack = pack;
            until = now + Limits.ControlGapSeconds;
        }
    }
}
