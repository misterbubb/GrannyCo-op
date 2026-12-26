using System.Collections.Generic;
using GrannyCoop.Net;
using UnityEngine;

namespace GrannyCoop.Game
{
    /// <summary>
    /// The host's game settings. During a round every player's game reads these instead of its own. Nobody's saved
    /// settings are changed.
    /// </summary>
    public static class SharedRules
    {
        private static readonly string[] Keys =
        {
            "DiffData", "DifficultyData", "randomNR", "twoLocksOnOff", "NightMareOnOff", "HalloweenOnOff",
                "ChristmasOnOff",
            "fogOnExtreme", "fogOnOff", "LightsourceOptions", "DiffGOsceneData", "teddyInPlace", "grannygrampsboth",
        };

        private static readonly Dictionary<string, int> values = new Dictionary<string, int>();

        public static bool InUse => values.Count > 0;

        /// <summary>Used by the PlayerPrefs hook. Returns false if the game should read its own value.</summary>
        public static bool TryGetSetting(string key, out int value) => values.TryGetValue(key, out value);

        public static void Clear() => values.Clear();

        /// <param name="needsGranny">Practice has no Granny, so a round that needs her is played on Normal.</param>
        public static void WriteOwn(ByteWriter writer, bool needsGranny)
        {
            const int practice = 4;
            foreach (string key in Keys)
            {
                int value = PlayerPrefs.GetInt(key, 0);
                writer.Int(needsGranny && key == "DiffData" && value == practice ? 0 : value);
            }
        }

        public static void Adopt(ByteReader reader)
        {
            values.Clear();
            foreach (string key in Keys) values[key] = reader.Int();
            CoopLog.Info($"House rules: {string.Join(", ", values)}");
        }
    }
}
