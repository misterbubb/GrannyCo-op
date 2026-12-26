using System;

namespace GrannyCoop.Voice
{
    /// <summary>
    /// Automatic gain, so that everyone's normal voice is equally loud and Granny hears all players the same. It only
    /// adapts in the lobby. In the house the gain stays fixed, so whispering stays quiet.
    /// </summary>
    internal sealed class VoiceLeveller
    {
        private const float NormalVoice = 0.08f;
        private const float LeastGain = 0.4f, MostGain = 20;
        private const float FaintestVoice = 0.0012f, AboveNoise = 2.5f;
        private const float LouderRate = 0.03f, QuieterRate = 0.01f; // Per 40 ms packet.
        private const float MostNoise = 0.05f;
        private const int FirstWords = 75;                           // In packets, about three seconds.

        // Quieter than any room: the device is starting up or muted.
        private const float Dead = 0.0001f;

        private float noise = MostNoise, usual;
        private float lastGain = 1;
        private int heard;

        /// <param name="known">The player's usual loudness from an earlier session, or 0.</param>
        public VoiceLeveller(float known)
        {
            if (known <= 0) return;
            usual = known;
            heard = FirstWords;
        }

        /// <summary>The player's usual loudness, or 0 if it is not known yet.</summary>
        public float Usual => heard < FirstWords ? 0 : usual;

        /// <summary>Whether the last packet was louder than the background noise.</summary>
        public bool IsVoice { get; private set; }

        /// <summary>The raw loudness of the last packet, for the log.</summary>
        public float Raw { get; private set; }
        public float Noise => noise;
        public float Gain => lastGain;

        /// <param name="own">The volume set by the player.</param>
        /// <param name="learn">False keeps the gain fixed once it is known.</param>
        /// <returns>The loudness of the packet after the gain.</returns>
        public float Apply(float[] samples, float own, bool learn)
        {
            Raw = Loudness(samples);
            // The noise floor drops at once and rises slowly.
            if (Raw > Dead) noise = Raw < noise ? Raw : Math.Min(MostNoise, noise + (Raw - noise) * 0.004f);
            IsVoice = Raw > Math.Max(FaintestVoice, noise * AboveNoise);
            if (IsVoice && (learn || heard < FirstWords))
            {
                float rate = heard < FirstWords ? 1f / (heard + 1) : Raw > usual ? LouderRate : QuieterRate;
                usual += (Raw - usual) * rate;
                heard++;
            }
            float gain = own * (heard == 0 ? 1 : Math.Clamp(NormalVoice / usual, LeastGain, MostGain));
            for (int i = 0; i < samples.Length; i++)
                samples[i] = VoiceFilter.Soften(samples[i] * (lastGain + (gain - lastGain) * (i + 1) / samples.Length));
            lastGain = gain;
            return Loudness(samples);
        }

        private static float Loudness(float[] samples)
        {
            float sum = 0;
            foreach (float sample in samples) sum += sample * sample;
            return MathF.Sqrt(sum / samples.Length);
        }
    }
}
