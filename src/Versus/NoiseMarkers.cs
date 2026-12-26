using System.Collections.Generic;
using GrannyCoop.Players;
using GrannyCoop.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Shows noises to a player Granny: a marker at the place of the noise, visible through walls for a few seconds.
    /// It does not follow whoever made the noise.
    /// </summary>
    internal static class NoiseMarkers
    {
        // The same vase breaks on every machine at almost the same time.
        private const float SamePlace = 4, SameNoiseSeconds = 1.5f;
        private const float OwnNoise = 3;       // Ignore things she bumps into herself.
        private const float SettleSeconds = 3;  // Objects are still settling at the start of a day.
        private const float MarkHeight = 0.8f;
        private const float OtherFloor = 4;
        private const float FadeSeconds = 0.8f, AppearSeconds = 0.12f, RingSeconds = 1.1f;
        private const float RingSize = 170, DotSize = 26, ArrowSize = 44, EdgeArrowDistance = 46;
        private const int MostMarks = 6;
        private static readonly Color red = new Color(0.86f, 0.16f, 0.11f);

        private sealed class Mark
        {
            public Vector3 Place;
            public float Since = float.NegativeInfinity;
            public Image Near, Far, Dot, Arrow;
        }

        private static readonly List<Mark> marks = new List<Mark>();
        private static GameObject canvas;
        private static float listensFrom;

        public static void Build()
        {
            marks.Clear();
            listensFrom = float.PositiveInfinity;
            canvas = Style.CreateCanvas("GrannyEars", 55);
            Sprite ring = Style.LoadSprite("PingRing.png"), dot = Style.LoadSprite("PingDot.png"),
                arrow = Style.LoadSprite("PingArrow.png");
            for (int i = 0; i < MostMarks; i++)
            {
                marks.Add(new Mark
                {
                    Near = Style.CreateImage(canvas.transform, ring), Far = Style.CreateImage(canvas.transform, ring),
                    Dot = Style.CreateImage(canvas.transform, dot), Arrow = Style.CreateImage(canvas.transform, arrow),
                });
                Hide(marks[i]);
            }
        }

        public static void Listen() => listensFrom = Time.time + SettleSeconds;

        public static void Cover()
        {
            listensFrom = float.PositiveInfinity;
            foreach (Mark mark in marks)
            {
                mark.Since = float.NegativeInfinity;
                Hide(mark);
            }
        }

        /// <param name="who">Whose machine reported it. Only used for the log.</param>
        public static void Hear(Vector3 place, string who)
        {
            float now = Time.time;
            if (now < listensFrom || GrannyMode.Settings.NoiseSeconds <= 0) return;
            float distance = Vector3.Distance(place, LocalPlayer.Feet);
            if (distance < OwnNoise)
            {
                CoopLog.Trace($"Noise at {place} from {who} is right next to Granny");
                return;
            }

            Mark mark = marks.Find(other => now - other.Since < GrannyMode.Settings.NoiseSeconds
                && Vector3.Distance(other.Place, place) < SamePlace);
            if (mark != null && now - mark.Since < SameNoiseSeconds) return;
            if (mark == null)
            {
                mark = marks[0];
                foreach (Mark other in marks) if (other.Since < mark.Since) mark = other;
            }
            mark.Place = place;
            mark.Since = now;
            CoopLog.Info($"Granny heard a noise at {place}, {distance:F1} away, from {who}");
        }

        /// <summary>Runs after the camera has moved.</summary>
        public static void LateUpdate()
        {
            Camera view = LocalPlayer.View;
            foreach (Mark mark in marks)
            {
                float age = Time.time - mark.Since;
                if (age < GrannyMode.Settings.NoiseSeconds) Show(mark, view, age);
                else if (mark.Dot.enabled) Hide(mark);
            }
        }

        private static void Hide(Mark mark)
        {
            mark.Near.enabled = mark.Far.enabled = mark.Dot.enabled = mark.Arrow.enabled = false;
        }

        private static void Show(Mark mark, Camera view, float age)
        {
            Marker at = new Marker(view, mark.Place + Vector3.up * MarkHeight);
            float strength = Mathf.Clamp01(age / AppearSeconds)
                * Mathf.Clamp01((GrannyMode.Settings.NoiseSeconds - age) / FadeSeconds);
            float size = Mathf.Clamp(20 / Mathf.Max(1, Vector3.Distance(view.transform.position, mark.Place)), 0.6f,
                1.15f);
            Vector2 spot = at.Spot;
            Ring(mark.Near, spot, age / RingSeconds, size, strength);
            Ring(mark.Far, spot, age / RingSeconds + 0.5f, size, strength);
            Place(mark.Dot, spot, DotSize * size, strength);

            // Points the way at the edge of the screen, or up and down for other floors.
            float higher = mark.Place.y - LocalPlayer.Feet.y;
            bool isOnOtherFloor = Mathf.Abs(higher) > OtherFloor;
            mark.Arrow.enabled = at.IsOutside || isOnOtherFloor;
            if (!mark.Arrow.enabled) return;
            Vector2 points = at.IsOutside ? at.Way : new Vector2(0, Mathf.Sign(higher));
            Place(mark.Arrow, spot + points * (EdgeArrowDistance * mark.Arrow.rectTransform.lossyScale.y), ArrowSize,
                strength);
            mark.Arrow.rectTransform.rotation =
                Quaternion.Euler(0, 0, Mathf.Atan2(points.y, points.x) * Mathf.Rad2Deg - 90);
        }

        private static void Ring(Image ring, Vector2 spot, float turn, float size, float strength)
        {
            float part = Mathf.Repeat(turn, 1);
            Place(ring, spot, RingSize * size * Mathf.Lerp(0.2f, 1, Mathf.Sqrt(part)), strength * (1 - part));
        }

        private static void Place(Image image, Vector2 spot, float size, float strength)
        {
            image.enabled = true;
            image.color = new Color(red.r, red.g, red.b, strength);
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.rectTransform.position = new Vector3(spot.x, spot.y, 0);
        }
    }
}
