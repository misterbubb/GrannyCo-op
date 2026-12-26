using System.Collections.Generic;
using GrannyCoop.Players;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityStandardAssets.Characters.FirstPerson;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// The skeleton, light sources and decorations for the lobby. They only exist in the house scene, so it is loaded
    /// once behind the splash screen and unloaded before anything in it runs.
    /// </summary>
    internal static class HouseModels
    {
        private static readonly Dictionary<string, GameObject> decorations = new Dictionary<string, GameObject>();
        private static bool loading;

        public static GameObject Skeleton { get; private set; }
        public static GameObject Lantern { get; private set; }
        public static GameObject Flashlight { get; private set; }

        /// <summary>The game's ragdoll for a caught player, without its camera and scripts.</summary>
        public static GameObject Ragdoll { get; private set; }

        public static bool AreReady => Skeleton != null && Lantern != null && Flashlight != null && Ragdoll != null;

        /// <summary>Returns a decoration by its short name, or null if it was not found.</summary>
        public static GameObject Decoration(string name) =>
            decorations.TryGetValue(name, out GameObject found) ? found : null;

        public static void Fetch()
        {
            if (AreReady || loading) return;
            loading = true;
            SceneManager.LoadSceneAsync(SceneWatcher.HouseScene, LoadSceneMode.Additive);
        }

        /// <summary>Called when the house has loaded behind another scene.</summary>
        public static void Take(Scene house)
        {
            loading = false;
            startNewDay day = null;
            foreach (GameObject root in house.GetRootGameObjects())
            {
                root.SetActive(false);
                day = root.GetComponent<startNewDay>() ?? day;
                if (root.GetComponent<SkeletonWanderer>() != null) Skeleton = Keep(root);
                if (root.GetComponent<GhostFlight>() != null) decorations["Ghost"] = Keep(root);
            }
            if (day != null)
            {
                Lantern = Keep(day.LanternTable);
                Flashlight = Keep(day.FlashligtTable);
                Ragdoll = Keep(
                    CopyRagdoll(day.Player.GetComponent<FirstPersonController_Egen>().playerRagdoll.gameObject));

                Transform cauldron = day.Halloween.transform.Find("All Kittlar/Kittel"),
                    fire = day.Halloween.transform.Find("All Kittlar/FireComplex");
                if (cauldron != null && fire != null) fire.SetParent(cauldron, true);
                Take("Cauldron", day.Halloween, "All Kittlar/Kittel");
                Take("Bat", day.Halloween, "All Bats/A Bat For Halloween");
                Take("Tree", day.Christmas, "Christmas_Tree");
                Take("Snowman", day.Christmas, "SnowMan");
                Take("Present 1", day.Christmas, "Paket_Santa");
                Take("Present 2", day.Christmas, "Paket_Ball");
                Take("Present 3", day.Christmas, "Paket_Bomb");
                Take("Snowfall", day.Christmas, "Falling_Snow");
                Take("Snow", day.Christmas, "BackyardSnow/Backyard_Snow4");
                Take("Blood", day.bloodHanging, "BloodSlime (1)");
                Take("Rat", day.rats, "Rat1");
            }
            SceneManager.UnloadSceneAsync(house);
            CoopLog.Info(
                $"Took the models for the lobby: {(AreReady ? "skeleton and lights" : "SOMETHING IS MISSING")}, and "
                + $"{decorations.Count} decorations");
        }

        private static void Take(string name, GameObject from, string path)
        {
            Transform found = from.transform.Find(path);
            if (found == null)
            {
                CoopLog.Warn($"The house has no {path}");
                return;
            }
            found.SetParent(null, true);
            decorations[name] = Keep(found.gameObject);
        }

        private static GameObject CopyRagdoll(GameObject original)
        {
            original.SetActive(false); // Otherwise the copy would start to fall and its camera would take over.
            GameObject copy = Object.Instantiate(original);
            original.SetActive(true);
            // Removes the camera and everything on it.
            Object.DestroyImmediate(Carried.Bone(copy, "PlayerEyes").gameObject);
            foreach (destroyObjects script in copy.GetComponentsInChildren<destroyObjects>(true))
                Object.DestroyImmediate(script);
            // Pushes away from the local player.
            foreach (adForceToBody script in copy.GetComponentsInChildren<adForceToBody>(true))
                Object.DestroyImmediate(script);
            return copy;
        }

        private static GameObject Keep(GameObject model)
        {
            model.SetActive(false);
            Object.DontDestroyOnLoad(model);
            return model;
        }
    }
}
