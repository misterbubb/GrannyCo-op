using GrannyCoop.Enemies;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Plays the catch scene for a survivor hit by a player Granny. It is the game's own scene with different timing,
    /// because her swing has already landed.
    /// </summary>
    internal static class CatchScene
    {
        /// <summary>
        /// From the hit until the player drops. The game waits 0.75 s because its Granny still has to swing.
        /// </summary>
        public const float TurnSeconds = 0.25f;

        public const float Push = 2.2f;

        private static bool fell;
        private static Vector3 toGranny;
        private static Vector3 coffinLid, gardenCoffinLid;

        /// <summary>This player was hit in the open and the catch scene is running.</summary>
        public static bool IsStruck { get; private set; }

        public static void Build()
        {
            OnNewDay();
            EnemyAIGranny ai = SceneIndex.Script<EnemyAIGranny>();
            coffinLid = ai.coffinLock.transform.localEulerAngles;
            gardenCoffinLid = ai.coffinLockBY.transform.localEulerAngles;
        }

        public static void OnNewDay() => IsStruck = false;

        public static void Begin(Knockdown how)
        {
            EnemyAIGranny ai = SceneIndex.Script<EnemyAIGranny>();
            string where = how.UnderBed ? "under a bed"
                : ai.playerHidingInCoffin || ai.playerHidingInCoffinBackyard ? "in a coffin"
                : ai.playerHidingInCar ? "in the car" : "in the open";
            CoopLog.Info($"Granny got this player {where}, from {how.Distance:F1} away");
            LocalPlayer.CloseMenu();
            ai.playerGetCaught = true;
            ai.attackingPlayer = true;
            EnemySync.Granny.CutChaseMusic();
            // Not while climbing out.
            if (how.UnderBed && ai.playerHidingUnderBed)
            {
                LookOutOfBed(ai);
                return;
            }

            LeaveHidingPlace(ai);
            LocalPlayer.StandUp();
            ai.playerHukaKnappParent.SetActive(false);
            toGranny = how.ToGranny;
            fell = false;
            IsStruck = true;
            playerCaught scene = SceneIndex.Script<playerCaught>();
            scene.startFOV = true;
            scene.grannyTakePlayer = true;
        }

        /// <summary>Makes the ragdoll look the way the player was facing.</summary>
        public static void BeforeFall(FirstPersonController_Egen controller)
        {
            if (!IsStruck || fell) return;
            fell = true;
            controller.playerRagdollSP.transform.rotation = Quaternion.LookRotation(toGranny);
            SceneIndex.Script<playerCaught>().soundHolder.GetComponent<soundEffects>().playerGetHit();
            SceneIndex.Script<playerInBeartrap>().playerHit();
        }

        public static void AfterFall(FirstPersonController_Egen controller)
        {
            controller.playerRagdollSP.transform.localRotation = Quaternion.identity;
            GameObject ragdoll = IsStruck ? GameObject.Find("PlayerRagdoll(Clone)") : null;
            if (ragdoll == null) return;
            Ragdoll.Knock(ragdoll, toGranny, Push);
            IsStruck = false; // From here on it is a normal end of the day.
        }

        /// <summary>Same as when the AI Granny finds a player under the bed.</summary>
        private static void LookOutOfBed(EnemyAIGranny ai)
        {
            GameObject bed = ai.hidingUnderBed1 ? ai.bedCam1 : ai.hidingUnderBed2 ? ai.bedCam2 : ai.bedCam3;
            if (ai.hidingUnderBed1) bed.GetComponent<bedEyes>().lookAtGranny = true;
            else if (ai.hidingUnderBed2) bed.GetComponent<bedEyes2>().lookAtGranny = true;
            else bed.GetComponent<bedEyes3>().lookAtGranny = true;
            bed.GetComponentInChildren<soundEffectsBeds>().playerCaught();
            // Or the player could still climb out while the screen goes black. The scene turns it on again.
            ai.allBedButtons.SetActive(false);
            ai.optionButton.SetActive(false);
            playerCaughtUnderBed under = SceneIndex.Script<playerCaughtUnderBed>();
            under.StartCoroutine(under.EndDayUnderBed());
        }

        /// <summary>Same as when the AI Granny pulls a player out of a coffin or the car.</summary>
        private static void LeaveHidingPlace(EnemyAIGranny ai)
        {
            Transform outside;
            if (ai.playerHidingInCoffin)
            {
                outside = ai.PlayerCoffinPos;
                ai.coffinHead1.SetActive(false);
                ai.coffinLock.transform.localEulerAngles = coffinLid;
            }
            else if (ai.playerHidingInCoffinBackyard)
            {
                outside = ai.PlayerCoffinBYPos;
                ai.coffinHead2.SetActive(false);
                ai.coffinLockBY.transform.localEulerAngles = gardenCoffinLid;
            }
            else if (ai.playerHidingInCar)
            {
                outside = ai.PlayerCarPos;
                ai.carHead.SetActive(false);
            }
            else
            {
                return;
            }
            LocalPlayer.Object.transform.position = outside.position;
            LocalPlayer.Object.SetActive(true); // Makes the game clear its hiding flags.
        }
    }
}
