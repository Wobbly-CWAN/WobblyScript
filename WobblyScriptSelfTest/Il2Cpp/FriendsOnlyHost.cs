// Game Pass has no direct IP, so stage 3 hosts a real Epic session that friends of the test account can see, never one for
// strangers (HostTools' LobbyGuard, with a second check where the session is made). Everything here refuses when unsure.
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HawkNetworking;
using Il2CppInterop.Runtime;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace WobblyScriptSelfTest
{
    internal static class FriendsOnlyHost
    {
        private const string Owner = "cwan.wobblyscript.selftest.friendsonly";

        private static Harmony harmony;
        private static MethodInfo host, create, change;
        private static bool installed, prepared, listening, ended, noted, wasFriendsOnly;

        public static string Tripped { get; private set; }
        /// <summary>HostServer calls let through, and sessions then made: both friends only.</summary>
        public static int Hosted { get; private set; }
        public static int Created { get; private set; }

        /// <summary>Call in Awake: from then on no session is made until <see cref="Prepare"/>, and only a friends-only one after it.</summary>
        public static void Install()
        {
            harmony = new Harmony(Owner);
            host = AccessTools.DeclaredMethod(typeof(GameCoreNetworkManager), "HostServer", new[] { typeof(int) })
                ?? throw new MissingMethodException("GameCoreNetworkManager.HostServer");
            create = AccessTools.DeclaredMethod(typeof(EOSSessionManager), "CreateSession")
                ?? throw new MissingMethodException("EOSSessionManager.CreateSession");
            // Not the static call behind it: the game's build inlines that one.
            change = AccessTools.DeclaredMethod(typeof(EOSNetworkManager), "SetPublicType", new[] { typeof(HawkPublicType) })
                ?? throw new MissingMethodException("EOSNetworkManager.SetPublicType");
            // Last, so no other mod's prefix runs after the type has been read.
            harmony.Patch(host, prefix: new HarmonyMethod(typeof(FriendsOnlyHost), nameof(HostPrefix)) { priority = Priority.Last });
            harmony.Patch(create, prefix: new HarmonyMethod(typeof(FriendsOnlyHost), nameof(CreatePrefix)) { priority = Priority.Last });
            harmony.Patch(change, prefix: new HarmonyMethod(typeof(FriendsOnlyHost), nameof(ChangePrefix)) { priority = Priority.Last });
            // Unity's own log, not BepInEx's copy of it, which a setting can switch off.
            Application.add_logMessageReceived(DelegateSupport.ConvertDelegate<Application.LogCallback>(
                new Action<string, string, LogType>((message, trace, type) => OnLog(message))));
            installed = true;
        }

        private static void Trip(string why) { if (Tripped == null) Tripped = why; }

        private static HawkNetworkManager Manager() => HawkNetworkManager.InstanceExists ? HawkNetworkManager.DefaultInstance : null;

        // Null when all three prefixes are on.
        private static string Unpatched()
        {
            if (!installed) return "the guard isn't installed";
            foreach (var method in new[] { host, create, change })
            {
                var patches = Harmony.GetPatchInfo(method);
                if (patches == null || !patches.Prefixes.Any(p => p.owner == Owner)) return "no guard on " + method.Name;
            }
            return null;
        }

        // Runs before anything of the game's hosting. False: nothing is made.
        private static bool HostPrefix(HawkNetworkManager __instance)
        {
            string seen = "nothing readable";
            try
            {
                var type = __instance.publicType;
                seen = type.ToString();
                if (prepared && !ended && Tripped == null && type == HawkPublicType.FriendsOnly) { Hosted++; return true; }
            }
            catch (Exception e) { seen = "nothing readable (" + e.GetType().Name + ")"; }
            Trip("hosting refused: " + (prepared ? "the manager says " + seen : "the guard wasn't prepared"));
            return false;
        }

        // The value that goes to Epic. The game reads it again here, after a sign-in check that can take a while.
        private static bool CreatePrefix(bool friendsOnly)
        {
            if (prepared && !ended && Tripped == null && friendsOnly) { Created++; return true; }
            Trip("making the session refused: friends only " + friendsOnly);
            return false;
        }

        // Once prepared, nothing may move the manager off friends only: on a running session that would reach Epic at once.
        private static bool ChangePrefix(HawkPublicType publicType)
        {
            if (!listening || publicType == HawkPublicType.FriendsOnly) return true;
            Trip("changing the session to " + publicType + " was refused");
            return false;
        }

        private static void OnLog(string message)
        {
            if (!listening || message == null) return;
            if (message.StartsWith("PublicType changed: ", StringComparison.Ordinal) && !message.TrimEnd().EndsWith("FriendsOnly", StringComparison.Ordinal))
                Trip("log: " + message);
            if (message.Contains("FRIENDS_ONLY attribute to False")) Trip("log: FRIENDS_ONLY set to False");
        }

        // Null when the game's option and the manager both say friends only.
        private static string NotClosed()
        {
            try
            {
                var options = SaveGameManager.InstanceExists ? SaveGameManager.Instance.GetOptionsData() : null;
                if (options == null) return "the game's options can't be read";
                if (!options.bOnlyFriends) return "the game's Friends only option is off";
                var manager = Manager();
                if (manager == null) return "no network manager";
                var type = manager.publicType;
                return type == HawkPublicType.FriendsOnly ? null : "the manager says " + type;
            }
            catch (Exception e) { return "friends only can't be read: " + e.GetType().Name + ": " + e.Message; }
        }

        /// <summary>
        /// Sets both places the game keeps the choice: the session is made from the manager's value, and the option is applied
        /// only afterwards. Null when both read back as friends only, else why not.
        /// </summary>
        public static string Close()
        {
            try
            {
                var options = SaveGameManager.InstanceExists ? SaveGameManager.Instance.GetOptionsData() : null;
                if (options == null) return "the game's options can't be read";
                var manager = HawkNetworkManager.DefaultInstance;
                if (manager == null) return "no network manager";
                if (!noted) { wasFriendsOnly = options.bOnlyFriends; noted = true; }
                options.bOnlyFriends = true;
                manager.SetPublicType(HawkPublicType.FriendsOnly);
                return NotClosed();
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        /// <summary>Sets friends only and allows hosting. Null when hosting is safe, else why not.</summary>
        public static string Prepare()
        {
            try
            {
                var why = Unpatched();
                if (why != null) return why;
                if (GameInfo.Flavour != BuildFlavour.GamePass) return "not Game Pass";
                var manager = HawkNetworkManager.DefaultInstance;
                if (manager == null) return "no network manager";
                if (ModInterop.As<GameCoreNetworkManager>(manager) == null) return "the network manager isn't the guarded one";
                if (manager.IsServer() && !manager.IsOffline()) return "a game is already hosted";
                why = Close();
                if (why != null) return why;
                listening = true;
                if (!prepared) ModHostSetup.BeforeHost += LastCheck;
                prepared = true;
                return Problem();
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        /// <summary>Null while no stranger can be in the game, else what's wrong. Before, during and after hosting.</summary>
        public static string Problem()
        {
            try
            {
                if (!prepared) return "the guard wasn't prepared";
                if (Tripped != null) return Tripped;
                var why = Unpatched();
                if (why != null) return why;
                var manager = Manager();
                if (manager == null) return "no network manager";
                if (manager.IsServer() && !manager.IsOffline())
                {
                    if (manager.publicType != HawkPublicType.FriendsOnly) return "the manager says " + manager.publicType;
                    if (Hosted == 0 || Created < Hosted) return "a game is hosted that didn't pass both checks: hosted " + Hosted + ", created " + Created;
                }
                int others = manager.IsConnected() ? Edition.Seq(manager.GetPlayers()).Count(c => c != null && !c.Me) : 0;   // a count, never a name
                return others > 0 ? others + " other connection(s)" : null;
            }
            catch (Exception e) { return "the session can't be read: " + e.GetType().Name + ": " + e.Message; }
        }

        // Runs right before the game's Play.
        private static void LastCheck(ModHostContext context)
        {
            var why = Problem() ?? NotClosed();
            if (why != null) context.Cancel("self-test: " + why);
        }

        /// <summary>Leaves the game at once. Also while the session is still being made, when nothing says connected yet.</summary>
        public static void Leave()
        {
            if (WobblyNetworkManager.InstanceExists) WobblyNetworkManager.Instance.Disconnect();
        }

        /// <summary>At the end of the run: nothing more is hosted, a game still hosted is left, then the game's option goes back.</summary>
        public static void Restore()
        {
            ended = true;
            if (!noted) return;
            try
            {
                var manager = Manager();
                if (manager != null && manager.IsServer() && !manager.IsOffline()) Leave();
            }
            catch (Exception e) { Trip("leaving failed: " + e.Message); }
            var options = SaveGameManager.InstanceExists ? SaveGameManager.Instance.GetOptionsData() : null;
            if (options != null) options.bOnlyFriends = wasFriendsOnly;
        }
    }
}
