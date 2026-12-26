using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// Hooks the engine functions behind SetActive, Animation.Play, Destroy and so on. IL2CPP inlined the managed
    /// wrappers into many of the game's scripts, but every call still ends up in these native functions.
    /// </summary>
    internal static unsafe class EngineHooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetBoolean(IntPtr self, byte value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetText(IntPtr self, IntPtr text);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte PlayClip(IntPtr self, IntPtr clip, int mode);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte PlayDefaultClip(IntPtr self, int mode);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void DestroyObject(IntPtr self, float delay);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr InstantiateObject(IntPtr original, Vector3* position, Quaternion* rotation);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PlayOneShot(IntPtr source, IntPtr clip, float volume);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadSetting(IntPtr key, int fallback);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int RandomInteger(int minimum, int maximum);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetNumber(float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte Ask(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Tell(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetPlace(IntPtr self, Vector3* place);

        // Native code holds pointers to these delegates, so they must not be collected.
        private static readonly List<object> alive = new List<object>();
        private static readonly HashSet<IntPtr> hooked = new HashSet<IntPtr>();

        private static SetText setTag, setName;
        private static PlayClip play;
        private static PlayDefaultClip playDefault;
        private static DestroyObject destroy;
        private static InstantiateObject instantiate;
        private static PlayOneShot playOneShot;
        private static ReadSetting readSetting;
        private static RandomInteger randomInteger;
        private static SetNumber setTimeScale;
        private static Ask isOnFloor;
        private static SetPlace setDestination;
        private static SetBoolean setStopped;
        private static Tell resetPath;

        public static void Install()
        {
            HookSwitch("UnityEngine.GameObject::SetActive_Injected", WorldOp.SetActive);
            HookSwitch("UnityEngine.Behaviour::set_enabled_Injected", WorldOp.SetEnabled);
            HookSwitch("UnityEngine.Collider::set_enabled_Injected", WorldOp.SetEnabled);
            HookSwitch("UnityEngine.Renderer::set_enabled_Injected", WorldOp.SetEnabled);
            HookSwitch("UnityEngine.Rigidbody::set_isKinematic_Injected", WorldOp.SetKinematic);
            HookSwitch("UnityEngine.AI.NavMeshObstacle::set_carving_Injected", WorldOp.SetCarving);

            setTag = Hook<SetText>("UnityEngine.GameObject::set_tag_Injected", (self, text) =>
            {
                setTag(self, text);
                if (WorldCapture.Active) WorldCapture.OnText(WorldOp.SetTag, self, Read(text));
            });
            setName = Hook<SetText>("UnityEngine.Object::SetName_Injected", (self, text) =>
            {
                setName(self, text);
                if (WorldCapture.Active) WorldCapture.OnText(WorldOp.SetName, self, Read(text));
            });
            play = Hook<PlayClip>("UnityEngine.Animation::Play_Injected", (self, clip, mode) =>
            {
                byte started = play(self, clip, mode);
                if (WorldCapture.Active) WorldCapture.OnAnimation(self, Read(clip));
                return started;
            });
            playDefault = Hook<PlayDefaultClip>("UnityEngine.Animation::PlayDefaultAnimation_Injected", (self, mode) =>
            {
                byte started = playDefault(self, mode);
                if (WorldCapture.Active) WorldCapture.OnAnimation(self, string.Empty);
                return started;
            });
            destroy = Hook<DestroyObject>("UnityEngine.Object::Destroy_Injected", (self, delay) =>
            {
                if (WorldCapture.Active) WorldCapture.OnDestroy(self, delay);
                destroy(self, delay);
            });
            instantiate = Hook<InstantiateObject>("UnityEngine.Object::Internal_InstantiateSingle_Injected",
                (original, position, rotation) =>
            {
                IntPtr handle = instantiate(original, position, rotation);
                if (WorldCapture.Active || WorldCapture.SpawningTogether)
                    WorldCapture.OnInstantiate(original, handle, *position, *rotation);
                return handle;
            });
            playOneShot =
                Hook<PlayOneShot>("UnityEngine.AudioSource::PlayOneShotHelper_Injected", (source, clip, volume) =>
            {
                playOneShot(source, clip, volume);
                if (WorldCapture.Active) WorldCapture.OnSound(source, clip, volume);
            });
            readSetting = Hook<ReadSetting>("UnityEngine.PlayerPrefs::GetInt_Injected", (key, fallback) =>
                Game.SharedRules.InUse && Game.SharedRules.TryGetSetting(Read(key), out int shared) ? shared
                    : readSetting(key, fallback));
            randomInteger = Hook<RandomInteger>("UnityEngine.Random::RandomRangeInt", (minimum, maximum) =>
                Game.SharedRandom.TryNext(minimum, maximum, out int shared) ? shared : randomInteger(minimum, maximum));
            setTimeScale = Hook<SetNumber>("UnityEngine.Time::set_timeScale", value =>
                // Opening the pause menu must not stop time for one player only.
                setTimeScale(Net.Session.InGame ? 1f : value));
            KeepStill();
        }

        /// <summary>
        /// Mirrored creatures don't navigate on this machine, but parts of their scripts still run, for example
        /// during a knockout. Without this check every navigation call would log an engine error.
        /// </summary>
        private static void KeepStill()
        {
            isOnFloor = Marshal.GetDelegateForFunctionPointer<Ask>(
                IL2CPP.il2cpp_resolve_icall("UnityEngine.AI.NavMeshAgent::get_isOnNavMesh_Injected"));
            setDestination = Hook<SetPlace>("UnityEngine.AI.NavMeshAgent::set_destination_Injected", (self, place) =>
            {
                if (CanWalk(self)) setDestination(self, place);
            });
            setStopped = Hook<SetBoolean>("UnityEngine.AI.NavMeshAgent::set_isStopped_Injected", (self, value) =>
            {
                if (CanWalk(self)) setStopped(self, value);
            });
            resetPath = Hook<Tell>("UnityEngine.AI.NavMeshAgent::ResetPath_Injected", self =>
            {
                if (CanWalk(self)) resetPath(self);
            });
        }

        private static bool CanWalk(IntPtr agent) =>
            !Net.Session.InGame || agent == IntPtr.Zero || isOnFloor(agent) != 0;

        private static void HookSwitch(string engineFunction, WorldOp op)
        {
            // The linker may merge functions with identical code. One hook then covers both.
            if (hooked.Contains(IL2CPP.il2cpp_resolve_icall(engineFunction))) return;
            SetBoolean original = null;
            original = Hook<SetBoolean>(engineFunction, (self, value) =>
            {
                original(self, value);
                if (WorldCapture.Active) WorldCapture.OnSwitch(op, self, value != 0);
            });
        }

        private static T Hook<T>(string engineFunction, T replacement) where T : Delegate
        {
            IntPtr address = IL2CPP.il2cpp_resolve_icall(engineFunction);
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException(engineFunction);
            INativeDetour detour = INativeDetour.CreateAndApply(address, replacement, out T original);
            hooked.Add(address);
            alive.Add(detour);
            alive.Add(replacement);
            alive.Add(original);
            return original;
        }

        /// <summary>Reads a string argument: a pointer to UTF-16 characters followed by their count.</summary>
        private static string Read(IntPtr span)
        {
            char* characters = *(char**)span;
            int length = *(int*)(span + IntPtr.Size);
            return characters == null ? string.Empty : new string(characters, 0, length);
        }
    }
}
