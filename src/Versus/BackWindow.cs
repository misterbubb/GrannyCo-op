using GrannyCoop.Enemies;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Limits the back window in Granny mode. A player Granny can't climb through it, so each survivor has to wait
    /// before using it again. Normal co-op is unchanged.
    /// </summary>
    internal static class BackWindow
    {
        private static openDoors doors;
        private static float next;
        private static bool wantsOut, wantsIn;

        public static void Build()
        {
            doors = SceneIndex.Script<openDoors>();
            next = 0;
            wantsOut = wantsIn = false;
        }

        public static void OnNewDay() => next = 0;

        /// <summary>Called when the local player starts to climb. Returns false if they have to wait.</summary>
        public static bool MayClimb(bool outwards)
        {
            if (!GrannyMode.IsOn || !SceneWatcher.InHouse) return true;
            if (Time.time >= next)
            {
                next = Time.time + GrannyMode.Settings.WindowSeconds;
                CoopLog.Info(
                    $"Climbs {(outwards ? "out" : "in")} through the window, and can do it again in "
                    + $"{GrannyMode.Settings.WindowSeconds} s");
                Granny.ReportNoise(LocalPlayer.Feet); // Climbing makes a noise.
                return true;
            }
            CoopLog.Trace($"The window has to wait another {next - Time.time:F1} s");
            Hud.Think("I need to catch my breath before I climb again");
            if (outwards) wantsOut = true; else wantsIn = true;
            return false;
        }

        /// <summary>Lets the game offer the window again without the player stepping away first.</summary>
        public static void LateUpdate()
        {
            if (wantsOut) doors.canJumpOut = true;
            if (wantsIn) doors.canJumpIn = true;
            wantsOut = wantsIn = false;
        }
    }
}
