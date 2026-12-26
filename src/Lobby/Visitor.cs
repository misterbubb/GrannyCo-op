using UnityEngine;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// Now and then the lights go out for a moment, and Granny stands at the door behind the players when they come
    /// back. After the next blackout she is gone.
    /// </summary>
    internal static class Visitor
    {
        private const float DarkSeconds = 0.28f;
        private const float StaySeconds = 3.5f;

        // On the porch, in front of the door.
        private static readonly Vector3 spot = new Vector3(15.0f, -1.94f, 68.72f);

        private static GameObject granny;
        private static float size, nextChange;
        private static int stage;

        /// <param name="outdoorSize">Granny's size in the intro.</param>
        public static void Prepare(float outdoorSize)
        {
            size = outdoorSize;
            granny = null;
            stage = 0;
            nextChange = Time.time + Random.Range(35f, 60f);
        }

        public static void Update()
        {
            if (Time.time < nextChange) return;
            switch (stage++)
            {
                case 0: // Dark; she comes
                    Decor.SwitchLights(false);
                    granny = Summon(spot, Quaternion.identity);
                    CoopLog.Info("Granny looks out of the door");
                    nextChange = Time.time + DarkSeconds;
                    break;
                case 1: // There she is
                    Decor.SwitchLights(true);
                    nextChange = Time.time + StaySeconds;
                    break;
                case 2: // Dark; she goes
                    Decor.SwitchLights(false);
                    if (granny != null) Object.Destroy(granny);
                    nextChange = Time.time + DarkSeconds;
                    break;
                default:
                    Decor.SwitchLights(true);
                    stage = 0;
                    nextChange = Time.time + Random.Range(60f, 130f);
                    break;
            }
        }

        /// <summary>Ends the visit, restores the lights and schedules the next one.</summary>
        public static void SendAway()
        {
            if (granny != null) Object.Destroy(granny);
            granny = null;
            if (stage != 0) Decor.SwitchLights(true);
            stage = 0;
            nextChange = Time.time + Random.Range(35f, 60f);
        }

        /// <summary>Copies her from the main menu, where the game has already dressed her.</summary>
        public static GameObject Summon(Vector3 feet, Quaternion facing)
        {
            GameObject parent = GameObject.Find("GrannyParent");
            Transform original = parent == null ? null : parent.transform.Find("GrannyTest6");
            if (original == null) return null;
            GameObject copy = Object.Instantiate(original.gameObject);
            foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true)) Object.Destroy(collider);
            foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(body);
            // The walk animation calls her footstep script, so only the sound is muted.
            foreach (AudioSource sound in copy.GetComponentsInChildren<AudioSource>(true)) sound.mute = true;
            // It applies the local theme.
            foreach (changeTextureNightmareGranny own in copy.GetComponentsInChildren<changeTextureNightmareGranny>(
                true))
            {
                Object.DestroyImmediate(own);
            }
            Decor.Dress(original, copy.transform);
            copy.transform.localScale = Vector3.one * size;
            copy.transform.SetPositionAndRotation(feet, facing);
            return copy;
        }
    }
}
