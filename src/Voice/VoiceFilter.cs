using System;

namespace GrannyCoop.Voice
{
    /// <summary>Applies room acoustics to a voice: a low-pass filter for walls and a light reverb.</summary>
    internal sealed class VoiceFilter
    {
        public const float Clear = 7000; // In hertz. Voice packets contain nothing above this.
        private const float Smoothness = 0.0015f; // Per sample, to avoid clicks when the values change.
        private const float RingOn = 0.76f, Dullness = 0.45f;
        // In samples, 30 to 46 ms. Without common factors, to avoid a metallic sound.
        private static readonly int[] delays = { 487, 571, 653, 743 };

        private readonly float[][] walls = Array.ConvertAll(delays, delay => new float[delay]);
        private readonly int[] places = new int[delays.Length];
        private readonly float[] dulled = new float[delays.Length];
        private float cutoff = Clear, room;
        private float first, second;

        /// <summary>Low-pass frequency in hertz.</summary>
        public float Cutoff { get; set; } = Clear;

        /// <summary>The amount of reverb from 0 to 1.</summary>
        public float Room { get; set; }

        public void Apply(float[] samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                cutoff += (Cutoff - cutoff) * Smoothness;
                room += (Room - room) * Smoothness;
                float dry = samples[i], wet = 0;
                for (int k = 0; k < delays.Length; k++)
                {
                    float[] wall = walls[k];
                    float back = wall[places[k]];
                    dulled[k] += (back - dulled[k]) * (1 - Dullness);
                    wall[places[k]] = dry + dulled[k] * RingOn;
                    if (++places[k] == wall.Length) places[k] = 0;
                    wet += back;
                }
                float sample = dry + wet / delays.Length * room;
                // Two poles sound like a wall. A single one sounds like a radio.
                float share = cutoff >= Clear - 50 ? 1 : 1 - MathF.Exp(-2 * MathF.PI * cutoff / VoiceCodec.Rate);
                first += (sample - first) * share;
                second += (first - second) * share;
                samples[i] = Soften(second);
            }
        }

        /// <summary>Soft clipping.</summary>
        public static float Soften(float sample)
        {
            float size = Math.Abs(sample);
            return size <= 0.8f ? sample : Math.Sign(sample) * (0.8f + 0.2f * MathF.Tanh((size - 0.8f) / 0.2f));
        }
    }
}
