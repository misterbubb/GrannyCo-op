using GrannyCoop.Enemies;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>The balance settings of Granny mode. The host's values apply to everyone.</summary>
    internal struct GrannyModeSettings
    {
        public float WalkSpeed;       // Survivors walk at 6.
        public float ChaseSpeed;      // Reached after seeing someone for ChaseSeconds.
        public float ChaseSeconds;
        public float Reach;           // From the middle of Granny to the middle of the survivor.
        public float MissSpeed;       // While recovering from a swing.
        public float MissSeconds;
        public float KnockoutSeconds; // From the hit until she is back, on every difficulty.
        public float Days;            // The game has five.
        public float NoiseSeconds;    // How long a noise is marked.
        public float Traps;
        public float TrapSeconds;     // Time to place one.
        public float CrawlSeconds;    // Until rats bite someone in a crawlspace she can't reach.
        public float RatSeconds;      // Until the rats kill them.
        public float HideSeconds;     // Until she can hear the heartbeat of someone hiding.

        public float WindowSeconds;   // Until the same survivor can use the back window again.

        public float ClockMinutes;    // Into a day, before the clock starts to strike.
        public float EscapeSeconds;   // For the others, once the first survivor is out.

        // Weapon limits. 0 keeps the game's own rules.
        public float Darts;           // Hits per day.
        public float Shells;          // In each of the four places where the game has three.
        public float Sprays;          // Shared by all survivors.
        public float Freezes;         // Per day.

        public static readonly GrannyModeSettings Standard = new GrannyModeSettings
        {
            WalkSpeed = 5, ChaseSpeed = 6.6f, ChaseSeconds = 6, Reach = 3.4f, MissSpeed = 2, MissSeconds = 1.3f,
                KnockoutSeconds = 15, Days = 5,
            NoiseSeconds = 3, Traps = 3, TrapSeconds = 2, CrawlSeconds = 20, RatSeconds = 40, HideSeconds = 30,
                WindowSeconds = 30, ClockMinutes = 10, EscapeSeconds = 120,
            Darts = 1, Shells = 1, Sprays = 3, Freezes = 1,
        };

        public void Write(ByteWriter writer) =>
            writer.Float(WalkSpeed).Float(ChaseSpeed).Float(ChaseSeconds).Float(Reach).Float(MissSpeed)
                .Float(MissSeconds).Float(KnockoutSeconds).Float(Days)
                .Float(NoiseSeconds).Float(Traps).Float(TrapSeconds).Float(CrawlSeconds).Float(RatSeconds)
                    .Float(HideSeconds).Float(WindowSeconds).Float(ClockMinutes).Float(EscapeSeconds)
                .Float(Darts).Float(Shells).Float(Sprays).Float(Freezes);

        public static GrannyModeSettings Read(ByteReader reader) => new GrannyModeSettings
        {
            WalkSpeed = reader.Float(), ChaseSpeed = reader.Float(), ChaseSeconds = reader.Float(),
                Reach = reader.Float(),
            MissSpeed = reader.Float(), MissSeconds = reader.Float(), KnockoutSeconds = reader.Float(),
                Days = reader.Float(),
            NoiseSeconds = reader.Float(), Traps = reader.Float(), TrapSeconds = reader.Float(),
                CrawlSeconds = reader.Float(), RatSeconds = reader.Float(), HideSeconds = reader.Float(),
                WindowSeconds = reader.Float(), ClockMinutes = reader.Float(), EscapeSeconds = reader.Float(),
            Darts = reader.Float(), Shells = reader.Float(), Sprays = reader.Float(), Freezes = reader.Float(),
        };

        public override string ToString() =>
            $"walk {WalkSpeed}, chase {ChaseSpeed} after {ChaseSeconds} s, reach {Reach}, miss {MissSpeed} for "
            + $"{MissSeconds} s, knocked out {KnockoutSeconds} s, {Days} days, noises marked for {NoiseSeconds} s, "
            + $"{Traps} traps in {TrapSeconds} s, rats after {CrawlSeconds} s, deadly after {RatSeconds} s, heartbeat "
            + $"after {HideSeconds} s, window every {WindowSeconds} s, clock after {ClockMinutes} min, "
            + $"{EscapeSeconds} s after the first escape, {Darts} darts and {Freezes} freezes a day, {Shells} shells "
            + $"in each place, {Sprays} sprays";
    }

    /// <summary>
    /// Granny mode: one player is Granny. This class holds the shared and the survivors' side. The player Granny
    /// herself is in <see cref="GrannyPlayer"/>.
    /// </summary>
    internal static class GrannyMode
    {
        /// <summary>No player is Granny, so the AI plays her.</summary>
        public const byte Nobody = 255;

        private static byte grannyId = Nobody;
        private static EnemyAIGranny ai;
        private static bool introduced, chased, bodyFades, isLate;
        private static float downSince;     // 0 while she is up.

        public static GrannyModeSettings Settings { get; private set; } = GrannyModeSettings.Standard;
        public static bool IsOn => Session.InGame && grannyId != Nobody;
        public static byte GrannyId => grannyId;

        /// <summary>The local player is Granny.</summary>
        public static bool IsGranny => IsOn && Session.Local != null && Session.Local.Id == grannyId;

        public static void Register()
        {
            AntiCamping.Register();
            GrannyVoice.Register();
            StrikingClock.Register();
            EscapeTimer.Register();
            WeaponLimits.Register();
            Session.On(Msg.Struck, (_, reader) =>
            {
                Knockdown how = Knockdown.Read(reader);
                if (!SceneWatcher.InHouse || Session.Find(how.Victim)?.Status != PlayerStatus.Alive) return;
                if (how.Victim != Session.Local.Id)
                {
                    PlayerSync.PuppetOf(how.Victim)?.KnockDown(how);
                    return;
                }
                if (ai.playerGetCaught) return;
                chased = false;
                CatchScene.Begin(how);
            });
            Session.On(Msg.Chased, (_, reader) =>
            {
                bool now = reader.Byte() == Session.Local.Id;
                if (!SceneWatcher.InHouse || IsGranny || now == chased) return;
                chased = now;
                CoopLog.Info(now ? "Granny is after this player" : "Granny lost this player");
                EnemySync.Granny.PlayChaseMusic(now);
            });
        }

        public static void Write(ByteWriter writer, byte granny)
        {
            writer.Byte(granny);
            CoopConfig.GrannyModeSettings.Write(writer);
        }

        public static void Read(ByteReader reader)
        {
            grannyId = reader.Byte();
            Settings = GrannyModeSettings.Read(reader);
        }

        /// <summary>Assigns the role when the round starts.</summary>
        public static void AssignRole()
        {
            Player granny = Session.Find(grannyId);
            if (granny == null)
            {
                grannyId = Nobody;
                return;
            }
            granny.Status = PlayerStatus.Granny;
            CoopLog.Info($"{granny.Name} plays Granny: {Settings}");
        }

        public static void Build()
        {
            introduced = false;
            chased = false;
            downSince = 0;
            GrannyWakeUp.Build();
            ai = SceneIndex.Script<EnemyAIGranny>();
            GrannyEnding.Build();
            GrannyCollision.Build();
            BackWindow.Build();
            StrikingClock.Build();
            EscapeTimer.Build();
            GrannyPlayer.Build();
            CatchScene.Build();
            AntiCamping.Build();
            GrannyVoice.Build();
            WeaponLimits.Build();
        }

        public static void Update()
        {
            if (!IsOn) return;
            TimeKnockout();
            WeaponLimits.Update();
            // The game's script would count this down, but it does not run for a player Granny.
            if (IsGranny && ai.hitByPepper && !ai.hitByPepperStart && KnockoutLeft <= 0) ai.hitByPepper = false;
            AntiCamping.Update();
            GrannyCollision.Update();
            StrikingClock.Update();
            EscapeTimer.Update();
            if (IsGranny)
            {
                GrannyPlayer.Update();
                GrannyVoice.Update();
                return;
            }
            if (introduced || !LocalPlayer.IsVisible || GameCameras.Active != GameCameras.Eyes) return;
            introduced = true;
            Hud.Announce($"{Session.Find(grannyId)?.Name} is Granny");
        }

        private const float BodyFadeSeconds = 5, LateSeconds = 2;

        /// <summary>Seconds until she is back.</summary>
        public static float KnockoutLeft =>
            downSince <= 0 ? 0 : Mathf.Max(0, Settings.KnockoutSeconds - (Time.time - downSince));

        /// <summary>
        /// The game leaves her body lying for half a minute, fades it out, and then waits depending on the
        /// difficulty. Here all of that takes one fixed time. Every machine counts by itself, starting from the same
        /// hit.
        /// </summary>
        private static void TimeKnockout()
        {
            bool isDown = EnemySync.Granny.IsKnockedOut;
            if (!isDown)
            {
                if (downSince > 0) CoopLog.Info($"Granny is back, {Time.time - downSince:F1} s after she was hit");
                downSince = 0;
                return;
            }
            if (downSince <= 0)
            {
                downSince = Time.time;
                bodyFades = false;
                isLate = false;
            }
            if (!bodyFades && KnockoutLeft <= BodyFadeSeconds) bodyFades = FadeBody();
            if (isLate || Time.time - downSince < Settings.KnockoutSeconds + LateSeconds) return;
            isLate = true;
            CoopLog.Warn(
                $"Granny should be back by now. Body found: {bodyFades}, arrow {ai.hitByArrow}, gun {ai.hitByGun}, car "
                + $"{ai.hitByCar}, pepper {ai.hitByPepperStart}, frozen {ai.freeze}, sauna {ai.bastuKilled}");
        }

        /// <summary>The game uses different ragdolls for darts, shots and ice.</summary>
        internal static bool FadeBody()
        {
            RagdollFade fallen = GameObject.Find("GrannyRagdoll(Clone)")?.GetComponentInChildren<RagdollFade>(true);
            RagdollShotFade shot =
                GameObject.Find("GrannyRagdollShoot(Clone)")?.GetComponentInChildren<RagdollShotFade>(true);
            GrannyBreak frozen = GameObject.Find("GrannyFreezeDoll(Clone)")?.GetComponentInChildren<GrannyBreak>(true);
            if (fallen != null)
            {
                fallen.ragdollFade = true;
                fallen.timerCount = Mathf.Min(fallen.timerCount, KnockoutLeft);
            }
            else if (shot != null)
            {
                shot.ragdollFade = true;
                shot.timerCount = Mathf.Min(shot.timerCount, KnockoutLeft);
            }
            else if (frozen != null)
            {
                // It may have shattered by falling over. The game would still leave the pieces for half a minute.
                if (!frozen.haveBreaked) frozen.startBrake();
                frozen.StartCoroutine(frozen.Destroytimer());
            }
            else
            {
                return false;
            }
            CoopLog.Trace($"Granny's body disappears {Time.time - downSince:F1} s after she was hit");
            return true;
        }

        /// <summary>Called when the game has decided how much longer she stays away.</summary>
        public static void AfterSetTime(grannyRestart timer)
        {
            if (!IsOn) return;
            CoopLog.Trace(
                $"The game would keep Granny away for another {timer.timerCount:F0} s, here it is {KnockoutLeft:F1}");
            timer.timerCount = KnockoutLeft;
        }

        /// <summary>
        /// Called before the game counts a new day. After the last one it shows its game over scene.
        /// </summary>
        public static void CountDays(startNewDay days)
        {
            if (IsOn && (EscapeTimer.IsLost || days.daysCounter >= Settings.Days))
                days.daysCounter = Mathf.Max(days.daysCounter, GrannyModeSettings.Standard.Days);
        }

        public static void LateUpdate()
        {
            if (IsGranny) GrannyPlayer.LateUpdate();
            else if (IsOn) BackWindow.LateUpdate();
        }
    }
}
