using System;
using System.Linq;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.Versus;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// The lobby settings. The rules are the host's. They are saved and shown on the game's options page as if they
    /// were changed there.
    /// </summary>
    internal static class LobbyRules
    {
        // The values are the ones the game saves, in the order the lobby shows them.
        private static readonly (int Saved, string Name, string Picture)[] difficulties =
        {
            (4, "Practice", "DiffPractiseText2"), (1, "Easy", "DiffEasyText4"), (0, "Normal", "DiffTextNormal"),
                (2, "Hard", "DiffHardText3"), (3, "Extreme", "DiffExtremeText3"),
        };
        private static readonly string[] themes = { "Default", "Halloween", "Christmas", "Nightmare" };
        private static readonly string[] themeKeys = { null, "HalloweenOnOff", "ChristmasOnOff", "NightMareOnOff" };
        // The index of each one in the game's own dropdown.
        private static readonly int[] difficultyChoice = { 4, 3, 2, 1, 0 };
        private const int Extreme = 4;

        private static int difficulty = 2, theme, knownPlayers;
        private const int Practice = 4; // Has no Granny.
        private static bool extraLocks, lantern;
        private static bool playerIsGranny;

        public static event Action Changed;

        public static string Difficulty => difficulties[difficulty].Name;
        public static string DifficultyPicture => difficulties[difficulty].Picture;

        /// <summary>
        /// What the difficulty still changes with a player Granny. Her strength comes from the config file.
        /// </summary>
        public static string DifficultyNote =>
            "Granny is always the same. For the survivors:\n" + difficulties[difficulty].Saved switch
        {
            1 => "The floors don't creak, and the spider in the cellar is slow.",
            2 => "Some floors creak, which Granny hears. The spider in the cellar is fast.",
            3 => "Twice as many floors creak, the front door has extra locks, and the spider in the cellar is faster "
                + "than you.",
            _ => "Some floors creak, which Granny hears.",
        };

        /// <summary>How loud a voice has to be at Granny's position for the AI to notice it.</summary>
        public static float GrannyHearing =>
            difficulties[difficulty].Saved switch { 1 => 0.028f, 2 => 0.009f, 3 => 0.006f, _ => 0.014f };

        public static string Theme => themes[theme];
        public static int ThemeNumber => theme;
        public static bool ExtraLocks => extraLocks || difficulty == Extreme;
        public static bool CanChangeLocks => difficulty != Extreme; // Extreme always has the extra locks.

        /// <summary>The host's choice between a player Granny and the AI.</summary>
        public static bool PlayerIsGranny => playerIsGranny;

        /// <summary>The player who will be Granny, or null with the AI.</summary>
        public static byte Granny => playerIsGranny
            ? Session.Players.FirstOrDefault(player => player.WantsGranny)?.Id ?? GrannyMode.Nobody : GrannyMode.Nobody;

        /// <summary>Why the round can't start with the current roles, or null if it can.</summary>
        public static string Problem
        {
            get
            {
                if (!playerIsGranny || Session.State != SessionState.Lobby) return null;
                string[] names =
                    Session.Players.Where(player => player.WantsGranny).Select(player => player.Name).ToArray();
                if (names.Length == 0) return "Nobody is Granny yet. One player has to pick her under their name";
                if (names.Length > 1)
                    return $"Only one player can be Granny, but {string.Join(" and ", names)} picked her";
                return Session.Players.Count == 1 ? "Granny needs at least one survivor" : null;
            }
        }

        public static LightKind Light => lantern ? LightKind.Lantern : LightKind.Flashlight;

        public static void Register()
        {
            Session.On(Msg.LobbyRules, (_, reader) =>
            {
                difficulty = reader.Byte() % difficulties.Length;
                theme = reader.Byte() % themes.Length;
                extraLocks = reader.Bool();
                lantern = reader.Bool();
                playerIsGranny = reader.Bool();
                Changed?.Invoke();
            });
            Session.On(Msg.LobbyRole, (sender, reader) =>
            {
                sender.WantsGranny = reader.Bool();
                Changed?.Invoke();
            });
            Session.Changed += () =>
            {
                // Send everything to a new player.
                int players = Session.State == SessionState.Lobby ? Session.Players.Count : 0;
                if (players > knownPlayers && Session.IsHost)
                {
                    ReadSaved();
                    SendRules();
                }
                if (players > knownPlayers) SendRole();
                knownPlayers = players;
            };
        }

        /// <summary>Starts from what this player last chose on the game's options page.</summary>
        public static void ReadSaved()
        {
            int saved = PlayerPrefs.GetInt("DiffData", 0);
            difficulty = Math.Max(0, Array.FindIndex(difficulties, entry => entry.Saved == saved));
            theme = 0;
            for (int i = 1; i < themes.Length; i++) if (PlayerPrefs.GetInt(themeKeys[i], 0) == 1) theme = i;
            extraLocks = PlayerPrefs.GetInt("twoLocksOnOff", 0) == 1;
            lantern = PlayerPrefs.GetInt("LightsourceOptions", 0) == 0; // 0 is the lantern, 1 the flashlight.
        }

        public static void StepDifficulty(int step)
        {
            do difficulty = Step(difficulty, step, difficulties.Length);
            while (playerIsGranny && difficulties[difficulty].Saved == Practice);
            Save("DiffData", difficulties[difficulty].Saved);
            if (difficulty == Extreme) Save("twoLocksOnOff", 1);
            foreach (dropDownOptions option in Resources.FindObjectsOfTypeAll<dropDownOptions>())
                option.dropdownOptions.SetValueWithoutNotify(difficultyChoice[difficulty]);
            Publish();
        }

        public static void StepTheme(int step)
        {
            theme = Step(theme, step, themes.Length);
            for (int i = 1; i < themes.Length; i++) Save(themeKeys[i], i == theme ? 1 : 0);
            foreach (gameThemeOptions option in Resources.FindObjectsOfTypeAll<gameThemeOptions>())
            {
                option.dropdownOptions.SetValueWithoutNotify(theme);
                option.SetThemePlayerPrefs(); // Also dresses Granny and changes the music.
            }
            Publish();
        }

        public static void ToggleGranny()
        {
            playerIsGranny = !playerIsGranny;
            if (playerIsGranny && difficulties[difficulty].Saved == Practice) StepDifficulty(1);
            Publish();
        }

        /// <summary>Every player picks their own role. The round can't start with more than one Granny.</summary>
        public static void ToggleRole()
        {
            Session.Local.WantsGranny = !Session.Local.WantsGranny;
            SendRole();
            Changed?.Invoke();
        }

        private static void SendRole()
        {
            if (Session.State == SessionState.Lobby)
                Session.Broadcast(Msg.LobbyRole, new ByteWriter().Bool(Session.Local.WantsGranny));
        }

        public static void ToggleLocks()
        {
            extraLocks = !extraLocks;
            Save("twoLocksOnOff", extraLocks ? 1 : 0);
            foreach (LocksOnOff option in Resources.FindObjectsOfTypeAll<LocksOnOff>())
                option.GetComponent<Toggle>().SetIsOnWithoutNotify(extraLocks);
            Publish();
        }

        public static void ToggleLight()
        {
            lantern = !lantern;
            Save("LightsourceOptions", lantern ? 0 : 1);
            foreach (LightsourceOption option in Resources.FindObjectsOfTypeAll<LightsourceOption>())
                option.dropdownOptions.SetValueWithoutNotify(lantern ? 0 : 1);
            Publish();
        }

        /// <summary>Plays the music of the host's theme for guests too.</summary>
        public static void MatchMusic()
        {
            if (!OwnOptions.Music) return;
            foreach (stopMusik music in Resources.FindObjectsOfTypeAll<stopMusik>())
            {
                AudioSource source = music.GetComponent<AudioSource>();
                AudioClip clip = theme == 1 ? music.halloweenMusicClip
                    : theme == 2 ? music.christmasMusicClip
                    : theme == 3 ? music.nightmareMusicClip : music.defaultMusicClip;
                if (source == null || clip == null || source.clip == clip) continue;
                source.clip = clip;
                source.Play();
            }
        }

        /// <summary>Returns to the music of this player's own theme.</summary>
        public static void OwnMusic()
        {
            if (!OwnOptions.Music) return;
            foreach (stopMusik music in Resources.FindObjectsOfTypeAll<stopMusik>()) music.ChangeThemeMusic();
        }

        private static int Step(int value, int step, int count) => (value + step + count) % count;

        private static void Save(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }

        private static void Publish()
        {
            SendRules();
            Changed?.Invoke();
        }

        private static void SendRules()
        {
            if (Session.State != SessionState.Lobby) return;
            Session.Broadcast(Msg.LobbyRules, new ByteWriter().Byte((byte)difficulty).Byte((byte)theme).Bool(extraLocks)
                .Bool(lantern).Bool(playerIsGranny));
        }
    }
}
