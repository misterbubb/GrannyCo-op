using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GrannyCoop.World
{
    /// <summary>A component on a shared object: the object's key and the component's position on it.</summary>
    public readonly struct ComponentKey
    {
        public readonly uint Object;
        public readonly byte Index;

        public ComponentKey(uint obj, byte index)
        {
            Object = obj;
            Index = index;
        }
    }

    /// <summary>
    /// Gives every object in the house a key that is the same on every machine. The scene loads in the same order
    /// everywhere, so the position in the hierarchy is enough. Objects created during play get their key from the
    /// machine that created them.
    /// </summary>
    public static class SceneIndex
    {
        private const uint SpawnedBit = 0x80000000;
        private const uint CommonOwner = 7;

        // Objects that belong to the local player's view. Granny has her own sync.
        private static readonly string[] PersonalRoots =
        {
            "Player", "PlayerInBed", "HandHoldObjects", "GameController", "BackgroundNoise", "PlaceButtonParent",
                "ShootGunButtonParent",
            "OHCrouchButtonParent", "OptionButtonParent", "optionMenu", "AllhidePictures", "InGameOptionMenuHolder",
            "EventSystem", "GrannyParent", "BeartrapFunction", "GameOverScenes", "EscapeSpiderCellarScene",
        };

        // Blocks the back window while this player climbs through it. It must stay open for the others.
        private const string WindowBlocker = "WindowHoleInCollider";

        private static readonly Dictionary<uint, GameObject> objects = new Dictionary<uint, GameObject>();
        private static readonly Dictionary<IntPtr, uint> objectByPointer = new Dictionary<IntPtr, uint>();
        private static readonly Dictionary<IntPtr, ComponentKey> componentByPointer =
            new Dictionary<IntPtr, ComponentKey>();
        private static readonly HashSet<IntPtr> scenePointers = new HashSet<IntPtr>();
        private static readonly Dictionary<string, List<Component>> scripts = new Dictionary<string, List<Component>>();
        private static uint nextSpawn, nextCommon;

        public static IEnumerable<KeyValuePair<uint, GameObject>> Objects => objects;

        public static void Build(Scene scene)
        {
            Clear();
            uint key = 0;
            foreach (GameObject root in scene.GetRootGameObjects()) AddTree(root.transform, false, ref key);
            foreach (GameObject item in objects.Values) scenePointers.Add(item.m_CachedPtr);
            CoopLog.Info($"Indexed {key} objects and {componentByPointer.Count} components in {scene.name}");
        }

        public static void Clear()
        {
            objects.Clear();
            objectByPointer.Clear();
            componentByPointer.Clear();
            scripts.Clear();
            scenePointers.Clear();
            nextSpawn = 0;
            nextCommon = 0;
        }

        /// <summary>Every script of a type that was in the scene when it loaded, active or not.</summary>
        public static List<T> Scripts<T>() where T : Component
        {
            List<T> result = new List<T>();
            if (scripts.TryGetValue(typeof(T).Name, out List<Component> found))
                foreach (Component component in found) result.Add(component.Cast<T>());
            return result;
        }

        public static T Script<T>() where T : Component
        {
            List<T> found = Scripts<T>();
            if (found.Count == 0) throw new InvalidOperationException($"{typeof(T).Name} is not in this scene");
            return found[0];
        }

        public static GameObject Find(uint key) =>
            objects.TryGetValue(key, out GameObject found) && found != null ? found : null;

        public static Component Find(ComponentKey key)
        {
            GameObject owner = Find(key.Object);
            if (owner == null) return null;
            Il2CppArrayBase<Component> components = owner.GetComponents<Component>();
            return key.Index < components.Length ? components[key.Index] : null;
        }

        /// <summary>True for every object that was in the house when it loaded, including personal ones.</summary>
        public static bool Contains(GameObject item) => scenePointers.Contains(item.m_CachedPtr);

        /// <summary>Finds a shared object by its native pointer. Fails for personal and unknown objects.</summary>
        public static bool TryGetKey(IntPtr engineObject, out uint key)
        {
            // The engine can reuse the address of a destroyed object, so make sure it is still the same one.
            return objectByPointer.TryGetValue(engineObject, out key) && objects[key].m_CachedPtr == engineObject;
        }

        public static bool TryGetKey(IntPtr engineComponent, out ComponentKey key)
        {
            return componentByPointer.TryGetValue(engineComponent, out key)
                && objects[key.Object].m_CachedPtr != IntPtr.Zero;
        }

        public static uint NewSpawnKey(byte player) => SpawnedBit | (uint)player << 28 | (nextSpawn++ & 0xFFFFF) << 8;

        /// <summary>
        /// A key for an object that every machine creates at the same point, such as the teddy on a new day.
        /// </summary>
        public static uint NewCommonKey() => SpawnedBit | CommonOwner << 28 | nextCommon++ << 8;

        /// <summary>The player who created an object during play, or the host if every machine did.</summary>
        public static byte Creator(uint key) =>
            (key >> 28 & 7) is var creator && creator == CommonOwner ? Net.Session.HostId : (byte)creator;

        /// <summary>Registers an object created during play, together with its children.</summary>
        public static void AddSpawned(uint key, GameObject root) => AddTree(root.transform, false, ref key);

        public static string Describe(uint key)
        {
            GameObject found = Find(key);
            return found == null ? $"#{key:X} (gone)" : $"#{key:X} {found.name}";
        }

        private static void AddTree(Transform transform, bool personal, ref uint key)
        {
            GameObject item = transform.gameObject;
            uint own = key++;
            personal = personal || IsPersonal(transform);
            objects[own] = item;
            if (!personal) objectByPointer[item.m_CachedPtr] = own;

            Il2CppArrayBase<Component> components = item.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null) continue;
                if (!personal) componentByPointer[component.m_CachedPtr] = new ComponentKey(own, (byte)i);
                string type =
                    Marshal.PtrToStringUTF8(
                    IL2CPP.il2cpp_class_get_name(IL2CPP.il2cpp_object_get_class(component.Pointer)));
                if (!scripts.TryGetValue(type, out List<Component> sameType))
                    scripts[type] = sameType = new List<Component>();
                sameType.Add(component);
            }

            for (int i = 0; i < transform.childCount; i++) AddTree(transform.GetChild(i), personal, ref key);
        }

        private static bool IsPersonal(Transform transform)
        {
            if (transform.name == WindowBlocker || transform.TryCast<RectTransform>() != null
                || transform.GetComponent<Camera>() != null)
            {
                return true;
            }
            return transform.parent == null && Array.IndexOf(PersonalRoots, transform.name) >= 0;
        }
    }
}
