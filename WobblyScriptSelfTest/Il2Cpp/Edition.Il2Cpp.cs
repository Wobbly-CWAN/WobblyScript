// The Game Pass (IL2CPP) side of the hosted stages. Mono/Edition.Mono.cs has the same names. There is no direct IP here, so a
// real friends-only Epic session is hosted, closed by FriendsOnlyHost.
global using SafeHost = WobblyScriptSelfTest.FriendsOnlyHost;

using System;
using System.Collections.Generic;
using HawkNetworking;
using Il2CppInterop.Runtime;
using ModdingToolkit;

namespace WobblyScriptSelfTest
{
    internal static class Edition
    {
        internal const string InstallCheck = "SAFE the friends-only guard installs";

        /// <summary>This edition's catalog and emotes haven't been compared with Steam's: what it lacks is listed, not failed.</summary>
        internal static bool MayLack => true;

        internal static bool HostsOn(BuildFlavour flavour) => flavour == BuildFlavour.GamePass;

        internal static void SetActiveSlot(Action then, int slot) =>
            SaveGameManager.Instance.SetActiveSlot(DelegateSupport.ConvertDelegate<Il2CppSystem.Action<SaveSlotInfoData>>(new Action<SaveSlotInfoData>(s => then())), slot);

        /// <summary>A game list as a sequence for LINQ, read by index: LINQ and foreach don't take an Il2CppSystem list.</summary>
        internal static IEnumerable<T> Seq<T>(Il2CppSystem.Collections.Generic.List<T> l)
        {
            if (l == null) yield break;
            for (int i = 0; i < l.Count; i++) yield return l[i];
        }

        /// <summary>Calls read with each camera just before it draws; the returned action stops that.</summary>
        internal static Action BeforeRender(Action<UnityEngine.Camera> read)
        {
            var call = DelegateSupport.ConvertDelegate<UnityEngine.Camera.CameraCallback>(read);
            var before = UnityEngine.Camera.onPreRender;
            UnityEngine.Camera.onPreRender = before == null ? call
                : Il2CppSystem.Delegate.Combine(before, call).Cast<UnityEngine.Camera.CameraCallback>();
            return () => UnityEngine.Camera.onPreRender =
                Il2CppSystem.Delegate.Remove(UnityEngine.Camera.onPreRender, call)?.Cast<UnityEngine.Camera.CameraCallback>();
        }

        internal static int GameCollections() => Il2CppSystem.GC.CollectionCount(0);

        /// <summary>The class name of a game script.</summary>
        internal static string ScriptName(UnityEngine.MonoBehaviour script) => script.GetIl2CppType().Name;

        internal static string HostState() => "friends-only session, " + FriendsOnlyHost.Hosted + " hosted, " + FriendsOnlyHost.Created + " created";
    }

    public partial class SelfTest
    {
        /// <summary>H0, once FriendsOnlyHost.Prepare has run. False when the run must not host.</summary>
        private bool PrepareChecks(string why)
        {
            Check("H0 hosting is closed to strangers: friends only, guarded before any session is made", why == null, why ?? "");
            return why == null;
        }

        // The game's option and the manager's type, set and read back before each of the three games.
        private static bool CloseBeforeHosting()
        {
            var why = FriendsOnlyHost.Close();
            Check("SAFE friends only is set before hosting", why == null, why ?? "");
            return why == null;
        }

        // The socket count is Steam's.
        private static void SocketsSoFar(string at, int sockets) { }

        private static void AllHostingsClosed(int games) =>
            Check("H9 every game hosted (" + games + ") was made friends only", FriendsOnlyHost.Tripped == null && FriendsOnlyHost.Hosted >= games && FriendsOnlyHost.Created >= games,
                (FriendsOnlyHost.Tripped ?? "") + " hosted " + FriendsOnlyHost.Hosted + ", created " + FriendsOnlyHost.Created);

        private static void RestoreClosed() => FriendsOnlyHost.Restore();
    }
}
