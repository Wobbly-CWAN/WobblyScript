using System;

namespace WobblyScript.Core
{
    internal struct NetState
    {
        /// <summary>True offline too.</summary>
        public bool InSession;
        public bool Authority;
        public bool Offline;
        /// <summary>The toolkit's <c>ModHostSetup.IsCustomSession</c>.</summary>
        public bool CustomWindow;
    }

    internal enum FlowAction { None, Start, Stop }

    /// <summary>When the packs start and stop, from what the network and the world do.</summary>
    internal sealed class SessionFlow
    {
        /// <summary>Of the last <see cref="Update"/>; null = unknown.</summary>
        public SessionKind? Kind { get; private set; }
        /// <summary>What the packs were started as.</summary>
        public SessionKind RunningAs { get; private set; }
        /// <summary>Packs are on in this world; false again after a Stop.</summary>
        public bool Started { get; private set; }
        /// <summary>This is the custom session's first started world.</summary>
        public bool FirstWorld { get; private set; }
        public string StopReason { get; private set; }
        /// <summary>Nothing more starts in this world.</summary>
        public bool Blocked => blocked;
        /// <summary>The main menu loaded, or this PC became a client.</summary>
        public Action SessionEnded;

        private bool world;
        private bool blocked;       // nothing more starts in this world
        private bool latched;       // this session was a custom game
        private bool wasClient;
        private int customWorlds;

        public void WorldLoaded(bool mainMenu)
        {
            world = !mainMenu;
            if (!mainMenu) return;
            latched = false;
            customWorlds = 0;
            SessionEnded?.Invoke();
        }

        public void WorldUnloading()
        {
            world = false;
            Started = blocked = false;
        }

        public FlowAction Update(NetState s, bool settingsLoaded)
        {
            bool client = s.InSession && !s.Authority;
            if (client && !wasClient)
            {
                latched = false;
                customWorlds = 0;
                SessionEnded?.Invoke();
            }
            wasClient = client;

            // The toolkit forgets the window's session on any other Play, so the session stays latched.
            bool custom = s.CustomWindow || latched;
            if (client) Kind = SessionKind.Vanilla;
            else if (s.Offline && !custom) Kind = SessionKind.Offline;
            else if (s.InSession && !s.Offline) Kind = custom ? SessionKind.CustomGame : SessionKind.Vanilla;
            else Kind = null;

            if (!world) return FlowAction.None;
            if (Kind == SessionKind.CustomGame) latched = true;
            if (Started)
            {
                if (Kind == RunningAs) return FlowAction.None;
                Started = false;
                blocked = true;
                StopReason = client ? "not the host any more"
                    : Kind == null && RunningAs == SessionKind.Offline ? "the session ended"
                    : RunningAs == SessionKind.Offline ? "the session went online; packs picked for offline play stop"
                    : "the hosted game ended";
                return FlowAction.Stop;
            }
            if (blocked) return FlowAction.None;
            // A vanilla host whose connection drops would otherwise start offline packs mid-world.
            if (Kind == SessionKind.Vanilla)
            {
                blocked = true;
                return FlowAction.None;
            }
            // Not a block: a custom game whose world loads before the network is up starts once it reads CustomGame.
            if (Kind == null || !settingsLoaded) return FlowAction.None;
            Started = true;
            RunningAs = Kind.Value;
            if (Kind == SessionKind.CustomGame) customWorlds++;
            FirstWorld = customWorlds == 1;
            return FlowAction.Start;
        }
    }
}
