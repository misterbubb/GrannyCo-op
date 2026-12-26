using System;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Versus;
using GrannyCoop.World;
using Il2CppInterop.Runtime.InteropTypes;

namespace GrannyCoop
{
    internal static partial class GamePatches
    {
        private static void GateEnemies()
        {
            Prefix(typeof(spiderControll), "Update", nameof(MayThink));
            Prefix(typeof(MomSpiderHead), "Update", nameof(MayThink));
            Prefix(typeof(ratController), "Update", nameof(MayThink));
            Prefix(typeof(LittleSantaController), "Update", nameof(MayThink));
            Prefix(typeof(SkeletonWanderer), "Update", nameof(MayThink));
            // These two also wander in a coroutine that keeps running without Update.
            harmony.Patch(Step(typeof(LittleSantaController), "WanderRoutine"), Own(nameof(BeforeSantaWanders)));
            harmony.Patch(Step(typeof(SkeletonWanderer), "WanderRoutine"), Own(nameof(BeforeSkeletonWanders)));
            foreach (Type script in new[] { typeof(grannyRestart), typeof(RagdollFade), typeof(RagdollShotFade) })
                Prefix(script, "Update", nameof(BeforeReturn));
            foreach (string way in new[] { "setTime", "setTime2" })
                harmony.Patch(Method(typeof(grannyRestart), way), postfix: Own(nameof(AfterSetTime)));
            // Granny opens doors on her way, which has to be synced.
            harmony.Patch(Method(typeof(EnemyAIGranny), "FixedUpdate"), Own(nameof(BeforeGranny)),
                Own(nameof(ExitTouch)));
        }

        private static void BeforeReturn()
        {
            if (Session.InGame && SceneWatcher.InHouse) GrannyStart.HoldBack();
        }

        private static void AfterSetTime(grannyRestart __instance) => GrannyMode.AfterSetTime(__instance);

        private static bool MayThink(Il2CppObjectBase __instance) => EnemySync.ShouldThink(__instance);

        private static bool BeforeSantaWanders(LittleSantaController._WanderRoutine_d__67 __instance, ref bool __result)
        {
            if (EnemySync.ShouldThink(__instance.__4__this)) return true;
            __instance.__2__current = null; // Check again next frame, in case this machine takes over.
            __result = true;
            return false;
        }

        private static bool BeforeSkeletonWanders(SkeletonWanderer._WanderRoutine_d__47 __instance, ref bool __result)
        {
            if (EnemySync.ShouldThink(__instance.__4__this)) return true;
            __instance.__2__current = null;
            __result = true;
            return false;
        }

        private static bool BeforeGranny(Il2CppObjectBase __instance, out bool __state)
        {
            bool thinks = EnemySync.ShouldThink(__instance);
            __state = thinks;
            if (thinks) WorldCapture.EnterScope();
            return thinks;
        }
    }
}
