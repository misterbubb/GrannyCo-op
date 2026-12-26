using System;
using System.Reflection;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop
{
    internal static partial class GamePatches
    {
        /// <summary>
        /// The scripts through which a player changes the house. Everything they change is sent to the others.
        /// </summary>
        private static void RecordPlayerActions()
        {
            // Interacting with objects
            Record(typeof(PickUp), "Update");
            Record(typeof(openDoors), "Update");
            Record(typeof(InventoryController), "CheckInventory", "placePlankaHole");
            Record(typeof(fillingFuel), "Update");
            Record(typeof(playerVevar), "Update");
            Record(typeof(UseRemote), "Update");
            Record(typeof(seeBearTrap), "Update");
            Record(typeof(shootGun), "Update");
            Record(typeof(ShootArrow), "Update");
            Record(typeof(forwardCar), "Update");
            Record(typeof(reverseCar), "Update");

            // Coroutines started by those interactions
            RecordDelayed(typeof(openDoors), "bastuBommenNere", "bastuBommenUppe");
            RecordDelayed(typeof(skruvplatta), "Screw1Bort", "Screw2Bort", "plattaFaller");
            RecordDelayed(typeof(skruvplattaOutside), "Screw1Bort", "Screw2Bort", "Screw3Bort", "Screw4Bort",
                "plattaFaller");
            RecordDelayed(typeof(screwsSpiderCellar), "destroyLucka");
            RecordDelayed(typeof(cameraSeeTrigger), "OnTriggerEnter");
            RecordDelayed(typeof(moveTunnellock), "OnTriggerEnter");
            RecordDelayed(typeof(carbumberTrigger), "destroy");
            RecordDelayed(typeof(pushGaller), "destroyObject");

            // Triggers
            RecordTouch(typeof(tavelbitTrigger), "OnTriggerStay");
            RecordTouch(typeof(DeliverShotgunParts), "OnTriggerStay");
            foreach (Type trigger in new[]
            {
                typeof(openSecretDoorTrigger), typeof(triggerFallFloor), typeof(skullTrigger),
                typeof(disableKinematic), typeof(carbumberTrigger), typeof(pushGaller), typeof(OpenCloseDoors),
                typeof(OpenCloseSmallDoors), typeof(prisonDoorOpenClose), typeof(momStartCrawl),
                typeof(ventSnurraTrigger), typeof(GrannyHear), typeof(BearTrap), typeof(rivNerTavla),
                typeof(startMomSpiderTrigger),
            })
            {
                RecordTouch(trigger, "OnTriggerEnter");
            }

            // Granny's traps
            RecordDelayed(typeof(EnemyAIGranny), "dropBearTrap");
            Record(typeof(BearTrap), "beartrapDestroyed");
            Prefix(typeof(BearTrap), "Update", nameof(BeforeTrap));
            Prefix(typeof(freezeTrap), "OnTriggerEnter", nameof(BeforeFreeze));
            Prefix(typeof(GrannyFreeze), "OnTriggerEnter", nameof(BeforeFreeze)); // The snow of a Christmas ball.

            // Teddy placed at the start of a day
            harmony.Patch(Step(typeof(startNewDay), "newDay"), Own(nameof(BeforeCommonSpawns)),
                Own(nameof(AfterCommonSpawns)));
        }

        private static void Record(Type script, params string[] methods)
        {
            foreach (string method in methods)
                harmony.Patch(Method(script, method), Own(nameof(EnterScope)), Own(nameof(ExitScope)));
        }

        private static void RecordDelayed(Type script, params string[] coroutines)
        {
            foreach (string coroutine in coroutines)
                harmony.Patch(Step(script, coroutine), Own(nameof(EnterScope)), Own(nameof(ExitScope)));
        }

        private static void RecordTouch(Type script, string method) =>
            harmony.Patch(Method(script, method), Own(nameof(EnterTouch)), Own(nameof(ExitTouch)));

        private static void BeforeTrap(BearTrap __instance) => GrannyTraps.KeepSet(__instance);

        private static bool BeforeFreeze(Collider other) =>
            !SceneWatcher.InHouse || !GrannyMode.IsOn || !other.CompareTag("granny") || WeaponLimits.CanFreeze;

        private static void EnterScope() => WorldCapture.EnterScope();
        private static void ExitScope() => WorldCapture.ExitScope();

        private static bool EnterTouch(Collider other, out bool __state, MethodBase __originalMethod)
        {
            bool isGranny = GrannyMode.IsOn && other.CompareTag("granny");
            __state = SceneWatcher.InHouse && (LocalPlayer.Owns(other) || isGranny && GrannyMode.IsGranny);
            if (__state) WorldCapture.EnterScope();
            // Doors fly open when the AI Granny touches them. A player Granny uses E instead, except for the prison
            // door, which she could not open otherwise.
            return !isGranny || GrannyMode.IsGranny && __originalMethod.DeclaringType == typeof(prisonDoorOpenClose);
        }

        private static void ExitTouch(bool __state)
        {
            if (__state) WorldCapture.ExitScope();
        }

        private static void BeforeCommonSpawns() => WorldCapture.SpawningTogether = SceneWatcher.InHouse;
        private static void AfterCommonSpawns() => WorldCapture.SpawningTogether = false;

        private static void ShareDiceRolls()
        {
            foreach (MethodBase roll in new MethodBase[]
            {
                Step(typeof(startNewDay), "Start"), Step(typeof(startNewDay), "newDay"),
                    Method(typeof(CoffinsController), "Start"),
                Method(typeof(LostItemResetManager), "ResetLostItem"), Method(typeof(grannyRestart), "Update"),
                    Method(typeof(MomSpiderHead), "Start"),
            })
            {
                harmony.Patch(roll, Own(nameof(BeforeRoll)), Own(nameof(AfterRoll)));
            }
        }

        private static void BeforeRoll(MethodBase __originalMethod) =>
            SharedRandom.Enter(__originalMethod.DeclaringType.FullName);

        private static void AfterRoll() => SharedRandom.Exit();

        private static readonly string[] elevatorActions = { "ElevatorGo", "CallElevatorDown", "DoorsCloseOpen" };

        /// <summary>The elevator runs on its own timers, so button presses are replayed as a whole.</summary>
        private static void ShareElevator()
        {
            foreach (string action in elevatorActions)
                harmony.Patch(Method(typeof(elevatorController), action), Own(nameof(BeforeElevator)));
            Session.On(Msg.RemoteCall, (_, reader) =>
            {
                string action = elevatorActions[reader.Byte()];
                if (SceneWatcher.InHouse)
                {
                    WorldCapture.Muted(() => Method(typeof(elevatorController), action)
                        .Invoke(SceneIndex.Script<elevatorController>(), null));
                }
            });
        }

        private static void BeforeElevator(MethodBase __originalMethod)
        {
            if (WorldCapture.Active)
            {
                Session.Broadcast(Msg.RemoteCall,
                    new ByteWriter().Byte((byte)Array.IndexOf(elevatorActions, __originalMethod.Name)));
            }
        }
    }
}
