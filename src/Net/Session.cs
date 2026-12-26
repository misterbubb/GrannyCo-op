using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace GrannyCoop.Net
{
    public enum SessionState { Offline, Connecting, Lobby, InGame }

    public enum PlayerStatus : byte { Alive, Out, Escaped, Granny }

    public sealed class Player
    {
        public byte Id;
        public string Name;
        public bool SceneReady;
        public PlayerStatus Status;

        /// <summary>Picked Granny in the lobby. Only matters if the host allows a player Granny.</summary>
        public bool WantsGranny;
    }

    /// <summary>
    /// The co-op session: its players, and message delivery between them. Clients only connect to the host, who
    /// relays messages. The host is always player 0.
    /// </summary>
    public static class Session
    {
        public const int MaxPlayers = 4;
        public const byte HostId = 0;
        private const byte Everyone = 255;

        /// <summary>Raise this whenever the messages change. Players with different versions can't join.</summary>
        private const byte ProtocolVersion = 1;
        public static string Version => ProtocolVersion.ToString();

        private static readonly SortedDictionary<byte, Player> players = new SortedDictionary<byte, Player>();
        private static readonly Dictionary<ulong, byte> peerToPlayer = new Dictionary<ulong, byte>();
        private static readonly Dictionary<Msg, Action<Player, ByteReader>> handlers =
            new Dictionary<Msg, Action<Player, ByteReader>>();
        private static readonly ByteWriter envelope = new ByteWriter();
        private static ITransport transport;
        private static ulong hostPeer;

        public static event Action Changed;
        public static event Action<Player> PlayerLeft;
        public static event Action<string> Ended;

        public static SessionState State { get; private set; }
        public static bool IsHost { get; private set; }
        public static Player Local { get; private set; }
        public static IReadOnlyCollection<Player> Players => players.Values;
        public static bool InGame => State == SessionState.InGame;
        public static SteamTransport Steam => transport as SteamTransport;

        public static Player Find(byte id) => players.TryGetValue(id, out Player player) ? player : null;

        public static void On(Msg type, Action<Player, ByteReader> handler) => handlers[type] = handler;

        public static void HostSteam() => StartHost(SteamTransport.Host(MaxPlayers));
        public static void HostDirect(int port) => StartHost(UdpTransport.Host(port));
        public static void JoinSteam(ulong lobby) => StartJoin(SteamTransport.Join(lobby));
        public static void JoinDirect(IPEndPoint host) => StartJoin(UdpTransport.Join(host));

        public static void Leave() => End(null);

        public static void Poll() => transport?.Poll();

        public static void EnterGame()
        {
            foreach (Player player in players.Values)
            {
                player.SceneReady = false;
                player.Status = PlayerStatus.Alive;
            }
            SetState(SessionState.InGame);
        }

        public static void ReturnToLobby() => SetState(SessionState.Lobby);

        /// <summary>Sends to every other player.</summary>
        public static void Broadcast(Msg type, ByteWriter body, bool reliable = true) =>
            Send(Everyone, type, body, reliable);

        /// <summary>Sends to one player. A message to yourself is handled immediately.</summary>
        public static void SendTo(byte player, Msg type, ByteWriter body, bool reliable = true)
        {
            if (Local == null) return;
            if (player == Local.Id) Dispatch(Local, type, new ByteReader(body.ToArray(), 0, body.Length));
            else Send(player, type, body, reliable);
        }

        private static void Send(byte to, Msg type, ByteWriter body, bool reliable)
        {
            if (transport == null || Local == null) return;
            envelope.Clear().Byte(Local.Id).Byte(to).Byte((byte)type).Bytes(body.Buffer, 0, body.Length);
            if (IsHost) Forward(to, Local.Id, envelope.Buffer, envelope.Length, reliable);
            else transport.Send(hostPeer, envelope.Buffer, envelope.Length, reliable);
        }

        private static void Forward(byte to, byte except, byte[] data, int length, bool reliable)
        {
            foreach (KeyValuePair<ulong, byte> peer in peerToPlayer)
            {
                if (peer.Value != except && (to == Everyone || to == peer.Value))
                    transport.Send(peer.Key, data, length, reliable);
            }
        }

        private static void StartHost(ITransport newTransport)
        {
            Attach(newTransport);
            IsHost = true;
            Local = AddPlayer(HostId, CoopConfig.PlayerName);
            SetState(SessionState.Lobby);
        }

        private static void StartJoin(ITransport newTransport)
        {
            Attach(newTransport);
            IsHost = false;
            SetState(SessionState.Connecting);
        }

        private static void Attach(ITransport newTransport)
        {
            if (transport != null) End(null);
            transport = newTransport;
            transport.Connected += OnConnected;
            transport.Disconnected += OnDisconnected;
            transport.Received += OnReceived;
        }

        private static void OnConnected(ulong peer)
        {
            if (IsHost) return; // The host waits for the client's Join message.
            hostPeer = peer;
            ByteWriter join = new ByteWriter().Byte(0).Byte(HostId).Byte((byte)Msg.Join).Byte(ProtocolVersion)
                .Text(CoopConfig.PlayerName);
            transport.Send(peer, join.Buffer, join.Length, true);
        }

        private static void OnDisconnected(ulong peer, string reason)
        {
            if (!IsHost || peer == 0)
            {
                End(peer == 0 ? reason : "The host " + reason);
                return;
            }
            if (!peerToPlayer.Remove(peer, out byte id)) return;
            Broadcast(Msg.PlayerLeft, new ByteWriter().Byte(id));
            RemovePlayer(id);
        }

        private static void OnReceived(ulong peer, ByteReader reader)
        {
            try
            {
                int start = reader.Position;
                byte from = reader.Byte();
                byte to = reader.Byte();
                Msg type = (Msg)reader.Byte();

                if (IsHost)
                {
                    if (type == Msg.Join)
                    {
                        Admit(peer, reader);
                        return;
                    }
                    if (!peerToPlayer.TryGetValue(peer, out from)) return;
                    if (to != HostId)
                    {
                        envelope.Clear().Byte(from).Byte(to).Byte((byte)type);
                        byte[] body = CopyRest(reader);
                        envelope.Bytes(body, 0, body.Length);
                        Forward(to, from, envelope.Buffer, envelope.Length, IsReliable(type));
                        if (to != Everyone) return;
                        reader = new ByteReader(body, 0, body.Length);
                    }
                }

                if (HandleLobbyMessage(type, reader)) return;
                Player sender = Find(from);
                if (sender != null) Dispatch(sender, type, reader);
            }
            catch (FormatException error)
            {
                CoopLog.Warn($"Dropped a damaged message: {error.Message}");
            }
        }

        private static byte[] CopyRest(ByteReader reader)
        {
            byte[] rest = new byte[reader.Remaining];
            for (int i = 0; i < rest.Length; i++) rest[i] = reader.Byte();
            return rest;
        }

        /// <summary>Movement and voice are sent constantly, so a lost packet does no harm.</summary>
        private static bool IsReliable(Msg type) =>
            type != Msg.PlayerState && type != Msg.EnemyState && type != Msg.Bodies && type != Msg.Voice;

        private static void Dispatch(Player sender, Msg type, ByteReader reader)
        {
            if (!handlers.TryGetValue(type, out Action<Player, ByteReader> handler)) return;
            try
            {
                handler(sender, reader);
            }
            catch (Exception error)
            {
                CoopLog.Error($"Handling {type} from {sender.Name} failed: {error}");
            }
        }

        private static void Admit(ulong peer, ByteReader reader)
        {
            byte version = reader.Byte();
            string name = reader.Text();
            string problem = version != ProtocolVersion ? "You have a different version of the mod"
                : InGame ? "The game has already started"
                : players.Count >= MaxPlayers ? "The game is full" : null;
            if (problem != null)
            {
                ByteWriter refusal = new ByteWriter().Byte(HostId).Byte(Everyone).Byte((byte)Msg.Refused).Text(problem);
                transport.Send(peer, refusal.Buffer, refusal.Length, true);
                return;
            }

            byte id = 1;
            while (players.ContainsKey(id)) id++;
            Player newcomer = AddPlayer(id, UniqueName(name));
            peerToPlayer[peer] = id;

            ByteWriter welcome = new ByteWriter().Byte(id).Byte((byte)players.Count);
            foreach (Player player in players.Values) welcome.Byte(player.Id).Text(player.Name);
            Send(id, Msg.Welcome, welcome, true);
            foreach (Player player in players.Values)
            {
                if (player.Id != HostId && player.Id != id)
                    Send(player.Id, Msg.PlayerJoined, new ByteWriter().Byte(id).Text(newcomer.Name), true);
            }
            CoopLog.Info($"{newcomer.Name} joined as player {id}");
            Changed?.Invoke();
        }

        private static string UniqueName(string name)
        {
            string unique = name;
            for (int number = 2; players.Values.Any(player => player.Name == unique); number++)
                unique = $"{name} {number}";
            return unique;
        }

        /// <summary>Handles lobby messages, which only the host may send.</summary>
        private static bool HandleLobbyMessage(Msg type, ByteReader reader)
        {
            if (IsHost) return false;
            switch (type)
            {
                case Msg.Welcome:
                    byte ownId = reader.Byte();
                    players.Clear();
                    for (int count = reader.Byte(); count > 0; count--) AddPlayer(reader.Byte(), reader.Text());
                    Local = Find(ownId);
                    SetState(SessionState.Lobby);
                    return true;
                case Msg.Refused:
                    End(reader.Text());
                    return true;
                case Msg.PlayerJoined:
                    AddPlayer(reader.Byte(), reader.Text());
                    Changed?.Invoke();
                    return true;
                case Msg.PlayerLeft:
                    RemovePlayer(reader.Byte());
                    return true;
                default:
                    return false;
            }
        }

        private static Player AddPlayer(byte id, string name) => players[id] = new Player { Id = id, Name = name };

        private static void RemovePlayer(byte id)
        {
            if (!players.Remove(id, out Player player)) return;
            CoopLog.Info($"{player.Name} left");
            PlayerLeft?.Invoke(player);
            Changed?.Invoke();
        }

        private static void SetState(SessionState state)
        {
            State = state;
            CoopLog.Info($"Session: {state} ({(IsHost ? "host" : "client")}, {players.Count} players)");
            Changed?.Invoke();
        }

        private static void End(string reason)
        {
            if (transport == null) return;
            ITransport closing = transport;
            transport = null;
            closing.Dispose();
            players.Clear();
            peerToPlayer.Clear();
            Local = null;
            IsHost = false;
            SetState(SessionState.Offline);
            Ended?.Invoke(reason);
        }
    }
}
