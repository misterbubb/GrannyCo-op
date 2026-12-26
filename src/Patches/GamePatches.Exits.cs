using System;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop
{
    internal static partial class GamePatches
    {
        private static void GateExits()
        {
            Prefix(Step(typeof(CheckExitDoor), "openExitdoor"), nameof(BeforeDoorEnding));
            Prefix(Step(typeof(escapeSpiderCellarTrigger), "escapeCam"), nameof(BeforeCellarEnding));
            Prefix(Step(typeof(carFrontSensor), "OnTriggerEnter"), nameof(BeforeCarHit));
            foreach (Type sensor in new[] { typeof(carFrontSensor), typeof(carBackSensor) })
                harmony.Patch(Step(sensor, "OnTriggerEnter"), Own(nameof(BeforeCarStops)), Own(nameof(AfterCarStops)));
        }

        /// <summary>
        /// Whenever the car stops, the game shows the driver's options. The car moves on every machine, so this must
        /// not appear for players who are not in it.
        /// </summary>
        private static void BeforeCarStops(out bool[] __state) =>
            __state = Session.InGame && SceneWatcher.InHouse && !Exits.IsDriving
                ? Array.ConvertAll(DriverPrompts, prompt => prompt.activeSelf) : null;

        private static void AfterCarStops(bool[] __state)
        {
            if (!Session.InGame) return;
            WorldCapture.ForgetSwitches(); // The sensors have just switched the car's sounds and bumpers.
            for (int i = 0; __state != null && i < __state.Length; i++) DriverPrompts[i].SetActive(__state[i]);
        }

        private static GameObject[] DriverPrompts
        {
            get
            {
                carFrontSensor sensor = SceneIndex.Script<carFrontSensor>();
                return new[] { sensor.forwardButton, sensor.ReverseButton, sensor.outOffCarButton,
                    sensor.shouldOpenDoorFirstText };
            }
        }

        private static bool BeforeDoorEnding(CheckExitDoor._openExitdoor_d__46 __instance, ref bool __result)
        {
            // Step 0 checks the locks. The later steps only run once the door has opened.
            if (!Session.InGame || __instance.__1__state <= 0 || !Exits.HoldEnding(out bool cancel) && !cancel)
                return true;
            __instance.__2__current = null;
            __result = !cancel;
            return false;
        }

        private static bool BeforeCellarEnding(escapeSpiderCellarTrigger._escapeCam_d__24 __instance, ref bool __result)
        {
            if (!Session.InGame || __instance.__1__state != 1 || !Exits.HoldEnding(out bool cancel) && !cancel)
                return true;
            __instance.__2__current = null;
            __result = !cancel;
            return false;
        }

        /// <summary>On the third hit the car breaks through the garage wall and drives away.</summary>
        private static bool BeforeCarHit(carFrontSensor._OnTriggerEnter_d__37 __instance, ref bool __result)
        {
            carFrontSensor sensor = __instance.__4__this;
            if (!Session.InGame || __instance.__1__state != 0 || !sensor.garagedoorOpen
                || sensor.hitGaragedoorCounter != 2 || !__instance.other.CompareTag("car"))
            {
                return true;
            }

            bool cancel = true;
            if (Exits.IsDriving && !Exits.HoldEnding(out cancel) && !cancel) return true;
            Exits.BreakWall();
            __instance.__2__current = null;
            __result = !cancel;
            return false;
        }
    }
}
