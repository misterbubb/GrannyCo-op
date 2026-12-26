using System.Collections.Generic;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.PostProcessing;
using UnityEngine.UI;
using UnityStandardAssets.Characters.FirstPerson;
using com.ootii.Actors.BoneControllers;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Granny controlled by the local player. Movement and camera use the game's own player object, which nobody else
    /// sees. Granny's real body follows it, and that is what the others see.
    /// </summary>
    internal static partial class GrannyPlayer
    {
        private enum Phase { Waiting, Hunting, Searching, KnockedOut }

        // Moment in the clip when the bat is level and in front of her.
        private const float BlowInClip = 0.70f;
        private const float SwingSpeed = 1.25f;
        public const float BlowSeconds = BlowInClip / SwingSpeed;
        private const float SwingAngle = 50;
        private const float MaxHeightDifference = 2.6f;

        private const float SightRange = 45;
        private const float SightAngle = 50;
        private const float ChestHeight = 2.6f;
        private const float SightMemory = 0.8f;     // Seconds before a chase starts to cool down.
        private const float LoseSeconds = 3;
        private const float CoolDownRate = 1.5f;

        private const float WalkClipPerUnit = 0.9f / 2.3f; // Matches the game's walk animation.
        private const int Walls = 1;
        private const int PlayerLayer = 8;

        // Sauna, using the game's own times
        private const float SteamSeconds = 15;
        private const float BoltHoldsSeconds = 20;

        private const float DoorReach = 4;
        private const float DoorSwingSeconds = 0.9f;
        private const KeyCode TauntKey = KeyCode.T;
        private const float TagDelay = 0.25f;
        private static readonly string[] doorTags =
            { "innerdoor", "smalldoor", "vitrindoor", "kitchenDoor", "kyl", "garde1", "steeldoor" };

        // Position of her neck relative to the camera.
        public const float NeckBehind = 0.28f;
        public const float NeckBelow = 0.38f;

        private static Phase phase;
        private static bool sawBed;
        private static EnemyAIGranny ai;
        private static Transform body, model, neck, head;
        private static Animation animation;
        private static Vector3 modelPosition, lastFeet;
        private static Vector3 headSize;
        private static FirstPersonController_Egen controller;
        private static CharacterController legs;
        private static Light nightEyes;
        private static Image cover;
        private static Text coverText;

        private static float chase, lastSeen, moving;
        private static byte target;
        private static float swungAt, recoverUntil;
        private static bool struck;
        private static string shownClip;

        /// <summary>
        /// A bed, a coffin or the car, with the area where the game offers to hide and the camera inside.
        /// </summary>
        private sealed class HidingPlace
        {
            public BoxCollider Area;
            public Transform Inside;
            public byte Camera;
            public string Prompt;
            public Transform Outside; // Where a player is put after being pulled out. Null for beds.
        }

        // Seconds from the start of a search. Someone who gets out before Decide is not caught.
        private const float Decide = 0.45f, HoldLook = 1.5f, StandUpSeconds = 0.4f;
        private const float StareSeconds = 2.3f; // After finding someone under a bed. Their screen is black by then.
        private const float SlowAfterSearch = 1.0f;
        private const float BedDistance = 2.4f;
        private const float SearchReach = 5, SearchAngle = 50;
        private const float DayOverDelay = 2.6f; // The screen is black by then.

        private static readonly List<HidingPlace> hidingPlaces = new List<HidingPlace>();
        private static HidingPlace searched;
        private static float searchStarted, searchPlayed, dayOverAt, backUp;
        private static Vector3 searchFrom, searchStand, viewRest;
        private static Quaternion searchLook, viewRestTurn;

        private static float untagAt;
        private static readonly List<GameObject> tagged = new List<GameObject>();
        private static openDoors doors;
        private static BoxCollider sauna;
        private static float saunaSeconds, steamSeconds;
        private static bool isGone; // Pepper spray only blinds her, so she stays where she is.
        private static readonly List<(Collider Door, float Until)> swingingDoors = new List<(Collider, float)>();

        /// <summary>The steam knocked her out. The game's script plays the rest.</summary>
        public static bool IsSteamed { get; private set; }

        /// <summary>Someone is in sight, or was a moment ago.</summary>
        public static bool IsChasing => phase == Phase.Hunting && target != GrannyMode.Nobody;

        public static void Build()
        {
            phase = Phase.Waiting;
            sawBed = false;
            dayOverAt = 0;
            IsSteamed = false;
            swingingDoors.Clear();
            tagged.Clear();
            if (!GrannyMode.IsGranny) return;

            ai = SceneIndex.Script<EnemyAIGranny>();
            body = ai.transform;
            model = ai.animationHolder.transform;
            modelPosition = model.localPosition;
            animation = ai.animationHolder.GetComponent<Animation>();
            neck = Carried.Bone(model.gameObject, "Bip01 Neck");
            head = Carried.Bone(model.gameObject, "Bip01 Head");
            headSize = head.localScale;
            doors = SceneIndex.Script<openDoors>();
            sauna = SceneIndex.Script<BastuTrigger>().GetComponent<BoxCollider>();
            controller = SceneIndex.Script<FirstPersonController_Egen>();
            legs = controller.GetComponent<CharacterController>();
            FindHidingPlaces();
            foreach (SkinnedMeshRenderer skin in model.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.updateWhenOffscreen = true;

            nightEyes = AddNightEyes(LocalPlayer.View.transform);
            // Blood, frost and vomit effects are for survivors only.
            SceneIndex.Script<startNewDay>().bloodscreen.transform.parent.gameObject.SetActive(false);

            GrannyTraps.Build();
            NoiseMarkers.Build();

            GameObject canvas = Style.CreateCanvas("GrannyCover", 58);
            cover = Style.CreateImage(canvas.transform, null);
            cover.color = Color.black;
            Style.Stretch(cover.rectTransform);
            coverText = Style.CreateText(canvas.transform, string.Empty, 54, TextAnchor.MiddleCenter);
            Style.Place(coverText.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 120));
            Cover(null);
        }

        /// <summary>
        /// A faint light for the player Granny, who has no lamp and doesn't see those of the survivors.
        /// </summary>
        public static Light AddNightEyes(Transform view)
        {
            Light light = new GameObject("Granny's eyes").AddComponent<Light>();
            light.transform.SetParent(view, false);
            light.type = LightType.Point;
            light.color = new Color(0.62f, 0.72f, 0.85f);
            light.range = 26;
            light.intensity = 1.1f;
            light.enabled = false;
            return light;
        }

        public static void Update()
        {
            if (dayOverAt > 0 && Time.time > dayOverAt) LeaveDay();
            if (Round.IsGameOver)
            {
                GrannyEnding.Update();
                return;
            }
            byte camera = GameCameras.Active;
            if (camera != GameCameras.Eyes && camera != GameCameras.None) sawBed = true;
            bool present = body.gameObject.activeInHierarchy && !EnemySync.Granny.IsKnockedOut;

            switch (phase)
            {
                case Phase.Waiting:
                    // The game wakes this player up in a bed like everyone else, but the camera shows Granny. She
                    // takes over once that is done.
                    if (sawBed && camera == GameCameras.Eyes && LocalPlayer.IsVisible && present && !Round.DayIsEnding)
                        TakeOver();
                    break;
                case Phase.KnockedOut:
                    SetSpeed(0);
                    isGone |= WeaponLimits.IsGone;
                    CoverKnockout();
                    if (!isGone && !ai.hitByPepperStart) Show("idle"); // The others still see her.
                    if (!present) break;
                    if (isGone) body.position = GrannyStart.AfterKnockout();
                    TakeOver();
                    break;
                case Phase.Searching:
                    if (!present)
                    {
                        EndSearch();
                        KnockOut();
                        break;
                    }
                    Search();
                    break;
                case Phase.Hunting:
                    if (!present)
                    {
                        KnockOut();
                        break;
                    }
                    if (untagAt > 0 && Time.time > untagAt)
                    {
                        StopBeingThePlayer();
                    }
                    ai.grannyIsFollow = true; // The prison only opens for her during a chase.
                    Look();
                    if (!LocalPlayer.IsMenuOpen && Input.GetKeyDown(TauntKey)) GrannyVoice.Taunt();
                    bool atDoor = !GrannyTraps.IsKneeling && UseDoors();
                    SitInSauna();
                    bool offersSearch = OfferSearch(atDoor);
                    if (phase == Phase.Searching) break;
                    GrannyTraps.Update(!atDoor && !offersSearch && struck && Time.time >= recoverUntil
                        && !LocalPlayer.IsMenuOpen && !Round.DayIsEnding);
                    if (!GrannyTraps.IsWorking) Swing();
                    Walk();
                    break;
            }
        }

        /// <summary>Attaches her body to the camera by the neck. Runs after the animation.</summary>
        public static void LateUpdate()
        {
            GrannyEnding.LateUpdate();
            GrannyWakeUp.LateUpdate();
            if (phase != Phase.Hunting && phase != Phase.Searching) return;
            Transform view = LocalPlayer.View.transform;
            model.localPosition = modelPosition;
            if (phase == Phase.Searching && !LookIn(view))
            {
                NoiseMarkers.LateUpdate();
                return;
            }
            GrannyTraps.LateUpdate();
            HangBodyOn(view);
            NoiseMarkers.LateUpdate();
        }

        /// <summary>Runs after the animation.</summary>
        public static void HangBodyOn(Transform view)
        {
            model.localPosition = modelPosition;
            head.localScale = Vector3.one * 0.001f; // Hide the head, because the camera sits inside it.
            Vector3 forward = Quaternion.Euler(0, view.eulerAngles.y, 0) * Vector3.forward;
            model.position += view.position - forward * NeckBehind + Vector3.down * NeckBelow - neck.position;
        }

        /// <summary>Ends the day for the player Granny as well, so her game counts it too.</summary>
        public static void EndDay()
        {
            CoopLog.Info("Granny's day is over");
            dayOverAt = Time.time + DayOverDelay;
            endDay day = SceneIndex.Script<endDay>();
            day.StartCoroutine(day.EndDay());
        }

        /// <summary>Called once the screen is black.</summary>
        private static void LeaveDay()
        {
            dayOverAt = 0;
            if (phase == Phase.Searching) EndSearch();
            Release();
            phase = Phase.Waiting;
            sawBed = false;
            Cover(null); // The day counter shows on top.
        }

        private static void TakeOver()
        {
            bool first = phase == Phase.Waiting;
            phase = Phase.Hunting;
            chase = 0;
            target = GrannyMode.Nobody;
            swungAt = float.NegativeInfinity;
            struck = true;
            recoverUntil = 0;
            shownClip = null;

            // The house reacts to the object tagged as the player: creaking floors, traps, hiding places, spiders.
            // The tag is removed a moment late, or the bed would never notice that the player has left.
            untagAt = Time.time + TagDelay;
            saunaSeconds = 0;
            steamSeconds = 0;
            foreach (PickUp script in SceneIndex.Scripts<PickUp>()) script.enabled = false;
            foreach (pickupFlashlight script in SceneIndex.Scripts<pickupFlashlight>()) script.enabled = false;
            foreach (pickupLantern script in SceneIndex.Scripts<pickupLantern>()) script.enabled = false;
            foreach (seeBearTrap script in SceneIndex.Scripts<seeBearTrap>()) script.enabled = false;
            foreach (Footsteps script in SceneIndex.Scripts<Footsteps>())
            {
                script.enabled = false; // Her own body has footsteps.
                script.day2 = false; // The limp is for survivors who were caught before.
                script.day3 = false;
            }
            LocalPlayer.Hands.SetActive(false);
            controller.fallHurtBad = 1000;
            controller.fallDead = 1000;
            controller.day3 = false;
            controller.day2 = false;

            if (first) GrannyVoice.OnMorning(); else GrannyVoice.Hush();
            bool looked = GrannyWakeUp.End(out float yaw, out float pitch);
            // Back from a knockout.
            if (!looked)
            {
                yaw = body.eulerAngles.y;
                pitch = 0;
            }
            StandStill();
            legs.enabled = false;
            LocalPlayer.Object.transform.SetPositionAndRotation(Floor + Vector3.up * (LocalPlayer.PivotToFeet + 0.02f),
                Quaternion.Euler(0, yaw, 0));
            controller.m_Camera.localRotation = Quaternion.Euler(pitch, 0, 0);
            controller.m_MouseLook.Init(LocalPlayer.Object.transform, controller.m_Camera);
            UseLegs();
            lastFeet = LocalPlayer.Feet;
            GrannyBounds.Begin(lastFeet);
            nightEyes.enabled = true;
            Cover(null);
            CoopLog.Info($"This player is Granny now, at {body.position}");
            if (first) Hud.Announce("You are Granny. Left click to swing, E to search, F to set a trap, T to taunt");
            NoiseMarkers.Listen();
        }

        /// <summary>
        /// Several child objects have a tag of their own. If any of them stayed active, beds would offer to hide her,
        /// pictures would fall off the walls and her own traps would snap.
        /// </summary>
        private static void StopBeingThePlayer()
        {
            untagAt = 0;
            LocalPlayer.Object.tag = "Untagged";
            foreach (Transform part in LocalPlayer.Object.GetComponentsInChildren<Transform>(true))
            {
                if (!part.CompareTag("Player")) continue;
                part.gameObject.tag = "Untagged";
                tagged.Add(part.gameObject);
            }
            foreach (bedTrigger place in SceneIndex.Scripts<bedTrigger>()) place.button.SetActive(false);
            CoopLog.Info(
                $"The house takes her for Granny now, with {tagged.Count} other parts: "
                + $"{string.Join(", ", tagged.ConvertAll(part => part.name))}");
        }

        /// <summary>Disables the AI, so nothing else moves her.</summary>
        public static void StandStill()
        {
            BoneController bones = ai.boneController.GetComponent<BoneController>();
            if (bones != null) bones.enabled = false; // Turns her head to the player, which is where she is now.
            foreach (Collider part in body.gameObject.GetComponentsInChildren<Collider>(true))
                if (!part.isTrigger) part.gameObject.layer = PlayerLayer;
            shownClip = null;
            Show("idle");
        }

        /// <summary>
        /// The floor below her. Her own position can be slightly off, depending on what the game did last.
        /// </summary>
        public static Vector3 Floor =>
            Physics.Raycast(body.position + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 4, Walls,
                QueryTriggerInteraction.Ignore) ? ground.point : body.position;

        public static Vector2 Mouse() =>
            new Vector2(Input.GetAxis("Mouse X") * controller.m_MouseLook.XSensitivity,
                Input.GetAxis("Mouse Y") * controller.m_MouseLook.YSensitivity);

        /// <summary>
        /// Adds a camera with the same settings as the player's, drawn on top of whatever the game shows.
        /// </summary>
        public static Camera CreateView(string name)
        {
            Camera view = new GameObject(name).AddComponent<Camera>(), usual = GameCameras.Find(GameCameras.Eyes);
            view.CopyFrom(usual);
            view.depth = 95;
            view.enabled = true;
            PostProcessingBehaviour look = usual.GetComponent<PostProcessingBehaviour>();
            if (look != null && look.enabled)
                view.gameObject.AddComponent<PostProcessingBehaviour>().profile = look.profile;
            AddNightEyes(view.transform).enabled = true;
            Spectator.LightRoomsAround(view);
            return view;
        }

        /// <summary>
        /// Darts, traps and the sauna detect her by the colliders on her body, so those stay enabled. They only must
        /// not push the player inside or block their view. Unity forgets ignored collisions whenever the player's
        /// collider is disabled, so this has to be repeated.
        /// </summary>
        private static void UseLegs()
        {
            legs.enabled = true;
            foreach (Collider part in body.gameObject.GetComponentsInChildren<Collider>(true))
            {
                if (!part.isTrigger) Physics.IgnoreCollision(legs, part, true);
            }
        }

        private static void KnockOut()
        {
            CoopLog.Info(
                $"Granny was knocked out: arrow {ai.hitByArrow}, gun {ai.hitByGun}, car {ai.hitByCar}, pepper "
                + $"{ai.hitByPepper || ai.hitByPepperStart}, frozen {ai.freeze}, sauna {ai.bastuKilled}");
            IsSteamed = false;
            GrannyVoice.Hush();
            LoseTarget();
            GrannyTraps.Cancel();
            NoiseMarkers.Cover();
            RestoreBody();
            nightEyes.enabled = false;
            HideDoorButton();
            Hud.ShowGive(string.Empty);
            phase = Phase.KnockedOut;
            shownClip = null;
            isGone = WeaponLimits.IsGone;
            CoverKnockout();
        }

        private static void CoverKnockout()
        {
            int left = Mathf.CeilToInt(GrannyMode.KnockoutLeft);
            Cover((isGone ? "You were knocked out" : "Pepper spray! You can't see")
                + (left > 0 ? $"   {left}" : string.Empty));
        }

        /// <summary>Restores the normal player.</summary>
        private static void Release()
        {
            if (phase == Phase.Waiting) return;
            LoseTarget();
            GrannyTraps.Cancel();
            NoiseMarkers.Cover();
            RestoreBody();
            nightEyes.enabled = false;
            HideDoorButton();
            Hud.ShowGive(string.Empty);
            untagAt = 0;
            LocalPlayer.Object.tag = "Player";
            foreach (GameObject part in tagged) part.tag = "Player";
            tagged.Clear();
            LocalPlayer.Hands.SetActive(true);
            SetSpeed(0);
        }

        private static void RestoreBody()
        {
            model.localPosition = modelPosition;
            head.localScale = headSize;
        }

        public static void Cover(string text)
        {
            cover.enabled = text != null;
            coverText.enabled = text != null;
            if (text != null) coverText.text = text;
        }
    }
}
