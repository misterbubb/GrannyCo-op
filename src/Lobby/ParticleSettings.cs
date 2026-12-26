using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// Particle system settings that were stripped from the game's managed code. Calls the engine functions directly.
    /// </summary>
    internal static class ParticleSettings
    {
        /// <summary>
        /// The engine expects a module to be a struct holding only a reference to its particle system.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct Module { public IntPtr System; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetWhole(ref Module module, int value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetFraction(ref Module module, float value);

        private const string Main = "UnityEngine.ParticleSystem/MainModule::";
        private const string Emission = "UnityEngine.ParticleSystem/EmissionModule::";
        private const int Hierarchy = 0;

        private static readonly SetWhole scalingMode = Find<SetWhole>(Main + "set_scalingMode");
        private static readonly SetWhole maxParticles = Find<SetWhole>(Main + "set_maxParticles");
        private static readonly SetFraction gravity = Find<SetFraction>(Main + "set_gravityModifierMultiplier");
        private static readonly SetFraction rate = Find<SetFraction>(Emission + "set_rateOverTimeMultiplier");

        /// <summary>Makes the particles scale with their object.</summary>
        public static void ScaleWithObject(ParticleSystem particles) => Set(scalingMode, particles, Hierarchy);

        public static void MostAtOnce(ParticleSystem particles, int count) => Set(maxParticles, particles, count);
        public static void Gravity(ParticleSystem particles, float strength) => Set(gravity, particles, strength);
        public static void FlakesPerSecond(ParticleSystem particles, float count) => Set(rate, particles, count);

        private static void Set(SetWhole setting, ParticleSystem particles, int value)
        {
            Module module = new Module { System = particles.Pointer };
            setting?.Invoke(ref module, value);
        }

        private static void Set(SetFraction setting, ParticleSystem particles, float value)
        {
            Module module = new Module { System = particles.Pointer };
            setting?.Invoke(ref module, value);
        }

        private static T Find<T>(string name) where T : Delegate
        {
            IntPtr function = IL2CPP.il2cpp_resolve_icall(name);
            if (function != IntPtr.Zero) return Marshal.GetDelegateForFunctionPointer<T>(function);
            CoopLog.Warn($"The engine has no {name}");
            return null;
        }
    }
}
