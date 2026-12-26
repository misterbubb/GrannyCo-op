using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GrannyCoop.Net
{
    /// <summary>Connects through a Steam lobby, so nobody has to forward a port.</summary>
    public sealed class SteamTransport : ITransport
    {
        private const double LobbySeconds = 15;

        private readonly bool isHost;
        private readonly HashSet<ulong> peers = new HashSet<ulong>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ByteWriter writer = new ByteWriter();
        private byte[] receiveBuffer = new byte[2048];
        private ulong pendingCall;
        private double lastGreeting = double.NegativeInfinity;

        public event Action<ulong> Connected;
        public event Action<ulong, string> Disconnected;
        public event Action<ulong, ByteReader> Received;

        /// <summary>The Steam lobby, or 0 until Steam has answered.</summary>
        public ulong Lobby { get; private set; }

        public static SteamTransport Host(int maxPlayers) =>
            new SteamTransport(true, SteamApi.CreateLobby(maxPlayers, CoopConfig.FriendsCanJoin));

        public static SteamTransport Join(ulong lobby) => new SteamTransport(false, SteamApi.JoinLobby(lobby));

        private SteamTransport(bool isHost, ulong call)
        {
            this.isHost = isHost;
            pendingCall = call;
        }

        public void Send(ulong peer, byte[] data, int length, bool reliable)
        {
            if (!peers.Contains(peer)) return;
            writer.Clear().Byte((byte)PacketKind.Data).Bytes(data, 0, length);
            SteamApi.Send(peer, writer.Buffer, writer.Length, reliable);
        }

        public void Poll()
        {
            if (Lobby == 0)
            {
                PollLobby();
                if (Lobby == 0) return;
            }

            if (!isHost && peers.Count == 0) Greet();
            while (SteamApi.TryReceive(ref receiveBuffer, out int length, out ulong sender))
                Handle(sender, new ByteReader(receiveBuffer, 0, length));

            foreach (ulong peer in new List<ulong>(peers))
                if (!SteamApi.IsLobbyMember(Lobby, peer)) Drop(peer, "left the game");
        }

        public void Disconnect(ulong peer)
        {
            if (!peers.Remove(peer)) return;
            SendControl(peer, PacketKind.Goodbye);
        }

        public void Dispose()
        {
            foreach (ulong peer in peers) SendControl(peer, PacketKind.Goodbye);
            peers.Clear();
            if (Lobby != 0) SteamApi.LeaveLobby(Lobby);
            Lobby = 0;
        }

        private void PollLobby()
        {
            if (pendingCall == 0) return;
            ulong? result = isHost ? SteamApi.PollLobbyCreated(pendingCall) : SteamApi.PollLobbyEntered(pendingCall);
            bool expired = clock.Elapsed.TotalSeconds > LobbySeconds;
            if (result == null && !expired) return;
            pendingCall = 0;
            Lobby = result ?? 0;
            if (Lobby == 0)
                Disconnected?.Invoke(0, isHost ? "Steam could not open a lobby" : "That lobby is no longer open");
        }

        private void Greet()
        {
            if (clock.Elapsed.TotalSeconds - lastGreeting < 0.5) return;
            lastGreeting = clock.Elapsed.TotalSeconds;
            SendControl(SteamApi.LobbyOwner(Lobby), PacketKind.Connect);
        }

        private void Handle(ulong sender, ByteReader reader)
        {
            if (reader.Remaining == 0 || !SteamApi.IsLobbyMember(Lobby, sender)) return;
            switch ((PacketKind)reader.Byte())
            {
                case PacketKind.Connect when isHost:
                    SteamApi.AcceptSession(sender);
                    SendControl(sender, PacketKind.Accept);
                    if (peers.Add(sender)) Connected?.Invoke(sender);
                    break;
                case PacketKind.Accept when !isHost:
                    if (peers.Add(sender)) Connected?.Invoke(sender);
                    break;
                case PacketKind.Data when peers.Contains(sender):
                    // The receive buffer is reused, so hand over a copy.
                    byte[] data = new byte[reader.Remaining];
                    Array.Copy(receiveBuffer, 1, data, 0, data.Length);
                    Received?.Invoke(sender, new ByteReader(data, 0, data.Length));
                    break;
                case PacketKind.Goodbye:
                    Drop(sender, "left the game");
                    break;
            }
        }

        private void Drop(ulong peer, string reason)
        {
            if (!peers.Remove(peer)) return;
            SteamApi.CloseSession(peer);
            Disconnected?.Invoke(peer, reason);
        }

        private void SendControl(ulong peer, PacketKind kind) => SteamApi.Send(peer, new[] { (byte)kind }, 1, true);
    }
}
