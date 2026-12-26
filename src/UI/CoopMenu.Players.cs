using System;
using System.Collections.Generic;
using System.Linq;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using GrannyCoop.Voice;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    public static partial class CoopMenu
    {
        private static void UpdateGuests()
        {
            if (!HouseModels.AreReady) return;
            if (!Session.InGame)
            {
                List<Player> present = Present();
                // Joining or leaving a lobby changes the scene, which happens behind a fade.
                bool settled = !NeedsRearranging();
                foreach (Guest guest in guests.ToList())
                {
                    if (guest.IsGone)
                    {
                        guest.Remove();
                        guests.Remove(guest);
                    }
                    else if (!settled || guest.IsLeaving || present.Contains(guest.Player))
                    {
                        continue;
                    }
                    else if (guest.IsLocal)
                    {
                        guest.Player = present.Find(IsLocal);
                    }
                    else
                    {
                        guest.Leave();
                    }
                }
                bool first = guests.Count == 0; // After a round everyone is already standing there.
                if (settled) AddMissing(present, _ => !first);
            }
            foreach (Guest guest in guests) guest.Update();
        }

        /// <summary>Everyone to show in the lobby. Without a session, only the local player.</summary>
        private static List<Player> Present() =>
            Session.State == SessionState.Lobby ? Session.Players.ToList() : new List<Player> { null };

        /// <summary>
        /// Players stand in the order of their ID, so everyone sees the same group with the host in the middle.
        /// </summary>
        private static int PlaceOf(Player player) => player?.Id ?? 0;

        private static bool NeedsRearranging()
        {
            Guest own = guests.Find(guest => guest.IsLocal);
            return own != null && own.Slot != PlaceOf(Session.State == SessionState.Lobby ? Session.Local : null);
        }

        private static void AddMissing(List<Player> present, Func<Player, bool> walksIn)
        {
            foreach (Player player in present)
            {
                if (guests.Exists(guest => !guest.IsLeaving && guest.Player == player)) continue;
                guests.Add(new Guest(player, IsLocal(player), PlaceOf(player), walksIn(player)));
                needsRefresh = true;
            }
        }

        /// <summary>Updates the scene while the screen is dark.</summary>
        private static void ChangeScene()
        {
            if (Decor.Current != LobbyRules.ThemeNumber) Decor.Show(LobbyRules.ThemeNumber);
            if (Session.InGame || !NeedsRearranging()) return;
            // A new player finds the others already waiting and is the only one to walk in.
            ClearGuests();
            AddMissing(Present(), player => player != null && IsLocal(player));
        }

        private static bool IsLocal(Player player) => player == null || player == Session.Local;

        private static void ClearGuests()
        {
            foreach (Guest guest in guests) guest.Remove();
            guests.Clear();
        }

        /// <summary>Keeps a name above its player's head.</summary>
        private static void PlaceLabel(int slot, RectTransform label)
        {
            Guest guest = guests.Find(candidate => !candidate.IsLeaving && candidate.Slot == slot);
            Vector3 spot = Forest.View.WorldToScreenPoint(guest == null ? Guest.HeadIn(slot) : guest.NamePosition);
            // Leaves room for the role below the name.
            bool hasRole = guest?.Player != null && LobbyRules.PlayerIsGranny;
            if (guest != null)
            {
                label.GetComponent<Text>().color = VoiceChat.LevelOf(guest.Player) > 0
                    && Session.State == SessionState.Lobby ? Style.Talking : Style.Bright;
            }
            label.position = new Vector3(spot.x, spot.y + (hasRole ? RoleHeight * label.lossyScale.y : 0), 0);
        }
    }
}
