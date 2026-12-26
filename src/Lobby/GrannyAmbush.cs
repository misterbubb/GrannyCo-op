using System.Collections.Generic;
using System.Linq;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using UnityEngine;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// The transition into the house from the player Granny's side: the same moment as <see cref="Ambush"/>, on the
    /// same clock and in the same places. The lamp goes out for a moment, and when it is back the camera is in
    /// Granny's head as she walks up to the survivors.
    /// </summary>
    internal static class GrannyAmbush
    {
        private const float StepsEnd = 1.05f;       // She stands still by the time they turn round.
        private const float StepsLength = 0.6f;
        private const float StepSeconds = 0.36f, StepRise = 0.022f, StepSway = 0.018f;
        private const float FadeOut = 0.22f, FadeIn = 0.26f;
        private const float FieldOfView = 60;
        private const float AngleBetween = 36;      // They stand in an arc around her, all within arm's reach.
        private const float FallEach = 0.05f;
        private const float HeadHeight = 1.18f;
        private const float Push = 1.5f;

        private sealed class Victim
        {
            public Guest Guest;
            public Vector3 Place;
            // From facing the house to facing her, in the direction the survivors' view turns.
            public float Turn;
        }

        private static readonly List<Victim> victims = new List<Victim>();
        private static Camera view;
        private static Transform model, neck, head;
        private static Vector3 eyes, feet, back, middle;
        private static Animation body;
        private static float startYaw, arrival;
        private static bool isThere;

        /// <param name="granny">The Granny model that the survivors see, or null if there is none.</param>
        public static void Begin(Camera camera, GameObject granny, Vector3 grannyFeet, Vector3 behind, float distance)
        {
            view = camera;
            feet = grannyFeet;
            back = behind;
            startYaw = camera.transform.eulerAngles.y;
            isThere = false;
            camera.nearClipPlane = 0.02f; // The scene is small, and she gets close.

            model = neck = head = null;
            body = null;
            if (granny != null)
            {
                model = granny.transform;
                body = granny.GetComponent<Animation>();
                neck = Carried.Bone(granny, "Bip01 Neck");
                head = Carried.Bone(granny, "Bip01 Head");
                foreach (SkinnedMeshRenderer skin in granny.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    skin.updateWhenOffscreen = true;
            }
            // Her neck stays in place in all animations, so this is where the survivors see her face.
            Vector3 grannyNeck = neck == null ? feet + Vector3.up * 1.36f : neck.position;
            eyes = grannyNeck - back * (GrannyPlayer.NeckBehind * Forest.Scale)
                + Vector3.up * (GrannyPlayer.NeckBelow * Forest.Scale);

            // From left to right, as they stood in the lobby.
            victims.Clear();
            List<Guest> group = CoopMenu.Guests.Where(guest => !guest.IsLeaving && guest.Player != null
                && guest.Player.Id != GrannyMode.GrannyId)
                .OrderBy(guest => Vector3.Dot(guest.Place, camera.transform.right)).ToList();
            middle = Vector3.zero;
            for (int i = 0; i < group.Count; i++)
            {
                float angle = (i - (group.Count - 1) / 2f) * AngleBetween;
                Vector3 toGranny = Quaternion.AngleAxis(angle, Vector3.up) * back;
                Vector3 place = Forest.OnGround(feet - toGranny * distance);
                float turn = Mathf.DeltaAngle(startYaw, Quaternion.LookRotation(toGranny).eulerAngles.y);
                victims.Add(new Victim { Guest = group[i], Place = place, Turn = turn > 0 ? turn - 360 : turn });
                middle += place / group.Count;
            }
            if (group.Count == 0) middle = feet - back * distance;
            CoopLog.Info(
                $"Granny's side of the way in: camera {camera.transform.position}, walks "
                + $"{(body != null && body["Walk"] != null ? "with" : "WITHOUT")} animation, her feet {feet}, neck "
                + $"{grannyNeck}, eyes {eyes}, survivors at "
                + $"{string.Join(" ", victims.Select(victim => victim.Place))}");
        }

        /// <summary>Switches to her view while the screen is dark.</summary>
        public static void Arrive(float time)
        {
            isThere = true;
            arrival = time;
            if (model != null) model.gameObject.SetActive(true);
            if (body != null && body["Walk"] != null) body.Play("Walk");
            foreach (Victim victim in victims) victim.Guest.Stand(victim.Place, startYaw, false);
            Decor.LightFrom(back, middle);
        }

        /// <summary>
        /// How dark her screen is around the switch to her view. The flickering lamp alone would not hide it.
        /// </summary>
        public static float Blink(float time, float off, float on) =>
            Mathf.SmoothStep(0, 1, (time - off + FadeOut) / FadeOut)
                * (1 - Mathf.SmoothStep(0, 1, (time - on) / FadeIn));

        /// <param name="turned">How far the survivors have turned towards her, from 0 to 1.</param>
        /// <param name="blow">The moment they start to fall.</param>
        public static void Play(float before, float time, float turned, float blow)
        {
            if (!isThere) return;
            if (before < StepsEnd - 0.2f && time >= StepsEnd - 0.2f && body != null && body["idle"] != null)
                body.CrossFade("idle", 0.25f);
            for (int i = 0; i < victims.Count; i++)
            {
                Victim victim = victims[i];
                if (turned > 0) victim.Guest.Stand(victim.Place, startYaw + victim.Turn * turned, turned > 0.5f);
                float falls = blow + i * FallEach;
                if (before < falls && time >= falls) victim.Guest.Fall(feet, Push);
            }

            // She is already walking when the light comes back, and slows down as she reaches them.
            float left = 1 - Mathf.InverseLerp(arrival, StepsEnd, time);
            float stride = (time - arrival) / StepSeconds * Mathf.PI, walking = Mathf.Clamp01(left * 3);
            Vector3 sideways = Vector3.Cross(Vector3.up, back);
            Vector3 steps = back * (StepsLength * left * left)
                + (Vector3.down * (Mathf.Abs(Mathf.Sin(stride)) * StepRise)
                + sideways * (Mathf.Sin(stride) * StepSway)) * walking;

            float lean = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(blow - 0.4f, blow, time))
                * (1 - 0.6f * Mathf.InverseLerp(blow, blow + 0.6f, time));
            Vector3 sway = new Vector3(Mathf.Sin(time * 2.1f) * 0.012f, Mathf.Sin(time * 3.7f) * 0.008f, 0);
            Vector3 here = eyes + steps - back * (0.12f * lean) + sway;

            Vector3 target = middle + Vector3.up * HeadHeight;
            float down = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(blow + 0.1f, blow + 0.8f, time));
            target += Vector3.down * (0.75f * down);
            view.transform.SetPositionAndRotation(here,
                Quaternion.LookRotation(target - eyes) * Quaternion.Euler(0, 0, Mathf.Sin(time * 1.6f) * 0.8f));
            view.fieldOfView = FieldOfView;
        }

        /// <summary>Attaches her body to the camera by the neck. Runs after the animation.</summary>
        public static void LateUpdate()
        {
            if (model == null || view == null || !model.gameObject.activeSelf) return;
            Vector3 forward = view.transform.forward;
            forward.y = 0;
            forward.Normalize();
            head.localScale = Vector3.one * 0.001f; // Hide the head, because the camera sits inside it.
            model.rotation = Quaternion.LookRotation(forward);
            model.position += view.transform.position - forward * (GrannyPlayer.NeckBehind * Forest.Scale)
                + Vector3.down * (GrannyPlayer.NeckBelow * Forest.Scale) - neck.position;
        }
    }
}
