// The Steam (Mono) side of the hosted stages. Il2Cpp/Edition.Il2Cpp.cs has the same names. Hosting is closed by SafeHost.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;

#pragma warning disable CWAN006

namespace WobblyScriptSelfTest
{
    internal static class Edition
    {
        internal const string InstallCheck = "SAFE the lobby and socket patches install";

        internal static bool MayLack => false;

        internal static bool HostsOn(BuildFlavour flavour) => flavour == BuildFlavour.Steam;

        internal static void SetActiveSlot(Action then, int slot) => SaveGameManager.Instance.SetActiveSlot(s => then(), slot);

        /// <summary>A game list as a sequence for LINQ (a plain List here, an Il2CppSystem one on Game Pass).</summary>
        internal static IEnumerable<T> Seq<T>(List<T> l) => l ?? Enumerable.Empty<T>();

        internal static int GameCollections() => 0;     // the same collector

        /// <summary>The class name of a game script.</summary>
        internal static string ScriptName(UnityEngine.MonoBehaviour script) => script.GetType().Name;

        internal static string HostState() => KitProbe.NetProxy("state");

        /// <summary>Calls read with each camera just before it draws; the returned action stops that.</summary>
        internal static Action BeforeRender(Action<UnityEngine.Camera> read)
        {
            UnityEngine.Camera.CameraCallback call = c => read(c);
            UnityEngine.Camera.onPreRender += call;
            return () => UnityEngine.Camera.onPreRender -= call;
        }
    }

    public partial class SelfTest
    {
        /// <summary>H0, once SafeHost.Prepare has run. False when the run must not host.</summary>
        private bool PrepareChecks(string why)
        {
            Check("H0 hosting is closed to others: direct IP, the probe socket on this PC only, no lobby call", why == null, why ?? "");
            if (why != null) return false;
            var lobby = AccessTools.DeclaredMethod(typeof(SteamP2PNetworkManager), "HostServer", new[] { typeof(int) });
            var patches = Harmony.GetPatchInfo(lobby);
            bool blocked = patches != null && patches.Prefixes.Any(p => p.owner == "cwan.wobblyscript.selftest.safehost");
            Check("H0 the Steam lobby call carries the blocking prefix", blocked);
            Check("H0 the probe went through the socket patch", SafeHost.SocketStarts == 1, SafeHost.SocketStarts.ToString());
            return blocked && SafeHost.SocketStarts == 1;
        }

        // SafeHost's patches hold for the whole run: nothing to set before each game.
        private static bool CloseBeforeHosting() => true;

        private static void SocketsSoFar(string at, int sockets) =>
            Check(at + " " + sockets + " sockets so far (the probe's and one a game), no lobby call", SafeHost.SocketStarts == sockets && SafeHost.LobbyCalls == 0,
                SafeHost.SocketStarts + " and " + SafeHost.LobbyCalls);

        private static void AllHostingsClosed(int games) =>
            Check("H9 a socket for the probe and one for each game (" + games + "), no lobby call", SafeHost.SocketStarts == games + 1 && SafeHost.LobbyCalls == 0,
                SafeHost.SocketStarts + " and " + SafeHost.LobbyCalls);

        private static void RestoreClosed() { }

        private IEnumerator GamePassSections()
        {
            yield return null;
            Check("stage 16 is for Game Pass", false, "this is the Steam build");
        }
    }
}
