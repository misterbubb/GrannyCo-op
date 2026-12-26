using GrannyCoop.Lobby;
using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>
    /// Ragdoll physics for a teammate's skeleton. The game's player ragdoll is only a camera on a few invisible
    /// joints, so a copy of it falls here and drives the legs, chest and head of the skeleton.
    /// </summary>
    internal sealed class Ragdoll
    {
        private const float BackThickness = 0.2f;

        private readonly float thickness;
        private readonly GameObject holder;
        private readonly Transform legs, chest, head;
        private readonly Quaternion legsAtStart, chestAtStart, headAtStart, bodyTurn;
        private readonly Vector3 bodyOffset;

        /// <param name="body">The skeleton, standing where it was hit.</param>
        /// <param name="scale">The size of the skeleton relative to a player in the house.</param>
        /// <param name="ignored">Colliders the ragdoll must not touch.</param>
        public Ragdoll(Transform body, Vector3 toGranny, float scale, float push, params GameObject[] ignored)
        {
            thickness = BackThickness * scale;
            holder = Object.Instantiate(HouseModels.Ragdoll);
            holder.name = "Teammate ragdoll"; // The game looks for its own ragdoll by name.
            holder.transform.localScale *= scale;
            holder.transform.SetPositionAndRotation(body.position + Vector3.up * (0.05f * scale),
                Quaternion.LookRotation(toGranny));
            holder.SetActive(true);

            legs = Carried.Bone(holder, "Bone");
            chest = Carried.Bone(holder, "Spine1");
            head = Carried.Bone(holder, "head");
            legsAtStart = legs.rotation;
            chestAtStart = chest.rotation;
            headAtStart = head.rotation;
            Quaternion back = Quaternion.Inverse(legsAtStart);
            bodyOffset = back * (body.position - legs.position);
            bodyTurn = back * body.rotation;

            Collider[] parts = holder.GetComponentsInChildren<Collider>(true);
            foreach (GameObject other in ignored)
            {
                foreach (Collider hers in other.GetComponentsInChildren<Collider>(true))
                    foreach (Collider part in parts) Physics.IgnoreCollision(hers, part, true);
            }
            Knock(holder, toGranny, push);
        }

        /// <summary>Without a push the ragdoll just sinks down where it stands.</summary>
        public static void Knock(GameObject ragdoll, Vector3 toGranny, float push) =>
            Carried.Bone(ragdoll, "Spine1").GetComponent<Rigidbody>().AddForce(-toGranny * push,
                ForceMode.VelocityChange);

        /// <summary>Both upper arms, each followed by its forearm.</summary>
        public static Transform[] ArmsOf(GameObject skeleton) =>
            new[] { Carried.Bone(skeleton, "LeftArm"), Carried.Bone(skeleton, "LeftForeArm"),
                Carried.Bone(skeleton, "RightArm"), Carried.Bone(skeleton, "RightForeArm") };

        /// <summary>Applies the ragdoll to the skeleton. Runs after the animation.</summary>
        public void Pose(Transform body, Transform spine, Transform neck, Transform[] arms)
        {
            Move(body);
            Bend(spine, neck);
            Carried.Point(arms[0], arms[1], body.rotation * new Vector3(-1, 0.15f, 0), Fallen);
            Carried.Point(arms[2], arms[3], body.rotation * new Vector3(1, 0.15f, 0), Fallen);
        }

        /// <summary>How far it has fallen over, from 0 (upright) to 1 (on the floor).</summary>
        private float Fallen => Mathf.Clamp01(Quaternion.Angle(legsAtStart, legs.rotation) / 80);

        private void Move(Transform body) => body.SetPositionAndRotation(legs.position + legs.rotation * bodyOffset
            + Vector3.up * (thickness * Fallen), legs.rotation * bodyTurn);

        /// <summary>Bends the skeleton the way the ragdoll is bent.</summary>
        private void Bend(Transform spine, Transform neck)
        {
            Quaternion legsTurned = legs.rotation * Quaternion.Inverse(legsAtStart),
                chestTurned = chest.rotation * Quaternion.Inverse(chestAtStart),
                headTurned = head.rotation * Quaternion.Inverse(headAtStart);
            spine.rotation = chestTurned * Quaternion.Inverse(legsTurned) * spine.rotation;
            neck.rotation = headTurned * Quaternion.Inverse(chestTurned) * neck.rotation;
        }

        public void Remove() => Object.Destroy(holder);
    }
}
