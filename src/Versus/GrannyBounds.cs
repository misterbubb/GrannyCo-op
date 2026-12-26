using GrannyCoop.UI;
using UnityEngine;
using UnityEngine.AI;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Keeps a player Granny out of places the AI Granny can't reach. She would get stuck in the holes meant for
    /// survivors, so she stops at drops, can't enter areas that are cut off from her navigation mesh, and is moved
    /// back if she gets there anyway. Flat ground never blocks her.
    /// </summary>
    internal static class GrannyBounds
    {
        private const int Walls = 1;
        private const float MapReach = 2, AsideOnMap = 0.9f, HeightOnMap = 1.2f;
        private const float KneeHeight = 0.6f, DeepestStep = 1.3f, Fallen = 1.6f;
        private const float FarAway = 30;
        private const float ThinkEach = 5, LogEach = 2;

        // Parts of the navigation mesh that are not connected to Granny's own. None of these overlap a place she can
        // walk.
        private static readonly (string Name, Vector3 Low, Vector3 High)[] cutOff =
        {
            ("the spider's tunnels", new Vector3(-20, 1.9f, -41), new Vector3(41, 5.5f, -8)),
            ("the tunnel by the old house", new Vector3(-19, 9, -40), new Vector3(-11.5f, 11.6f, -33)),
            ("the end of the tunnels", new Vector3(13, 2, -61), new Vector3(41, 12, -40.35f)),
            ("the crawlspace beside the cellar", new Vector3(8.6f, 6.8f, -3), new Vector3(11.6f, 9.5f, 8.9f)),
            ("the crawlspace behind the cellar", new Vector3(-4.5f, 6.8f, 9.9f), new Vector3(2.8f, 9.5f, 12)),
        };

        // The last position on the navigation mesh, and the last one with solid ground below.
        private static Vector3 known, firm;
        private static float nextThought, nextLog;

        /// <summary>Resets the known positions after Granny was placed somewhere else.</summary>
        public static void Begin(Vector3 feet)
        {
            if (!IsOnMap(feet, out Vector3 nearest) && NavMesh.SamplePosition(feet, out NavMeshHit far, FarAway, -1))
                nearest = far.position;
            known = firm = nearest;
        }

        /// <summary>Returns true if Granny has to be moved, and where to.</summary>
        public static bool Correct(Vector3 feet, out Vector3 allowed)
        {
            allowed = feet;
            // The last known position is always a fair one. If it counts as cut off, don't trap her there.
            string place = CutOffAt(known) == null ? CutOffAt(feet) : null;
            if (place == null && IsOnMap(feet, out _))
            {
                known = firm = feet;
                return false;
            }
            if (place == null && feet.y > known.y - Fallen)
            {
                if (HasFloor(feet))
                {
                    firm = feet;
                    return false;
                }
                // Allow sliding along the edge.
                Vector3 sideways = new Vector3(feet.x, firm.y, firm.z), forwards = new Vector3(firm.x, firm.y, feet.z);
                allowed = CanStand(sideways) ? sideways : CanStand(forwards) ? forwards : firm;
                Tell($"stops at the edge of a drop at {feet}");
                return true;
            }
            bool walkedIn = place != null && CutOffAt(firm) == null && Vector3.Distance(firm, feet) < 1;
            allowed = walkedIn ? firm : known;
            Tell(walkedIn ? $"stays out of {place} at {feet}"
                : $"is put back to {allowed}, because she was in {place ?? "a hole"} at {feet}");
            return true;
        }

        private static bool CanStand(Vector3 feet) => CutOffAt(feet) == null && HasFloor(feet);

        private static bool IsOnMap(Vector3 feet, out Vector3 nearest)
        {
            bool found = NavMesh.SamplePosition(feet, out NavMeshHit hit, MapReach, -1);
            nearest = found ? hit.position : feet;
            Vector3 way = nearest - feet;
            return found && Mathf.Abs(way.y) < HeightOnMap && way.x * way.x + way.z * way.z < AsideOnMap * AsideOnMap
                && (way.sqrMagnitude < 0.01f || HasFloor(feet));
        }

        private static bool HasFloor(Vector3 feet) =>
            Physics.Raycast(feet + Vector3.up * KneeHeight, Vector3.down, KneeHeight + DeepestStep, Walls,
                QueryTriggerInteraction.Ignore);

        /// <summary>
        /// Compares the coordinates itself, because Bounds.Contains is unreliable here: Il2CppInterop reads its
        /// one-byte result as four bytes and nearly always returns true.
        /// </summary>
        private static string CutOffAt(Vector3 feet)
        {
            foreach ((string name, Vector3 low, Vector3 high) in cutOff)
            {
                if (feet.x >= low.x && feet.x <= high.x && feet.y >= low.y && feet.y <= high.y
                    && feet.z >= low.z && feet.z <= high.z)
                {
                    return name;
                }
            }
            return null;
        }

        private static void Tell(string what)
        {
            if (Time.time >= nextThought) Hud.Think("I can't go down there");
            nextThought = Time.time + ThinkEach; // Shows once for as long as she keeps trying.
            if (Time.time < nextLog) return;
            nextLog = Time.time + LogEach;
            CoopLog.Info($"Granny {what}");
        }
    }
}
