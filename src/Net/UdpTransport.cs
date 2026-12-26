using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace GrannyCoop.Net
{
    /// <summary>Direct IP connection over a single UDP port.</summary>
    public sealed class UdpTransport : ITransport
    {
        // Loading the house blocks the game for several seconds, so the timeout is generous.
        private const double TimeoutSeconds = 45;
        private const double ConnectSeconds = 10;
        private const double KeepAliveSeconds = 1;
        private const uint Magic = 0x4752434F;
        private const int IgnoreConnectionReset = -1744830452;

        private sealed class Peer
        {
            public ulong Id;
            public IPEndPoint Address;
            public ReliableLink Link;
            public bool Open;
            public double LastHeard;
            public double LastSent;
        }

        private readonly Socket socket;
        private readonly bool isHost;
        private readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
        private readonly byte[] receiveBuffer = new byte[2048];
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly double startedAt;
        private bool closed;

        public event Action<ulong> Connected;
        public event Action<ulong, string> Disconnected;
        public event Action<ulong, ByteReader> Received;

        private double Now => clock.Elapsed.TotalSeconds;

        public static UdpTransport Host(int port) => new UdpTransport(port, null);
        public static UdpTransport Join(IPEndPoint host) => new UdpTransport(0, host);

        private UdpTransport(int port, IPEndPoint host)
        {
            isHost = host == null;
            startedAt = Now;
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            socket.IOControl(IgnoreConnectionReset, new byte[4], null);
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
            if (!isHost) AddPeer(host);
        }

        public int Port => ((IPEndPoint)socket.LocalEndPoint).Port;

        public void Send(ulong peer, byte[] data, int length, bool reliable)
        {
            if (peers.TryGetValue(peer, out Peer target) && target.Open) target.Link.Queue(data, length, reliable);
        }

        public void Poll()
        {
            ReceiveAll();
            if (closed) return;
            foreach (Peer peer in new List<Peer>(peers.Values)) Maintain(peer);
        }

        public void Disconnect(ulong peer)
        {
            if (!peers.Remove(peer, out Peer target)) return;
            SendControl(target, PacketKind.Goodbye);
        }

        public void Dispose()
        {
            foreach (Peer peer in peers.Values)
            {
                peer.Link.Flush(Now);
                SendControl(peer, PacketKind.Goodbye);
            }
            peers.Clear();
            closed = true;
            socket.Dispose();
        }

        private void ReceiveAll()
        {
            while (!closed)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int count;
                try
                {
                    if (socket.Available == 0) return;
                    count = socket.ReceiveFrom(receiveBuffer, ref from);
                }
                catch (SocketException)
                {
                    return;
                }

                try
                {
                    Handle((IPEndPoint)from, new ByteReader(receiveBuffer, 0, count));
                }
                catch (FormatException) { /* Not one of our packets. */ }
            }
        }

        private void Handle(IPEndPoint from, ByteReader reader)
        {
            ulong id = IdOf(from);
            peers.TryGetValue(id, out Peer peer);
            PacketKind kind = (PacketKind)reader.Byte();

            if (kind == PacketKind.Connect)
            {
                if (!isHost || reader.UInt() != Magic) return;
                bool isNew = peer == null;
                if (isNew) peer = AddPeer(from);
                peer.LastHeard = Now;
                SendControl(peer, PacketKind.Accept);
                if (isNew) Open(peer);
                return;
            }

            if (peer == null) return;
            peer.LastHeard = Now;
            switch (kind)
            {
                case PacketKind.Accept when !isHost && !peer.Open:
                    Open(peer);
                    break;
                case PacketKind.Data when peer.Open:
                    peer.Link.Read(reader, data => Received?.Invoke(id, new ByteReader(data, 0, data.Length)));
                    break;
                case PacketKind.Goodbye:
                    Drop(peer, "left the game");
                    break;
            }
        }

        private void Maintain(Peer peer)
        {
            if (!peers.ContainsKey(peer.Id)) return;
            double now = Now;
            if (!peer.Open)
            {
                if (now - startedAt > ConnectSeconds) Drop(peer, "could not be reached");
                else if (now - peer.LastSent > 0.25) SendControl(peer, PacketKind.Connect);
                return;
            }

            if (now - peer.LastHeard > TimeoutSeconds)
            {
                Drop(peer, "lost connection");
                return;
            }
            peer.Link.Flush(now);
            if (now - peer.LastSent > KeepAliveSeconds) SendControl(peer, PacketKind.KeepAlive);
        }

        private Peer AddPeer(IPEndPoint address)
        {
            Peer peer = new Peer { Id = IdOf(address), Address = address, LastHeard = Now,
                LastSent = double.NegativeInfinity };
            peer.Link = new ReliableLink((data, length) => SendRaw(peer, data, length));
            peers[peer.Id] = peer;
            return peer;
        }

        private void Open(Peer peer)
        {
            peer.Open = true;
            Connected?.Invoke(peer.Id);
        }

        private void Drop(Peer peer, string reason)
        {
            if (peers.Remove(peer.Id)) Disconnected?.Invoke(peer.Id, reason);
        }

        private void SendControl(Peer peer, PacketKind kind)
        {
            ByteWriter writer = new ByteWriter().Byte((byte)kind);
            if (kind == PacketKind.Connect) writer.UInt(Magic);
            SendRaw(peer, writer.Buffer, writer.Length);
        }

        private void SendRaw(Peer peer, byte[] data, int length)
        {
            peer.LastSent = Now;
            try
            {
                socket.SendTo(data, 0, length, SocketFlags.None, peer.Address);
            }
            catch (SocketException) { /* The timeout reports a peer that stays unreachable. */ }
        }

        private static ulong IdOf(IPEndPoint address)
        {
            byte[] ip = address.Address.GetAddressBytes();
            return (ulong)BitConverter.ToUInt32(ip, 0) << 16 | (ushort)address.Port;
        }
    }
}
