using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// A player's outfit on the host's copy of the body. The host is the only one who sends clothes, so players without mods see
    /// it too. Nothing here writes the saved outfit. Each game call is in its own method, as in Bodies.
    /// </summary>
    internal static class Clothes
    {
        private static readonly ClothingSelectionType[] Slots =
            { ClothingSelectionType.Hat, ClothingSelectionType.Top, ClothingSelectionType.Bottom, ClothingSelectionType.Outfit };

        public static OutfitState? Get(ModPlayer p) => p != null && p.IsValid ? Read(p.GameController) : (OutfitState?)null;
        public static void TakeOff(ModPlayer p) { if (p != null && p.IsValid) Remove(p.GameController); }
        public static void GiveBack(ModPlayer p) { if (p != null && p.IsValid) Load(p.GameController); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static OutfitState? Read(object controller)
        {
            var customize = Bodies.Customize(controller);
            if (customize == null) return null;
            var state = new OutfitState { BodyId = customize.GetInstanceID() };
            foreach (var slot in Slots)
            {
                var piece = customize.GetClothingPiece(slot);
                if (!piece) continue;
                state.Wearing = true;
                if (Flies(piece)) state.Parachute = true;
            }
            return state;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Flies(ClothingPiece piece) => piece.GetComponent<ClothingParachute>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Remove(object controller)
        {
            var customize = Bodies.Customize(controller);
            if (customize == null) return;
            foreach (var slot in Slots)
                if (customize.GetClothingPiece(slot)) customize.RemoveClothing(slot);
        }

        // Not forced: the game's own rule for when saved clothes may be loaded stays in charge.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Load(object controller) => ((PlayerController)controller).ServerLoadSavedClothesOnActivePlayer(false);
    }
}
