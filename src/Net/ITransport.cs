using System;

namespace GrannyCoop.Net
{
    /// <summary>Moves raw messages between host and clients. All events are raised by <see cref="Poll"/>.</summary>
    public interface ITransport : IDisposable
    {
        /// <summary>A remote machine finished connecting.</summary>
        event Action<ulong> Connected;

        /// <summary>A remote machine left or timed out; the text says why.</summary>
        event Action<ulong, string> Disconnected;

        event Action<ulong, ByteReader> Received;

        void Poll();
        void Send(ulong peer, byte[] data, int length, bool reliable);
        void Disconnect(ulong peer);
    }
}
