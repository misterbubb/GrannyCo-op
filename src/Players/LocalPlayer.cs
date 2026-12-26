using GrannyCoop.Game;
using GrannyCoop.World;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

namespace GrannyCoop.Players
{
    /// <summary>The local player as seen by the game's own scripts.</summary>
    public static class LocalPlayer
    {
        // From the pivot of the player object down to the feet.
        public const float PivotToFeet = 0.92f;

        /// <summary>From the feet to the camera.</summary>
        public const float EyeHeight = 3.72f;

        private static playerCrawl crawl;
        private static FirstPersonController_Egen controller;
        private static lanternController lantern;
        private static flashlightController flashlight;
        private static bool mustStandUp;
        private static Vector3 headPosition; // At rest. The landing animation tilts the head.
        private static Quaternion headRotation;

        public static GameObject Object { get; private set; }
        public static Camera View { get; private set; }

        /// <summary>Holds every first-person item. It follows the camera but is not a child of the player.</summary>
        public static GameObject Hands { get; private set; }

        public static void Build()
        {
            controller = SceneIndex.Script<FirstPersonController_Egen>();
            Object = controller.gameObject;
            View = controller.mainCam.GetComponent<Camera>();
            crawl = SceneIndex.Script<playerCrawl>();
            Hands = SceneIndex.Script<InventoryController>().dropPoint.transform.parent.gameObject;
            GameCameras.Build(Object.transform);
            lantern = SceneIndex.Script<lanternController>();
            flashlight = SceneIndex.Script<flashlightController>();
            Transform head = controller.playerLandAnim.transform;
            headPosition = head.localPosition;
            headRotation = head.localRotation;
            mustStandUp = false;
        }

        /// <summary>
        /// False while waking up, hiding under a bed, in a coffin or car, or climbing through the window.
        /// </summary>
        public static bool IsVisible => Object != null && Object.activeInHierarchy;

        public static Vector3 Feet => Object.transform.position + Vector3.down * PivotToFeet;
        public static float Yaw => View.transform.eulerAngles.y;
        public static float Pitch => View.transform.eulerAngles.x;
        public static bool IsMenuOpen => controller.menuEnabled;

        /// <summary>
        /// Opens the pause menu for a player who is out. The game only does that for an active player.
        /// </summary>
        public static void OpenMenu()
        {
            CoopLog.Info("Pause menu opened while watching");
            controller.inGameOptionMenu.SetActive(true);
            controller.menuEnabled = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>Presses No and Resume, so that every button is in its default state next time.</summary>
        public static void CloseMenu()
        {
            if (!IsMenuOpen) return;
            CoopLog.Info("Pause menu closed");
            controller.inGameOptionMenu.GetComponent<clickNoButton>().TaskOnClick();
            controller.inGameOptionMenu.GetComponent<clickResumeButton>().TaskOnClick();
        }

        /// <summary>Enables or disables walking, looking around and the pause menu.</summary>
        public static void SetControl(bool on) => controller.enabled = on;

        public static void StandUp()
        {
            if (IsCrouching) crawl.standUp();
        }

        /// <summary>Same as when the player opens the trap they are in.</summary>
        public static void GetOutOfTrap(BearTrap trap)
        {
            FreeLegs();
            controller.resetMouse();
            if (trap.allBedButtons != null) trap.allBedButtons.SetActive(true);
        }

        private static void FreeLegs()
        {
            crawl.playerIsStuck = false;
            controller.m_WalkSpeed = IsCrouching ? 2.5f : 6;
        }

        /// <summary>
        /// Lets the player move on a new day, whatever they were caught in. The game forgets to do so in two cases: in
        /// a trap if they were caught under a bed, and while they were getting up from a fall.
        /// </summary>
        public static void OnNewDay()
        {
            CoopLog.Info(
                $"This player was in a trap: {crawl.playerIsStuck}, getting up: {controller.playerLandHard}, legs: "
                + $"{controller.character.enabled}, speed {controller.m_WalkSpeed}");
            FreeLegs();
            controller.playerLandHard = false;
            controller.resetSwipeToZero = false;
            controller.playerInFreezetrap = false;
            controller.character.enabled = true;
            controller.landHardSound.SetActive(false);
            controller.playerLandAnim.transform.SetLocalPositionAndRotation(headPosition, headRotation);
            SceneIndex.Script<EnemyAIGranny>().allBedButtons.SetActive(true);
            mustStandUp = IsCrouching;
        }

        /// <summary>
        /// A player who crouched before hiding under a bed and was caught there would still be crouching the next day.
        /// The game can only change that while the player is active.
        /// </summary>
        public static void Update()
        {
            if (!mustStandUp || !IsVisible || Round.DayIsEnding) return;
            mustStandUp = false;
            StandUp();
        }

        public static bool IsCrouching => crawl.PlayerHukarSig;

        // The hand models can't be used here, because the game disables them in hiding places.
        public static bool HasLantern => lantern.playerHaveLantern;
        public static bool HasFlashlight => flashlight.playerHaveFlashlight;

        public static bool Owns(Collider collider) =>
            collider != null && Object != null && collider.transform.root == Object.transform;
    }
}
