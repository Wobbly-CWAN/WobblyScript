using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// What holds a player in the game: their keys off, their body locked on its feet, both under one handle of ours.
    /// The game keeps a list of handles, so what other mods and the game hold is left alone.
    /// </summary>
    internal sealed class Holding
    {
        /// <summary>What we have to give back for one player.</summary>
        private sealed class Held
        {
            public PlayerController Controller;     // keys taken on this one
            public RagdollController Locked;        // and this body locked
        }

        private readonly GameHost host;
        private readonly Dictionary<uint, Held> held = new Dictionary<uint, Held>();
        private GameObject handle;
        private bool noLock;

        public Holding(GameHost host)
        {
            this.host = host;
            Vehicles = new VehicleHolds(host, Handle);
        }

        /// <summary>The held vehicles, under the same handle.</summary>
        public VehicleHolds Vehicles { get; }

        public string KeysOff(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid) return "no character";
            // It would reach the vehicle's controls, and its next driver couldn't drive.
            if (p.IsSeated == true) return "seated";
            return host.Guarded("taking a player's keys", () => Take(id, p.GameController), "unavailable");
        }

        public string Stand(uint id, float? yaw)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid) return "no character";
            if (p.IsSeated == true) return "seated";
            return host.Guarded("standing a player up", () => WakeAndLock(id, p.GameController, yaw), "unavailable");
        }

        public void LetGo(uint id)
        {
            Vehicles.LetGo(id);
            if (!held.TryGetValue(id, out var h)) return;
            held.Remove(id);
            // Apart: one that fails must not leave the other. A body or controller that is gone holds nothing.
            if (h.Controller) host.Guarded("giving a player's keys back", () => GiveKeys(h.Controller), false);
            if (h.Locked) host.Guarded("unlocking a player's body", () => Unlock(h.Locked), false);
        }

        public HoldLook? Look(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid) return null;
            return host.Guarded("looking at a held player", () => Read(p), null);
        }

        /// <summary>With the plugin.</summary>
        public void Destroy()
        {
            Vehicles.Clear();
            if (handle) UnityEngine.Object.Destroy(handle);
        }

        // Not the player controller's object (the pause menu's handle) and not a plain C# object (fails on Game Pass).
        private GameObject Handle()
        {
            if (handle) return handle;
            handle = new GameObject("WobblyScript hold") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(handle);
            return handle;
        }

        private Held Entry(uint id)
        {
            if (!held.TryGetValue(id, out var h)) held[id] = h = new Held();
            return h;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Take(uint id, object controller)
        {
            var pc = (PlayerController)controller;
            var character = pc.GetPlayerCharacter();
            if (!character) return "no character";
            var input = pc.GetPlayerControllerInputManager();
            // What is pressed right now would stay pressed.
            input.ResetPlayerInput();
            character.GetPlayerCharacterMovement().SimulateButtons(false, false, false, false);
            var h = Entry(id);
            if (h.Controller != pc)
            {
                h.Controller = pc;      // first: whatever fails, LetGo gives it back
                input.DisablePlayerTransformInput(Handle());
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string WakeAndLock(uint id, object controller, float? yaw)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            var ragdoll = character ? character.GetRagdollController() : null;
            if (!ragdoll) return "no character";
            var h = Entry(id);
            // The list would take a second lock of ours, and one unlock would leave it.
            if (h.Locked) Unlock(h.Locked);
            h.Locked = null;
            ragdoll.Wakeup(true);
            bool locked = Lock(h, ragdoll);
            if (yaw.HasValue) character.GetPlayerCharacterMovement().SetRotation(yaw.Value, 0f);
            return locked ? null : "unavailable";
        }

        // 0.9.6.5 has no lock with a handle.
        private bool Lock(Held h, RagdollController ragdoll)
        {
            if (noLock) return false;
            try
            {
                h.Locked = ragdoll;
                LockState(ragdoll, Handle());
                return true;
            }
            catch (MissingMethodException)
            {
                h.Locked = null;
                noLock = true;
                host.Log(LogLevel.Warning, "this game version can't lock a held player on their feet; they're helped up when they fall");
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LockState(RagdollController ragdoll, GameObject by) => ragdoll.LockRagdollState(by);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Unlock(RagdollController ragdoll)
        {
            ragdoll.UnlockRagdollState(handle);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool GiveKeys(PlayerController pc)
        {
            pc.GetPlayerControllerInputManager().EnablePlayerTransformInput(handle);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static HoldLook? Read(ModPlayer p)
        {
            var character = ((PlayerController)p.GameController).GetPlayerCharacter();
            if (!character || !character.GetPlayerBody()) return null;
            return new HoldLook(p.IsSeated == true, !character.GetRagdollController().IsActiveRagdoll(),
                character.GetPlayerCharacterInput().IsControlsEnabled());
        }
    }
}
