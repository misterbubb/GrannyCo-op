using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.Players;
using UnityEngine;
using UnityEngine.AI;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// A player waiting in the lobby. New players walk in from the dark, and leaving ones walk off again.
    /// </summary>
    internal sealed class Guest
    {
        private const float WalkSpeed = 1.15f;
        private const float TurnRate = 7;
        private const float GazeRate = 6, GazeSideways = 50, GazeUpDown = 22;
        private const float NeckShare = 0.4f;
        private const float NodDegrees = 9;
        private const float NameRise = 0.22f;
        private const float HatRise = 0.18f;
        // The bone rotation in the pose the hats were fitted to.
        private static readonly Quaternion skullLevel =
            Quaternion.LookRotation(new Vector3(0, -0.36f, 0.93f), new Vector3(0.02f, 0.93f, 0.36f));
        // The speed at which the walk animation matches the skeleton at full size.
        private const float WalkAnimationSpeed = 2.5f;

        // From the middle outwards, so the group looks balanced at any size.
        private static readonly Vector3[] spots =
        {
            new Vector3(14.55f, 0, 72.1f), new Vector3(13.6f, 0, 72.1f), new Vector3(15.5f, 0, 72.4f),
                new Vector3(12.8f, 0, 72.3f),
        };
        private static readonly Vector3 dark = new Vector3(8.4f, 0, 70.8f);
        private const float PathBehind = 70.8f;

        private readonly GameObject body;
        private readonly Animator animator;
        private readonly HandLight light;
        private readonly Transform face, skull, spine, neck;
        private readonly Transform[] arms;
        private readonly Queue<Vector3> path = new Queue<Vector3>();
        private Vector3 position;
        private GameObject hat;
        private int dressedFor = -1;
        private bool leaving;
        private bool isPlaced, facesGranny;
        private Ragdoll ragdoll;
        private float nod;
        private Vector2 gaze; // Head rotation in degrees.

        /// <param name="player">Null for the local player while there is no session.</param>
        public Guest(Player player, bool isLocal, int slot, bool walksIn)
        {
            IsLocal = isLocal;
            Player = player;
            Slot = slot;
            body = Object.Instantiate(HouseModels.Skeleton);
            body.name = "Lobby skeleton";
            // The walk animation calls it for footsteps, so it is disabled and not removed.
            body.GetComponent<SkeletonWanderer>().enabled = false;
            body.GetComponent<NavMeshAgent>().enabled = false;
            foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (ParticleSystem particles in body.GetComponentsInChildren<ParticleSystem>(true))
                particles.gameObject.SetActive(false);
            body.transform.localScale *= Forest.Scale;

            animator = body.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            face = Carried.Bone(body, "headfront");
            skull = Carried.Bone(body, "Head");
            spine = Carried.Bone(body, "Spine01");
            neck = Carried.Bone(body, "neck");
            arms = Ragdoll.ArmsOf(body);
            light = new HandLight(body, HouseModels.Lantern, HouseModels.Flashlight, Forest.Scale);

            position = Forest.OnGround(walksIn ? dark : Spot);
            if (walksIn) WalkTo(new Vector3(Spot.x, 0, PathBehind), Spot);
            body.transform.SetPositionAndRotation(position,
                Quaternion.LookRotation(Flat(walksIn ? Spot - dark : Forest.View.transform.position - position)));
            body.SetActive(true);
            animator.speed = Random.Range(0.9f, 1.1f);
        }

        public Player Player { get; set; }
        public int Slot { get; }

        /// <summary>True once a leaving player is out of sight.</summary>
        public bool IsGone => leaving && path.Count == 0;
        public bool IsLeaving => leaving;
        public bool IsLocal { get; }
        public Vector3 Place => Forest.OnGround(Spot);
        public Vector3 NamePosition => face.position + Vector3.up * (hat == null ? NameRise : NameRise + HatRise);

        private Vector3 Spot => spots[Slot];

        /// <summary>The head position for this spot.</summary>
        public static Vector3 HeadIn(int slot) => Forest.OnGround(spots[slot]) + Vector3.up * 1.15f;

        public void Leave()
        {
            leaving = true;
            WalkTo(new Vector3(Spot.x, 0, PathBehind), dark);
        }

        /// <summary>Moves the player to another spot and stops looking at the camera.</summary>
        /// <param name="atGranny">Whether Granny is in front of them.</param>
        public void Stand(Vector3 place, float yaw, bool atGranny)
        {
            path.Clear();
            isPlaced = true;
            facesGranny = atGranny;
            position = place;
            body.transform.SetPositionAndRotation(place, Quaternion.Euler(0, yaw, 0));
        }

        public void Hide() => body.SetActive(false);

        /// <summary>Falls like a caught player in the house.</summary>
        /// <param name="from">Where the blow comes from.</param>
        public void Fall(Vector3 from, float push)
        {
            path.Clear();
            animator.SetBool("IsWalking", false);
            animator.speed = 0;
            light.Show(LightKind.None);
            ragdoll = new Ragdoll(body.transform, Flat(from - position).normalized, Forest.Scale, push);
        }

        public void Remove() => Object.Destroy(body);

        private void WalkTo(params Vector3[] points)
        {
            path.Clear();
            foreach (Vector3 point in points) path.Enqueue(point);
        }

        public void Update()
        {
            if (ragdoll != null) return;
            bool walking = path.Count > 0;
            Vector3 facing = Flat(Forest.View.transform.position - position);
            if (walking)
            {
                Vector3 way = Flat(path.Peek() - position);
                float step = WalkSpeed * Time.deltaTime;
                if (way.magnitude <= step) path.Dequeue();
                else facing = way;
                position = Forest.OnGround(position + Vector3.ClampMagnitude(way, step));
            }
            if (!isPlaced)
            {
                body.transform.SetPositionAndRotation(position,
                    Quaternion.Slerp(body.transform.rotation, Quaternion.LookRotation(facing),
                    1 - Mathf.Exp(-TurnRate * Time.deltaTime)));
            }
            animator.SetBool("IsWalking", walking);
            animator.SetFloat("Speed", walking ? WalkAnimationSpeed : 0, 0.1f, Time.deltaTime);
            if (walking) animator.speed = WalkSpeed / (WalkAnimationSpeed * Forest.Scale);
            else if (animator.speed > 1.1f) animator.speed = 1;
        }

        /// <summary>Runs after the animation.</summary>
        public void LateUpdate()
        {
            if (ragdoll != null)
            {
                ragdoll.Pose(body.transform, spine, neck, arms);
                return;
            }
            LightKind wanted = LobbyRules.Light;
            if (light.Kind != wanted) light.Show(wanted);
            if (!isPlaced) TurnHead();
            nod = Mathf.Lerp(nod, Player == null && !IsLocal ? 0 : Voice.VoiceChat.LevelOf(Player) * NodDegrees,
                1 - Mathf.Exp(-14 * Time.deltaTime));
            if (nod > 0.05f) Turn(skull, new Vector2(-nod, 0));
            Quaternion facing = body.transform.rotation;
            // Flashlights point at the ground and not into the camera, except when facing Granny.
            light.Pose(facing, facing * Quaternion.Euler(facesGranny ? -4 : 18, 0, 0));

            if (dressedFor != Decor.Current) ChangeHat();
        }

        /// <summary>The mouse position this player looks at, or null.</summary>
        public Vector3? LooksAt { get; set; }

        /// <summary>Makes the head follow the mouse. The neck takes part of the rotation.</summary>
        private void TurnHead()
        {
            Vector2 wanted = Vector2.zero;
            if (LooksAt is Vector3 target && path.Count == 0)
            {
                Vector3 way = body.transform.InverseTransformDirection(target - face.position);
                float side = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg,
                    down = -Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude) * Mathf.Rad2Deg;
                wanted = new Vector2(Mathf.Clamp(down, -GazeUpDown, GazeUpDown),
                    Mathf.Clamp(side, -GazeSideways, GazeSideways));
            }
            gaze = Vector2.Lerp(gaze, wanted, 1 - Mathf.Exp(-GazeRate * Time.unscaledDeltaTime));
            if (gaze.sqrMagnitude < 0.01f) return;
            Turn(neck, gaze * NeckShare);
            Turn(skull, gaze * (1 - NeckShare));
        }

        private void Turn(Transform bone, Vector2 degrees)
        {
            Quaternion own = body.transform.rotation;
            bone.rotation = own * Quaternion.Euler(degrees.x, degrees.y, 0) * Quaternion.Inverse(own) * bone.rotation;
        }

        private void ChangeHat()
        {
            dressedFor = Decor.Current;
            if (hat != null) Object.Destroy(hat);
            hat = null;
            Decor.HatFit fit = Decor.Hat;
            if (fit == null) return;
            hat = Carried.Copy(fit.Original, skull, fit.Original.transform.lossyScale * (fit.Size * Forest.Scale));
            // Placed once, then moves with the skull.
            Quaternion head = skull.rotation * Quaternion.Inverse(skullLevel);
            hat.transform.SetPositionAndRotation(skull.position + head * fit.Offset * Forest.Scale,
                head * fit.Rotation);
        }

        private static Vector3 Flat(Vector3 direction) => new Vector3(direction.x, 0, direction.z);
    }
}
