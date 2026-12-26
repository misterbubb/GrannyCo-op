using System.Collections.Generic;
using System.Linq;
using GrannyCoop.Enemies;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Game
{
    /// <summary>
    /// Keeps Granny from appearing right next to a player. The game knows four places for her, and one of them is in
    /// the hallway upstairs. That is far from the game's only bed, but close to the beds the mod adds.
    /// </summary>
    internal static class GrannyStart
    {
        private const float SafeDistance = 20;

        /// <summary>
        /// Before every day: replaces the hallway with one of the other places, the same one on every machine.
        /// </summary>
        public static void Prepare(startNewDay day)
        {
            Transform[] places = { day.GrannyStartPos1, day.GrannyStartPos3, day.GrannyStartPos4 };
            day.GrannyStartPos2 = places[SharedRandom.Pick($"Granny's start on day {day.daysCounter}", places.Length)];
        }

        /// <summary>
        /// When a player dies in a fall or to a spider, the game brings a knocked out Granny back at once, because its
        /// day is over. In co-op the others are still playing, so that has to wait until the day ends for everyone.
        /// Called right before the scripts that check for it.
        /// </summary>
        public static void HoldBack()
        {
            grannyRestart restart = SceneIndex.Script<grannyRestart>();
            restart.playerDead = false;
            restart.playerFallDead = Round.DayIsEnding && EnemySync.Granny.IsKnockedOut;
        }

        /// <summary>The day is over. If Granny is knocked out, she has to be back for the next one.</summary>
        public static void OnDayEnded()
        {
            if (!EnemySync.Granny.IsKnockedOut) return;
            CoopLog.Info("Granny is still knocked out, so she is brought back for the next day");
            GrannyMode.FadeBody();
        }

        /// <summary>A place for a player Granny to come back to, away from everyone she could catch.</summary>
        public static Vector3 AfterKnockout()
        {
            grannyRestart restart = SceneIndex.Script<grannyRestart>();
            List<(Vector3 Place, float Nearest)> places = new[]
            {
                restart.GrannyStartPos1, restart.GrannyStartPos2, restart.GrannyStartPos3, restart.GrannyStartPos4,
            }.Select(place => (place.position, NearestSurvivor(place.position))).ToList();

            List<(Vector3 Place, float Nearest)> safe = places.FindAll(place => place.Nearest >= SafeDistance);
            (Vector3 Place, float Nearest) chosen = safe.Count > 0 ? safe[Random.Range(0, safe.Count)]
                : places.OrderByDescending(place => place.Nearest).First();
            CoopLog.Info($"Granny comes back at {chosen.Place}, the nearest survivor is {chosen.Nearest:F1} away");
            return chosen.Place;
        }

        private static float NearestSurvivor(Vector3 place)
        {
            float nearest = float.PositiveInfinity;
            foreach (Player player in Session.Players)
            {
                if (player.Status == PlayerStatus.Alive)
                    nearest = Mathf.Min(nearest, PlayerSync.DistanceTo(player.Id, place));
            }
            return nearest;
        }
    }
}
