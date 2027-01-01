using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// The colour of a player's body, the one paint and toxic waste change: the host's call reaches vanilla players too.
    /// Each game call is in its own method, so one a game version lacks throws to the caller (Tints).
    /// </summary>
    internal static class Bodies
    {
        public static BodyColour? Get(ModPlayer p) => p != null && p.IsValid ? Read(p.GameController) : (BodyColour?)null;

        public static void Set(ModPlayer p, Rgb colour, bool smooth)
        {
            if (p != null && p.IsValid) Write(p.GameController, colour, smooth);
        }

        /// <summary>The body's identity; null without one.</summary>
        public static int? Id(ModPlayer p) => p != null && p.IsValid ? ReadId(p.GameController) : null;

        /// <summary>The body last seen of one player.</summary>
        internal sealed class Note
        {
            public int Id;
            public object Body;
        }

        /// <summary>Whether the body noted is gone and had died; notes the one they have now.</summary>
        public static bool LastDied(ModPlayer p, ref Note note) => p != null && p.IsValid && ReadLastDied(p.GameController, ref note);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadLastDied(object controller, ref Note note)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            if (!character) return false;
            int id = character.GetInstanceID();
            if (note != null && note.Id == id) return false;
            var old = note?.Body;
            note = new Note { Id = id, Body = character };      // noted first, so that a throw can't repeat
            // No look whether the old one is still there: Unity calls a destroyed object null. Nothing else is read from it.
            return old != null && ((PlayerCharacter)old).IsDead();
        }

        /// <summary>The point a teleport places, not the body's middle; null without a body.</summary>
        public static ScriptPosition? Feet(ModPlayer p) => p != null && p.IsValid ? ReadFeet(p) : null;

        /// <summary>When the host last got walking input from their PC; 0 before the first, and without a body.</summary>
        public static float InputAt(ModPlayer p) => p != null && p.IsValid ? ReadInputAt(p.GameController) : 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float ReadInputAt(object controller)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            if (!character) return 0;
            var input = character.GetPlayerCharacterInput();
            // Despite its name the game returns the time of the last input, not how long ago that was.
            return input ? input.GetTimeSinceLatestInput() : 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ScriptPosition? ReadFeet(ModPlayer p)
        {
            var character = ((PlayerController)p.GameController).GetPlayerCharacter();
            // Without a body the game answers (0, 0, 0), the middle of the map.
            if (!character || !character.GetPlayerBody()) return null;
            return ScriptPosition.From(character.GetCenterFeetPosition(), p.Yaw ?? 0f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int? ReadId(object controller)
        {
            var customize = Customize(controller);
            return customize == null ? (int?)null : customize.GetInstanceID();
        }

        internal static CharacterCustomize Customize(object controller)
        {
            var character = ((PlayerController)controller).GetPlayerCharacter();
            if (!character) return null;
            var customize = character.GetPlayerCharacterCustomize();
            return customize && customize.GetDefaultMaterial() ? customize : null;
        }

        // Not the mesh's own material: a wizard effect may have swapped it.
        private static Color Default(CharacterCustomize customize) => customize.GetDefaultMaterial().GetColor(CharacterCustomize._TintID);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static BodyColour? Read(object controller)
        {
            var customize = Customize(controller);
            if (customize == null) return null;
            return new BodyColour
            {
                BodyId = customize.GetInstanceID(),
                Now = From(customize.GetCharacterColor()),
                Default = From(Default(customize)),
            };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Write(object controller, Rgb colour, bool smooth)
        {
            var customize = Customize(controller);
            if (customize == null) return;
            customize.SetCharacterColor(new Color(colour.R, colour.G, colour.B, Default(customize).a), smooth);
        }

        private static Rgb From(Color c) => new Rgb(c.r, c.g, c.b);
    }
}
