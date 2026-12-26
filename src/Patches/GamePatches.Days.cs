using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

namespace GrannyCoop
{
    internal static partial class GamePatches
    {
        private static void GateDays()
        {
            harmony.Patch(Step(typeof(startNewDay), "Start"), Own(nameof(BeforeFirstDay)), Own(nameof(AfterFirstDay)));
            harmony.Patch(Step(typeof(startNewDay), "newDay"), Own(nameof(BeforeNewDay)), Own(nameof(AfterNewDay)));
            Prefix(Step(typeof(endDay), "EndDay"), nameof(BeforeEndOfDay));
            Prefix(Step(typeof(playerCaughtUnderBed), "EndDayUnderBed"), nameof(BeforeEndOfDayUnderBed));
            harmony.Patch(Step(typeof(playerCaught), "faceGranny"), postfix: Own(nameof(AfterFaceGranny)));
            harmony.Patch(Method(typeof(FirstPersonController_Egen), "PlayerGetsCaught"), Own(nameof(BeforeRagdoll)),
                Own(nameof(AfterRagdoll)));
        }

        /// <summary>Holds the first day back until every player has loaded the house.</summary>
        private static bool BeforeFirstDay(startNewDay._Start_d__140 __instance, ref bool __result)
        {
            if (Session.InGame && __instance.__1__state == 0) GrannyStart.Prepare(__instance.__4__this);
            if (!Session.InGame || __instance.__1__state != 1 || Round.HasBegun) return true;
            __instance.__2__current = null;
            __result = true;
            return false;
        }

        // The steps where the players open their eyes. After these the scripts wait for the wake-up animation.
        private const int FirstDayWakes = 5, NewDayWakes = 0x1c;

        private static void AfterFirstDay(startNewDay._Start_d__140 __instance)
        {
            if (__instance.__1__state == FirstDayWakes && GrannyMode.IsGranny) GrannyWakeUp.Begin();
        }

        private static void BeforeNewDay(startNewDay._newDay_d__149 __instance)
        {
            if (!Session.InGame) return;
            WorldCapture.ForgetSwitches();
            if (__instance.__1__state == 0)
            {
                Round.OnNewDay();
                GrannyMode.CountDays(__instance.__4__this);
                GrannyStart.Prepare(__instance.__4__this);
            }
        }

        /// <summary>The step that detects the end of the last day also starts the game over scene.</summary>
        private static void AfterNewDay(startNewDay._newDay_d__149 __instance)
        {
            if (__instance.__1__state == NewDayWakes && GrannyMode.IsGranny) GrannyWakeUp.Begin();
            if (!Session.InGame || Round.IsGameOver || !__instance.__4__this.playerNotMadeIt) return;
            CoopLog.Info("Nobody got out in time, so the game over scene begins");
            Round.IsGameOver = true;
        }

        /// <summary>The first step waits for the AI Granny's swing. A player Granny has already swung.</summary>
        private static void AfterFaceGranny(playerCaught._faceGranny_d__35 __instance)
        {
            if (CatchScene.IsStruck && __instance.__1__state == 1)
                __instance.__2__current = new WaitForSeconds(CatchScene.TurnSeconds);
        }

        private static void BeforeRagdoll(FirstPersonController_Egen __instance) => CatchScene.BeforeFall(__instance);
        private static void AfterRagdoll(FirstPersonController_Egen __instance) => CatchScene.AfterFall(__instance);

        private static bool BeforeEndOfDay(endDay._EndDay_d__83 __instance, ref bool __result)
        {
            if (!MustWaitForTeam(__instance.__1__state)) return true;
            __instance.__2__current = null;
            __result = true;
            return false;
        }

        /// <summary>
        /// The game runs this coroutine on Granny's object. In co-op it can wait a long time for the team, and
        /// knocking Granny out deactivates her object, which would kill the coroutine and leave the player stuck. So
        /// it is restarted on an object that stays active.
        /// </summary>
        private static bool BeforeEndOfDayUnderBed(playerCaughtUnderBed._EndDayUnderBed_d__42 __instance,
            ref bool __result)
        {
            if (Session.InGame && __instance.__1__state == 0 && !isMovingScene)
            {
                playerCaughtUnderBed scene = __instance.__4__this;
                isMovingScene = true;
                // Runs the first step immediately.
                try
                {
                    scene.StartCoroutine(scene.EndDayUnderBed());
                }
                finally
                {
                    isMovingScene = false;
                }
                __result = false; // End the original coroutine.
                return false;
            }
            if (!MustWaitForTeam(__instance.__1__state)) return true;
            __instance.__2__current = null;
            __result = true;
            return false;
        }

        private static bool isMovingScene;

        /// <summary>
        /// Both end-of-day coroutines start at step 0 when this player is caught. At step 2 the screen is black and
        /// the carried item has been dropped, so that is where a caught player waits and spectates.
        /// </summary>
        private static bool MustWaitForTeam(int step)
        {
            if (!Session.InGame || Round.DayIsEnding) return false;
            if (step == 0) Round.ReportCaught();
            if (step != 2 || Round.DayIsEnding) return false;
            Spectator.Start();
            return true;
        }
    }
}
