using System.Collections.Generic;

namespace GrannyCoop.Game
{
    /// <summary>
    /// Makes the game's random choices come out the same for everyone, such as where Granny starts the day. Each
    /// script has its own sequence, so they can't disturb each other.
    /// </summary>
    public static class SharedRandom
    {
        private static readonly Dictionary<string, uint> sequences = new Dictionary<string, uint>();
        private static uint seed;
        private static string current;

        public static void Start(int newSeed)
        {
            seed = (uint)newSeed;
            sequences.Clear();
            current = null;
        }

        public static void Enter(string sequence)
        {
            if (Net.Session.InGame) current = sequence;
        }

        public static void Exit() => current = null;

        /// <summary>Used by the Random hook. Returns false if a normal random number is fine.</summary>
        public static bool TryNext(int minimum, int maximum, out int value)
        {
            value = 0;
            if (current == null || maximum <= minimum) return false;
            if (!sequences.TryGetValue(current, out uint state)) state = seed ^ Hash(current);
            state = Scramble(state + 0x9E3779B9);
            sequences[current] = state;
            value = minimum + (int)(state % (uint)(maximum - minimum));
            return true;
        }

        /// <summary>One choice that does not depend on any other. The same name gives the same result.</summary>
        public static int Pick(string name, int count) => (int)(Scramble(seed ^ Hash(name)) % (uint)count);

        private static uint Hash(string text)
        {
            uint hash = 2166136261;
            foreach (char character in text) hash = (hash ^ character) * 16777619;
            return hash;
        }

        private static uint Scramble(uint value)
        {
            value ^= value >> 16;
            value *= 0x85EBCA6B;
            value ^= value >> 13;
            value *= 0xC2B2AE35;
            return value ^ value >> 16;
        }
    }
}
