using System;

namespace GrannyCoop.Voice
{
    /// <summary>
    /// A looping clip used as a ring buffer. New samples are written slightly ahead of the playback position, and
    /// played ones are cleared.
    /// </summary>
    internal sealed class VoiceRing
    {
        // Longer than any loading pause, or old samples would play again.
        public const int Length = VoiceCodec.Rate * 10;
        private const int Ahead = VoiceCodec.Rate * 12 / 100;     // The buffer that absorbs network jitter.
        private const int MostAhead = VoiceCodec.Rate * 40 / 100; // Beyond this, samples are dropped to catch up.
        private const int WipeBehind = VoiceCodec.Rate / 10;

        private readonly Action<float[], int> write;
        private long played, written, wiped;
        private int lastPosition;

        /// <param name="write">Writes samples to the clip at an offset.</param>
        public VoiceRing(Action<float[], int> write) => this.write = write;

        /// <summary>The number of samples still to be played.</summary>
        public int Waiting => (int)Math.Max(0, written - played);

        /// <param name="position">The current playback position of the clip.</param>
        public void Advance(int position)
        {
            played += (position - lastPosition + Length) % Length;
            lastPosition = position;
            long until = Math.Min(played - WipeBehind, written);
            if (until <= wiped) return;
            Put(new float[Math.Min(until - wiped, Length)], wiped);
            wiped = until;
        }

        /// <summary>Returns false if the buffer is full.</summary>
        public bool Add(float[] samples)
        {
            if (written <= played)
            {
                written = played + Ahead; // Start of speech, or the packets came too late.
                wiped = Math.Max(wiped, played - WipeBehind);
            }
            if (written - played > MostAhead) return false;
            Put(samples, written);
            written += samples.Length;
            return true;
        }

        private void Put(float[] samples, long at)
        {
            int start = (int)(at % Length), fits = Math.Min(samples.Length, Length - start);
            if (fits == samples.Length)
            {
                write(samples, start);
                return;
            }
            write(samples.AsSpan(0, fits).ToArray(), start);
            write(samples.AsSpan(fits).ToArray(), 0);
        }
    }
}
