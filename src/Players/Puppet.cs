using GrannyCoop.Net;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace GrannyCoop.Players
{
    /// <summary>A teammate, shown as the game's Halloween skeleton.</summary>
    public sealed class Puppet
    {
        public const float EyeHeight = 3.72f;
        private const float FollowRate = 16;
        private const float TeleportDistance = 4;
        private const float WalkAnimationSpeed = 2.5f;
        private const float LabelScale = 0.0032f;
        private const float LabelRise = 0.6f;
        private const float NodDegrees = 9; // The skull has no jaw, so it nods while they talk.
        // Dim enough to stay below the game's bloom threshold.
        private static readonly Color quietName = new Color(0.72f, 0.7f, 0.66f, 0.8f);
        private const float ReachSpeed = 4;
        private const float BodyStaysSeconds = 5;
        private const float PickUpRange = 5; // Same as in the game.
        // The game's first-person items are this much smaller than the real ones.
        private const float HandModelShrink = 3.35f;

        private readonly Player player;
        private readonly GameObject body;
        private readonly Animator animator;
        private readonly AudioSource voice;
        private readonly HandLight light;
        private readonly Transform head, label;
        private readonly Text nameText;
        private float nod;
        private readonly Transform face, hips, spine, neck, leftThigh, rightThigh, leftShin, rightShin, rightArm,
            rightForearm, rightHand, rightPalm;

        private const float ClimbBendRate = 9;

        private float climbBend;
        private Vector3 targetPosition;
        private float targetYaw, pitch, crouch, speed;
        private bool crouching, placed, fitted;
        private bool offering, offered, taken, watched;
        private readonly Transform[] arms;
        private Versus.Knockdown? knockdown;
        private Ragdoll ragdoll;
        private bool staged;
        private Vector3 stagedLook;
        private float knockedAt;
        private string hiddenIn;
        private readonly int bodyLayer;
        private float reach;
        private byte item = HeldItems.None, shownItem = HeldItems.None;
        private LightKind carriedLight;
        private GameObject itemModel;
        private Vector3 offerMiddle, offerPoint;
        private Quaternion offerTurn;

        public Puppet(Player player)
        {
            this.player = player;
            GameObject original = SceneIndex.Script<SkeletonWanderer>().gameObject;
            body = Object.Instantiate(original);
            body.name = "Teammate " + player.Name;
            body.tag = "Untagged";
            bodyLayer = body.layer;

            // The wandering script stays on the object but disabled, because the walk animation calls it for
            // footsteps.
            body.GetComponent<SkeletonWanderer>().enabled = false;
            body.GetComponent<NavMeshAgent>().enabled = false;
            foreach (Collider collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (ParticleSystem particles in body.GetComponentsInChildren<ParticleSystem>(true))
                particles.gameObject.SetActive(false);

            animator = body.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            face = Bone("headfront");
            hips = Bone("Hips");
            spine = Bone("Spine01");
            neck = Bone("neck");
            leftThigh = Bone("LeftUpLeg");
            rightThigh = Bone("RightUpLeg");
            leftShin = Bone("LeftLeg");
            rightShin = Bone("RightLeg");
            rightArm = Bone("RightArm");
            arms = Ragdoll.ArmsOf(body);
            rightForearm = Bone("RightForeArm");
            rightHand = Bone("RightHand");
            rightPalm = Bone("RightHand_end");
            startNewDay day = SceneIndex.Script<startNewDay>();
            light = new HandLight(body, day.LanternTable, day.FlashligtTable, 1);

            foreach (SkinnedMeshRenderer skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.updateWhenOffscreen = true;

            // Holds the voice and the name, and follows the skull.
            GameObject holder = new GameObject("Teammate head");
            head = holder.transform;
            head.SetParent(body.transform, false);
            voice = holder.AddComponent<AudioSource>();
            voice.spatialBlend = 1;
            voice.minDistance = 3;
            voice.maxDistance = 30;
            label = CreateLabel(player.Name, head, out nameText);
        }

        public Vector3 Feet => targetPosition;

        /// <summary>The position of their head, even while they are hidden.</summary>
        internal Vector3 Hideout => Views.Place ?? targetPosition + Vector3.up * EyeHeight;

        /// <summary>False until the first movement update arrives.</summary>
        public bool HasPosition { get; private set; }

        /// <summary>Lying on the floor after being caught.</summary>
        public bool IsDown => knockdown != null;

        /// <summary>Knocks this teammate down. The body stays where it falls until nobody here is looking.</summary>
        internal void KnockDown(Versus.Knockdown how)
        {
            if (IsDown) return;
            knockdown = how;
            knockedAt = Time.time;
            offering = false;
            crouching = false;
            crouch = 0;
            carriedLight = LightKind.None;
            item = HeldItems.None;
            body.SetActive(true);
            label.gameObject.SetActive(false);
            animator.speed = 0;
            if (how.UnderBed)
            {
                how.LieUnderBed(out Vector3 feet, out Quaternion rotation);
                body.transform.SetPositionAndRotation(feet, rotation);
                return;
            }
            body.transform.SetPositionAndRotation(how.Feet, Quaternion.LookRotation(how.ToGranny));
            // Granny often stands right in it and would kick it across the room.
            ragdoll = new Ragdoll(body.transform, how.ToGranny, 1, Versus.CatchScene.Push,
                SceneIndex.Script<EnemyAIGranny>().gameObject, LocalPlayer.Object);
        }

        /// <summary>Poses the skeleton in a scene for this frame.</summary>
        /// <param name="along">From the feet to the head.</param>
        /// <param name="chest">The direction the chest faces.</param>
        /// <param name="ground">The floor height. If the eyes are too low, the knees bend.</param>
        public void Stage(Vector3 eyes, Vector3 along, Vector3 chest, Vector3 look, float ground)
        {
            if (!staged)
            {
                GetUp();
                staged = true;
                offering = false;
                carriedLight = LightKind.None;
                item = HeldItems.None;
                label.gameObject.SetActive(false);
                animator.SetBool("IsWalking", false);
                animator.SetFloat("Speed", 0);
                animator.speed = 1;
            }
            stagedLook = look;
            along.Normalize();
            crouch = 0;
            Vector3 feet = eyes - along * EyeHeight;
            if (along.y > 0.95f && feet.y < ground)
            {
                crouch = BendFor(ground - feet.y);
                feet.y = ground;
            }
            else if (feet.y < ground + 0.2f)
            {
                // Keep the limbs above the floor when lying down.
                Vector3 level = new Vector3(along.x, 0, along.z).normalized;
                float rise = Mathf.Clamp((eyes.y - ground - 0.2f) / EyeHeight, 0, 0.9f);
                along = level * Mathf.Sqrt(1 - rise * rise) + Vector3.up * rise;
                feet = eyes - along * EyeHeight;
            }
            Vector3 front = Vector3.ProjectOnPlane(chest, along);
            if (front.magnitude < 0.05f) front = Vector3.ProjectOnPlane(Vector3.up, along);
            body.SetActive(true);
            body.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(front, along));
        }

        /// <summary>How far to crouch to be lower by this amount.</summary>
        private float BendFor(float lower)
        {
            float thigh = Vector3.Distance(leftThigh.position, leftShin.position);
            return Mathf.Acos(Mathf.Clamp(1 - lower / (2 * thigh), 0.2f, 1)) * Mathf.Rad2Deg / 75;
        }

        public void GetUp()
        {
            if (!IsDown) return;
            knockdown = null;
            ragdoll?.Remove();
            ragdoll = null;
            placed = false;
            label.gameObject.SetActive(true);
            body.SetActive(false); // Until their machine reports that they are up.
        }

        private bool IsForgotten(Camera viewer)
        {
            if (player.Status == PlayerStatus.Alive || Time.time - knockedAt < BodyStaysSeconds || viewer == null)
                return false;
            Vector3 middle = (head.position + body.transform.position) / 2, spot = viewer.WorldToViewportPoint(middle);
            return spot.z < 0 || spot.x < -0.3f || spot.x > 1.3f || spot.y < -0.3f || spot.y > 1.3f;
        }

        /// <summary>
        /// True if this teammate offers an item and the player looks right at it from close enough.
        /// </summary>
        public bool IsOfferInView(Transform view)
        {
            if (!offered || itemModel == null || !body.activeSelf) return false;
            Vector3 item = offerPoint - view.position;
            float along = Vector3.Dot(item, view.forward);
            return along > 0 && along < PickUpRange
                && Vector3.Distance(item, view.forward * along) < Carried.OfferRadius;
        }

        /// <summary>
        /// Climbing through the back window. The game moves them out of the house for that time, so nothing can
        /// happen to them.
        /// </summary>
        internal bool IsClimbing { get; private set; }

        /// <summary>Visible in the house, so not hiding or waking up.</summary>
        internal bool IsShown => HasPosition && body.activeSelf;
        internal ViewTrack Views { get; } = new ViewTrack();
        internal LightKind CarriedLight => carriedLight;
        internal byte Item => item;
        internal bool IsOffering => offering;

        /// <summary>
        /// Hides the body from the spectator camera inside its head. It keeps moving, so its footsteps are still
        /// heard.
        /// </summary>
        public void SetWatched(bool value)
        {
            if (watched == value) return;
            watched = value;
            // The next update shows it again where needed.
            if (itemModel != null) Object.Destroy(itemModel);
            itemModel = null;
            offered = false;
            shownItem = HeldItems.None;
            light.Show(LightKind.None);
            foreach (Transform part in body.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = value ? Game.WatchedView.HiddenLayer : bodyLayer;
        }

        public void Read(ByteReader reader)
        {
            PlayerFlags flags = (PlayerFlags)reader.Byte();
            Vector3 position = reader.Vector();
            targetYaw = reader.Float();
            pitch = reader.Float();
            item = reader.Byte();
            Views.Read(reader);

            if (IsDown || staged) return;
            bool climbs = WindowClimb.TryPose(player.Status == PlayerStatus.Alive && (flags & PlayerFlags.Visible) == 0
                ? Views.Camera : GameCameras.None, Hideout, out Vector3 climbFeet, out float climbYaw);
            if (climbs != IsClimbing)
            {
                CoopLog.Trace(
                    $"{player.Name} {(climbs ? "climbs through the window" : "is through the window")}, feet at "
                    + $"{(climbs ? climbFeet : position)}");
            }
            IsClimbing = climbs;
            if (climbs)
            {
                position = climbFeet;
                targetYaw = climbYaw;
                pitch = 0;
                climbBend = BendFor(EyeHeight - (Hideout.y - climbFeet.y));
            }
            string cupboard = (flags & PlayerFlags.Visible) != 0 ? Cupboards.Hiding(position) : null;
            if (cupboard != hiddenIn)
            {
                CoopLog.Trace(cupboard != null ? $"{player.Name} is out of sight in the {cupboard}"
                    : $"{player.Name} is in sight again, out of the {hiddenIn}");
            }
            hiddenIn = cupboard;
            bool visible = climbs || (flags & PlayerFlags.Visible) != 0 && cupboard == null;
            if (visible != body.activeSelf)
            {
                body.SetActive(visible);
                placed = false;
            }
            crouching = (flags & PlayerFlags.Crouching) != 0;
            offering = (flags & PlayerFlags.Offering) != 0 && !climbs && item != HeldItems.None;
            carriedLight = (flags & PlayerFlags.Lantern) != 0 ? LightKind.Lantern
                : (flags & PlayerFlags.Flashlight) != 0 ? LightKind.Flashlight : LightKind.None;
            targetPosition = position;
            HasPosition = true;
            if (!placed || Vector3.Distance(body.transform.position, position) > TeleportDistance)
            {
                body.transform.SetPositionAndRotation(position, Quaternion.Euler(0, targetYaw, 0));
                placed = true;
            }
        }

        public void Update()
        {
            if (IsDown || staged) return;
            if (!body.activeSelf || Time.deltaTime <= 0) return;
            Transform transform = body.transform;
            float blend = 1 - Mathf.Exp(-FollowRate * Time.deltaTime);
            Vector3 before = transform.position;
            transform.SetPositionAndRotation(Vector3.Lerp(before, targetPosition, blend),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, targetYaw, 0), blend));

            Vector3 step = transform.position - before;
            step.y = 0;
            speed = Mathf.Lerp(speed, step.magnitude / Time.deltaTime, blend);
            crouch = Mathf.MoveTowards(crouch, IsClimbing ? climbBend : crouching ? 1 : 0,
                Time.deltaTime * (IsClimbing ? ClimbBendRate : 5));
            bool walking = speed > 0.3f && !IsClimbing;
            animator.SetBool("IsWalking", walking);
            animator.SetFloat("Speed", walking ? WalkAnimationSpeed : 0, 0.1f, Time.deltaTime);
            animator.speed = walking ? Mathf.Clamp(speed / (WalkAnimationSpeed * transform.localScale.y), 0.6f, 2f) : 1;
        }

        /// <summary>Bends the animated skeleton into a crouch and turns its head. Runs after the animation.</summary>
        public void LateUpdate(Camera viewer)
        {
            NoticeTake();
            if (!body.activeSelf) return;
            if (IsDown && IsForgotten(viewer))
            {
                body.SetActive(false);
                ragdoll?.Remove();
                ragdoll = null;
                return;
            }
            if (!fitted) Fit();
            if (!taken && (item != shownItem || (offering && !watched) != offered)) ShowItem();
            LightKind wantedLight = watched ? LightKind.None : carriedLight;
            if (wantedLight != light.Kind) light.Show(wantedLight);
            Vector3 right = body.transform.right;
            if (crouch > 0)
            {
                float thigh = Vector3.Distance(leftThigh.position, leftShin.position);
                float bend = 75 * crouch;
                hips.position += Vector3.down * (thigh * 2 * (1 - Mathf.Cos(bend * Mathf.Deg2Rad)));
                foreach (Transform bone in new[] { leftThigh, rightThigh })
                    bone.rotation = Quaternion.AngleAxis(-bend, right) * bone.rotation;
                foreach (Transform bone in new[] { leftShin, rightShin })
                    bone.rotation = Quaternion.AngleAxis(2 * bend, right) * bone.rotation;
                spine.rotation = Quaternion.AngleAxis(25 * crouch, right) * spine.rotation;
            }
            float lookDown = Mathf.Clamp(Mathf.DeltaAngle(0, pitch), -45, 45);
            if (IsDown)
            {
                lookDown = knockdown.Value.UnderBed ? -60 : 0;
                if (ragdoll != null)
                {
                    ragdoll.Pose(body.transform, spine, neck, arms);
                }
                else
                {
                    for (int side = 0; side < 2; side++)
                    {
                        Carried.Point(arms[side * 2], arms[side * 2 + 1],
                            body.transform.rotation * new Vector3(side * 2 - 1, 0.9f, 0));
                    }
                }
            }
            if (staged)
            {
                lookDown = 0;
                Quaternion turn = Quaternion.FromToRotation(body.transform.forward, stagedLook);
                neck.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 65) * neck.rotation;
            }
            float level = Voice.VoiceChat.LevelOf(player);
            nod = Mathf.Lerp(nod, IsDown ? 0 : level * NodDegrees, 1 - Mathf.Exp(-14 * Time.deltaTime));
            neck.rotation = Quaternion.AngleAxis(lookDown - 25 * crouch - nod, right) * neck.rotation;
            nameText.color = level > 0 ? Style.Talking : quietName;
            light.Pose(body.transform.rotation, body.transform.rotation * Quaternion.Euler(lookDown, 0, 0));
            HoldOut();
            head.position = face.position;
            label.position = head.position + Vector3.up * LabelRise;
            if (viewer != null) label.rotation = viewer.transform.rotation;
        }

        /// <summary>
        /// Scales the skeleton from its first animated pose, so that its eyes are at the height of the player's
        /// camera.
        /// </summary>
        private void Fit()
        {
            fitted = true;
            float measured = face.position.y - body.transform.position.y;
            body.transform.localScale *= EyeHeight / measured;
            label.localScale = Vector3.one * (LabelScale / head.lossyScale.x);
            CoopLog.Info($"{body.name}: eyes were {measured:F2} above the floor, now {EyeHeight}");
        }

        public void PlaySound(AudioClip clip, float volume)
        {
            if (clip != null && body.activeSelf) voice.PlayOneShot(clip, volume);
        }

        public void Remove() => Object.Destroy(body);

        private Transform Bone(string name) => Carried.Bone(body, name);

        /// <summary>
        /// Only the game's pick-up script destroys an offered item, so once it is gone the player has it. The
        /// teammate may still appear to hold it until their next update arrives.
        /// </summary>
        private void NoticeTake()
        {
            if (offered && itemModel == null)
            {
                offered = false;
                taken = true;
                Giving.OnTaken(player, shownItem);
            }
            if (!taken || (offering && item == shownItem)) return;
            taken = false;
            shownItem = HeldItems.None;
        }

        /// <summary>Stretches the right arm forward with the item in the open hand.</summary>
        private void HoldOut()
        {
            reach = Mathf.MoveTowards(reach, offered ? 1 : 0, ReachSpeed * Time.deltaTime);
            if (reach <= 0) return;
            Quaternion facing = body.transform.rotation;
            Vector3 aim = facing * new Vector3(-0.15f, 0.1f, 1).normalized;
            float weight = Mathf.SmoothStep(0, 1, reach);
            Carried.Point(rightArm, rightForearm, facing * new Vector3(0, -0.35f, 1), weight);
            Carried.Point(rightForearm, rightHand, aim, weight);
            Carried.Point(rightHand, rightPalm, aim, weight);
            if (!offered) return;
            offerPoint = rightHand.position + (rightPalm.position - rightHand.position).normalized * Carried.PalmReach;
            Transform item = itemModel.transform;
            item.rotation = facing * offerTurn;
            item.position += offerPoint - item.TransformPoint(offerMiddle);
        }

        private void ShowItem()
        {
            shownItem = item;
            offered = offering && !watched;
            if (itemModel != null) Object.Destroy(itemModel);
            itemModel = null;
            if (item == HeldItems.None) return;
            if (offered)
            {
                itemModel = Carried.Offer(HeldItems.Prefab(item), rightHand, out offerMiddle, out offerTurn);
                CoopLog.Info($"{body.name} holds out {itemModel.name} ({itemModel.tag})");
                return;
            }
            GameObject original = HeldItems.HandModel(item);
            itemModel = Carried.Copy(original, rightHand, original.transform.lossyScale * HandModelShrink);
            // The bone points along the hand.
            itemModel.transform.localPosition = Vector3.up * (Carried.PalmReach / rightHand.lossyScale.y);
        }

        private static Transform CreateLabel(string name, Transform head, out Text text)
        {
            GameObject holder = new GameObject("Name");
            holder.transform.SetParent(head, false);
            holder.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            RectTransform area = holder.GetComponent<RectTransform>();
            area.sizeDelta = new Vector2(600, 90);
            text = Style.CreateText(holder.transform, name, 60, TextAnchor.MiddleCenter);
            text.color = quietName;
            Style.Stretch(text.rectTransform);
            return holder.transform;
        }
    }
}
