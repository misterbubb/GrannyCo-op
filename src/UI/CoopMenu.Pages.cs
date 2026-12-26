using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using GrannyCoop.Voice;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    public static partial class CoopMenu
    {
        private static void HidePage()
        {
            typingAddress = false;
            items.Clear();
            names.Clear();
            if (content != null) UnityEngine.Object.Destroy(content);
            content = null;
            if (page != null) page.SetActive(false);
        }

        private static void Refresh()
        {
            needsRefresh = false;
            if (page == null)
            {
                page = Style.CreateCanvas("CoopPage", 50);
                pageGroup = page.AddComponent<CanvasGroup>();
                pageGroup.alpha = 0;
                Image shade = Style.CreateImage(page.transform, Style.LoadSprite("Shade.png"));
                shade.rectTransform.anchorMin = Vector2.zero;
                shade.rectTransform.anchorMax = new Vector2(0, 1);
                shade.rectTransform.pivot = middleLeft;
                shade.rectTransform.offsetMin = Vector2.zero;
                shade.rectTransform.offsetMax = new Vector2(1000, 0);
            }
            if (!page.activeSelf)
            {
                page.SetActive(true);
                pageGroup.alpha = 0;
            }
            if (content != null) UnityEngine.Object.Destroy(content);
            content = new GameObject("Content");
            content.transform.SetParent(page.transform, false);
            Style.Stretch(content.AddComponent<RectTransform>());
            items.Clear();
            names.Clear();
            typingAddress = false;

            switch (Session.State)
            {
                case SessionState.Offline:
                    BuildStart();
                    break;
                case SessionState.Connecting:
                    BuildConnecting();
                    break;
                case SessionState.Lobby:
                    BuildLobby();
                    break;
            }

            message = Style.CreateText(content.transform, notice, 36, TextAnchor.MiddleCenter);
            message.color = Style.Dim;
            Style.Place(message.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 135), new Vector2(1100, 60));
        }

        private static void BuildStart()
        {
            NameLabel(guests.Find(guest => guest.IsLocal)?.Slot ?? 0, "You", string.Empty);
            Corner(Style.GameSprite("BackText"), 0, 199, 100, GoBack, BackPadding);
            if (showsAddressPage)
            {
                BuildAddressPage();
                return;
            }
            nextRow = 330;
            if (!SteamApi.Ready)
            {
                Choice("Play by IP address", 62, OpenAddressPage);
                nextRow -= 20;
                Words("Steam is not running. Start the game from", 34, Style.Dim, 42);
                Words("Steam to play with your friends there", 34, Style.Dim, 42);
                return;
            }

            Choice("Host a game", 62, () => Try(Session.HostSteam));
            nextRow -= 45;
            Words("Join a friend", 42, Style.Dim, 62);
            BuildHouses();
            nextRow = AddressRow;
            Choice("Play by IP address", 38, OpenAddressPage);
        }

        /// <summary>The friends who are hosting. Lobbies that can't be joined are listed with the reason.</summary>
        private static void BuildHouses()
        {
            IReadOnlyList<FriendHouses.House> houses = FriendHouses.Open;
            if (houses.Count == 0)
            {
                Words("None of your friends are hosting", 34, Style.Dim, 42);
                Words("You can also accept an invite on Steam", 34, Style.Dim, 42);
                return;
            }
            foreach (FriendHouses.House house in houses.Take(MostHouses))
            {
                string name = $"{Shorten(house.Host)}'s house";
                string state = !house.IsSameVersion ? "other version"
                    : house.IsPlaying ? "playing" : house.IsFull ? "full" : $"{house.Players}/{Session.MaxPlayers}";
                float row = nextRow;
                float width;
                if (house.CanJoin)
                {
                    width = Choice(name, 48, () => Try(() =>
                    {
                        joining = name;
                        Session.JoinSteam(house.Lobby);
                    }), HouseRow);
                }
                else
                {
                    width = Words(name, 48, Style.Dim, HouseRow).preferredWidth;
                }
                Text text = Style.CreateText(content.transform, state, 38, TextAnchor.MiddleLeft);
                text.color = Style.Dim;
                Style.Place(text.rectTransform, middleLeft, new Vector2(Left + width + HouseStateGap + 100, row),
                    new Vector2(200, HouseRow));
            }
            if (houses.Count > MostHouses) Words($"and {houses.Count - MostHouses} more", 34, Style.Dim, 42);
        }

        private static void OpenAddressPage()
        {
            notice = string.Empty;
            showsAddressPage = true;
            needsRefresh = true;
        }

        /// <summary>For playing without Steam, on a LAN or over a VPN.</summary>
        private static void BuildAddressPage()
        {
            nextRow = 330;
            Heading("Play by IP address", 54);
            Choice("Host a game", 52, () => Try(() => Session.HostDirect(CoopConfig.Port)));
            nextRow -= 45;
            Words("Join at this address", 42, Style.Dim, 62);

            addressText = Style.CreateText(content.transform, address, 48, TextAnchor.MiddleLeft);
            Style.Place(addressText.rectTransform, middleLeft, new Vector2(Left + AddressWidth / 2, nextRow),
                new Vector2(AddressWidth, RowHeight));
            Image line = Style.CreateImage(content.transform, null);
            line.color = Style.Dim;
            Style.Place(line.rectTransform, middleLeft, new Vector2(Left + AddressWidth / 2, nextRow - 32),
                new Vector2(AddressWidth, 2));
            items.Add(new MenuItem(addressText.rectTransform, StartTyping, false));
            nextRow -= 90;
            Choice("Join", 52, () => Try(Join));
        }

        private static void StartTyping()
        {
            typingAddress = true;
            message.text = "Type or paste the host's address, then press Enter";
        }

        private static void GoBack()
        {
            notice = string.Empty;
            if (!showsAddressPage)
            {
                Exit();
                return;
            }
            showsAddressPage = false;
            needsRefresh = true;
        }

        private static void BuildConnecting()
        {
            nextRow = 330;
            Words(joining.Length > 0 ? $"Going to {joining}..." : "Connecting...", 52, Style.Bright);
            Corner(Style.GameSprite("BackText"), 0, 199, 100, Leave, BackPadding);
        }

        private static void BuildLobby()
        {
            bool host = Session.IsHost;
            nextRow = 385;
            Tabs();
            if (tab == Tab.Own) BuildOwnOptions();
            else if (tab == Tab.Voice) BuildVoice();
            else BuildRules(host);

            for (int slot = 0; slot < Session.MaxPlayers; slot++)
            {
                Guest guest = guests.Find(candidate => !candidate.IsLeaving && candidate.Slot == slot);
                if (guest?.Player != null)
                {
                    NameLabel(slot, guest.Player.Name, guest.Player.Id == Session.HostId ? "Host" : string.Empty,
                        guest.Player);
                }
                else if (guest == null && Session.Steam != null)
                {
                    InviteLabel(slot);
                }
            }

            if (Session.Steam == null && host) notice = $"Your address is {LocalAddresses()}, port {CoopConfig.Port}";
            else notice = host ? string.Empty : "The host picks the settings and starts the game";
            if (Session.Players.Count > 1 && CoopConfig.VoiceMode == VoiceMode.HoldToTalk)
                notice += $"{(notice.Length > 0 ? "   -   " : string.Empty)}Hold {CoopConfig.TalkKey} to talk";
            notice = LobbyRules.Problem ?? notice;
            Corner(Style.LoadSprite("LeaveButton.png"), 0, 215, 56, Leave);
            if (host) Corner(Style.LoadSprite("StartButton.png"), 1, 213, 56, Game.Round.StartFromMenu);
        }

        /// <summary>The rules of the round. Only the host can change them.</summary>
        private static void BuildRules(bool host)
        {
            Setting("Difficulty", LobbyRules.Difficulty, host, LobbyRules.StepDifficulty);
            Setting("Extra locks", OnOff(LobbyRules.ExtraLocks), host && LobbyRules.CanChangeLocks, _ =>
                LobbyRules.ToggleLocks());
            Setting("Game theme", LobbyRules.Theme, host, LobbyRules.StepTheme);
            Setting("Light", LobbyRules.Light.ToString(), host, _ => LobbyRules.ToggleLight());
            Setting("Granny", LobbyRules.PlayerIsGranny ? "Player" : "AI", host, _ => LobbyRules.ToggleGranny());
            if (host && Session.Steam != null)
                Setting("Who can join", CoopConfig.FriendsCanJoin ? "Friends" : "Invite only", true, _ => ToggleOpen());

            if (LobbyRules.PlayerIsGranny)
            {
                // The game's description is about the strength of its own Granny, which does not apply here.
                Text note = Style.CreateText(content.transform, LobbyRules.DifficultyNote, 30, TextAnchor.UpperLeft);
                note.horizontalOverflow = HorizontalWrapMode.Wrap;
                note.color = Style.Dim;
                Style.Place(note.rectTransform, middleLeft, new Vector2(Left + 250, nextRow - 85),
                    new Vector2(500, 170));
                return;
            }

            // The game's own description of the difficulty.
            Image about = Style.CreateImage(content.transform, Style.GameSprite(LobbyRules.DifficultyPicture));
            Style.Place(about.rectTransform, middleLeft, new Vector2(Left + 165, nextRow - 75), new Vector2(330, 165));
        }

        private static void ToggleOpen()
        {
            CoopConfig.FriendsCanJoin = !CoopConfig.FriendsCanJoin;
            if (Session.Steam.Lobby != 0) SteamApi.SetLobbyOpen(Session.Steam.Lobby, CoopConfig.FriendsCanJoin);
            CoopLog.Info($"The lobby takes {(CoopConfig.FriendsCanJoin ? "friends" : "invites only")}");
            needsRefresh = true;
        }

        /// <summary>Options of the local player.</summary>
        private static void BuildOwnOptions()
        {
            Own("Limping", OnOff(OwnOptions.Limping), _ => OwnOptions.ToggleLimping());
            nextRow -= 24;
            Own("Music", OnOff(OwnOptions.Music), _ => OwnOptions.ToggleMusic());
            Own("Volume", OwnOptions.Volume, OwnOptions.StepVolume);
            nextRow -= 24;
            Own("Graphics", OwnOptions.Quality, OwnOptions.StepQuality);
            Own("Image effects", OnOff(OwnOptions.Effects), _ => OwnOptions.ToggleEffects());
            Own("VSync", OnOff(OwnOptions.VSync), _ => OwnOptions.ToggleVSync());
        }

        /// <summary>Voice chat settings.</summary>
        private static void BuildVoice()
        {
            VoiceMode mode = CoopConfig.VoiceMode;
            Own("Voice chat", mode == VoiceMode.HoldToTalk ? $"Hold {CoopConfig.TalkKey}"
                : mode == VoiceMode.OpenMic ? "Open mic" : "Off", step =>
                CoopConfig.VoiceMode = (VoiceMode)(((int)mode + step + 3) % 3));
            if (mode == VoiceMode.Off) return;

            List<string> microphones = Voice.Microphone.Names();
            int current = microphones.IndexOf(CoopConfig.Microphone) + 1; // The first entry is the Windows default.
            Own("Microphone", current == 0 ? "Usual" : $"{current} of {microphones.Count}", step =>
            {
                int next = (current + step + microphones.Count + 1) % (microphones.Count + 1);
                CoopConfig.Microphone = next == 0 ? string.Empty : microphones[next - 1];
            });
            Words(current == 0 ? "The one that Windows uses" : microphones[current - 1], 30, Style.Dim, 50);
            Own("Mic level", Percent(CoopConfig.MicLevel), step =>
                CoopConfig.MicLevel = Mathf.Clamp(CoopConfig.MicLevel + step * 0.25f, 0.25f, 4));
            Own("Others", Percent(CoopConfig.VoiceVolume), step =>
                CoopConfig.VoiceVolume = Mathf.Clamp(CoopConfig.VoiceVolume + step * 0.25f, 0, 2));

            nextRow -= 14;
            Image back = Style.CreateImage(content.transform, null);
            back.color = new Color(1, 1, 1, 0.12f);
            Style.Place(back.rectTransform, middleLeft, new Vector2(Left + MicBarWidth / 2, nextRow),
                new Vector2(MicBarWidth, 8));
            micBar = Style.CreateImage(content.transform, null);
            Style.Place(micBar.rectTransform, middleLeft, new Vector2(Left, nextRow), new Vector2(0, 8));
            micBar.rectTransform.pivot = middleLeft;

            Text note = micNote = Style.CreateText(content.transform, MicAdvice, 30, TextAnchor.UpperLeft);
            note.horizontalOverflow = HorizontalWrapMode.Wrap;
            note.color = Style.Dim;
            Style.Place(note.rectTransform, middleLeft, new Vector2(Left + 250, nextRow - 100), new Vector2(500, 150));
        }

        private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";

        private static void ShowMicrophone()
        {
            if (!ShowsVoicePage || micBar == null || micNote == null) return;
            micBar.rectTransform.sizeDelta = new Vector2(MicBarWidth * VoiceChat.OwnLevel, 8);
            micBar.color = VoiceChat.IsSending ? Style.Talking : Style.Bright;
            micNote.text = VoiceChat.Problem ?? (VoiceChat.HearsNothing
                ? "Nothing comes from this microphone.\nIf you are talking, try another one." : MicAdvice);
            micNote.color = VoiceChat.Problem != null || VoiceChat.HearsNothing ? Style.Talking : Style.Dim;
        }

        private static void Own(string label, string value, Action<int> change) =>
            Setting(label, value, true, step =>
            {
                change(step);
                needsRefresh = true;
            });

        private static string OnOff(bool value) => value ? "On" : "Off";

        private static void Leave()
        {
            notice = string.Empty;
            Session.Leave();
        }

        private static void ReadTyping()
        {
            foreach (char key in Input.inputString)
            {
                if (key == '\b')
                {
                    if (address.Length > 0) address = address.Substring(0, address.Length - 1);
                }
                else if (key == '\r' || key == '\n')
                {
                    typingAddress = false;
                    Try(Join);
                    return;
                }
                else if (key > ' ' && address.Length < MaxAddressLength)
                {
                    address += key;
                }
            }
            bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (control && Input.GetKeyDown(KeyCode.V)) address = GUIUtility.systemCopyBuffer.Trim();
            addressText.color = Style.Bright;
            addressText.text = address + (Time.unscaledTime % 1 < 0.5f ? "|" : string.Empty);
        }

        /// <summary>Accepts "address" and "address:port".</summary>
        private static void Join()
        {
            string[] parts = address.Split(':');
            int port = parts.Length > 1 ? int.Parse(parts[1]) : CoopConfig.Port;
            IPAddress host =
                Array.Find(Dns.GetHostAddresses(parts[0]), found => found.AddressFamily == AddressFamily.InterNetwork)
                ?? throw new InvalidOperationException("That address was not found");
            CoopConfig.LastAddress = address;
            joining = string.Empty;
            Session.JoinDirect(new IPEndPoint(host, port));
        }

        private static void Try(Action action)
        {
            try
            {
                notice = string.Empty;
                action();
            }
            catch (SocketException error)
            {
                CoopLog.Warn(error.ToString());
                Show(error.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? "This PC is already hosting a game. Join it with 127.0.0.1" : "That address was not found");
            }
            catch (FormatException)
            {
                Show("That port is not a number");
            }
            catch (Exception error)
            {
                CoopLog.Warn(error.ToString());
                Show(error.Message);
            }
        }

        /// <summary>One per network, because a VPN such as Radmin or Hamachi has its own address.</summary>
        private static string LocalAddresses()
        {
            List<string> addresses = new List<string>();
            foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
            {
                IPInterfaceProperties properties = network.GetIPProperties();
                if (network.OperationalStatus != OperationalStatus.Up || properties.GatewayAddresses.Count == 0)
                    continue;
                foreach (UnicastIPAddressInformation own in properties.UnicastAddresses)
                    if (own.Address.AddressFamily == AddressFamily.InterNetwork) addresses.Add(own.Address.ToString());
            }
            return addresses.Count == 0 ? "127.0.0.1" : string.Join(" or ", addresses);
        }

        /// <summary>Underlined text, like the headings on the game's options page.</summary>
        private static void Heading(string title, int size)
        {
            Title(title, Left, size);
            nextRow -= 98;
        }

        /// <summary>Tab headings. The dim ones switch the page.</summary>
        private static void Tabs()
        {
            const int size = 54;
            const float gap = 50;
            float place = Left;
            for (int i = 0; i < tabNames.Length; i++)
            {
                Tab own = (Tab)i;
                if (own == tab)
                {
                    place += Title(tabNames[i], place, size) + gap;
                    continue;
                }
                MenuItem other = MenuItem.Label(content.transform, tabNames[i], size, middleLeft, Vector2.zero, () =>
                {
                    tab = own;
                    needsRefresh = true;
                });
                other.Dim();
                other.MoveTo(new Vector2(place + other.Width / 2, nextRow));
                items.Add(other);
                place += other.Width + gap;
            }
            nextRow -= 98;
        }

        /// <summary>Returns its width.</summary>
        private static float Title(string title, float left, int size)
        {
            Text text = Style.CreateText(content.transform, title, size, TextAnchor.MiddleCenter);
            float width = text.preferredWidth;
            Vector2 centre = new Vector2(left + width / 2, nextRow);
            Style.Place(text.rectTransform, middleLeft, centre, new Vector2(width, size * 1.3f));
            Style.Place(Style.CreateImage(content.transform, null).rectTransform, middleLeft,
                centre + Vector2.down * (size * 0.55f), new Vector2(width, 4));
            return width;
        }

        private static Text Words(string line, int size, Color color, float height = RowHeight)
        {
            Text text = Style.CreateText(content.transform, line, size, TextAnchor.MiddleLeft);
            text.color = color;
            Style.Place(text.rectTransform, middleLeft, new Vector2(Left + ColumnWidth / 2, nextRow),
                new Vector2(ColumnWidth, height));
            nextRow -= height;
            return text;
        }

        /// <summary>A clickable line of text. Returns its width.</summary>
        private static float Choice(string label, int size, Action onClick, float height = RowHeight)
        {
            MenuItem item = MenuItem.Label(content.transform, label, size, middleLeft, Vector2.zero, onClick);
            item.MoveTo(new Vector2(Left + item.Width / 2, nextRow));
            items.Add(item);
            nextRow -= height;
            return item.Width;
        }

        /// <summary>
        /// A setting with its value. Players who may change it get arrows and can also click the value.
        /// </summary>
        private static void Setting(string label, string value, bool canChange, Action<int> change)
        {
            float row = nextRow;
            Words(label, 46, Style.Bright);
            Vector2 centre = new Vector2(Left + ValueCentre, row);
            if (canChange)
            {
                items.Add(MenuItem.Label(content.transform, value, 46, middleLeft, centre, () => change(1)));
                items.Add(MenuItem.Label(content.transform, "\u2039", 64, middleLeft,
                    centre + new Vector2(-ArrowDistance, 4), () => change(-1)));
                items.Add(MenuItem.Label(content.transform, "\u203A", 64, middleLeft,
                    centre + new Vector2(ArrowDistance, 4), () => change(1)));
                return;
            }
            Text text = Style.CreateText(content.transform, value, 46, TextAnchor.MiddleCenter);
            text.color = Style.Dim;
            Style.Place(text.rectTransform, middleLeft, centre, new Vector2(ArrowDistance * 2, RowHeight));
        }

        private static string Shorten(string name) =>
            name.Length > MaxNameLength ? name.Substring(0, MaxNameLength - 1) + "\u2026" : name;

        /// <param name="player">Whose role to show below the name, if a player can be Granny.</param>
        private static void NameLabel(int slot, string name, string title, Player player = null)
        {
            Text text = Style.CreateText(content.transform, Shorten(name), 38, TextAnchor.LowerCenter);
            Style.Place(text.rectTransform, Vector2.zero, Vector2.zero, new Vector2(400, 50));
            text.rectTransform.pivot = new Vector2(0.5f, 0);
            names.Add((slot, text.rectTransform));
            if (player != null && LobbyRules.PlayerIsGranny) RoleLabel(text.transform, player);
            if (title.Length == 0) return;
            Text above = Style.CreateText(text.transform, title, 28, TextAnchor.LowerCenter);
            above.color = quiet;
            Style.Place(above.rectTransform, new Vector2(0.5f, 1), new Vector2(0, 14), new Vector2(300, 34));
        }

        /// <summary>Granny or survivor. Players can change their own.</summary>
        private static void RoleLabel(Transform name, Player player)
        {
            string role = player.WantsGranny ? "Granny" : "Survivor";
            Vector2 below = new Vector2(0.5f, 0), centre = new Vector2(0, -RoleHeight / 2);
            Color color = player.WantsGranny ? grannyRed : IsLocal(player) ? Style.Bright : Style.Dim;
            if (!IsLocal(player))
            {
                Text text = Style.CreateText(name, role, 34, TextAnchor.MiddleCenter);
                text.color = color;
                Style.Place(text.rectTransform, below, centre, new Vector2(300, RoleHeight));
                return;
            }
            MenuItem value = MenuItem.Label(name, role, 34, below, centre, LobbyRules.ToggleRole);
            value.Paint(color);
            items.Add(value);
            items.Add(MenuItem.Label(name, "\u2039", 50, below, centre + new Vector2(-95, 3), LobbyRules.ToggleRole));
            items.Add(MenuItem.Label(name, "\u203A", 50, below, centre + new Vector2(95, 3), LobbyRules.ToggleRole));
        }

        /// <summary>An empty slot for inviting a friend.</summary>
        private static void InviteLabel(int slot)
        {
            Text text = Style.CreateText(content.transform, "+ Invite", 36, TextAnchor.LowerCenter);
            text.color = quiet;
            Style.Place(text.rectTransform, Vector2.zero, Vector2.zero, new Vector2(text.preferredWidth, 50));
            names.Add((slot, text.rectTransform));
            items.Add(new MenuItem(text.rectTransform, () =>
            {
                if (Session.Steam.Lobby != 0) SteamApi.OpenInviteDialog(Session.Steam.Lobby);
            }));
        }

        /// <summary>
        /// A button in the bottom left (0) or bottom right (1) corner, aligned with the text margin.
        /// </summary>
        /// <param name="padding">The empty space the picture has on that side.</param>
        private static void Corner(Sprite sprite, int side, float width, float height, Action onClick,
            float padding = 0)
        {
            float centre = Left + width / 2 - padding;
            items.Add(MenuItem.Picture(content.transform, sprite, new Vector2(side, 0),
                new Vector2(side == 0 ? centre : -centre, 135), new Vector2(width, height), onClick));
        }
    }
}
