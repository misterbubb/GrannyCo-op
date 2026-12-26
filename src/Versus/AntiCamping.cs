using System.Collections.Generic;
using System.Linq;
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
    /// Keeps survivors from hiding forever in Granny mode. In the crawlspaces out of her reach, rats start to bite
    /// and eventually kill. In other hiding places the player's heartbeat becomes audible to Granny when she is near.
    /// </summary>
    internal static class AntiCamping
    {
        private const byte Pounding = 1, Eaten = 2;
        private const float BiteEach = 5, WarnBefore = 6;
        private const float CalmDown = 2;               // How much faster the heart calms down than it speeds up.
        private const float HeightInCrawlspace = 1.6f;
        private const float HeartNear = 1.5f, HeartFar = 11, HeartFloors = 4.5f, HeartFade = 0.25f, OwnHeart = 0.3f;

        // The four crawlspaces where a swing can't reach anyone inside, measured in the house model.
        private static readonly Vector3[] outOfReach =
        {
            new Vector3(8.9f, 12.3f, -21.0f), new Vector3(21.2f, 9.2f, -7.4f), new Vector3(-5.3f, 8.2f, -11.5f),
                new Vector3(11.6f, 8.1f, -6.1f),
        };

        private static readonly List<BoxCollider> crawlspaces = new List<BoxCollider>();
        private static readonly Dictionary<byte, byte> givenAway = new Dictionary<byte, byte>();
        private static readonly Dictionary<byte, AudioSource> hearts = new Dictionary<byte, AudioSource>();
        private static EnemyAIGranny ai;
        private static AudioClip heartbeat, squeak;
        private static AudioSource ownHeart;
        private static float inCrawlspace, inHiding, nextBite;
        private static bool warned;
        private static byte told;

        public static void Register() => Session.On(Msg.GivenAway, (sender, reader) =>
        {
            byte signs = reader.Byte();
            if (!SceneWatcher.InHouse) return;
            givenAway[sender.Id] = signs;
            string state = (signs & Eaten) != 0 ? "was killed by the rats"
                : (signs & Pounding) != 0 ? "can be heard by their heartbeat" : "is quiet again";
            CoopLog.Info($"{sender.Name} {state}");
            if ((signs & Eaten) != 0) GrannyEnding.Remember(sender.Id);
        });

        public static void Build()
        {
            crawlspaces.Clear();
            givenAway.Clear();
            hearts.Clear();
            ownHeart = null;
            if (!GrannyMode.IsOn) return;
            ai = SceneIndex.Script<EnemyAIGranny>();
            foreach (BoxCollider area in SceneIndex.Scripts<hideTrigger>().Cast<Component>()
                .Concat(SceneIndex.Scripts<crawlHoleTrigger>()).Select(place => place.GetComponent<BoxCollider>()))
            {
                if (area != null && outOfReach.Any(place => Vector3.Distance(place,
                    area.transform.TransformPoint(area.center)) < 0.5f))
                {
                    crawlspaces.Add(area);
                }
            }
            heartbeat = Sounds.Find("HeartBeatLoop");
            squeak = Sounds.Find("RatNoise");
            CoopLog.Info(
                $"{crawlspaces.Count} of {outOfReach.Length} crawlspaces are out of Granny's reach. Heartbeat "
                + $"{(heartbeat == null ? "MISSING" : "found")}, rats {(squeak == null ? "MISSING" : "found")}");
            Calm();
        }

        public static void OnNewDay()
        {
            givenAway.Clear();
            foreach (AudioSource heart in hearts.Values) if (heart != null) heart.volume = 0;
            Calm();
        }

        private static void Calm()
        {
            inCrawlspace = inHiding = 0;
            warned = false;
            told = 0;
            if (ownHeart != null) ownHeart.volume = 0;
        }

        public static void Update()
        {
            if (GrannyMode.IsGranny)
            {
                Listen();
                return;
            }
            bool plays = Session.Local.Status == PlayerStatus.Alive && !Round.DayIsEnding && !ai.playerGetCaught;
            if (!plays)
            {
                if (told != 0) Calm();
                return;
            }
            byte signs = StayInCrawlspace() ? Eaten : StayInHiding() ? Pounding : (byte)0;
            Beat(ref ownHeart, (signs & Pounding) != 0 ? OwnHeart : 0, 0);
            if (signs == told) return;
            if (signs == Pounding) Hud.Think("My heart is pounding... She will hear me");
            told = signs;
            Session.Broadcast(Msg.GivenAway, new ByteWriter().Byte(signs));
            if (signs == Eaten) Die();
        }

        /// <summary>The player was killed by the rats and not by Granny.</summary>
        public static bool WasEaten(Player player) =>
            givenAway.TryGetValue(player.Id, out byte signs) && (signs & Eaten) != 0;

        /// <returns>True once the rats have killed this player.</returns>
        private static bool StayInCrawlspace()
        {
            float limit = GrannyMode.Settings.CrawlSeconds, end = Mathf.Max(limit + 1, GrannyMode.Settings.RatSeconds);
            bool isIn = limit > 0 && LocalPlayer.IsVisible && crawlspaces.Exists(area => IsIn(area, LocalPlayer.Feet));
            inCrawlspace = Mathf.Clamp(inCrawlspace + (isIn ? 1 : -1) * Time.deltaTime, 0, end);
            if (inCrawlspace <= 0) warned = false;
            if (!isIn)
            {
                nextBite = 0;
                return false;
            }
            if (!warned && inCrawlspace > limit - WarnBefore)
            {
                warned = true;
                Play(1, false);
                Hud.Think(GrannyMode.Settings.RatSeconds > 0
                    ? "I hear rats... They will eat me alive if I stay in here"
                    : "I hear rats... I should get out of here");
            }
            if (inCrawlspace < limit) return false;
            if (Time.time > nextBite)
            {
                CoopLog.Info($"Bitten by a rat after {inCrawlspace:F0} s at {LocalPlayer.Feet}");
                nextBite = Time.time + BiteEach;
                float left = end - inCrawlspace;
                Bite(GrannyMode.Settings.RatSeconds <= 0 ? "Ouch! She must have heard that"
                    : left < BiteEach * 1.5f ? "I'm going to die in here! I have to get out now"
                    : left < BiteEach * 2.5f ? "There are more and more of them..."
                    : left < BiteEach * 3.5f ? "They won't stop. They are going to kill me"
                        : "Ouch! A rat bit me. I have to get out of here");
            }
            return GrannyMode.Settings.RatSeconds > 0 && inCrawlspace >= end;
        }

        private static bool IsIn(BoxCollider area, Vector3 feet)
        {
            Vector3 local = area.transform.InverseTransformPoint(feet) - area.center, half = area.size * 0.5f;
            float height = Mathf.Abs(area.transform.TransformPoint(area.center).y - feet.y);
            return Mathf.Abs(local.x) <= Mathf.Abs(half.x) && Mathf.Abs(local.z) <= Mathf.Abs(half.z)
                && height < HeightInCrawlspace;
        }

        /// <summary>Same effect as a rat bite in nightmare mode.</summary>
        private static void Bite(string message)
        {
            SceneIndex.Script<playerInBeartrap>().playerBiten();
            playerRatBite dizziness = SceneIndex.Script<playerRatBite>();
            dizziness.playerIsBitten = true;
            dizziness.timer = 0;
            Play(1, true);
            Hud.Think(message);
            Granny.ReportNoise(LocalPlayer.Feet);
        }

        /// <summary>Uses the game's death from falling, because Granny is not involved.</summary>
        private static void Die()
        {
            CoopLog.Info($"Killed by the rats at {LocalPlayer.Feet}");
            LocalPlayer.CloseMenu();
            ai.playerGetCaught = true;
            WorldCapture.EnterScope();
            SceneIndex.Script<soundEffects>().playerGetHit();
            WorldCapture.ExitScope();
            Play(1, true);
            Granny.ReportNoise(LocalPlayer.Feet);
            playerCaught scene = SceneIndex.Script<playerCaught>();
            scene.StartCoroutine(scene.fallingDead());
        }

        private static void Play(float volume, bool isHeard)
        {
            if (squeak == null) return;
            if (isHeard) WorldCapture.EnterScope();
            SceneIndex.Script<soundEffects>().GetComponent<AudioSource>().PlayOneShot(squeak, volume);
            if (isHeard) WorldCapture.ExitScope();
        }

        private static bool StayInHiding()
        {
            float limit = GrannyMode.Settings.HideSeconds;
            bool isIn = limit > 0 && (ai.playerHidingUnderBed || ai.playerHidingInCoffin
                || ai.playerHidingInCoffinBackyard || ai.playerHidingInCar
                || LocalPlayer.IsVisible && Cupboards.Hiding(LocalPlayer.Feet) != null);
            inHiding = Mathf.Clamp(inHiding + (isIn ? 1 : -CalmDown) * Time.deltaTime, 0, limit + 1);
            return isIn && inHiding >= limit;
        }

        private static void Listen()
        {
            foreach (Player player in Session.Players)
            {
                if (player.Status == PlayerStatus.Granny) continue;
                Puppet survivor = PlayerSync.PuppetOf(player.Id);
                bool pounds = survivor != null && Has(player, Pounding);
                hearts.TryGetValue(player.Id, out AudioSource heart);
                if (pounds || heart != null)
                {
                    Vector3 place = survivor == null ? Vector3.down * 1000 : survivor.Hideout;
                    bool sameFloor = Mathf.Abs(place.y - LocalPlayer.View.transform.position.y) < HeartFloors;
                    Beat(ref heart, pounds && sameFloor ? 1 : 0, 1);
                    if (heart != null)
                    {
                        heart.transform.position = place;
                        hearts[player.Id] = heart;
                    }
                }
            }
        }

        private static bool Has(Player player, byte sign) =>
            player.Status == PlayerStatus.Alive && !Round.DayIsEnding
                && givenAway.TryGetValue(player.Id, out byte signs) && (signs & sign) != 0;

        private static void Beat(ref AudioSource heart, float volume, float spatial)
        {
            if (heart == null)
            {
                if (volume <= 0 || heartbeat == null) return;
                heart = new GameObject("Heartbeat").AddComponent<AudioSource>();
                heart.clip = heartbeat;
                heart.loop = true;
                heart.volume = 0;
                heart.spatialBlend = spatial;
                heart.rolloffMode = AudioRolloffMode.Linear;
                heart.minDistance = HeartNear;
                heart.maxDistance = HeartFar;
                heart.Play();
            }
            if (heart.volume != volume)
                heart.volume = Mathf.MoveTowards(heart.volume, volume, HeartFade * Time.deltaTime);
        }

    }
}
