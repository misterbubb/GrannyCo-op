using System;

namespace GrannyCoop.Voice
{
    /// <summary>
    /// The local player's loudness and the threshold at which Granny hears it. The bar on the screen and the actual
    /// check use the same values.
    /// </summary>
    internal sealed class VoiceMeter
    {
        public const float OutOfReach = 1.3f; // The bar ends at 1.
        private const float FrameSeconds = VoiceCodec.FrameSamples / (float)VoiceCodec.Rate;
        private const float Rise = 0.55f, Fall = 0.22f; // Per packet. Short knocks hardly move it.
        private const float NoticeSeconds = 0.2f;
        private const float QuietestDecibels = -46, LoudestDecibels = -14;

        private float over;

        /// <summary>From 0 to 1.</summary>
        public float Level { get; private set; }

        /// <summary>The level from which Granny hears the player. Above 1 she can't.</summary>
        public float Line { get; private set; } = OutOfReach;
        public bool IsOver => Level >= Line;

        public static float Decibels(float loudness) => 20 * MathF.Log10(Math.Max(loudness, 0.00001f));

        /// <summary>Converts a loudness to a position on the bar.</summary>
        public static float PlaceOf(float loudness) =>
            Math.Max(0, (Decibels(loudness) - QuietestDecibels) / (LoudestDecibels - QuietestDecibels));

        /// <summary>Called for every packet. Background noise is ignored.</summary>
        public void Add(float loudness, bool isVoice)
        {
            float place = isVoice ? Math.Min(1, PlaceOf(loudness)) : 0;
            Level += (place - Level) * (place > Level ? Rise : Fall);
        }

        /// <param name="share">How far to move towards the new value. Smooths the line while she walks.</param>
        public void MoveLine(float place, float share) => Line += (Math.Min(place, OutOfReach) - Line) * share;

        /// <summary>
        /// Called for every packet that is sent. Returns true if she notices. Short peaks over the line add up.
        /// </summary>
        public bool IsNoticed()
        {
            over = IsOver ? over + FrameSeconds : Math.Max(0, over - FrameSeconds / 6);
            if (over < NoticeSeconds) return false;
            over = NoticeSeconds;
            return true;
        }

        public void Silence() => over = 0;
    }
}
