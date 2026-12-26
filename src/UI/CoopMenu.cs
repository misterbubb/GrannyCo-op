using System;
using System.Collections.Generic;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    /// <summary>
    /// The Co-op button in the main menu and the lobby behind it: players in front of the house, settings on the
    /// left, and buttons in the bottom corners.
    /// </summary>
    public static partial class CoopMenu
    {
        private const float Left = 130;
        private const float ColumnWidth = 560;
        private const float ValueCentre = 545;
        private const float ArrowDistance = 135;
        private const float RowHeight = 66;
        private const float FadeSeconds = 0.35f;
        private const int MaxAddressLength = 60;
        private const int MaxNameLength = 14;
        private const float RoleHeight = 44;
        private const float MicBarWidth = 480;
        private const float GazeDepth = 3; // Roughly halfway between the camera and the players.
        private const float WatchSeconds = 4;
        private const float HouseRow = 54;
        private const int MostHouses = 4;
        private const float HouseStateGap = 28;
        private const float AddressWidth = 480;
        private const float BackPadding = 48;
        private const float AddressRow = -215; // Fixed, no matter how many friends are listed.

        private enum Tab { Rules, Own, Voice }

        private static readonly string[] tabNames = { "House rules", "Your game", "Voice" };
        private static readonly Color grannyRed = new Color(0.78f, 0.2f, 0.16f);

        private static readonly Vector2 middleLeft = new Vector2(0, 0.5f);
        // For text over the lit wall, where the dim grey is hard to read.
        private static readonly Color quiet = new Color(0.78f, 0.78f, 0.78f);
        private static readonly List<MenuItem> items = new List<MenuItem>();
        private static readonly List<Guest> guests = new List<Guest>();
        private static readonly List<(int Slot, RectTransform Label)> names = new List<(int, RectTransform)>();
        private static GameObject mainButtons, page, content;
        private static CanvasGroup pageGroup;
        private static ButtonClicks sounds;
        private static MenuItem openButton;
        private static Text message, addressText;
        private static string address, notice = string.Empty;
        private static bool typingAddress, needsRefresh, showsAddressPage, steamWasReady;
        private static string joining = string.Empty;
        private static Tab tab;
        private static Image micBar;
        private static Text micNote;
        private const string MicAdvice =
            "Say something to try your microphone.\nGranny can hear you too. The harder the game, the better she "
            + "listens.";
        private static float nextRow;
        private static Vector3 lastMouse;
        private static float mouseMoved;

        public static void Register()
        {
            Session.Changed += () => needsRefresh = true;
            LobbyRules.Changed += () => needsRefresh = true;
            Session.Ended += reason => { if (reason != null) Show(reason); };
            SteamApi.JoinRequested += lobby =>
            {
                if (Session.InGame) return;
                joining = string.Empty;
                Session.JoinSteam(lobby);
                Show(string.Empty);
            };
        }

        /// <summary>Adds the Co-op button to the main menu and prepares the lobby.</summary>
        public static void Attach(Scene menu)
        {
            address = CoopConfig.LastAddress;
            guests.Clear();
            names.Clear();
            items.Clear();
            page = null;
            content = null;
            mainButtons = GameObject.Find("MenuButtonsHolder");
            sounds = Resources.FindObjectsOfTypeAll<ButtonClicks>()[0];
            Vector2 middle = new Vector2(0.5f, 0.5f);
            // Halfway between Play and Quit.
            openButton = MenuItem.Picture(mainButtons.transform, Style.LoadSprite("CoopButton.png"), middle,
                new Vector2(-571, -54), new Vector2(215, 62),
                () =>
                {
                    sounds.clickButton();
                    Show(string.Empty);
                });
            HouseModels.Fetch();
            Forest.Load(menu);
            // After a round the players are still connected, so they return to the lobby.
            if (Session.State == SessionState.Lobby || notice.Length > 0) Enter(false);
        }

        /// <summary>Opens the lobby with a short message at the bottom.</summary>
        public static void Show(string text)
        {
            notice = text;
            if (mainButtons == null) return;
            needsRefresh = true;
            Enter(true);
        }

        /// <summary>Highlights the message that is already shown.</summary>
        public static void ShowProblem()
        {
            if (message != null) message.color = grannyRed;
        }

        private static void Enter(bool fromHall)
        {
            // Guests already have the host's settings.
            if (Session.State != SessionState.Lobby || Session.IsHost) LobbyRules.ReadSaved();
            mainButtons.SetActive(false);
            // An invite can arrive while the game's options page is open.
            Resources.FindObjectsOfTypeAll<ClickPlayButton>()[0].OptionButtons.SetActive(false);
            Forest.Open(fromHall, () => needsRefresh = true, () => mainButtons.SetActive(true));
        }

        private static void Exit()
        {
            HidePage();
            showsAddressPage = false;
            FriendHouses.Forget();
            Forest.Close(() =>
            {
                ClearGuests();
                mainButtons.SetActive(true);
            });
            LobbyRules.OwnMusic();
        }

        /// <summary>Plays the transition and loads the house.</summary>
        public static void Depart(Action load)
        {
            if (!Forest.IsOpen)
            {
                load();
                return;
            }
            HidePage();
            Forest.Leave(load);
        }

        public static void Update()
        {
            if (mainButtons == null) return;
            if (mainButtons.activeInHierarchy && !Forest.IsBusy) openButton.Update();
            Forest.Update();
            if (Forest.View == null || !Forest.View.enabled) return;
            UpdateGuests();
            Decor.Update();
            if (Forest.IsOpen && !Session.InGame) Visitor.Update();
            if (!Forest.IsOpen || Session.InGame) return;
            if (Decor.Current != LobbyRules.ThemeNumber || NeedsRearranging()) Forest.ChangeInTheDark(ChangeScene);

            if (Session.State == SessionState.Offline) LookForHouses();
            if (needsRefresh) Refresh();
            pageGroup.alpha =
                Mathf.MoveTowards(pageGroup.alpha, 1, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / FadeSeconds);
            foreach ((int slot, RectTransform label) in names) PlaceLabel(slot, label);
            if (typingAddress) ReadTyping();
            ShowMicrophone();
            // A click can rebuild the page, so stop at the first one.
            foreach (MenuItem item in items)
            {
                if (item.Update())
                {
                    sounds.clickButton();
                    return;
                }
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (typingAddress) needsRefresh = true; else if (Session.State == SessionState.Offline) GoBack();
            }
        }

        private static void LookForHouses()
        {
            // Not while typing, because that would close the text box.
            if (FriendHouses.Look() && !showsAddressPage) needsRefresh = true;
            if (steamWasReady == SteamApi.Ready) return;
            steamWasReady = SteamApi.Ready;
            if (!showsAddressPage) needsRefresh = true;
        }

        public static void LateUpdate()
        {
            if (Forest.View == null || !Forest.View.enabled) return;
            // Only for the local player. The others can't see where this player's mouse is.
            Vector3? watched = WatchedSpot();
            foreach (Guest guest in guests)
            {
                guest.LooksAt = guest.IsLocal ? watched : null;
                guest.LateUpdate();
            }
            Lobby.Ambush.LateUpdate();
        }

        /// <summary>
        /// The mouse position for the skeleton to look at. After a while without movement it looks back into the
        /// camera.
        /// </summary>
        private static Vector3? WatchedSpot()
        {
            Vector3 mouse = Input.mousePosition;
            if (mouse != lastMouse)
            {
                lastMouse = mouse;
                mouseMoved = Time.unscaledTime;
            }
            bool isInside = mouse.x >= 0 && mouse.y >= 0 && mouse.x <= Screen.width && mouse.y <= Screen.height;
            if (!Forest.IsOpen || Session.InGame || !isInside || !Application.isFocused
                || Time.unscaledTime - mouseMoved > WatchSeconds)
            {
                return null;
            }
            return Forest.View.ScreenToWorldPoint(new Vector3(mouse.x, mouse.y, GazeDepth));
        }

        internal static IReadOnlyList<Guest> Guests => guests;

        /// <summary>Keyboard input goes to the address box.</summary>
        internal static bool IsTyping => typingAddress;

        /// <summary>The Voice page with the microphone meter is open.</summary>
        internal static bool ShowsVoicePage =>
            tab == Tab.Voice && Session.State == SessionState.Lobby && page != null && page.activeInHierarchy;
    }
}
