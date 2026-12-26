using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using UnityEngine.SceneManagement;
using UnityStandardAssets.Characters.FirstPerson;
using UnityStandardAssets.CrossPlatformInput;

namespace GrannyCoop
{
    internal static partial class GamePatches
    {
        /// <summary>
        /// The game pauses time while its menu is open and relies on that. In co-op time keeps running, so clicks
        /// must not lock the cursor and the movement keys must not walk while the menu is open.
        /// </summary>
        private static void KeepPauseMenuUsable()
        {
            Prefix(typeof(MouseLook), nameof(MouseLook.UpdateCursorLock), nameof(BeforeCursorLock));
            Prefix(typeof(CrossPlatformInputManager).GetMethod(nameof(CrossPlatformInputManager.GetAxis),
                new[] { typeof(string) }), nameof(BeforeWalkingKeys));
        }

        /// <summary>Granny is too tall for the crawlspaces.</summary>
        private static bool BeforeCrouch() => !GrannyMode.IsGranny;

        private static bool BeforeClimbOut() => BackWindow.MayClimb(true);
        private static bool BeforeClimbIn() => BackWindow.MayClimb(false);

        private static bool IsPaused => SceneWatcher.InHouse && LocalPlayer.IsMenuOpen;

        private static bool BeforeCursorLock() => !IsPaused;

        private static bool BeforeWalkingKeys(ref float __result)
        {
            if (!IsPaused) return true;
            __result = 0;
            return false;
        }

        /// <summary>The host's Continue button starts the game for the whole lobby.</summary>
        private static bool BeforeContinue()
        {
            if (Session.State != SessionState.Lobby) return true;
            if (Session.IsHost) Round.StartFromMenu();
            return false;
        }

        private static bool BeforePlay()
        {
            if (Session.State != SessionState.Lobby || Session.IsHost) return true;
            CoopMenu.Show("The host picks the options and starts the game.");
            return false;
        }

        private static void AfterSceneLoaded(Scene scene, LoadSceneMode mode) =>
            SceneWatcher.OnSceneLoaded(scene, mode);
    }
}
