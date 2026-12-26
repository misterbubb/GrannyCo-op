using System;
using System.Collections.Generic;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// Prefabs loaded with the house scene, by name. Scene.IsValid always returns true in this game, so anything that
    /// is not part of the scene hierarchy counts as a prefab.
    /// </summary>
    public static class Prefabs
    {
        private static readonly Dictionary<string, GameObject> byName = new Dictionary<string, GameObject>();
        private static readonly Dictionary<IntPtr, string> byPointer = new Dictionary<IntPtr, string>();

        public static void Build()
        {
            byName.Clear();
            byPointer.Clear();
            foreach (Transform transform in Resources.FindObjectsOfTypeAll<Transform>())
            {
                GameObject root = transform.gameObject;
                if (transform.parent != null || SceneIndex.Contains(root) || !byName.TryAdd(root.name, root)) continue;
                // Scripts reference either the object itself or one of its components.
                byPointer[root.m_CachedPtr] = root.name;
                foreach (Component component in root.GetComponents<Component>())
                    if (component != null) byPointer[component.m_CachedPtr] = root.name;
            }
            CoopLog.Info($"Found {byName.Count} prefabs");
        }

        public static bool TryGetName(IntPtr engineObject, out string name) =>
            byPointer.TryGetValue(engineObject, out name);

        public static GameObject Find(string name) => byName.TryGetValue(name, out GameObject prefab) ? prefab : null;
    }

    /// <summary>Audio clips loaded with the house scene, by name.</summary>
    public static class Sounds
    {
        private static readonly Dictionary<string, AudioClip> byName = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<IntPtr, string> byPointer = new Dictionary<IntPtr, string>();

        public static void Build()
        {
            byName.Clear();
            byPointer.Clear();
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                byName.TryAdd(clip.name, clip);
                byPointer[clip.m_CachedPtr] = clip.name;
            }
        }

        public static bool TryGetName(IntPtr engineObject, out string name) =>
            byPointer.TryGetValue(engineObject, out name);

        public static AudioClip Find(string name) => byName.TryGetValue(name, out AudioClip clip) ? clip : null;
    }
}
