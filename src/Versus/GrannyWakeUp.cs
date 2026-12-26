using GrannyCoop.Game;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// The start of a day for a player Granny. While the survivors wake up she stands at her spawn point and can only
    /// look around.
    /// </summary>
    internal static class GrannyWakeUp
    {
        private const float HangingHead = 58, HeadDrop = 0.3f;
        private const float LiftFrom = 0.8f, LiftUntil = 4.2f;
        private const float SteepestLook = 80;

        private static GameObject holder;
        private static Transform body;
        private static AudioListener bedEars;
        private static float startedAt, yaw, pitch;

        public static bool IsOn => holder != null;

        public static void Build() => holder = null;

        /// <summary>The game has just placed Granny and starts to fade in.</summary>
        public static void Begin()
        {
            if (IsOn) return;
            startNewDay day = SceneIndex.Script<startNewDay>();
            body = SceneIndex.Script<EnemyAIGranny>().transform;
            day.kliverUrBedLjud.GetComponent<AudioSource>().mute = true; // The sound of someone getting out of bed.
            bedEars = day.animationHolder.GetComponent<AudioListener>();
            if (bedEars != null) bedEars.enabled = false;

            Camera view = GrannyPlayer.CreateView("Granny's morning");
            holder = view.gameObject;
            holder.AddComponent<AudioListener>();
            startedAt = Time.time;
            yaw = body.eulerAngles.y;
            pitch = 0;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            GrannyPlayer.Cover(null);
            GrannyPlayer.StandStill();
            Hud.ShowGive("They are waking up...");
            CoopLog.Info($"Granny's morning begins at {body.position}");
        }

        public static void LateUpdate()
        {
            if (!IsOn) return;
            float time = Time.time - startedAt,
                hanging = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(LiftFrom, LiftUntil, time));
            Vector2 mouse = GrannyPlayer.Mouse() * (1 - hanging);
            yaw += mouse.x;
            pitch = Mathf.Clamp(pitch - mouse.y, -SteepestLook, SteepestLook);
            body.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 breath = Vector3.up * (Mathf.Sin(time * 1.5f) * 0.02f), floor = GrannyPlayer.Floor;
            holder.transform.SetPositionAndRotation(floor + Vector3.up * (LocalPlayer.EyeHeight - HeadDrop * hanging)
                + breath,
                Quaternion.Euler(Mathf.Lerp(pitch, HangingHead, hanging), yaw,
                    Mathf.Sin(time * 0.7f) * 0.6f + 5 * hanging));
            GrannyPlayer.HangBodyOn(holder.transform);
        }

        /// <summary>Hands control to the player without changing the view.</summary>
        public static bool End(out float lookYaw, out float lookPitch)
        {
            lookYaw = yaw;
            lookPitch = pitch;
            if (!IsOn) return false;
            Object.Destroy(holder);
            holder = null;
            if (bedEars != null) bedEars.enabled = true;
            Hud.ShowGive(string.Empty);
            Spectator.LightRoomsAround(LocalPlayer.View);
            return true;
        }
    }
}
