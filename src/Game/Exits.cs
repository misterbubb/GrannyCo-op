using System.Linq;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Game
{
    /// <summary>The ways out of the house: front door, spider cellar, car, and the wall the car breaks.</summary>
    public static class Exits
    {
        private const float WallHoleRadius = 4;

        private static carFrontSensor front;
        private static insideCarButton seat;
        private static escapeSpiderCellarTrigger cellar;
        private static EnemyAIGranny granny;
        private static bool carHasLeft;
        private static bool abandoned;
        private static Vector3 wallHole;

        /// <summary>One of the endings has started on this machine and is on hold.</summary>
        public static bool EndingIsWaiting { get; private set; }

        /// <summary>Where the car breaks through the garage wall.</summary>
        public static Vector3 WallHole => wallHole;

        public static void Build()
        {
            front = SceneIndex.Script<carFrontSensor>();
            seat = SceneIndex.Script<insideCarButton>();
            cellar = SceneIndex.Script<escapeSpiderCellarTrigger>();
            granny = SceneIndex.Script<EnemyAIGranny>();
            wallHole = front.brickWallStart.GetComponentInChildren<Renderer>().bounds.center;
            carHasLeft = false;
            abandoned = false;
            EndingIsWaiting = false;
        }

        /// <summary>
        /// Called every frame by an ending that has started on this machine. Returns true while it has to wait for
        /// the team, and cancels the ending if the team did not make it.
        /// </summary>
        public static bool HoldEnding(out bool cancel)
        {
            cancel = abandoned;
            if (abandoned) return false;
            if (!Round.IsWon)
            {
                EndingIsWaiting = true;
                Leave();
            }
            if (!Round.IsWon) return true;
            Resume();
            return false;
        }

        /// <summary>The ending has started, but this player still has teammates to watch.</summary>
        private static void Pause()
        {
            granny.enabled = true; // The endings disable Granny, but she is still active in the house.
            cellar.music.SetActive(false);
            if (IsDriving) front.camInCar.SetActive(false); // The driver camera carries the ending music.
        }

        private static void Resume()
        {
            granny.enabled = false;
            if (cellar.spiderMom.GetComponent<MomSpiderHead>().playerEscape) cellar.music.SetActive(true);
            if (IsDriving) BlackScreen.Fade(0, 0.3f); // The other two endings fade in by themselves.
        }

        /// <summary>This player sits in the car. This flag is reset by the game every new day.</summary>
        public static bool IsDriving => seat.PlayerHiding && Session.Local.Status != PlayerStatus.Out;

        /// <summary>
        /// The last teammate was caught after this player escaped, so everyone wakes up in the house again.
        /// </summary>
        public static void WakeUpAgain()
        {
            abandoned = true;
            CoopLog.Info("The others did not make it, so this player wakes up in the house again");

            // The game never returns from an ending, so everything has to be undone here.
            cellar.spiderMom.GetComponent<MomSpiderHead>().playerEscape = false;
            cellar.music.SetActive(false);
            SceneIndex.Script<forwardCar>().escapeMusic.SetActive(false);
            SceneIndex.Script<checkTheCar>().engineOn = false;
            granny.hidingInCar = false;
            granny.playerHidingInCar = false;
            granny.playerStartCar = false;
            foreach (GameObject off in new[] { seat.startButton, seat.forwardButton, seat.reverseButton })
                off.SetActive(false);
            foreach (GameObject on in new[] { seat.dropButtonHolder, seat.shootGunButtonHolder, seat.objectsHolder })
                on.SetActive(true);

            endDay day = SceneIndex.Script<endDay>();
            day.StartCoroutine(day.EndDay());
        }

        public static void OnNewDay()
        {
            abandoned = false;
            EndingIsWaiting = false;
        }

        /// <summary>A teammate drove out through the garage wall. The hole stays open for the others.</summary>
        public static void BreakWall()
        {
            if (carHasLeft) return;
            carHasLeft = true;
            front.brickWallStart.SetActive(false);
            front.brickWallBroken.SetActive(true);
            front.crashSound.SetActive(true);
            CoopLog.Info("The car broke through the garage wall");
        }

        public static void Update()
        {
            if (!carHasLeft || Session.Local.Status != PlayerStatus.Alive || !LocalPlayer.IsVisible) return;
            if (Vector3.Distance(LocalPlayer.Feet, wallHole) > WallHoleRadius) return;
            LocalPlayer.Object.SetActive(false);
            Leave();
        }

        private static void Leave()
        {
            if (Session.Local.Status != PlayerStatus.Alive) return;
            Round.ReportEscaped();
            // The last one out only waits for the host's confirmation.
            if (Round.IsWon || !Session.Players.Any(player => player.Status == PlayerStatus.Alive)) return;
            if (EndingIsWaiting) Pause();
            Spectator.Start();
        }
    }
}
