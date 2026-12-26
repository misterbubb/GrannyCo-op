using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace GrannyCoop.Voice
{
    /// <summary>
    /// Records through the Windows API, because parts of Unity's Microphone class were stripped from the game. Runs
    /// on its own thread, since opening a device can take a moment.
    /// </summary>
    internal sealed class Microphone
    {
        private const uint AnyDevice = 0xFFFFFFFF, ConvertForDevice = 4;
        private const uint IsDone = 1;
        private const int BufferCount = 10, BufferBytes = VoiceCodec.FrameSamples; // 20 ms each, 16 bit.
        private const int PollMilliseconds = 5;
        private const int MostWaiting = 25;
        private const int SilentTooLong = 3000; // In milliseconds. The device was most likely unplugged.

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Format { public ushort Kind, Channels; public uint Rate,
            BytesPerSecond; public ushort BytesPerSample, Bits, Extra; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Header { public IntPtr Data; public uint Length, Recorded; public IntPtr User; public uint Flags,
            Loops; public IntPtr Next, Reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        private struct Device
        {
            public ushort Maker, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }

        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")]
        private static extern uint waveInGetDevCaps(UIntPtr device, out Device about, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInOpen(out IntPtr handle, uint device, ref Format format, IntPtr callback,
            IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern uint waveInPrepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveInUnprepareHeader(IntPtr handle, IntPtr header, uint size);

        [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr handle);

        private readonly ConcurrentQueue<short[]> recorded = new ConcurrentQueue<short[]>();
        private volatile bool stopping;
        private volatile string problem;
        private static string known; // The last logged problem, to avoid repeating it on every retry.

        public string Name { get; }

        /// <summary>Why nothing is recorded, or null.</summary>
        public string Problem => problem;

        /// <param name="name">One of <see cref="Names"/>, or empty for the Windows default.</param>
        public Microphone(string name)
        {
            Name = name;
            new Thread(Record) { IsBackground = true, Name = "Granny Co-op microphone" }.Start();
        }

        /// <summary>Windows limits the names to 31 characters.</summary>
        public static List<string> Names()
        {
            List<string> names = new List<string>();
            for (uint i = 0; i < waveInGetNumDevs(); i++)
            {
                if (waveInGetDevCaps((UIntPtr)i, out Device about, (uint)Marshal.SizeOf<Device>()) == 0)
                    names.Add(about.Name);
            }
            return names;
        }

        public bool TryRead(out short[] samples) => recorded.TryDequeue(out samples);

        public void Stop() => stopping = true;

        private void Record()
        {
            IntPtr handle = IntPtr.Zero;
            List<IntPtr> headers = new List<IntPtr>();
            uint headerSize = (uint)Marshal.SizeOf<Header>();
            try
            {
                handle = Open();
                if (handle == IntPtr.Zero) return;
                for (int i = 0; i < BufferCount; i++)
                {
                    IntPtr header = Marshal.AllocHGlobal((int)headerSize);
                    headers.Add(header);
                    Marshal.StructureToPtr(new Header { Data = Marshal.AllocHGlobal(BufferBytes),
                        Length = BufferBytes }, header, false);
                    Check(waveInPrepareHeader(handle, header, headerSize), "prepare");
                    Check(waveInAddBuffer(handle, header, headerSize), "queue");
                }
                Check(waveInStart(handle), "start");
                known = null;
                CoopLog.Info($"Listening to {(Name.Length == 0 ? "the usual microphone" : Name)}");

                // Windows fills the buffers in order.
                long lastAt = Environment.TickCount64;
                for (int next = 0; !stopping;)
                {
                    Header header = Marshal.PtrToStructure<Header>(headers[next]);
                    if ((header.Flags & IsDone) == 0)
                    {
                        if (Environment.TickCount64 - lastAt > SilentTooLong)
                            throw new InvalidOperationException("nothing comes from it any more");
                        Thread.Sleep(PollMilliseconds);
                        continue;
                    }
                    lastAt = Environment.TickCount64;
                    short[] samples = new short[header.Recorded / 2];
                    Marshal.Copy(header.Data, samples, 0, samples.Length);
                    recorded.Enqueue(samples);
                    while (recorded.Count > MostWaiting) recorded.TryDequeue(out _); // The game is busy loading.
                    Check(waveInAddBuffer(handle, headers[next], headerSize), "queue");
                    next = (next + 1) % headers.Count;
                }
            }
            catch (Exception error)
            {
                problem = "The microphone stopped working";
                CoopLog.Warn($"Microphone: {error.Message}");
            }
            finally
            {
                if (handle != IntPtr.Zero)
                {
                    waveInReset(handle);
                    foreach (IntPtr header in headers) waveInUnprepareHeader(handle, header, headerSize);
                    waveInClose(handle);
                    CoopLog.Info("The microphone is off");
                }
                foreach (IntPtr header in headers)
                {
                    Marshal.FreeHGlobal(Marshal.PtrToStructure<Header>(header).Data);
                    Marshal.FreeHGlobal(header);
                }
            }
        }

        private IntPtr Open()
        {
            int device = Name.Length == 0 ? -1 : Names().IndexOf(Name);
            if (Name.Length > 0 && device < 0)
                CoopLog.Info($"{Name} is not plugged in, so the usual microphone is used");
            Format format = new Format { Kind = 1, Channels = 1, Rate = VoiceCodec.Rate,
                BytesPerSecond = VoiceCodec.Rate * 2, BytesPerSample = 2, Bits = 16 };
            uint result = waveInOpen(out IntPtr handle, device < 0 ? AnyDevice : (uint)device, ref format, IntPtr.Zero,
                IntPtr.Zero, device < 0 ? 0 : ConvertForDevice);
            if (result != 0 && device >= 0)
                result = waveInOpen(out handle, (uint)device, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            if (result == 0) return handle;
            problem = waveInGetNumDevs() == 0 ? "No microphone found" : "Windows won't let the game use the microphone";
            string reason = $"The microphone can't be opened: error {result}, {waveInGetNumDevs()} microphones";
            if (known != reason) CoopLog.Warn(reason);
            known = reason;
            return IntPtr.Zero;
        }

        private static void Check(uint result, string step)
        {
            if (result != 0) throw new InvalidOperationException($"could not {step}, error {result}");
        }
    }
}
