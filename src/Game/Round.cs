using System;
using System.Linq;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GrannyCoop.Game
{
    /// <summary>
    /// The rules of a co-op round. A caught player is out until the day ends. The next day starts for everyone once
    /// nobody is left in the house, and the team wins when the last player still inside gets out.
    /// </summary>
    public static class Round
    {
        private const string EndingScene = "EndScene";

        /// <summary>True from the moment nobody is left in the house until the next day starts.</summary>
        public static bool DayIsEnding { get; private set; }

        public static bool HasBegun { get; private set; }

        private const float LongestNight = 25; // Normally about seven seconds.
        // Step of the under-bed coroutine at which the screen is black. It can continue from here no matter where the
        // player was.
        private const int BlackStep = 2;
        private static float dayEndedAt;
        private static bool mustWake;
        public static bool IsWon { get; private set; }

        public static void Register()
        {
            Session.On(Msg.StartGame, (_, reader) =>
            {
                SharedRandom.Start(reader.Int());
                GrannyMode.Read(reader);
                SharedRules.Adopt(reader);
                Launch();
            });
            Session.On(Msg.SceneReady, (sender, _) =>
            {
                sender.SceneReady = true;
                if (Session.IsHost) CheckEveryoneReady();
            });
            Session.On(Msg.RoundBegin, (_, _) => HasBegun = true);
            Session.On(Msg.StatusChanged, (sender, reader) => OnStatus(sender, (PlayerStatus)reader.Byte()));
            Session.On(Msg.DayEnded, (_, reader) => EndDay(reader.Byte() == 1));
            Session.On(Msg.TeamEscaped, (_, _) => Win());
            Session.On(Msg.ReturnToMenu, (_, _) =>
            {
                IsGameOver = true; // The host ended the round, so this does not count as quitting.
                SceneManager.LoadScene(SceneWatcher.MenuScene);
            });
            Session.Ended += _ => SharedRules.Clear();
            Session.PlayerLeft += player =>
            {
                if (!Session.InGame || !Session.IsHost || !SceneWatcher.InHouse) return;
                if (player.Status == PlayerStatus.Granny)
                {
                    CoopLog.Info("Granny left, so the round is over");
                    Session.Broadcast(Msg.ReturnToMenu, new ByteWriter());
                    IsGameOver = true;
                    SceneManager.LoadScene(SceneWatcher.MenuScene);
                    return;
                }
                CheckEveryoneReady();
                CheckHouseEmpty(null);
            };
        }

        /// <summary>The host pressed Continue on the options page.</summary>
        public static void StartFromMenu()
        {
            if (Lobby.LobbyRules.Problem != null)
            {
                CoopMenu.ShowProblem();
                return;
            }
            ByteWriter start = new ByteWriter().Int(Environment.TickCount);
            GrannyMode.Write(start, Lobby.LobbyRules.Granny);
            SharedRules.WriteOwn(start, Lobby.LobbyRules.Granny != GrannyMode.Nobody);
            Session.Broadcast(Msg.StartGame, start);
            Session.SendTo(Session.HostId, Msg.StartGame, start);
        }

        public static void OnHouseReady()
        {
            Session.Local.SceneReady = true;
            Session.Broadcast(Msg.SceneReady, new ByteWriter());
            if (Session.IsHost) CheckEveryoneReady();
        }

        public static void OnBackInMenu()
        {
            // Players return at different times after an ending. Leaving earlier means quitting the round.
            bool leftEarly = !IsWon && !IsGameOver;
            SharedRules.Clear();
            if (!leftEarly)
            {
                Session.ReturnToLobby();
                return;
            }
            if (Session.IsHost)
            {
                Session.Broadcast(Msg.ReturnToMenu, new ByteWriter());
                Session.ReturnToLobby();
            }
            else
            {
                Session.Leave();
            }
        }

        /// <summary>The last day is over and the game shows its game over scene.</summary>
        public static bool IsGameOver { get; set; }

        /// <summary>
        /// Safety net: if the end-of-day coroutine was lost on this machine, the next day would never start and the
        /// player would stay on a black screen.
        /// </summary>
        public static void Update()
        {
            LocalPlayer.Update();
            if (!mustWake || Time.unscaledTime - dayEndedAt < LongestNight) return;
            mustWake = false;
            if (!DayIsEnding || IsWon || IsGameOver) return;
            CoopLog.Warn($"The next day did not start by itself within {LongestNight} s, so it is started now");
            playerCaughtUnderBed scene = SceneIndex.Script<playerCaughtUnderBed>();
            playerCaughtUnderBed._EndDayUnderBed_d__42 steps =
                scene.EndDayUnderBed().Cast<playerCaughtUnderBed._EndDayUnderBed_d__42>();
            steps.__1__state = BlackStep;
            scene.StartCoroutine(steps.Cast<Il2CppSystem.Collections.IEnumerator>());
        }

        public static void OnNewDay()
        {
            string wait = DayIsEnding ? $", {Time.unscaledTime - dayEndedAt:F1} s after the last one" : string.Empty;
            CoopLog.Info($"The next day begins for this player{wait}");
            mustWake = false;
            DayIsEnding = false;
            LocalPlayer.OnNewDay();
            Exits.OnNewDay();
            PlayerSync.OnNewDay();
            CatchScene.OnNewDay();
            if (!GrannyMode.IsOn) return;
            AntiCamping.OnNewDay();
            BackWindow.OnNewDay();
            StrikingClock.OnNewDay();
            WeaponLimits.OnNewDay();
        }

        public static void ReportCaught()
        {
            LocalPlayer.CloseMenu(); // Time keeps running in co-op, so the menu may be open.
            Report(PlayerStatus.Out);
        }

        public static void ReportEscaped() => Report(PlayerStatus.Escaped);

        private static void Launch()
        {
            mustWake = false;
            DayIsEnding = false;
            HasBegun = false;
            IsWon = false;
            IsGameOver = false;
            Session.EnterGame();
            GrannyMode.AssignRole();
            CoopMenu.Depart(() =>
            {
                GameObject.Find("GameController")?.GetComponent<ClickContinueButton>()?.LoadingScreen.SetActive(true);
                SceneManager.LoadScene(SceneWatcher.HouseScene);
            });
        }

        private static void CheckEveryoneReady()
        {
            if (HasBegun || !Session.Players.All(player => player.SceneReady)) return;
            HasBegun = true;
            Session.Broadcast(Msg.RoundBegin, new ByteWriter());
        }

        private static void Report(PlayerStatus status)
        {
            if (Session.Local.Status != PlayerStatus.Alive) return;
            Session.Broadcast(Msg.StatusChanged, new ByteWriter().Byte((byte)status));
            OnStatus(Session.Local, status);
        }

        private static void OnStatus(Player player, PlayerStatus status)
        {
            player.Status = status;
            CoopLog.Info($"{player.Name}: {status}");
            if (player != Session.Local)
            {
                Hud.Announce(status == PlayerStatus.Out
                    ? GrannyMode.IsOn && AntiCamping.WasEaten(player) ? $"The rats got {player.Name}"
                    : $"{player.Name} was caught" : $"{player.Name} got out");
            }
            if (Session.IsHost) CheckHouseEmpty(status == PlayerStatus.Escaped ? player : null);
        }

        /// <param name="escaped">The player who just escaped, if any.</param>
        private static void CheckHouseEmpty(Player escaped)
        {
            if (IsWon || EscapeTimer.Decide(escaped)
                || Session.Players.Any(player => player.Status == PlayerStatus.Alive))
            {
                return;
            }
            if (escaped != null)
            {
                TellWin();
            }
            else
            {
                Session.Broadcast(Msg.DayEnded, new ByteWriter().Byte(0));
                EndDay(false);
            }
        }

        /// <summary>Host only.</summary>
        internal static void TellWin()
        {
            Session.Broadcast(Msg.TeamEscaped, new ByteWriter());
            Win();
        }

        /// <summary>Host only: too few escaped, so Granny wins.</summary>
        internal static void TellLost()
        {
            Session.Broadcast(Msg.DayEnded, new ByteWriter().Byte(1));
            EndDay(true);
        }

        private static void EndDay(bool isLost)
        {
            CoopLog.Info(isLost ? "Granny wins" : "The day is over");
            if (isLost) EscapeTimer.Lose();
            bool hadEscaped = Session.Local.Status == PlayerStatus.Escaped;
            bool isUp = isLost && Session.Local.Status == PlayerStatus.Alive
                && !SceneIndex.Script<EnemyAIGranny>().playerGetCaught;
            foreach (Player player in Session.Players)
                if (player.Status != PlayerStatus.Granny) player.Status = PlayerStatus.Alive;
            Spectator.Stop();
            DayIsEnding = true;
            dayEndedAt = Time.unscaledTime;
            mustWake = !isLost && !GrannyMode.IsGranny;
            GrannyStart.OnDayEnded();
            if (hadEscaped) Exits.WakeUpAgain();
            else if (isUp) EscapeTimer.ShutIn();
            if (GrannyMode.IsGranny) GrannyPlayer.EndDay();
        }

        private static void Win()
        {
            CoopLog.Info("The team escaped");
            IsWon = true;
            Spectator.Stop();
            // Players with a pending ending continue it. The others see the front door ending.
            if (!Exits.EndingIsWaiting) SceneManager.LoadScene(EndingScene);
        }
    }
}
