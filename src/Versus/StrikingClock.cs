using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Keeps rounds against a player Granny from dragging on. After a while a clock strikes from time to time, and
    /// Granny hears everyone who moves while it does. The host keeps the time.
    /// </summary>
    internal static class StrikingClock
    {
        private const float LongestPause = 90, ShortestPause = 60, SoonerEachTime = 4, LeastPause = 35;
        private const int Tolls = 3;
        private const float TollEach = 1.6f;
        private const float Grace = 1.3f;       // Time to stop after the first toll.
        private const float ListenSeconds = 5;  // From the first toll.
        private const float MoveSpeed = 0.8f, CheckEach = 0.15f, TellEach = 1.2f;

        private const float Volume = 0.6f;

        private static AudioClip strike; // Ships with the mod.
        private static AudioSource bell;
        private static float dayTime, strikesAt;
        private static int strikes, tollsLeft;
        private static float nextToll, struckAt, nextCheck, nextTell;
        private static Vector3 lastFeet;
        private static bool explained, wasHeard, listens;

        public static void Register() => Session.On(Msg.ClockStrikes, (_, _) =>
        {
            if (SceneWatcher.InHouse) Strike();
        });

        public static void Build()
        {
            bell = null;
            if (GrannyMode.IsOn && strike == null) strike = OwnSound.Load("ClockStrike.wav");
            explained = wasHeard = false;
            struckAt = float.NegativeInfinity;
            tollsLeft = 0;
            OnNewDay();
        }

        public static void OnNewDay()
        {
            dayTime = 0;
            strikes = 0;
            strikesAt = GrannyMode.Settings.ClockMinutes * 60;
            struckAt = float.NegativeInfinity;
            tollsLeft = 0;
        }

        public static void Update()
        {
            if (Session.IsHost) KeepTime();
            if (tollsLeft > 0 && Time.time >= nextToll)
            {
                Toll();
                tollsLeft--;
                nextToll = Time.time + TollEach;
            }
            if (!GrannyMode.IsGranny) Listen();
        }

        private static void KeepTime()
        {
            if (GrannyMode.Settings.ClockMinutes <= 0 || GrannyMode.Settings.NoiseSeconds <= 0) return;
            if (!Round.HasBegun || Round.DayIsEnding || Round.IsWon || Round.IsGameOver || EscapeTimer.IsRunning)
                return;
            dayTime += Time.deltaTime;
            if (dayTime < strikesAt) return;
            strikesAt = dayTime + Mathf.Max(LeastPause,
                Random.Range(ShortestPause, LongestPause) - SoonerEachTime * strikes);
            strikes++;
            Session.Broadcast(Msg.ClockStrikes, new ByteWriter());
            Strike();
        }

        private static void Strike()
        {
            CoopLog.Info(
                "The clock strikes. This player is "
                + $"{(LocalPlayer.IsVisible ? $"at {LocalPlayer.Feet}" : "not up and about")}");
            struckAt = Time.time;
            nextCheck = Time.time + Grace;
            nextTell = 0;
            listens = false;
            lastFeet = LocalPlayer.Feet;
            tollsLeft = Tolls;
            nextToll = Time.time;
            if (GrannyMode.IsGranny)
            {
                if (!explained) Hud.Announce("The clock strikes. You hear everyone who moves");
            }
            else if (Session.Local.Status == PlayerStatus.Alive)
            {
                Hud.Think(explained ? "The clock again... Don't move"
                    : "A clock? It's so quiet all of a sudden... I'd better not move");
            }
            explained = true;
        }

        /// <summary>One toll. Also announces the final countdown.</summary>
        public static void Toll()
        {
            if (strike == null) return;
            if (bell == null)
            {
                bell = new GameObject("House clock").AddComponent<AudioSource>();
                bell.spatialBlend = 0;
            }
            bell.PlayOneShot(strike, Volume);
        }

        private static void Listen()
        {
            if (Time.time > struckAt + ListenSeconds || Time.time < nextCheck) return;
            float seconds = Time.time - nextCheck + CheckEach;
            nextCheck = Time.time + CheckEach;
            Vector3 feet = LocalPlayer.Feet, step = feet - lastFeet;
            lastFeet = feet;
            step.y = 0;
            bool isFirst = !listens; // Only used to mark where they stopped.
            listens = true;
            if (isFirst || !LocalPlayer.IsVisible || Session.Local.Status != PlayerStatus.Alive || Round.DayIsEnding)
                return;
            if (step.magnitude < MoveSpeed * seconds || Time.time < nextTell) return;
            nextTell = Time.time + TellEach;
            CoopLog.Info($"Moved while the clock was striking, at {feet}");
            Granny.ReportNoise(feet);
            if (!wasHeard) Hud.Think("She heard me move!");
            wasHeard = true;
        }
    }
}
