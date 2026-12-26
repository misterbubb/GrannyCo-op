using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Enemies
{
    /// <summary>How Granny noticed a player.</summary>
    public enum Notice : byte { Nothing, Seen, Touched, Teddy, Car }

    /// <summary>
    /// Granny. Her AI only knows "the player", meaning the one on its own machine. So every machine keeps checking
    /// what she can see and hear, and asks to run her when she notices its player.
    /// </summary>
    public sealed class Granny : ClipEnemy
    {
        private const float BlindSeconds = 30; // Same as in the game.
        private const float ClaimInterval = 0.25f;
        private const float RepeatedNoiseSeconds = 1.5f, SameNoiseDistance = 3;
        // Brief gaps in the line of sight, such as a door frame, don't count.
        private const float OutOfSightSeconds = 0.5f;
        private const float NoticeSeconds = 1;
        private const float SawThemHideSeconds = 3;
        private const float TouchDistance = 6; // The distance at which the AI ignores someone close to her.
        private const string NoiseMarker = "TempNavObjects(Clone)";

        private readonly EnemyAIGranny ai;
        private readonly GameObject noisePrefab;
        private float nextClaim;
        private System.IntPtr lastMarker;
        private bool hadTeddy;
        private float lastNoise = float.NegativeInfinity;
        private Vector3 lastNoisePlace;
        private float lastSeen = float.NegativeInfinity, lastInTheOpen;
        private Mood shownMood;
        private bool wasBlind;

        public Granny(byte id, EnemyAIGranny ai)
            : base(id, ai, ai.animationHolder.GetComponent<Animation>(), "Walk", "idle", "Look", "lookBed", "Hit",
                "arrowHit", "pepperHit", "freezeTrap")
        {
            this.ai = ai;
            noisePrefab = SceneIndex.Script<GrannyHear>().spawnObject.gameObject;
        }

        /// <summary>
        /// Hits, pepper spray and freezing play out the same way everywhere, so each machine runs them itself.
        /// </summary>
        private bool IsStruck =>
            ai.hitByArrow || ai.hitByGun || ai.hitByCar || ai.hitByPepperStart || ai.freeze || ai.bastuKilled;

        // After pepper spray the AI stumbles around at random. Only her owner runs that, so everyone sees the same.
        private bool IsHit => IsStruck || ai.hitByPepper;

        public bool IsKnockedOut => IsHit;

        /// <summary>
        /// With a player Granny, the game's script only runs while she is knocked out. It must not run while she is
        /// blind, because it would try to walk around with her.
        /// </summary>
        public override bool ShouldThink => IsStruck || IsMine && (!GrannyMode.IsOn || GrannyPlayer.IsSteamed);

        protected override bool IsHunting => GrannyMode.IsOn ? GrannyPlayer.IsChasing : ai.huntPlayer;

        /// <summary>
        /// After losing sight of a player the AI keeps hunting for up to 12 seconds. This counts as searching.
        /// </summary>
        protected override Mood CurrentMood =>
            GrannyMode.IsOn ? base.CurrentMood
            : ai.playerGetCaught || ai.grannyLookUnderBed ? Mood.Catching
            : !ai.huntPlayer ? Mood.Calm
            : Time.unscaledTime - lastSeen < OutOfSightSeconds ? Mood.Chasing : Mood.Searching;

        protected override void OnLost()
        {
            CoopLog.Info($"Granny leaves this player: {Describe()}");
            ai.seePlayer = false;
            ai.huntPlayer = false;
            ai.grannyIsFollow = false;
            ai.seePlayerTimer = false;
            ai.GrannyGonnaSmack = false;
            PlayChaseMusic(false);
            if (GrannyMode.IsOn) return;
            ai.disableOnlyHeadFollow(); // Otherwise her head would keep turning towards this player.
            lastSeen = float.NegativeInfinity;
        }

        /// <summary>
        /// Her script was paused on this machine since it last ran here, so its state is out of date: the door she
        /// waited for, the spot she searched, the player she was after.
        /// </summary>
        protected override void OnGained()
        {
            if (GrannyMode.IsOn) return;
            CoopLog.Info($"Granny comes for this player: {Describe()}");
            bool touched = IsTouched;
            bool saw = Time.unscaledTime - lastSeen < NoticeSeconds;
            ai.startTimerSearch = ai.GrannySearching = ai.GrannySearch = false;
            ai.grannySeeDoor = ai.grannySeeLockedDoor = ai.stopSeeLockedDoor = false;
            ai.grannyNOTSeeDoor = true;
            ai.waypointStop = false;
            ai.waypointStart = true;
            ai.startWalk = ai.stopWalk = false;
            ai.droppingBeartrap = false;
            ai.huntPlayer = ai.grannyIsFollow = ai.seePlayerTimer = false;
            ai.playerNearGranny = touched;
            ai.timer = ai.timerSee = ai.timerSearch =
                ai.timerBed = ai.safeTimer = ai.safeTimerStandStill = ai.seeClosedDoorTimer = ai.beforeHitTimer = 0;
            if (IsHit) return;

            // The player may be out of sight by now, but she did see them, so she gives chase.
            if (saw) ai.seePlayer = true;
            if (saw || ai.playerHaveTeddy || ai.playerStartCar) return; // The script starts the chase itself.
            // Turns round to look.
            if (touched)
            {
                ai.target = ai.player;
                ai.navComponent.speed = ai.walkSpeed;
                return;
            }
            ai.seePlayer = false;
            ai.number = Random.Range(1, 33);
            WorldCapture.EnterScope(); // The script also resets some objects here, which has to be synced.
            try
            {
                ai.newNav();
            }
            finally
            {
                WorldCapture.ExitScope();
            }
        }

        private bool IsTouched => ai.GrannyGonnaSmack && !ai.playerHiding && LocalPlayer.Object.activeInHierarchy
            && PlayerSync.DistanceTo(Session.Local.Id, Body.position) < TouchDistance;

        private string Describe() =>
            $"at {Body.position}, {PlayerSync.DistanceTo(Session.Local.Id, Body.position):F1} away, sees "
            + $"{ai.seePlayer}, hunts {ai.huntPlayer}, follows {ai.grannyIsFollow}, " +
            $"searches {ai.GrannySearching}, door {ai.grannySeeDoor}/{ai.grannySeeLockedDoor}, touched "
            + $"{ai.GrannyGonnaSmack}, target {(ai.target != null ? ai.target.name : "none")}, speed "
            + $"{ai.navComponent.speed:F1}";

        /// <summary>Stops the music at once, as when the AI Granny hits the player.</summary>
        public void CutChaseMusic()
        {
            fadeUpDownGrannyHunt music = ChaseMusic.GetComponent<fadeUpDownGrannyHunt>();
            music.grannySmackPlayer = true;
            music.playerCaught = true;
        }

        private GameObject ChaseMusic => PlayerPrefs.GetInt("NightMareOnOff") == 1 ? ai.GrannyHuntMusicHolderNightmare
                : PlayerPrefs.GetInt("HalloweenOnOff") == 1 ? ai.GrannyHuntMusicHolderHalloween
                : PlayerPrefs.GetInt("ChristmasOnOff") == 1 ? ai.GrannyHuntMusicHolderChristmas
                    : ai.GrannyHuntMusicHolder;

        public void PlayChaseMusic(bool play)
        {
            GameObject current = ChaseMusic;
            foreach (GameObject holder in new[] { ai.GrannyHuntMusicHolder, ai.GrannyHuntMusicHolderNightmare,
                ai.GrannyHuntMusicHolderHalloween, ai.GrannyHuntMusicHolderChristmas })
            {
                holder.GetComponent<fadeUpDownGrannyHunt>().startFade = play && holder == current;
            }
        }

        /// <summary>
        /// On a machine that is not running Granny: did she just notice this player, or hear something here?
        /// </summary>
        public void Watch()
        {
            FollowBlindness();
            if (GrannyMode.IsOn)
            {
                ListenForGranny();
                return;
            }
            FollowSight();
            if (IsMine || IsHit || !IsPresent) return;

            if (ai.grannyHearObject || ai.grannyHearPlayer)
            {
                ai.grannyHearObject = false;
                ai.grannyHearPlayer = false;
                GameObject marker = GameObject.Find(NoiseMarker);
                if (marker != null)
                {
                    Session.SendTo(Owner, Msg.Noise, new ByteWriter().Vector(marker.transform.position));
                    Object.Destroy(marker); // Only her script removes these markers, and it does not run here.
                }
            }

            Notice notice = ai.seePlayer ? Notice.Seen
                : ai.playerStartCar ? Notice.Car
                : ai.playerHaveTeddy ? Notice.Teddy : IsTouched ? Notice.Touched : Notice.Nothing;
            if (notice == Notice.Nothing || Session.Local.Status != PlayerStatus.Alive || Time.unscaledTime < nextClaim)
                return;
            nextClaim = Time.unscaledTime + ClaimInterval;
            float distance = PlayerSync.DistanceTo(Session.Local.Id, Body.position);
            Session.SendTo(Session.HostId, Msg.EnemyClaim,
                new ByteWriter().Byte(Id).Byte((byte)notice).Float(distance));
        }

        private void FollowSight()
        {
            float now = Time.unscaledTime;
            if (LocalPlayer.Object.activeInHierarchy) lastInTheOpen = now;
            // The script only forgets a hidden player once something blocks the view. Where it runs, it handles that
            // itself.
            else if (!IsMine && now - lastInTheOpen > SawThemHideSeconds) ai.seePlayer = false;
            if (ai.seePlayer) lastSeen = now;

            Mood mood = IsMine ? CurrentMood : Mood.Calm;
            if (mood == shownMood) return;
            shownMood = mood;
            if (IsMine) CoopLog.Info($"Granny is {mood} here: {Describe()}");
        }

        /// <summary>
        /// Normally only the machine of the player with the spray sets this up, and the one running Granny undoes it.
        /// Here everyone can bump into her while she is blind.
        /// </summary>
        private void FollowBlindness()
        {
            if (ai.hitByPepper)
            {
                if (!wasBlind)
                {
                    CoopLog.Info("Granny is blind");
                    ai.blindTimer = BlindSeconds;
                }
                wasBlind = true;
                if (ai.grannyCloseTrigger.activeSelf == GrannyMode.IsOn)
                    ai.grannyCloseTrigger.SetActive(!GrannyMode.IsOn);
                return;
            }
            if (!wasBlind) return;
            wasBlind = false;
            CoopLog.Info("Granny can see again");
            ai.GetComponent<Collider>().enabled = true;
            ai.grannyEye.GetComponent<EnemyEye>().enabled = true;
            ai.grannyCloseTrigger.SetActive(false);
            ai.grannyLock.SetActive(false);
            ai.grannyPepperReact = false;
            ai.blindTimer = BlindSeconds;
        }

        /// <summary>Shows a noise to the player Granny, no matter on which machine it happened.</summary>
        private void ListenForGranny()
        {
            if (ai.grannyHearObject || ai.grannyHearPlayer)
            {
                ai.grannyHearObject = false;
                ai.grannyHearPlayer = false;
                GameObject marker = GameObject.Find(NoiseMarker);
                // A few noises only raise the alarm and leave no marker.
                if (marker != null && marker.m_CachedPtr != lastMarker)
                {
                    lastMarker = marker.m_CachedPtr;
                    ReportNoise(marker.transform.position);
                }
            }
            if (GrannyMode.IsGranny) return;

            // The AI Granny simply knows about these two.
            if (ai.playerStartCar)
            {
                ai.playerStartCar = false;
                ReportNoise(ai.PlayerCarPos.position);
            }
            if (ai.playerHaveTeddy && !hadTeddy) ReportNoise(LocalPlayer.Feet);
            hadTeddy = ai.playerHaveTeddy;
        }

        internal static void ReportNoise(Vector3 place)
        {
            if (GrannyMode.IsGranny) NoiseMarkers.Hear(place, "this machine");
            else Session.SendTo(GrannyMode.GrannyId, Msg.Noise, new ByteWriter().Vector(place));
        }

        /// <summary>A noise made by another player. Works like a creaking floor: a marker she walks to.</summary>
        public void Hear(Vector3 position)
        {
            // Most falling objects fall on every machine, and this one has already reacted to its own copy.
            if (!IsMine) return;
            GameObject previous = GameObject.Find(NoiseMarker);
            if (ai.grannyHearObject && previous != null
                && Vector3.Distance(previous.transform.position, position) < SameNoiseDistance)
            {
                return;
            }
            if (Time.unscaledTime - lastNoise < RepeatedNoiseSeconds
                && Vector3.Distance(lastNoisePlace, position) < SameNoiseDistance)
            {
                return;
            }
            lastNoise = Time.unscaledTime;
            lastNoisePlace = position;
            if (previous != null) Object.Destroy(previous);
            Object.Instantiate(noisePrefab, position, Quaternion.identity);
            ai.grannyHearObject = true;
            ai.startTimerSearch = false;
            ai.GrannySearching = false;
            ai.timerSearch = 0;
            CoopLog.Info(
                "Granny heard a teammate at "
                + $"{position}{(CurrentMood == Mood.Calm ? string.Empty : $", but she is {CurrentMood}")}");
        }
    }
}
