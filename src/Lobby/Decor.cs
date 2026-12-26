using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// Decorates the lobby for the selected game theme, with the props and colours the game uses in the house. The
    /// players get matching hats.
    /// </summary>
    internal static class Decor
    {
        private const int Halloween = 1, Christmas = 2, Nightmare = 3;

        /// <summary>The colours of a theme for the moon, the porch lamp and the soft light from the camera.</summary>
        private readonly struct Mood
        {
            public readonly Color Moon, Door, Fill, Fog, Ambient;
            public readonly float MoonStrength;

            public Mood(Color moon, float moonStrength, Color door, Color fill, Color fog, Color ambient)
            {
                Moon = moon;
                MoonStrength = moonStrength;
                Door = door;
                Fill = fill;
                Fog = fog;
                Ambient = ambient;
            }
        }

        private static readonly Mood[] moods =
        {
            new Mood(new Color(0.65f, 0.75f, 1), 1, Color.white, Color.white, Color.black, Color.black),
            new Mood(new Color(1, 0.6f, 0.3f), 0.9f, new Color(1, 0.72f, 0.45f), new Color(1, 0.85f, 0.65f),
                new Color(0.05f, 0.024f, 0.008f), new Color(0.03f, 0.015f, 0.005f)),
            new Mood(new Color(0.8f, 0.9f, 1), 1.1f, new Color(1, 0.95f, 0.85f), Color.white,
                new Color(0.02f, 0.027f, 0.047f), new Color(0.03f, 0.035f, 0.05f)),
            new Mood(new Color(1, 0.2f, 0.2f), 1.3f, new Color(1, 0.25f, 0.2f), new Color(1, 0.4f, 0.35f),
                new Color(0.078f, 0.008f, 0.008f), new Color(0.09f, 0.008f, 0.008f)),
        };

        /// <summary>An animated decoration: a bat, the ghost or a rat.</summary>
        private sealed class Wanderer
        {
            public Transform Body;
            public Func<float, Vector3> Path;
        }

        private const float LightShare = 0.45f; // The house is much brighter than the forest.
        private const float SnowDepth = 0.03f;
        private const float SnowTile = 2.5f;

        private static readonly List<Wanderer> wanderers = new List<Wanderer>();
        private static readonly List<GameObject> placed = new List<GameObject>();
        private static Light moon, door, fill;
        private static GameObject ground;
        private static float doorStrength;

        /// <summary>The current theme, or -1 before the first one.</summary>
        public static int Current { get; private set; } = -1;

        /// <summary>A hat and how it fits on a skeleton's skull.</summary>
        internal sealed class HatFit
        {
            public GameObject Original;
            public float Size;          // Relative to the menu, which is a miniature.
            public Vector3 Offset;      // From the skull bone, in house scale.
            public Quaternion Rotation; // For a head that looks straight ahead.
        }

        /// <summary>The hat for this theme, or null.</summary>
        public static HatFit Hat
        {
            get
            {
                if (Current != Halloween && Current != Christmas) return null;
                foreach (gameThemeOptions menu in Resources.FindObjectsOfTypeAll<gameThemeOptions>())
                {
                    // The two characters wearing hats in the menu are not looking straight ahead, so the offsets are
                    // measured relative to their heads.
                    if (Current == Christmas)
                    {
                        GameObject santa = menu.SantahatTeddy;
                        return new HatFit { Original = santa, Size = 3.75f, Offset = new Vector3(0.02f, 0.325f, 0.03f),
                            Rotation = Quaternion.Euler(2, 0, -5) * santa.transform.localRotation };
                    }
                    GameObject witch = menu.WitchHat;
                    // This bone's up axis points out of Granny's face, and its left axis to the top of her head.
                    Transform head = witch.transform.parent;
                    Quaternion grannyLooks = Quaternion.LookRotation(head.up, -head.right);
                    return new HatFit { Original = witch, Size = 3.25f, Offset = new Vector3(0.03f, 0.375f, 0.03f),
                        Rotation = Quaternion.Euler(1, 0, 0) * Quaternion.Inverse(grannyLooks)
                        * witch.transform.rotation };
                }
                return null;
            }
        }

        public static void Prepare(Light moonLight, Light doorLight, Light fillLight, GameObject groundPlane)
        {
            moon = moonLight;
            door = doorLight;
            fill = fillLight;
            ground = groundPlane;
            doorStrength = door.intensity;
            Current = -1;
            placed.Clear();
            wanderers.Clear();
        }

        public static void Show(int theme)
        {
            SwitchLights(true);
            foreach (GameObject item in placed) if (item != null) Object.Destroy(item);
            placed.Clear();
            wanderers.Clear();
            Current = theme;

            Mood mood = moods[theme];
            moon.color = mood.Moon;
            moon.intensity = mood.MoonStrength;
            door.color = mood.Door;
            door.intensity = doorStrength;
            fill.color = mood.Fill;
            RenderSettings.fogColor = mood.Fog;
            RenderSettings.ambientLight = mood.Ambient;
            Forest.View.backgroundColor = mood.Fog;

            // One missing piece must not break the others.
            foreach (Action piece in PiecesOf(theme))
            {
                try
                {
                    piece();
                }
                catch (Exception error)
                {
                    CoopLog.Error($"A decoration could not be placed: {error}");
                }
            }
            LobbyRules.MatchMusic();
            CoopLog.Info($"The lobby shows theme {theme} with {placed.Count} decorations");
        }

        public static void Update()
        {
            float now = Time.time;
            foreach (Wanderer wanderer in wanderers)
            {
                if (wanderer.Body == null) continue;
                Vector3 here = wanderer.Path(now), ahead = wanderer.Path(now + 0.05f) - here;
                wanderer.Body.position = here;
                if (ahead.sqrMagnitude > 0) wanderer.Body.rotation = Quaternion.LookRotation(ahead);
            }
            if (Current != Nightmare) return;
            // A failing lamp: mostly a slight flicker, with a dropout now and then.
            float tremble = 0.85f + 0.15f * Mathf.Sin(now * 31) * Mathf.Sin(now * 7.3f);
            bool dropout = Mathf.Sin(now * 1.7f) * Mathf.Sin(now * 0.93f) > 0.86f && Mathf.Sin(now * 47) > 0;
            door.intensity = doorStrength * (dropout ? 0.15f : tremble);
        }

        /// <summary>
        /// Applies the theme's costume to a copy of the menu's Granny. The original wears the one of the local theme,
        /// which can differ from the host's.
        /// </summary>
        public static void Dress(Transform original, Transform copy)
        {
            foreach (gameThemeOptions menu in Resources.FindObjectsOfTypeAll<gameThemeOptions>())
            {
                foreach ((GameObject part, bool worn) in new[]
                {
                    (menu.WitchHat, Current == Halloween), (menu.WitchNose, Current == Halloween),
                        (menu.WitchBroom, Current == Halloween),
                    (menu.GrannyBat, Current != Halloween), (menu.SantaMask, Current == Christmas),
                })
                {
                    Transform same = part == null ? null : Counterpart(part.transform, original, copy);
                    if (same != null) same.gameObject.SetActive(worn);
                }
                Transform body = Counterpart(menu.GrannyBody.transform, original, copy);
                Texture2D look = Current == Halloween ? menu.halloweenTexture
                    : Current == Christmas ? menu.christmasTexture
                    : Current == Nightmare ? menu.nightmareTexture : menu.normalTexture;
                if (body != null && look != null) body.GetComponent<Renderer>().material.mainTexture = look;
                return;
            }
        }

        /// <summary>Finds the part of a copy that matches a part of the original.</summary>
        private static Transform Counterpart(Transform part, Transform original, Transform copy)
        {
            if (part == original) return copy;
            if (part.parent == null) return null;
            Transform parent = Counterpart(part.parent, original, copy);
            return parent == null ? null : parent.GetChild(part.GetSiblingIndex());
        }

        /// <summary>Switches the moon and the lamp off or on.</summary>
        public static void SwitchLights(bool on)
        {
            moon.enabled = on;
            door.enabled = on;
            fill.enabled = on;
        }

        /// <summary>Lights a group somewhere else like the one in front of the house.</summary>
        /// <param name="side">The side the light comes from.</param>
        /// <param name="feet">The middle of the group.</param>
        public static void LightFrom(Vector3 side, Vector3 feet)
        {
            Vector3 way = Forest.FillWay, flat = new Vector3(way.x, 0, way.z);
            way = -side * flat.magnitude + Vector3.up * way.y;
            Vector3 centre = feet + Vector3.up * 0.8f;
            fill.transform.SetPositionAndRotation(centre - way, Quaternion.LookRotation(way));
        }

        private static IEnumerable<Action> PiecesOf(int theme)
        {
            switch (theme)
            {
                case Halloween:
                    // The pumpkins face the camera. The light is inside, so it falls on the grass in front of them.
                    foreach ((float x, float z, float yaw, float size) in new[]
                    {
                        (15.95f, 70.15f, -20f, 1.1f), (16.25f, 70.4f, -35f, 0.8f), (13.95f, 70.15f, 0f, 0.9f),
                            (13.6f, 70.3f, 5f, 1.25f), (14.1f, 73.9f, -15f, 1.2f),
                    })
                    {
                        yield return () => Pumpkin(new Vector3(x, 0, z), yaw, size);
                    }
                    yield return () => Place(HouseModels.Decoration("Cauldron"), new Vector3(16.95f, 0, 70.6f), 0, 1);
                    for (int i = 0; i < 3; i++)
                    {
                        float phase = i * 2.1f, reach = 2.2f + i * 0.5f;
                        yield return () => Send(HouseModels.Decoration("Bat"), 2, now => new Vector3(
                            14.6f + Mathf.Cos(now * 0.9f + phase) * reach,
                                -0.05f + 0.25f * Mathf.Sin(now * 2.3f + phase * 2),
                                71.6f + Mathf.Sin(now * 0.9f + phase) * 1.7f));
                    }
                    yield return () => Send(HouseModels.Decoration("Ghost"), 1.2f, now => new Vector3(
                        14.5f + Mathf.Sin(now * 0.16f) * 7, -1.15f + 0.12f * Mathf.Sin(now * 0.9f),
                            70.2f + Mathf.Cos(now * 0.16f) * 0.9f));
                    break;

                case Christmas:
                    yield return SnowOnTheGround;
                    yield return Snowfall;
                    yield return () => Place(HouseModels.Decoration("Tree"), new Vector3(16.9f, 0, 70.5f), 0, 1);
                    yield return () =>
                        Place(HouseModels.Decoration("Present 1"), new Vector3(16.35f, 0, 71.1f), 20, 0.45f);
                    yield return () =>
                        Place(HouseModels.Decoration("Present 2"), new Vector3(17.3f, 0, 71.3f), -30, 1.3f);
                    yield return () =>
                        Place(HouseModels.Decoration("Present 3"), new Vector3(16.75f, 0, 71.4f), 60, 1.1f);
                    yield return () => Place(HouseModels.Decoration("Snowman"), new Vector3(12.6f, 0, 70.9f), 0, 0.9f);
                    break;

                case Nightmare:
                    yield return BloodOnThePorch;
                    for (int i = 0; i < 2; i++)
                    {
                        float phase = i * 2.6f;
                        yield return () => Rat(now => new Vector3(14.4f + Mathf.Sin(now * 0.45f + phase) * 3.4f, 0,
                            70.9f + Mathf.Cos(now * 0.45f + phase) * 0.45f));
                    }
                    break;
            }
        }

        private static void Pumpkin(Vector3 spot, float yaw, float size)
        {
            const float menuScale = 2.8f; // The menu's hallway is a miniature.
            foreach (gameThemeOptions menu in Resources.FindObjectsOfTypeAll<gameThemeOptions>())
            {
                GameObject pumpkin = Place(menu.Pumpkin, spot, 0, size * menuScale);
                pumpkin.transform.rotation = Quaternion.Euler(0, yaw, 0);
                Light glow = new GameObject("Glow").AddComponent<Light>();
                glow.transform.position = spot + new Vector3(0, Forest.OnGround(spot).y + 0.15f, 0.22f);
                glow.type = LightType.Point;
                glow.color = new Color(1, 0.48f, 0.1f);
                glow.intensity = 2.2f;
                glow.renderMode = LightRenderMode.ForcePixel; // Otherwise the engine drops such a small light.
                glow.range = 1.3f;
                placed.Add(glow.gameObject);
                return;
            }
        }

        private static void SnowOnTheGround()
        {
            Material snow = HouseModels.Decoration("Snow").GetComponentInChildren<Renderer>(true).sharedMaterial;
            // The large flat plane of the intro's ground fog also works for the snow.
            GameObject cover = Object.Instantiate(ground);
            Renderer surface = cover.GetComponent<Renderer>();
            Vector3 size = surface.bounds.size;
            surface.material = snow;
            surface.material.mainTextureScale = new Vector2(size.x, size.z) / SnowTile;
            cover.transform.position =
                new Vector3(cover.transform.position.x, Forest.GroundLevel + SnowDepth, cover.transform.position.z);
            cover.SetActive(true);
            placed.Add(cover);
        }

        private static void Snowfall()
        {
            GameObject fall = Copy(HouseModels.Decoration("Snowfall"), 1.5f);
            fall.transform.position = new Vector3(14.5f, 2.6f, 72.5f);
            foreach (ParticleSystem flakes in fall.GetComponentsInChildren<ParticleSystem>(true))
            {
                // The game limits this to 50 particles, which is not enough here.
                ParticleSettings.FlakesPerSecond(flakes, 130);
                ParticleSettings.MostAtOnce(flakes, 1600);
                ParticleSettings.Gravity(flakes, 0);
                flakes.main.startSpeedMultiplier = 3;
                fall.SetActive(true);
                flakes.Simulate(12, true, true); // Start with snow already in the air.
                flakes.Play(true);
            }
        }

        private static void BloodOnThePorch()
        {
            GameObject blood = Copy(HouseModels.Decoration("Blood"), 0.73f);
            blood.SetActive(true);
            blood.transform.position += new Vector3(14.85f, -0.39f, 69.42f) - BoundsOf(blood).center;
        }

        private static void Rat(Func<float, Vector3> path)
        {
            GameObject rat = Send(HouseModels.Decoration("Rat"), 1.4f, now => Forest.OnGround(path(now)));
            foreach (LODGroup detail in rat.GetComponentsInChildren<LODGroup>(true)) detail.ForceLOD(0);
            rat.GetComponentInChildren<Animator>(true).Play("Run");
        }

        /// <summary>Places an object on the ground, centred on the spot.</summary>
        private static GameObject Place(GameObject original, Vector3 spot, float yaw, float size)
        {
            GameObject item = Copy(original, size);
            item.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * item.transform.rotation;
            item.SetActive(true);
            Bounds bounds = BoundsOf(item);
            item.transform.position += Forest.OnGround(spot) - new Vector3(bounds.center.x, bounds.min.y,
                bounds.center.z);
            return item;
        }

        private static GameObject Send(GameObject original, float size, Func<float, Vector3> path)
        {
            GameObject item = Copy(original, size);
            item.SetActive(true);
            wanderers.Add(new Wanderer { Body = item.transform, Path = path });
            return item;
        }

        /// <summary>Makes a copy for display only.</summary>
        private static GameObject Copy(GameObject original, float size)
        {
            if (original == null) throw new InvalidOperationException("The game has no model for it");
            float scale = Forest.Scale * size;
            GameObject copy = Object.Instantiate(original);
            placed.Add(copy);
            copy.SetActive(false);
            copy.transform.localScale = original.transform.lossyScale * scale;
            // Destroyed immediately, because the scripts would otherwise wake up this frame.
            foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                Object.DestroyImmediate(script);
            foreach (NavMeshAgent agent in copy.GetComponentsInChildren<NavMeshAgent>(true))
                Object.DestroyImmediate(agent);
            foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
            foreach (AudioSource sound in copy.GetComponentsInChildren<AudioSource>(true)) sound.enabled = false;
            foreach (Light light in copy.GetComponentsInChildren<Light>(true))
            {
                light.range *= scale;
                light.intensity *= LightShare;
                light.shadows = LightShadows.None;
                light.renderMode = LightRenderMode.ForcePixel;
            }
            foreach (ParticleSystem particles in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSettings.ScaleWithObject(particles);
            }
            return copy;
        }

        private static Bounds BoundsOf(GameObject item)
        {
            Bounds bounds = new Bounds(item.transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer part in item.GetComponentsInChildren<Renderer>(false))
            {
                if (!part.enabled || part.TryCast<ParticleSystemRenderer>() != null) continue;
                if (any) bounds.Encapsulate(part.bounds);
                else bounds = part.bounds;
                any = true;
            }
            return bounds;
        }
    }
}
