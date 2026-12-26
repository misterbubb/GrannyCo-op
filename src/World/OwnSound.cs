using System;
using System.IO;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Bindings;

namespace GrannyCoop.World
{
    /// <summary>
    /// Sounds that ship with the mod. AudioClip.Create and SetData were stripped from the game, so this calls the
    /// engine functions behind them. The parameters were read from UnityPlayer.dll.
    /// </summary>
    internal static unsafe class OwnSound
    {
        private const int HeaderSize = 44; // Plain WAV, mono, 16 bit.

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Construct();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void CreateUserSound(IntPtr clip, ref ManagedSpanWrapper name, int samples, int channels,
            int rate, byte stream);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte SetData(IntPtr clip, ref ManagedSpanWrapper data, int offset);

        /// <summary>Returns null if the clip could not be created. The game continues without the sound.</summary>
        public static AudioClip Load(string resource)
        {
            try
            {
                using Stream stream = typeof(OwnSound).Assembly.GetManifestResourceStream(resource);
                byte[] file = new BinaryReader(stream).ReadBytes((int)stream.Length);
                int rate = BitConverter.ToInt32(file, 24), count = (file.Length - HeaderSize) / 2;
                float[] samples = new float[count];
                for (int i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(file, HeaderSize + i * 2) / 32768f;

                AudioClip clip = Create(resource, count, rate);
                if (clip == null) return null;
                byte isSet;
                fixed (float* data = samples)
                {
                    ManagedSpanWrapper span = new ManagedSpanWrapper(data, count);
                    isSet = Engine<SetData>("SetData")(clip.m_CachedPtr, ref span, 0);
                }
                CoopLog.Info(
                    $"Made the sound {resource}: {clip.length:F1} "
                    + $"s{(isSet != 0 ? string.Empty : ", but it is EMPTY")}");
                return isSet != 0 ? clip : null;
            }
            catch (Exception exception)
            {
                CoopLog.Warn($"No sound {resource}: {exception}");
                return null;
            }
        }

        /// <summary>An empty mono clip to be filled later. Returns null if it could not be created.</summary>
        public static AudioClip Create(string title, int samples, int rate)
        {
            try
            {
                AudioClip clip =
                    new AudioClip(IL2CPP.il2cpp_gchandle_get_target(Engine<Construct>("Construct_Internal")()));
                fixed (char* letters = title)
                {
                    ManagedSpanWrapper name = new ManagedSpanWrapper(letters, title.Length);
                    Engine<CreateUserSound>("CreateUserSound")(clip.m_CachedPtr, ref name, samples, 1, rate, 0);
                }
                clip.hideFlags = HideFlags.HideAndDontSave;
                return clip;
            }
            catch (Exception exception)
            {
                CoopLog.Warn($"The engine would not make the sound {title}: {exception}");
                return null;
            }
        }

        private static T Engine<T>(string function) where T : Delegate
        {
            IntPtr address = IL2CPP.il2cpp_resolve_icall($"UnityEngine.AudioClip::{function}_Injected");
            if (address == IntPtr.Zero) throw new MissingMethodException("AudioClip", function);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }
    }
}
