using System;
using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Granny's voice lines. The AI plays them at random. A player Granny says lines that fit what she is doing, and
    /// everyone nearby hears them.
    /// </summary>
    internal static class GrannyVoice
    {
        /// <summary>The game's clip names, which are only numbered.</summary>
        private const string WhereAreYou = "1", HideAndSeek = "2", ISeeYou = "3";
        private static readonly string[] laughs = { "4", "5", "6", "7" };

        private const float MorningPause = 1.5f, LostPause = 0.8f, CatchPause = 1.3f, TrapPause = 0.6f;
        private const float SeeAgain = 20, AskAgain = 12;
        // Laughs and the morning line are rare enough to always play.
        private const float SeeChance = 0.5f, AskChance = 0.35f, TauntPause = 1;

        private static GrannySounds lines;
        private static AudioSource mouth;
        private static string next, tauntedWith;
        private static float quietAt; // When the current line ends.
        private static float nextAt, sawAt, askedAt;

        public static void Register() => Session.On(Msg.GrannyVoice, (_, reader) =>
        {
            string line = reader.Text();
            if (SceneWatcher.InHouse) Play(line);
        });

        public static void Build()
        {
            lines = SceneIndex.Script<GrannySounds>();
            mouth = lines.GetComponent<AudioSource>();
            next = null;
            quietAt = float.NegativeInfinity;
            sawAt = askedAt = float.NegativeInfinity;
            string[] names =
                Array.ConvertAll<AudioClip, string>(lines.Glaugh, clip => clip == null ? "nothing" : clip.name);
            CoopLog.Info($"Granny's lines: {string.Join(", ", names)}");
        }

        public static void OnMorning() => Say(HideAndSeek, MorningPause);

        public static void OnSeen()
        {
            if (Time.time - sawAt < SeeAgain) return;
            sawAt = Time.time; // Counts even if she stays silent, or repeated sightings would keep rolling the dice.
            if (UnityEngine.Random.value < SeeChance) Say(ISeeYou, 0);
        }

        public static void OnLost() => Ask(LostPause);
        public static void OnNobodyThere() => Ask(0);
        public static void OnCatch() => Laugh(CatchPause);
        public static void OnTrapped() => Laugh(TrapPause);

        /// <summary>
        /// The player's taunt key. Picks any line except the last one, and also gives away her position.
        /// </summary>
        public static void Taunt()
        {
            if (Time.time < quietAt + TauntPause) return;
            string line;
            do line = UnityEngine.Random.Range(1, 8).ToString(); while (line == tauntedWith);
            tauntedWith = line;
            Say(line, 0);
        }

        /// <summary>Granny was knocked out, or the day is over.</summary>
        public static void Hush() => next = null;

        private static void Ask(float pause)
        {
            if (Time.time - askedAt < AskAgain) return;
            askedAt = Time.time;
            if (UnityEngine.Random.value < AskChance) Say(WhereAreYou, pause);
        }

        private static void Laugh(float pause) => Say(laughs[UnityEngine.Random.Range(0, laughs.Length)], pause);

        /// <summary>Only the most recent event is kept.</summary>
        private static void Say(string line, float pause)
        {
            next = line;
            nextAt = Time.time + pause;
        }

        /// <summary>Runs on the machine of the player Granny.</summary>
        public static void Update()
        {
            if (next == null || Time.time < nextAt) return;
            CoopLog.Trace($"Granny says line {next}");
            Session.Broadcast(Msg.GrannyVoice, new ByteWriter().Text(next));
            Play(next);
            next = null;
        }

        private static void Play(string line)
        {
            foreach (AudioClip clip in lines.Glaugh)
            {
                if (clip == null || clip.name != line) continue;
                mouth.clip = clip;
                mouth.Play();
                quietAt = Time.time + clip.length;
                return;
            }
            CoopLog.Warn($"Granny has no line {line}");
        }
    }
}
