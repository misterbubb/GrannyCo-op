using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Game
{
    /// <summary>
    /// Gives every player a bed of their own. The game has one wake-up animation made for one bed. For the other beds
    /// the camera movement is transformed each frame after the animation has run.
    /// </summary>
    public static class WakeUp
    {
        private readonly struct Bed
        {
            public readonly Vector3 Middle;
            public readonly Quaternion Facing;
            public readonly bool Mirrored;
            public readonly string FreeSpot;

            /// <param name="yaw">The direction from the middle of the bed to the player's head.</param>
            /// <param name="mirrored">True if the free side is on the right of someone lying in the bed.</param>
            /// <param name="freeSpot">Where the game puts a player who crawls out from under this bed.</param>
            public Bed(float x, float z, float yaw, bool mirrored, string freeSpot)
            {
                Middle = new Vector3(x, MattressTop, z);
                Facing = Quaternion.Euler(0, yaw, 0);
                Mirrored = mirrored;
                FreeSpot = freeSpot;
            }
        }

        private const float MattressTop = 21.74f;

        // Measured in the house model, where the beds are part of the room.
        private static readonly Bed[] beds =
        {
            new Bed(17.77f, -5.69f, 0, false, "PlayerOutsideBed3"), // The game's own bed.
            new Bed(-4.60f, -10.84f, 90, false, "PlayerOutsideBed2"),
            new Bed(-18.93f, 10.10f, 0, true, "PlayerOutsideBed1"),
            // There are only three beds, so the fourth player lies at the foot of this one.
            new Bed(-18.93f, 10.10f, 180, false, "PlayerOutsideBed1"),
        };

        // Position of the light on the mattress, beside the player's legs.
        private static readonly Vector3 lightSpot = new Vector3(-1, 0, -1.2f);
        private const float FlashlightRise = 0.09f;
        private const float LanternRise = 0.65f; // Its pivot is the top of the ring.

        private static bool moved;
        private static Bed bed;
        private static Transform camera;
        private static Vector3 placedPosition, standPosition;
        private static Quaternion placedRotation, standRotation;

        public static void Build()
        {
            int number = Session.Local.Id % beds.Length;
            bed = beds[number];
            moved = number != 0;
            CoopLog.Info($"This player wakes up in bed {number}");
            if (!moved) return;

            startNewDay day = SceneIndex.Script<startNewDay>();
            camera = day.animationHolder.transform;
            placedPosition = Vector3.positiveInfinity;

            Transform player = LocalPlayer.Object.transform;
            standPosition = Transfer(player.position);
            standRotation = Transfer(player.rotation);
            CheckStandingRoom();

            Transfer(day.bloodOnBed.transform);
            PutOnBed(day.FlashligtTable.transform, FlashlightRise);
            PutOnBed(day.LanternTable.transform, LanternRise);
        }

        /// <summary>Runs after the animation has placed the camera.</summary>
        public static void LateUpdate()
        {
            if (!moved || camera == null || !camera.gameObject.activeInHierarchy) return;

            // Once the animation has ended it no longer moves the camera.
            if (camera.localPosition != placedPosition || camera.localRotation != placedRotation)
            {
                Transfer(camera);
                placedPosition = camera.localPosition;
                placedRotation = camera.localRotation;
            }

            // The game enables the player when the animation ends and expects them at the camera's position.
            if (!LocalPlayer.IsVisible)
                LocalPlayer.Object.transform.SetPositionAndRotation(standPosition, standRotation);
        }

        /// <summary>
        /// The camera stops slightly further from the bed than the free spot, so check that nothing is in between.
        /// </summary>
        private static void CheckStandingRoom()
        {
            GameObject free = GameObject.Find(bed.FreeSpot);
            if (free == null)
            {
                CoopLog.Warn($"{bed.FreeSpot} was not found");
                return;
            }
            Vector3 from = free.transform.position;
            from.y = standPosition.y;
            bool blocked = Physics.Linecast(from, standPosition, out RaycastHit hit, 1, QueryTriggerInteraction.Ignore);
            CoopLog.Info($"Standing up at {standPosition}, {(blocked ? "blocked by " + hit.collider.name : "free")}");
            if (blocked) standPosition = from;
        }

        private static void PutOnBed(Transform item, float rise)
        {
            item.rotation = Transfer(item.rotation);
            item.position = Transfer(beds[0].Middle + lightSpot + Vector3.up * rise);
        }

        private static void Transfer(Transform item) =>
            item.SetPositionAndRotation(Transfer(item.position), Transfer(item.rotation));

        /// <summary>Maps a position at the game's own bed to the same position at this player's bed.</summary>
        private static Vector3 Transfer(Vector3 position)
        {
            Vector3 local = Quaternion.Inverse(beds[0].Facing) * (position - beds[0].Middle);
            if (bed.Mirrored) local.x = -local.x;
            return bed.Middle + bed.Facing * local;
        }

        private static Quaternion Transfer(Quaternion rotation)
        {
            Quaternion local = Quaternion.Inverse(beds[0].Facing) * rotation;
            if (bed.Mirrored) local = new Quaternion(local.x, -local.y, -local.z, local.w);
            return bed.Facing * local;
        }
    }
}
