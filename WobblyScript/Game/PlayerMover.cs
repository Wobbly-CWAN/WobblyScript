using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>Moves a player so that they stand when they arrive. Ours until the toolkit does it.</summary>
    internal interface IPlayerMover
    {
        /// <remarks><c>yaw</c> null: the way they face now. <c>done</c> runs once: null when they stand there, else the
        /// toolkit's status name.</remarks>
        void Teleport(ModPlayer player, Vector3 feet, float? yaw, Action<string> done);
    }

    /// <summary>The toolkit's move, then someone who lies there, or came out of a seat, is stood up.</summary>
    internal sealed class OwnMover : IPlayerMover
    {
        private readonly WobblyScriptPlugin plugin;
        private readonly Action<LogLevel, string> log;
        private bool landingWarned, noLockCheck;

        public OwnMover(WobblyScriptPlugin plugin, Action<LogLevel, string> log)
        {
            this.plugin = plugin;
            this.log = log;
        }

        public void Teleport(ModPlayer player, Vector3 feet, float? yaw, Action<string> done)
        {
            // Always a rotation: without one the toolkit turns a lying player north.
            float facing = yaw ?? player.Yaw ?? LyingYaw(player);
            var rotation = Quaternion.Euler(0f, facing, 0f);
            bool wasSeated = player.IsSeated == true;
            player.Teleport(plugin, feet, rotation, r =>
            {
                if (r.Status != ModMoveStatus.Done)
                {
                    done(r.Status.ToString());
                    return;
                }
                try { Land(player.GameController, feet, rotation, facing, wasSeated); }
                catch (Exception e)
                {
                    if (!landingWarned)
                    {
                        landingWarned = true;
                        log(LogLevel.Warning, "standing a moved player up failed: " + e.GetType().Name + ": " + e.Message);
                    }
                }
                done(null);     // they did arrive
            });
        }

        // Lying flat, the toolkit has no yaw for them.
        private static float LyingYaw(ModPlayer player)
        {
            if (!player.IsValid) return 0f;
            return BodyYaw(player.GameController);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float BodyYaw(object controller)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            return character ? character.GetPlayerTransform().rotation.eulerAngles.y : 0f;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Land(object controller, Vector3 feet, Quaternion rotation, float yaw, bool wasSeated)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            if (!character) return;
            var ragdoll = character.GetRagdollController();
            var movement = character.GetPlayerCharacterMovement();
            bool limp = ragdoll && !ragdoll.IsActiveRagdoll() && !Locked(ragdoll);
            // Out of a seat the legs are still stretched out: unless they're laid straight, the player ends up beside the place.
            if (!limp && !(wasSeated && ragdoll && ragdoll.IsActiveRagdoll()))
            {
                movement.SetRotation(yaw, 0f);
                return;
            }
            bool noclip = movement.IsNoClipEnabled();
            if (noclip) movement.SetNoClipEnabled(false);
            try
            {
                if (limp) ragdoll.Wakeup(true);
                // Twice, the legs laid straight in between: once leaves them sunk or lying.
                character.SetPlayerPositionAndRotation(feet, rotation, true);
                character.GetPlayerBody().ResetBodyPose();
                character.SetPlayerPositionAndRotation(feet, rotation, true);
                movement.SetRotation(yaw, 0f);
            }
            finally { if (noclip) movement.SetNoClipEnabled(true); }
        }

        // Somebody another mod holds down stays down. 0.9.6.5 can't say.
        private bool Locked(RagdollController ragdoll)
        {
            if (noLockCheck) return false;
            try { return ReadLocked(ragdoll); }
            catch (MissingMethodException)
            {
                noLockCheck = true;
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadLocked(RagdollController ragdoll) => ragdoll.IsRagdollStateLocked();
    }
}
