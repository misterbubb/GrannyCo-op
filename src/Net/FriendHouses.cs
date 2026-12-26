using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GrannyCoop.Net
{
    /// <summary>
    /// Lobbies hosted by Steam friends. The host publishes its state as lobby data, which friends can read without
    /// joining.
    /// </summary>
    internal static class FriendHouses
    {
        internal sealed class House
        {
            public ulong Lobby;
            public string Host;
            public int Players;
            public bool IsPlaying, IsSameVersion;

            public bool IsFull => Players >= Session.MaxPlayers;
            public bool CanJoin => IsSameVersion && !IsPlaying && !IsFull;

            public override string ToString() =>
                $"{Host} in {Lobby} ({Players} "
                + $"players{(IsPlaying ? ", playing" : "")}{(IsSameVersion ? "" : ", other version")})";
        }

        // The version key identifies lobbies of this mod.
        private const string VersionKey = "grannycoop_version", HostKey = "grannycoop_host",
            PlayersKey = "grannycoop_players", PlayingKey = "grannycoop_playing";
        private const float LookInterval = 2, FirstAnswerSeconds = 0.4f;

        private static readonly List<House> houses = new List<House>();
        private static readonly HashSet<ulong> asked = new HashSet<ulong>();
        private static float nextLook;
        private static string written;

        /// <summary>Kept in the order they were found, so entries don't jump around in the menu.</summary>
        public static IReadOnlyList<House> Open => houses;

        public static void Forget()
        {
            houses.Clear();
            nextLook = 0;
        }

        /// <summary>Polls Steam from time to time. Returns true if the list has changed.</summary>
        public static bool Look()
        {
            if (!SteamApi.Ready || Time.unscaledTime < nextLook) return false;
            nextLook = Time.unscaledTime + LookInterval;

            // Several friends can be in the same lobby.
            List<ulong> lobbies = SteamApi.FriendLobbies().Distinct().ToList();
            List<House> found = new List<House>();
            foreach (ulong lobby in lobbies)
            {
                SteamApi.RequestLobbyData(lobby); // The answer arrives later and is read on the next refresh.
                if (Read(lobby) is House house) found.Add(house);
                else if (asked.Add(lobby)) nextLook = Time.unscaledTime + FirstAnswerSeconds;
            }
            List<House> sorted = houses.Select(old => found.Find(house => house.Lobby == old.Lobby))
                .Where(house => house != null).ToList();
            sorted.AddRange(found.Where(house => !sorted.Contains(house)));
            if (sorted.Select(house => house.ToString()).SequenceEqual(houses.Select(house => house.ToString())))
                return false;
            houses.Clear();
            houses.AddRange(sorted);
            CoopLog.Info(
                $"Friends' houses: {(houses.Count == 0 ? "none" : string.Join(", ", houses))} ({lobbies.Count} "
                + "lobbies seen)");
            return true;
        }

        private static House Read(ulong lobby)
        {
            string version = SteamApi.LobbyData(lobby, VersionKey), host = SteamApi.LobbyData(lobby, HostKey);
            if (version.Length == 0 || string.IsNullOrWhiteSpace(host)) return null;
            int.TryParse(SteamApi.LobbyData(lobby, PlayersKey), out int players);
            return new House
            {
                Lobby = lobby, Host = host, Players = Math.Clamp(players, 1, Session.MaxPlayers),
                IsPlaying = SteamApi.LobbyData(lobby, PlayingKey) == "1", IsSameVersion = version == Session.Version,
            };
        }

        /// <summary>Host only: keeps the published lobby data up to date.</summary>
        public static void Describe()
        {
            ulong lobby = Session.IsHost && Session.Steam != null ? Session.Steam.Lobby : 0;
            if (lobby == 0)
            {
                written = null;
                return;
            }
            string players = Session.Players.Count.ToString(), playing = Session.InGame ? "1" : "0";
            string now = $"{lobby} {players} {playing}";
            if (now == written) return;
            written = now;
            SteamApi.SetLobbyData(lobby, HostKey, Session.Local.Name);
            SteamApi.SetLobbyData(lobby, PlayersKey, players);
            SteamApi.SetLobbyData(lobby, PlayingKey, playing);
            SteamApi.SetLobbyData(lobby, VersionKey, Session.Version);
            CoopLog.Info(
                $"The lobby says: {Session.Local.Name}, {players} players, {(Session.InGame ? "playing" : "waiting")}");
        }
    }
}
