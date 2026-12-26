using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace GrannyCoop
{
    /// <summary>All Harmony patches on the game's own scripts.</summary>
    internal static partial class GamePatches
    {
        private const BindingFlags AnyMethod = BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static Harmony harmony;

        public static void Install(string id)
        {
            harmony = new Harmony(id);
            RecordPlayerActions();
            ShareDiceRolls();
            ShareElevator();
            GateEnemies();
            GateDays();
            GateExits();
            KeepPauseMenuUsable();
            Prefix(typeof(playerCrawl), "crouching", nameof(BeforeCrouch));
            Prefix(typeof(PlayerWindowController), "jumpOut", nameof(BeforeClimbOut));
            Prefix(typeof(PlayerWindowController), "jumpIn", nameof(BeforeClimbIn));
            Prefix(typeof(ClickContinueButton), "TaskOnClick", nameof(BeforeContinue));
            Prefix(typeof(ClickPlayButton), "TaskOnClick", nameof(BeforePlay));
            harmony.Patch(typeof(SceneManager).GetMethod("Internal_SceneLoaded", AnyMethod),
                prefix: Own(nameof(AfterSceneLoaded)));
        }

        private static void Prefix(Type script, string method, string patch) => Prefix(Method(script, method), patch);
        private static void Prefix(MethodBase target, string patch) => harmony.Patch(target, prefix: Own(patch));

        private static HarmonyMethod Own(string name) =>
            new HarmonyMethod(typeof(GamePatches).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

        private static MethodInfo Method(Type script, string name) =>
            script.GetMethod(name, AnyMethod) ?? throw new MissingMethodException(script.Name, name);

        /// <summary>The MoveNext method of one of the game's coroutines.</summary>
        private static MethodInfo Step(Type script, string coroutine)
        {
            Type steps = script.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(type =>
                type.Name.StartsWith($"_{coroutine}_d__"));
            return steps?.GetMethod("MoveNext", AnyMethod) ?? throw new MissingMethodException(script.Name, coroutine);
        }
    }
}
