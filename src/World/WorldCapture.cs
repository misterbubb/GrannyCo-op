using System;
using System.Collections.Generic;
using GrannyCoop.Net;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace GrannyCoop.World
{
    public enum WorldOp : byte { SetActive, SetEnabled, SetKinematic, SetCarving, SetTag, SetName, Animate, Destroy,
        Spawn, Sound, PlayerSound }

    /// <summary>
    /// Records what the local player does to the house. While one of the game's interaction scripts runs inside a
    /// scope, every change it makes to a shared object is sent to the others, who replay it.
    /// </summary>
    public static class WorldCapture
    {
        private const float RepeatSeconds = 0.3f;

        // Short-lived objects that every machine creates for itself.
        private static readonly string[] LocalOnlyPrefabs =
            { "TempNav", "GrannyRagdoll", "GrannyFreezeDoll", "PlayerRagdoll" };

        private static readonly ByteWriter batch = new ByteWriter();
        private static readonly ByteWriter op = new ByteWriter();
        private static readonly Dictionary<(uint, WorldOp, byte), bool> knownSwitches =
            new Dictionary<(uint, WorldOp, byte), bool>();
        private static int scopeDepth;
        private static int muteDepth;
        private static readonly Dictionary<ComponentKey, (string, float)> lastAnimations =
            new Dictionary<ComponentKey, (string, float)>();

        public static bool Active => scopeDepth > 0 && muteDepth == 0;

        /// <summary>Set while a script creates objects that every machine creates for itself.</summary>
        public static bool SpawningTogether { get; set; }

        public static void Reset()
        {
            scopeDepth = 0;
            muteDepth = 0;
            batch.Clear();
            knownSwitches.Clear();
            lastAnimations.Clear();
            SpawningTogether = false;
        }

        public static void EnterScope()
        {
            if (Session.InGame) scopeDepth++;
        }

        public static void ExitScope()
        {
            if (scopeDepth > 0) scopeDepth--;
        }

        /// <summary>Runs something without sending its effects, such as replaying another player's action.</summary>
        public static void Muted(Action action)
        {
            muteDepth++;
            try
            {
                action();
            }
            finally
            {
                muteDepth--;
            }
        }

        /// <summary>Sends what was recorded this frame. Also closes scopes left open by a script error.</summary>
        public static void Flush()
        {
            scopeDepth = 0;
            if (batch.Length == 0) return;
            Session.Broadcast(Msg.WorldOps, batch);
            batch.Clear();
        }

        /// <summary>Remembers a value set by another player, so that changing it back later is noticed.</summary>
        public static void NoteSwitch(uint obj, WorldOp kind, byte component, bool value) =>
            knownSwitches[(obj, kind, component)] = value;

        /// <summary>
        /// The game has just reset things on every machine, so previously sent values no longer apply.
        /// </summary>
        public static void ForgetSwitches() => knownSwitches.Clear();

        internal static void OnSwitch(WorldOp kind, IntPtr self, bool value) => Guard(() =>
        {
            uint obj;
            byte component = 0;
            if (kind == WorldOp.SetActive)
            {
                if (!SceneIndex.TryGetKey(self, out obj)) return;
            }
            else
            {
                if (!SceneIndex.TryGetKey(self, out ComponentKey key)) return;
                obj = key.Object;
                component = key.Index;
            }

            // Scripts often set the same value every frame.
            if (knownSwitches.TryGetValue((obj, kind, component), out bool known) && known == value) return;
            knownSwitches[(obj, kind, component)] = value;
            Begin(kind, obj);
            if (kind != WorldOp.SetActive) op.Byte(component);
            End(op.Bool(value), $"{kind} {SceneIndex.Describe(obj)} = {value}");
        });

        internal static void OnText(WorldOp kind, IntPtr self, string text) => Guard(() =>
        {
            if (!SceneIndex.TryGetKey(self, out uint obj)) return;
            Begin(kind, obj);
            End(op.Text(text), $"{kind} {SceneIndex.Describe(obj)} = {text}");
        });

        internal static void OnAnimation(IntPtr self, string clip) => Guard(() =>
        {
            if (!SceneIndex.TryGetKey(self, out ComponentKey key)) return;
            // Holding the use key requests the same animation several frames in a row.
            float now = Time.unscaledTime;
            if (lastAnimations.TryGetValue(key, out (string Clip, float At) last) && last.Clip == clip
                && now - last.At < RepeatSeconds)
            {
                return;
            }
            lastAnimations[key] = (clip, now);
            Begin(WorldOp.Animate, key.Object);
            End(op.Byte(key.Index).Text(clip), $"Animate {SceneIndex.Describe(key.Object)}: {clip}");
        });

        internal static void OnDestroy(IntPtr self, float delay) => Guard(() =>
        {
            if (!SceneIndex.TryGetKey(self, out uint obj)) return;
            HeldItems.NoteLocalTake(obj);
            Begin(WorldOp.Destroy, obj);
            End(op.Float(delay), $"Destroy {SceneIndex.Describe(obj)}");
        });

        internal static void OnInstantiate(IntPtr original, IntPtr handle, Vector3 position, Quaternion rotation) =>
            Guard(() =>
        {
            if (!Prefabs.TryGetName(original, out string prefab) || Array.Exists(LocalOnlyPrefabs, prefab.StartsWith))
                return;
            IntPtr created = IL2CPP.il2cpp_gchandle_get_target(handle);
            if (created == IntPtr.Zero) return;
            UnityEngine.Object instance = new UnityEngine.Object(created);
            GameObject root = instance.TryCast<GameObject>() ?? instance.Cast<Component>().gameObject;

            uint key = SpawningTogether ? SceneIndex.NewCommonKey() : SceneIndex.NewSpawnKey(Session.Local.Id);
            SceneIndex.AddSpawned(key, root);
            PhysicsSync.AddSpawned(key, root);
            if (SpawningTogether) return;
            HeldItems.NoteDropped(root);
            Begin(WorldOp.Spawn, key);
            End(op.Text(prefab).Vector(position).Rotation(rotation), $"Spawn {prefab} as #{key:X}");
        });

        internal static void OnSound(IntPtr source, IntPtr clip, float volume) => Guard(() =>
        {
            if (!Sounds.TryGetName(clip, out string name)) return;
            if (SceneIndex.TryGetKey(source, out ComponentKey key))
            {
                Begin(WorldOp.Sound, key.Object);
                op.Byte(key.Index);
            }
            else
            {
                Begin(WorldOp.PlayerSound, 0);
            }
            End(op.Text(name).Float(volume), $"Sound {name}");
        });

        private static void Begin(WorldOp kind, uint obj) => op.Clear().Byte((byte)kind).UInt(obj);

        private static void End(ByteWriter finished, string description)
        {
            CoopLog.Trace("sent " + description);
            if (batch.Length + finished.Length > ReliableLink.MaxMessage - 16) FlushBatch();
            batch.Bytes(finished.Buffer, 0, finished.Length);
        }

        private static void FlushBatch()
        {
            Session.Broadcast(Msg.WorldOps, batch);
            batch.Clear();
        }

        /// <summary>These run inside engine calls, where an exception would crash the game.</summary>
        private static void Guard(Action record)
        {
            muteDepth++;
            try
            {
                record();
            }
            catch (Exception error)
            {
                CoopLog.Error($"Could not record a world change: {error}");
            }
            finally
            {
                muteDepth--;
            }
        }
    }
}
