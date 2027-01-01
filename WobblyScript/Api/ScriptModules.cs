using System;
using BepInEx;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>How other mods offer calls to script packs.</summary>
    public static partial class ScriptModules
    {
        /// <summary>
        /// A script moved an object with <c>object:teleport</c>; the value is its network id. Raised on the main thread, with
        /// the object's transform and rigidbody at the new place already. Other mods may find this event by its name.
        /// </summary>
        public static event Action<uint> ObjectTeleported;

        internal static void RaiseObjectTeleported(uint id, Action<Exception> failed) =>
            ModListeners.Each(ObjectTeleported, id, failed);

        /// <summary>
        /// Registers a module that packs get with <c>use(name, major)</c>. Call it from your mod's <c>Awake</c>, with
        /// <c>[BepInDependency("cwan.wobblyscript")]</c> so WobblyScript is there first. Never null, never throws: see
        /// <see cref="ScriptModule.Registered"/> and <see cref="ScriptModule.Problem"/>.
        /// <para>Never offer a script file, network or process access, reflection, running code, or granting permissions (D80).
        /// A mod is trusted C#; nothing in WobblyScript can stop it.</para>
        /// </summary>
        /// <param name="mod">Your mod; problems are logged under its name.</param>
        /// <param name="name">
        /// Your mod's name in one word, like <c>mymod</c>, or words with dots, like <c>mymod.admin</c>. The first word can't be
        /// one of WobblyScript's own, such as <c>players</c> or <c>world</c>.
        /// </param>
        /// <param name="major">Raised when a change would break packs.</param>
        /// <remarks>
        /// A mod that also works without WobblyScript declares the dependency with
        /// <c>BepInDependency.DependencyFlags.SoftDependency</c>, keeps every use of WobblyScript's types in one class, and
        /// reaches it through a <c>MethodImplOptions.NoInlining</c> method only when the WobblyScript assembly is loaded.
        /// </remarks>
        /// <param name="minor">Raised when something is added.</param>
        /// <param name="side">Where the functions exist; only server packs run today.</param>
        /// <param name="needs">Whether only CustomServers sessions have it.</param>
        /// <param name="grant">
        /// A permission the host has to approve before a pack may use the module, or null. For single calls, see
        /// <see cref="ScriptModule.Permission"/>.
        /// </param>
        /// <param name="grantLabel">What the host reads when asked; the permission's name when null.</param>
        public static ScriptModule Register(BaseUnityPlugin mod, string name, int major, int minor = 0,
            ScriptSide side = ScriptSide.Server, ScriptSession needs = ScriptSession.Any, string grant = null, string grantLabel = null)
        {
            if (mod == null) return ScriptModule.Refused(null, name, "no mod was given");
            Action<string, Exception> report = (what, e) => ModSafe.Report(mod, what, e);
            try
            {
                var scheduler = WobblyScriptPlugin.Instance?.Scheduler;
                if (scheduler == null)
                    return ScriptModule.Refused(report, name,
                        "WobblyScript isn't loaded yet: add [BepInDependency(\"cwan.wobblyscript\")] to your mod");
                return ScriptModule.Create(scheduler, mod.Info.Metadata.Name, report, name, major, minor, side, needs, grant, grantLabel);
            }
            catch (Exception e)
            {
                return ScriptModule.Refused(report, name, "registering failed: " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
