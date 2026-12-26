using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace GrannyCoop.Voice
{
    /// <summary>How a voice arrives at the listener.</summary>
    internal struct Heard
    {
        public float Gain;   // From 0 to 1.
        public float Cutoff; // Low-pass frequency in hertz.
        public Vector3 From; // The apparent position of the voice.
        public string How;   // For the log.
    }

    /// <summary>
    /// Calculates how voices travel through the house: straight through walls, which block most of the sound, or
    /// around them through open doors along a walkable path. The louder of the two is used.
    /// </summary>
    internal static class Acoustics
    {
        private const float UnitsPerMetre = 2.25f; // The camera is 3.72 units above the floor.
        private const float Near = 1.5f, Falloff = 0.22f, FadeFrom = 18, Silent = 26; // In metres.
        private const int Solid = 1 << 0 | 1 << 9; // The house with everything in it, and doors.
        private const int MostObstacles = 8;
        // Anything smaller is furniture, which does not block sound.
        private const float WallHeight = 5, WallWidth = 3;
        private const float HeadHeight = 3.2f;
        private const float FloorSearch = 5, PathEndsNear = 2;
        private const float TurnGain = 0.85f, TurnCutoff = 0.75f;

        private enum Kind { Nothing, Wall, Door }

        private static readonly Dictionary<IntPtr, Kind> kinds = new Dictionary<IntPtr, Kind>();
        private static NavMeshPath path;

        public static void Build()
        {
            kinds.Clear();
            path = new NavMeshPath();
        }

        /// <summary>Returns how a voice sounds between two positions.</summary>
        public static Heard Between(Vector3 mouth, Vector3 ears)
        {
            float distance = Vector3.Distance(mouth, ears);
            Heard straight =
                new Heard { Gain = Loudness(distance), Cutoff = Air(distance), From = mouth, How = "in the open" };
            if (straight.Gain <= 0) return straight;
            int walls = 0, doors = 0, floors = 0;
            Count(ears, mouth, ref walls, ref doors, ref floors);
            if (walls + doors + floors == 0) return straight;
            straight.Gain *= Mathf.Pow(0.3f, walls) * Mathf.Pow(0.5f, doors) * Mathf.Pow(0.12f, floors);
            straight.Cutoff = Mathf.Min(straight.Cutoff, floors > 0 ? 500 : walls > 0 ? 900 : 1600);
            straight.How = $"through {walls} walls, {doors} doors, {floors} floors";
            Heard round = Round(mouth, ears);
            return round.Gain > straight.Gain ? round : straight;
        }

        /// <summary>The amount of reverb, based on the distance to the surrounding walls.</summary>
        public static float Ring(Vector3 place)
        {
            float sum = 0;
            foreach (Vector3 way in new[] { Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                // Open sky reflects nothing.
                sum += Physics.Raycast(place, way, out RaycastHit hit, 40, Solid, QueryTriggerInteraction.Ignore)
                    ? hit.distance : 0;
            }
            return Mathf.Clamp((sum / 5 - 2.5f) * 0.06f, 0.03f, 0.4f);
        }

        /// <summary>The nearest walkable floor.</summary>
        public static bool FindFloor(Vector3 place, out Vector3 floor)
        {
            bool found = NavMesh.SamplePosition(place, out NavMeshHit hit, FloorSearch, -1);
            floor = found ? hit.position : place;
            return found;
        }

        private static float Loudness(float distance)
        {
            float metres = distance / UnitsPerMetre;
            return 1 / (1 + Mathf.Max(0, metres - Near) * Falloff)
                * (1 - Mathf.SmoothStep(0, 1, (metres - FadeFrom) / (Silent - FadeFrom)));
        }

        private static float Air(float distance) =>
            Mathf.Lerp(VoiceFilter.Clear, 3000, distance / (Silent * UnitsPerMetre));

        /// <summary>
        /// Counts obstacles by stepping from hit to hit, because the whole house is a single collider.
        /// </summary>
        private static void Count(Vector3 from, Vector3 to, ref int walls, ref int doors, ref int floors)
        {
            Vector3 way = (to - from).normalized;
            for (int i = 0; i < MostObstacles; i++)
            {
                float left = Vector3.Dot(to - from, way);
                if (left <= 0.05f || !Physics.Raycast(from, way, out RaycastHit hit, left, Solid,
                    QueryTriggerInteraction.Ignore))
                {
                    return;
                }
                Kind kind = KindOf(hit.collider);
                if (kind == Kind.Door)
                {
                    doors++;
                }
                else if (kind == Kind.Wall)
                {
                    if (Mathf.Abs(hit.normal.y) > 0.7f) floors++; else walls++;
                }
                from = hit.point + way * 0.05f;
            }
        }

        private static Kind KindOf(Collider collider)
        {
            if (kinds.TryGetValue(collider.Pointer, out Kind known)) return known;
            Vector3 size = collider.bounds.size;
            float wide = Mathf.Max(size.x, size.z), high = size.y;
            string name = collider.name;
            Kind kind = collider.gameObject.layer == 9
                || name.Contains("Door", StringComparison.OrdinalIgnoreCase) && high > WallWidth ? Kind.Door
                : wide >= WallHeight && high >= WallWidth || Mathf.Min(size.x, size.z) >= WallHeight ? Kind.Wall
                    : Kind.Nothing;
            kinds[collider.Pointer] = kind;
            if (kind != Kind.Nothing)
                CoopLog.Trace($"For voices {name} is a {kind.ToString().ToLowerInvariant()}: {size}");
            return kind;
        }

        /// <summary>
        /// The path around walls. The voice comes from the first corner in view. Closed doors block the path.
        /// </summary>
        private static Heard Round(Vector3 mouth, Vector3 ears)
        {
            Heard none = new Heard { From = mouth };
            if (!FindFloor(mouth, out Vector3 start) || !FindFloor(ears, out Vector3 end)
                || !NavMesh.CalculatePath(start, end, -1, path))
            {
                return none;
            }
            Vector3[] corners = path.corners;
            if (corners.Length < 2 || Vector3.Distance(corners[corners.Length - 1], end) > PathEndsNear) return none;
            float length = 0;
            for (int i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
                Vector3 opening = corners[i] + Vector3.up * HeadHeight;
                float rest = Vector3.Distance(opening, ears);
                if (Loudness(length + rest) <= 0) return none;
                int walls = 0, doors = 0, floors = 0;
                Count(ears, opening, ref walls, ref doors, ref floors);
                if (walls + doors + floors > 0) continue;
                return new Heard
                {
                    Gain = Loudness(length + rest) * Mathf.Pow(TurnGain, i),
                        Cutoff = Mathf.Max(1500, Air(length + rest) * Mathf.Pow(TurnCutoff, i)),
                    From = opening, How = $"round {i} corners, {length + rest:F1} long",
                };
            }
            return none;
        }
    }
}
