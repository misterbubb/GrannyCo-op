using System.Linq;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// How a round in Granny mode ends. Once the first survivor escapes, the others have limited time and there is no
    /// other day. The survivors win if at least half of those still up get out. The host decides.
    /// </summary>
    internal static class EscapeTimer
    {
        private const float Hurry = 30;
        private const float ShutSeconds = 0.6f;

        private static float endsAt, shutsAt;
        private static int team, needed, lastSecond;

        public static bool IsRunning { get; private set; }

        /// <summary>Too few escaped, so this day is the last one.</summary>
        public static bool IsLost { get; private set; }

        private static bool IsRuled => GrannyMode.IsOn && GrannyMode.Settings.EscapeSeconds > 0;
        private static int Escaped => Session.Players.Count(player => player.Status == PlayerStatus.Escaped);

        public static void Register() => Session.On(Msg.EscapeTimer, (_, reader) =>
        {
            byte first = reader.Byte();
            int of = reader.Byte();
            float seconds = reader.Float();
            if (SceneWatcher.InHouse) Begin(first, of, seconds);
        });

        public static void Build()
        {
            IsRunning = IsLost = false;
            shutsAt = 0;
            team = needed = 0;
        }

        /// <summary>
        /// Host only: called when someone escaped, was caught or left. Returns false if the normal rules apply.
        /// </summary>
        /// <param name="escaped">The player who just escaped, if any.</param>
        public static bool Decide(Player escaped)
        {
            if (!IsRuled || IsLost) return IsLost;
            int inside = Session.Players.Count(player => player.Status == PlayerStatus.Alive);
            if (!IsRunning)
            {
                if (escaped == null || inside == 0) return false;
                Session.Broadcast(Msg.EscapeTimer,
                    new ByteWriter().Byte(escaped.Id).Byte((byte)(inside + 1))
                    .Float(GrannyMode.Settings.EscapeSeconds));
                Begin(escaped.Id, inside + 1, GrannyMode.Settings.EscapeSeconds);
                return true;
            }
            if (inside == 0) Finish();
            return true;
        }

        private static void Begin(byte first, int of, float seconds)
        {
            IsRunning = true;
            team = of;
            needed = (of + 1) / 2;
            endsAt = Time.time + seconds;
            lastSecond = int.MaxValue;
            string name = first == Session.Local.Id ? "You" : Session.Find(first)?.Name;
            CoopLog.Info($"{name} got out first. The others have {seconds} s, and {needed} of {team} have to make it");
            StrikingClock.Toll();
            string time = Clock(seconds);
            Hud.Announce(GrannyMode.IsGranny ? $"{name} got out. Keep the others inside for {time}"
                : first == Session.Local.Id ? $"You got out. The others have {time} left"
                : needed > 1 ? $"{name} got out! {time} left, and {needed} of {team} have to make it"
                    : $"{name} got out! {time} left to follow");
        }

        private static string Clock(float seconds) =>
            $"{Mathf.CeilToInt(seconds) / 60}:{Mathf.CeilToInt(seconds) % 60:00}";

        public static void Update()
        {
            if (shutsAt > 0 && Time.time > shutsAt && !WindowClimb.IsClimbing) FallAsleep();
            if (!IsRunning || Round.IsWon || IsLost)
            {
                Hud.ShowTime(string.Empty, false);
                return;
            }
            float left = Mathf.Max(0, endsAt - Time.time);
            Hud.ShowTime(Clock(left), left <= Hurry);
            int second = Mathf.CeilToInt(left);
            if (second < lastSecond && (second == 60 || second == 30 || second == 10)) StrikingClock.Toll();
            lastSecond = second;
            if (left <= 0 && Session.IsHost) Finish();
        }

        private static void Finish()
        {
            int escaped = Escaped;
            CoopLog.Info($"The last minutes are over: {escaped} of {team} got out, {needed} were needed");
            if (escaped >= needed) Round.TellWin(); else Round.TellLost();
        }

        /// <summary>Runs on every machine right before the day ends.</summary>
        public static void Lose()
        {
            IsLost = true;
            IsRunning = false;
            Hud.Announce(GrannyMode.IsGranny ? $"Only {Escaped} of {team} got out. The house is yours"
                : $"Too late. Only {Escaped} of {team} got out");
        }

        /// <summary>
        /// This player is still in the house and was not caught, so their day has to be ended here.
        /// </summary>
        public static void ShutIn()
        {
            LocalPlayer.CloseMenu();
            LocalPlayer.SetControl(false);
            SceneIndex.Script<EnemyAIGranny>().playerGetCaught = true;
            BlackScreen.Fade(1, ShutSeconds);
            shutsAt = Time.time + ShutSeconds + 0.1f;
        }

        private static void FallAsleep()
        {
            shutsAt = 0;
            endDay day = SceneIndex.Script<endDay>();
            day.StartCoroutine(day.EndDay());
        }
    }
}
