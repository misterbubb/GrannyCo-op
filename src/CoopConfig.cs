using System;
using System.Globalization;
using BepInEx.Configuration;
using GrannyCoop.Net;
using GrannyCoop.Versus;
using GrannyCoop.Voice;
using UnityEngine;

namespace GrannyCoop
{
    /// <summary>The settings in BepInEx/config/misterbubb.granny.coop.cfg.</summary>
    public static class CoopConfig
    {
        private const string PlayerSection = "Player";
        private const string SteamSection = "Steam";
        private const string DirectSection = "Direct connection";
        private const string VoiceSection = "Voice";
        private const string GrannySection = "Playing Granny";
        private const string DiagnosticsSection = "Diagnostics";
        private const string DefaultMicrophone = "Usual";

        private static ConfigFile config;
        private static ConfigEntry<string> playerName, lastAddress, microphone, normalVoice;
        private static ConfigEntry<bool> friendsCanJoin, detailedLog;
        private static ConfigEntry<int> port;
        private static ConfigEntry<VoiceMode> voiceMode;
        private static ConfigEntry<KeyCode> talkKey;
        private static ConfigEntry<float> micLevel, voiceVolume;

        private static ConfigEntry<float> walkSpeed, chaseSpeed, chaseSeconds;
        private static ConfigEntry<float> reach, missSpeed, missSeconds;
        private static ConfigEntry<float> knockoutSeconds, days, noiseSeconds;
        private static ConfigEntry<float> traps, trapSeconds;
        private static ConfigEntry<float> crawlSeconds, ratSeconds, hideSeconds, windowSeconds;
        private static ConfigEntry<float> clockMinutes, escapeSeconds;
        private static ConfigEntry<float> darts, shells, sprays, freezes;

        public static string PlayerName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(playerName.Value)) return playerName.Value.Trim();
                return SteamApi.Ready ? SteamApi.LocalName : Environment.UserName;
            }
        }

        public static bool FriendsCanJoin
        {
            get => friendsCanJoin.Value;
            set => friendsCanJoin.Value = value;
        }

        public static int Port => port.Value;

        public static string LastAddress
        {
            get => lastAddress.Value;
            set => lastAddress.Value = value;
        }

        public static VoiceMode VoiceMode
        {
            get => voiceMode.Value;
            set => voiceMode.Value = value;
        }

        public static KeyCode TalkKey => talkKey.Value;

        public static string Microphone
        {
            get => microphone.Value;
            set => microphone.Value = value;
        }

        public static float MicLevel
        {
            get => micLevel.Value;
            set => micLevel.Value = value;
        }

        public static float VoiceVolume
        {
            get => voiceVolume.Value;
            set => voiceVolume.Value = value;
        }

        public static bool DetailedLog => detailedLog.Value;

        internal static GrannyModeSettings GrannyModeSettings => new GrannyModeSettings
        {
            WalkSpeed = walkSpeed.Value,
            ChaseSpeed = chaseSpeed.Value,
            ChaseSeconds = Math.Max(0.1f, chaseSeconds.Value),
            Reach = reach.Value,
            MissSpeed = missSpeed.Value,
            MissSeconds = missSeconds.Value,
            KnockoutSeconds = knockoutSeconds.Value,
            Days = Mathf.Clamp(days.Value, 1, 5),
            NoiseSeconds = noiseSeconds.Value,
            Traps = Mathf.Clamp(traps.Value, 0, 20),
            TrapSeconds = Math.Max(0.1f, trapSeconds.Value),
            CrawlSeconds = crawlSeconds.Value,
            RatSeconds = ratSeconds.Value,
            HideSeconds = hideSeconds.Value,
            WindowSeconds = windowSeconds.Value,
            ClockMinutes = clockMinutes.Value,
            EscapeSeconds = escapeSeconds.Value,
            Darts = Count(darts.Value),
            Shells = Count(shells.Value),
            Sprays = Count(sprays.Value),
            Freezes = Count(freezes.Value),
        };

        public static void Load(ConfigFile file)
        {
            config = file;
            playerName = file.Bind(PlayerSection, "Name", "",
                "Name shown to teammates. Leave empty to use your Steam name.");
            friendsCanJoin = file.Bind(SteamSection, "FriendsCanJoin", true,
                "Let Steam friends join without an invite. Can be changed in the lobby.");
            port = file.Bind(DirectSection, "Port", 27015, "UDP port for hosting and joining by IP address.");
            lastAddress = file.Bind(DirectSection, "LastAddress", "127.0.0.1", "The last address you joined.");
            detailedLog = file.Bind(DiagnosticsSection, "DetailedLog", true,
                "Write every synced event to BepInEx/GrannyCoop.log.");
            LoadVoice(file);
            LoadGrannyMode();
        }

        private static void LoadVoice(ConfigFile file)
        {
            voiceMode = file.Bind(VoiceSection, "Mode", VoiceMode.HoldToTalk,
                "Hold a key to talk, open microphone, or off. Can be changed in the lobby.");
            talkKey = file.Bind(VoiceSection, "TalkKey", KeyCode.V,
                "Push-to-talk key. With an open microphone it mutes and unmutes.");
            microphone = file.Bind(VoiceSection, "Microphone", "", "Leave empty to use the Windows default.");
            micLevel = file.Bind(VoiceSection, "MicLevel", 1f,
                "Volume of your microphone for everyone, including Granny.");
            voiceVolume = file.Bind(VoiceSection, "Volume", 1f, "Volume of the other players.");
            normalVoice = file.Bind(VoiceSection, "NormalVoice", "",
                "Your usual loudness and microphone. Set automatically in the lobby.");
        }

        private static void LoadGrannyMode()
        {
            GrannyModeSettings defaults = GrannyModeSettings.Standard;
            walkSpeed = Bind("WalkSpeed", defaults.WalkSpeed,
                "Granny's walking speed. Survivors walk at 6. The host's settings apply to everyone.");
            chaseSpeed = Bind("ChaseSpeed", defaults.ChaseSpeed,
                "Granny's top speed, reached after seeing someone for ChaseSeconds.");
            chaseSeconds = Bind("ChaseSeconds", defaults.ChaseSeconds,
                "Seconds of seeing someone until Granny reaches her top speed.");
            reach = Bind("SwingReach", defaults.Reach, "Reach of Granny's swing. The bat itself reaches 2.6.");
            missSpeed = Bind("SwingRecoverSpeed", defaults.MissSpeed, "Granny's speed right after a swing.");
            missSeconds =
                Bind("SwingRecoverSeconds", defaults.MissSeconds, "Seconds until Granny has recovered from a swing.");
            knockoutSeconds = Bind("KnockoutSeconds", defaults.KnockoutSeconds,
                "Seconds Granny is knocked out after a hit, on every difficulty.");
            days = Bind("Days", defaults.Days, "Number of days the survivors have, from 1 to 5.");
            noiseSeconds =
                Bind("NoiseSeconds", defaults.NoiseSeconds, "Seconds a noise is marked for Granny. 0 turns this off.");
            traps = Bind("Traps", defaults.Traps, "Number of bear traps Granny can place at the same time.");
            trapSeconds = Bind("TrapSeconds", defaults.TrapSeconds, "Seconds it takes to place a trap.");
            crawlSeconds = Bind("CrawlSeconds", defaults.CrawlSeconds,
                "Seconds in a crawlspace until the rats start to bite. 0 turns this off.");
            ratSeconds = Bind("RatSeconds", defaults.RatSeconds,
                "Seconds in a crawlspace until the rats kill. 0 turns this off.");
            hideSeconds = Bind("HideSeconds", defaults.HideSeconds,
                "Seconds in a hiding place until Granny can hear the heartbeat. 0 turns this off.");
            windowSeconds = Bind("WindowSeconds", defaults.WindowSeconds,
                "Seconds until a survivor can use the back window again. 0 turns this off.");
            clockMinutes = Bind("ClockMinutes", defaults.ClockMinutes,
                "Minutes into a day until the clock starts to strike. 0 turns this off.");
            escapeSeconds = Bind("EscapeSeconds", defaults.EscapeSeconds,
                "Seconds the others have after the first escape. 0 means everyone has to get out.");
            darts = Bind("DartsPerDay", defaults.Darts, "Dart hits on Granny per day. 0 means no limit.");
            shells = Bind("ShellsPerPlace", defaults.Shells,
                "Shotgun shells in each of the four places. 0 keeps the game's three.");
            sprays = Bind("Sprays", defaults.Sprays,
                "Uses of the pepper spray, shared by all survivors. 0 gives everyone the game's five.");
            freezes = Bind("FreezesPerDay", defaults.Freezes,
                "Times Granny can be frozen per day, by the trap or by snow. 0 means no limit.");
        }

        /// <summary>The player's usual loudness on this microphone, or 0 if it is not known yet.</summary>
        public static float VoiceOf(string name)
        {
            string[] parts = normalVoice.Value.Split(new[] { ' ' }, 2);
            if (parts.Length != 2 || parts[1] != LabelOf(name)) return 0;
            return float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float loudness)
                ? loudness : 0;
        }

        public static void RememberVoice(string name, float loudness)
        {
            normalVoice.Value = loudness.ToString("F5", CultureInfo.InvariantCulture) + " " + LabelOf(name);
        }

        private static ConfigEntry<float> Bind(string key, float value, string description) =>
            config.Bind(GrannySection, key, value, description);

        private static float Count(float value) => Mathf.Clamp(Mathf.Round(value), 0, 100);

        private static string LabelOf(string name) => name.Length == 0 ? DefaultMicrophone : name;
    }
}
