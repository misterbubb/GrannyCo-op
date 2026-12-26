using System.Collections.Generic;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.PostProcessing;

namespace GrannyCoop.Game
{
    /// <summary>
    /// Shows the house through a teammate's eyes, using the same game camera with its image effects, and copies of
    /// the first-person hands for what the teammate carries.
    /// </summary>
    internal sealed class WatchedView
    {
        /// <summary>
        /// A layer the game doesn't use. Hides the watched teammate's body, because the camera sits inside its head.
        /// </summary>
        public const int HiddenLayer = 3;

        private const float ViewDepth = 90;
        private const float HandTurnSpeed = 10; // Same as in the game.
        private const float ReachSpeed = 5;

        private static GameObject handsTemplate;

        private readonly GameObject holder;
        private readonly PostProcessingBehaviour effects;
        private readonly Transform hands;
        private readonly GameObject lantern, flashlight;
        private readonly List<(GameObject Copy, LightKind Kind)> lamps = new List<(GameObject, LightKind)>();
        private byte camera = GameCameras.None;
        private byte shownItem = HeldItems.None;
        private Transform itemModel;
        private Vector3 itemAtRest;
        private float reach;
        private bool started;

        public Camera View { get; }

        /// <summary>Copies the hands while the house loads, before the game changes them.</summary>
        public static void Build()
        {
            handsTemplate = Object.Instantiate(LocalPlayer.Hands);
            handsTemplate.SetActive(false);
            handsTemplate.name = "Watched hands";
            // These follow the local player's camera and mouse.
            Object.Destroy(handsTemplate.GetComponent<handObjectMoves>());
            Object.Destroy(handsTemplate.GetComponentInChildren<WeaponSway>(true));
        }

        public WatchedView()
        {
            holder = new GameObject("Spectator");
            View = holder.AddComponent<Camera>();
            effects = holder.AddComponent<PostProcessingBehaviour>();
            holder.AddComponent<AudioListener>();
            holder.transform.SetPositionAndRotation(LocalPlayer.View.transform.position,
                LocalPlayer.View.transform.rotation);

            hands = Object.Instantiate(handsTemplate).transform;
            Transform lights = hands.Find("LanternLightHand/HoldingLightSourcesAnimation");
            lantern = lights.Find("LanternHand").gameObject;
            flashlight = lights.Find("FlashlightHand").gameObject;
        }

        /// <summary>False once its scene is gone.</summary>
        public bool Exists => holder != null;

        public void Remove()
        {
            Object.Destroy(holder);
            Object.Destroy(hands.gameObject);
        }

        public void Follow(Puppet teammate, bool cut)
        {
            if (!teammate.Views.Advance(Time.unscaledDeltaTime, out ViewSample view)) return;
            if (view.Camera != camera || !started)
            {
                LookThrough(view.Camera);
                cut = true;
            }
            started = true;
            holder.transform.SetPositionAndRotation(view.Position, view.Rotation);
            foreach ((GameObject copy, LightKind kind) in lamps)
                copy.SetActive(kind == LightKind.None || kind == teammate.CarriedLight);

            // Hands are only visible while walking around, not in hiding places.
            hands.gameObject.SetActive(camera == GameCameras.Eyes);
            float turn = cut ? 1 : Time.deltaTime * HandTurnSpeed;
            hands.SetPositionAndRotation(view.Position, Quaternion.Slerp(hands.rotation, view.Rotation, turn));
            lantern.SetActive(teammate.CarriedLight == LightKind.Lantern);
            flashlight.SetActive(teammate.CarriedLight == LightKind.Flashlight);
            ShowItem(teammate.Item, teammate.IsOffering);
        }

        private void ShowItem(byte item, bool heldOut)
        {
            if (item != shownItem)
            {
                if (itemModel != null)
                {
                    itemModel.localPosition = itemAtRest;
                    itemModel.gameObject.SetActive(false);
                }
                shownItem = item;
                reach = 0;
                GameObject original = HeldItems.HandModel(item);
                itemModel = original == null ? null : hands.GetChild(original.transform.GetSiblingIndex());
                if (itemModel != null)
                {
                    itemAtRest = itemModel.localPosition;
                    itemModel.gameObject.SetActive(true);
                }
            }
            if (itemModel == null) return;
            reach = Mathf.MoveTowards(reach, heldOut ? 1 : 0, ReachSpeed * Time.deltaTime);
            itemModel.localPosition = itemAtRest + Giving.Stretch(reach);
        }

        /// <summary>Copies the settings and effects of one of the game's cameras.</summary>
        private void LookThrough(byte number)
        {
            Camera original = GameCameras.Find(number);
            if (original == null) return;
            camera = number;
            CoopLog.Info($"Watching through camera {number}: {original.name}");

            View.CopyFrom(original);
            View.cullingMask &= ~(1 << HiddenLayer);
            View.depth = ViewDepth;
            View.enabled = true;
            PostProcessingBehaviour look = original.GetComponent<PostProcessingBehaviour>();
            effects.profile = look == null ? null : look.profile;
            effects.enabled = look != null && look.enabled;

            foreach ((GameObject copy, LightKind _) in lamps) Object.Destroy(copy);
            lamps.Clear();
            Transform from = original.transform;
            Quaternion turnBack = Quaternion.Inverse(from.rotation);
            for (int i = 0; number != GameCameras.Eyes && i < from.childCount; i++)
            {
                // Each hiding place has its own lantern and flashlight. Show the one the player found.
                Transform lamp = from.GetChild(i);
                if (lamp.gameObject.GetComponentInChildren<Light>(true) == null) continue;
                LightKind kind = lamp.name.StartsWith("Flashlight") ? LightKind.Flashlight
                    : lamp.name.StartsWith("Lantern") || lamp.name.StartsWith("Lykta") ? LightKind.Lantern
                        : LightKind.None;
                if (kind == LightKind.None && !lamp.gameObject.activeSelf) continue;
                GameObject copy = Object.Instantiate(lamp.gameObject);
                copy.transform.localScale = lamp.lossyScale;
                copy.transform.SetParent(holder.transform, false);
                copy.transform.localPosition = turnBack * (lamp.position - from.position);
                copy.transform.localRotation = turnBack * lamp.rotation;
                lamps.Add((copy, kind));
            }
            if (number != GameCameras.Eyes)
            {
                CoopLog.Info(
                    $"It has {lamps.Count} lights: "
                    + $"{string.Join(", ", lamps.ConvertAll(lamp => $"{lamp.Copy.name} ({lamp.Kind})"))}");
            }
        }
    }
}
