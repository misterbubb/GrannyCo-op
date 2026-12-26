using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// Sound and graphics options of the local player. They are saved and applied the way the game's options page
    /// does it.
    /// </summary>
    internal static class OwnOptions
    {
        private static readonly string[] qualities = { "Low", "Medium", "High" };
        private const float VolumeSteps = 10;

        public static bool Music => PlayerPrefs.GetInt("musikOnOff", 0) == 0; // The game saves 1 for off.
        public static bool Effects => PlayerPrefs.GetInt("EffectsOnOff", 0) == 1;
        // Only affects how the camera sways from day two on.
        public static bool Limping => PlayerPrefs.GetInt("limpingOnOff", 0) == 1;
        public static bool VSync => QualitySettings.vSyncCount > 0;

        public static string Quality =>
            qualities[Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, qualities.Length - 1)];

        public static string Volume
        {
            get
            {
                InGameVolume option = VolumeOption;
                if (option == null) return string.Empty;
                Slider slider = option.m_slider;
                float volume = PlayerPrefs.GetFloat("GameVolume", 0);
                return $"{Mathf.RoundToInt(Mathf.InverseLerp(slider.minValue, slider.maxValue, volume) * 100)}%";
            }
        }

        public static void ToggleLimping()
        {
            bool limping = !Limping;
            PlayerPrefs.SetInt("limpingOnOff", limping ? 1 : 0);
            PlayerPrefs.Save();
            foreach (LimpingOnOff option in Resources.FindObjectsOfTypeAll<LimpingOnOff>())
                option.GetComponent<Toggle>().SetIsOnWithoutNotify(limping);
        }

        public static void ToggleMusic()
        {
            bool play = !Music;
            foreach (stopMusik music in Resources.FindObjectsOfTypeAll<stopMusik>())
            {
                if (play) music.turnOn();
                else music.turnOff();
            }
            foreach (ClickOnOffMusic option in Resources.FindObjectsOfTypeAll<ClickOnOffMusic>())
                option.GetComponent<Toggle>().SetIsOnWithoutNotify(play);
            LobbyRules.MatchMusic(); // The game would otherwise play the music of the local theme.
        }

        public static void StepVolume(int step)
        {
            InGameVolume option = VolumeOption;
            if (option == null) return;
            Slider slider = option.m_slider;
            float size = (slider.maxValue - slider.minValue) / VolumeSteps;
            float volume =
                Mathf.Clamp(PlayerPrefs.GetFloat("GameVolume", 0) + step * size, slider.minValue, slider.maxValue);
            slider.SetValueWithoutNotify(volume);
            option.SetVolume(volume); // Saves the slider value.
        }

        public static void StepQuality(int step)
        {
            bool vSync = VSync;
            int quality = (QualitySettings.GetQualityLevel() + step + qualities.Length) % qualities.Length;
            foreach (graphicsSettings option in Resources.FindObjectsOfTypeAll<graphicsSettings>())
            {
                option.SetQuality(quality);
                option.dropdownOptions.SetValueWithoutNotify(quality);
            }
            QualitySettings.vSyncCount = vSync ? 1 : 0; // Every quality level overrides this value.
        }

        public static void ToggleEffects()
        {
            bool on = !Effects;
            PlayerPrefs.SetInt("EffectsOnOff", on ? 1 : 0);
            PlayerPrefs.Save();
            foreach (imageEffectOnOff option in Resources.FindObjectsOfTypeAll<imageEffectOnOff>())
                option.GetComponent<Toggle>().SetIsOnWithoutNotify(on);
        }

        public static void ToggleVSync()
        {
            bool on = !VSync;
            QualitySettings.vSyncCount = on ? 1 : 0;
            PlayerPrefs.SetInt("VSyncOnOff", on ? 1 : 0);
            PlayerPrefs.Save();
            foreach (VSyncOnOff option in Resources.FindObjectsOfTypeAll<VSyncOnOff>())
                option.GetComponent<Toggle>().SetIsOnWithoutNotify(on);
        }

        private static InGameVolume VolumeOption
        {
            get
            {
                foreach (InGameVolume option in Resources.FindObjectsOfTypeAll<InGameVolume>())
                    if (option.m_slider != null) return option;
                return null;
            }
        }
    }
}
