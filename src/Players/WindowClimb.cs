using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>
    /// While a player climbs through the back window, the game moves them out of the house and plays a camera
    /// animation. This derives a body position from that camera, so the others can see them climb.
    /// </summary>
    internal static class WindowClimb
    {
        // How far around the wall the feet stay up, and the distance over which they come down.
        private const float SillDepth = 0.5f, SillSlope = 0.9f;

        private static byte goingOut, goingIn;
        private static Vector3 middle, outwards;
        private static float sill, inside, outside;

        public static void Build()
        {
            PlayerWindowController window = SceneIndex.Script<PlayerWindowController>();
            goingOut = GameCameras.NumberOf(window.camIndoor.GetComponent<Camera>());
            goingIn = GameCameras.NumberOf(window.camOutdoor.GetComponent<Camera>());

            // Each animation starts at the player's eye position in front of the window.
            Vector3 startIn = window.camIndoor.transform.parent.position,
                startOut = window.camOutdoor.transform.parent.position;
            Transform hole = window.holeCollider.transform; // Fills the opening while someone is in it.
            middle = hole.position;
            sill = middle.y - Mathf.Abs(hole.lossyScale.y) / 2;
            inside = startIn.y - LocalPlayer.EyeHeight;
            outside = startOut.y - LocalPlayer.EyeHeight;
            outwards = new Vector3(startOut.x - startIn.x, 0, startOut.z - startIn.z).normalized;
            CoopLog.Info(
                $"The window: cameras {goingOut} and {goingIn}, at {middle}, floor {inside:F2} inside and "
                + $"{outside:F2} outside, sill {sill:F2}");
        }

        /// <summary>The local player is climbing through the window.</summary>
        public static bool IsClimbing => GameCameras.Active is byte camera && camera != GameCameras.None
            && (camera == goingOut || camera == goingIn);

        /// <summary>Whether someone using this camera is climbing, and if so, where their feet are.</summary>
        /// <param name="eyes">The camera position.</param>
        /// <param name="yaw">The direction they climb in.</param>
        public static bool TryPose(byte camera, Vector3 eyes, out Vector3 feet, out float yaw)
        {
            feet = eyes;
            yaw = 0;
            if (camera == GameCameras.None || camera != goingOut && camera != goingIn) return false;
            float past = Vector3.Dot(eyes - middle, outwards);
            float up = 1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(past) - SillDepth) / SillSlope);
            float ground = Mathf.Lerp(past < 0 ? inside : outside, sill, up);
            feet.y = Mathf.Max(ground, eyes.y - LocalPlayer.EyeHeight);
            yaw = Quaternion.LookRotation(camera == goingOut ? outwards : -outwards).eulerAngles.y;
            return true;
        }
    }
}
