using System;

namespace GrannyCoop.Voice
{
    /// <summary>
    /// IMA ADPCM, which compresses 16 bit samples to 4 bits. Every packet contains the decoder state, so a lost
    /// packet does not affect the next one.
    /// </summary>
    internal sealed class VoiceCodec
    {
        public const int Rate = 16000;
        public const int FrameSamples = 640; // 40 ms
        public const int FrameBytes = FrameSamples / 2;

        private static readonly int[] turns = { -1, -1, -1, -1, 2, 4, 6, 8 };
        private static readonly int[] steps = BuildSteps();

        private int value, place;

        /// <summary>The state to send with the next packet.</summary>
        public (short Value, byte Place) Start => ((short)value, (byte)place);

        public void Encode(float[] samples, byte[] packed)
        {
            for (int i = 0; i < FrameSamples; i++)
            {
                int wanted = (int)(Math.Clamp(samples[i], -1f, 1f) * 32767), step = steps[place];
                int way = wanted - value, code = 0;
                if (way < 0)
                {
                    code = 8;
                    way = -way;
                }
                if (way >= step)
                {
                    code |= 4;
                    way -= step;
                }
                if (way >= step >> 1)
                {
                    code |= 2;
                    way -= step >> 1;
                }
                if (way >= step >> 2) code |= 1;
                Step(code);
                if (i % 2 == 0) packed[i / 2] = (byte)code;
                else packed[i / 2] |= (byte)(code << 4);
            }
        }

        public void Decode(short startValue, byte startPlace, byte[] packed, float[] samples)
        {
            value = startValue;
            place = Math.Min(startPlace, steps.Length - 1);
            for (int i = 0; i < FrameSamples; i++)
            {
                Step(packed[i / 2] >> (i % 2 * 4) & 15);
                samples[i] = value / 32768f;
            }
        }

        /// <summary>
        /// Replaces a lost packet with the last one played backwards, which avoids a click, and fades it out.
        /// </summary>
        public static float[] FillIn(float[] last, float loudness)
        {
            float[] result = new float[FrameSamples];
            for (int i = 0; i < FrameSamples; i++)
                result[i] = last[FrameSamples - 1 - i] * loudness * (1 - 0.5f * i / FrameSamples);
            return result;
        }

        private void Step(int code)
        {
            int step = steps[place], way = step >> 3;
            if ((code & 4) != 0) way += step;
            if ((code & 2) != 0) way += step >> 1;
            if ((code & 1) != 0) way += step >> 2;
            value = Math.Clamp((code & 8) != 0 ? value - way : value + way, short.MinValue, short.MaxValue);
            place = Math.Clamp(place + turns[code & 7], 0, steps.Length - 1);
        }

        /// <summary>
        /// Each step is about 10% larger than the previous one. Encoder and decoder only have to agree.
        /// </summary>
        private static int[] BuildSteps()
        {
            int[] result = new int[89];
            double step = 7;
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Math.Min((int)Math.Round(step), short.MaxValue);
                step = Math.Max(step + 1, step * 1.1);
            }
            return result;
        }
    }
}
