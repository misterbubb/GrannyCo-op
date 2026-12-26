using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>Copies of the game's item models for a teammate's hands.</summary>
    internal static class Carried
    {
        /// <summary>From the wrist to the middle of the palm.</summary>
        public const float PalmReach = 0.22f;

        /// <summary>The size of the collider that makes an offered item easy to look at.</summary>
        public const float OfferRadius = 0.35f;

        private const int IgnorePlayerLayer = 17;

        public static Transform Bone(GameObject body, string name)
        {
            foreach (Transform bone in body.GetComponentsInChildren<Transform>(true))
                if (bone.name == name) return bone;
            throw new System.InvalidOperationException($"The skeleton has no bone called {name}");
        }

        /// <summary>
        /// Copies only the visible parts. The copy has no scripts or colliders, so it can't be picked up or bumped
        /// into.
        /// </summary>
        /// <param name="size">The world scale of the copy, regardless of the scale of the hand.</param>
        public static GameObject Copy(GameObject original, Transform hand, Vector3 size)
        {
            GameObject copy = Object.Instantiate(original);
            copy.transform.SetParent(hand, false);
            foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.Destroy(script);
            foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true)) Object.Destroy(collider);
            foreach (Transform part in copy.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = hand.gameObject.layer;
            Vector3 parent = hand.lossyScale;
            copy.transform.localScale = new Vector3(size.x / parent.x, size.y / parent.y, size.z / parent.z);
            copy.SetActive(true);
            return copy;
        }

        /// <summary>
        /// Copies a dropped item so that the game's own script can pick it up. It is on a layer that players don't
        /// collide with, and has a large sphere collider so that small keys are easy to look at.
        /// </summary>
        /// <param name="middle">The middle of the item relative to its pivot.</param>
        /// <param name="turn">Lays long items across the hand, so they don't point at the other player.</param>
        public static GameObject Offer(GameObject prefab, Transform hand, out Vector3 middle, out Quaternion turn)
        {
            GameObject copy = Copy(prefab, hand, prefab.transform.lossyScale);
            foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(body);
            foreach (Transform part in copy.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = IgnorePlayerLayer;
            // The game uses this name for the ornament. Its dropped version breaks, so it can't be picked up
            // normally.
            if (prefab.name == "ChristmasBall") copy.name = "ChristmasKula";

            copy.transform.rotation = Quaternion.identity;
            Bounds bounds = new Bounds(copy.transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer part in copy.GetComponentsInChildren<Renderer>(false))
            {
                if (part.TryCast<ParticleSystemRenderer>() != null) continue;
                if (any) bounds.Encapsulate(part.bounds);
                else bounds = part.bounds;
                any = true;
            }
            middle = copy.transform.InverseTransformPoint(bounds.center);
            turn = bounds.size.z > bounds.size.x ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;

            Vector3 scale = copy.transform.lossyScale;
            SphereCollider target = copy.AddComponent<SphereCollider>();
            target.center = middle;
            target.radius = OfferRadius / Mathf.Max(scale.x, scale.y, scale.z);
            return copy;
        }

        /// <summary>
        /// Rotates a bone so that the next one points in a direction. Weight 0 keeps the animated pose.
        /// </summary>
        public static void Point(Transform bone, Transform end, Vector3 direction, float weight = 1) =>
            bone.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(end.position - bone.position, direction), weight) * bone.rotation;
    }
}
