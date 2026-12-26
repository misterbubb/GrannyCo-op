using System;
using System.Collections.Generic;

namespace GrannyCoop.Net
{
    /// <summary>
    /// Ordered, reliable delivery for one UDP peer. Reliable messages carry a sequence number and are resent until
    /// the other side acknowledges them; unreliable messages are sent once.
    /// </summary>
    public sealed class ReliableLink
    {
        public const int MaxMessage = 1100;
        private const int MaxPacket = 1200;
        private const double ResendAfter = 0.12;
        private const int MaxInFlight = 256;

        private sealed class Outgoing
        {
            public ushort Sequence;
            public byte[] Data;
            public double SentAt = double.NegativeInfinity;
        }

        private readonly Action<byte[], int> sendPacket;
        private readonly LinkedList<Outgoing> unacknowledged = new LinkedList<Outgoing>();
        private readonly List<byte[]> unreliable = new List<byte[]>();
        private readonly Dictionary<ushort, byte[]> early = new Dictionary<ushort, byte[]>();
        private readonly ByteWriter packet = new ByteWriter();
        private ushort nextSend;
        private ushort nextReceive;
        private bool acknowledgePending;

        public ReliableLink(Action<byte[], int> sendPacket) => this.sendPacket = sendPacket;

        public void Queue(byte[] data, int length, bool reliable)
        {
            if (length > MaxMessage)
                throw new ArgumentException($"Message of {length} bytes is over the {MaxMessage} byte limit");
            byte[] copy = new byte[length];
            Array.Copy(data, copy, length);
            if (reliable) unacknowledged.AddLast(new Outgoing { Sequence = nextSend++, Data = copy });
            else unreliable.Add(copy);
        }

        public void Flush(double now)
        {
            BeginPacket();
            int inFlight = 0;
            foreach (Outgoing message in unacknowledged)
            {
                if (++inFlight > MaxInFlight) break;
                if (now - message.SentAt < ResendAfter) continue;
                message.SentAt = now;
                Append(message.Data, message.Sequence, true, now);
            }
            foreach (byte[] message in unreliable) Append(message, 0, false, now);
            unreliable.Clear();
            if (packet.Length > 3 || acknowledgePending) EndPacket();
        }

        /// <summary>Processes a packet and passes the messages now in order to <paramref name="deliver"/>.</summary>
        public void Read(ByteReader reader, Action<byte[]> deliver)
        {
            ushort acknowledged = reader.UShort();
            while (unacknowledged.First != null && IsBefore(unacknowledged.First.Value.Sequence, acknowledged))
                unacknowledged.RemoveFirst();

            while (reader.Remaining > 0)
            {
                bool reliable = reader.Bool();
                ushort sequence = reliable ? reader.UShort() : (ushort)0;
                byte[] data = new byte[reader.UShort()];
                for (int i = 0; i < data.Length; i++) data[i] = reader.Byte();

                if (!reliable)
                {
                    deliver(data);
                    continue;
                }
                acknowledgePending = true;
                if (!IsBefore(sequence, nextReceive)) early[sequence] = data;
            }

            while (early.Remove(nextReceive, out byte[] next))
            {
                nextReceive++;
                deliver(next);
            }
        }

        private void Append(byte[] data, ushort sequence, bool reliable, double now)
        {
            if (packet.Length + data.Length + 5 > MaxPacket)
            {
                EndPacket();
                BeginPacket();
            }
            packet.Bool(reliable);
            if (reliable) packet.UShort(sequence);
            packet.UShort((ushort)data.Length).Bytes(data, 0, data.Length);
        }

        private void BeginPacket() => packet.Clear().Byte((byte)PacketKind.Data).UShort(nextReceive);

        private void EndPacket()
        {
            acknowledgePending = false;
            sendPacket(packet.Buffer, packet.Length);
        }

        private static bool IsBefore(ushort a, ushort b) => (short)(a - b) < 0;
    }

    internal enum PacketKind : byte { Connect, Accept, Data, Goodbye, KeepAlive }
}
