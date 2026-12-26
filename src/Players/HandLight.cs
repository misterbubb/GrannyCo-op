using UnityEngine;

namespace GrannyCoop.Players
{
    public enum LightKind : byte { None, Lantern, Flashlight }

    /// <summary>
    /// The lantern or flashlight in a teammate's left hand, based on the full-size models that lie on the table at
    /// the start.
    /// </summary>
    internal sealed class HandLight
    {
        // Dimmer than the player's own lantern, because the light is very close to the skeleton.
        private const float LanternBrightness = 1.5f;
        private const float FlashlightGrip = 0.025f; // From the pivot back along the handle, in model units.

        private readonly float scale;
        private readonly Transform upperArm, forearm, hand, palm;
        private readonly GameObject lanternTemplate, flashlightTemplate;
        private readonly Vector3 lanternSize, flashlightSize;
        private GameObject model;
        private Light glow;

        /// <param name="scale">The size of the holder relative to a player in the house.</param>
        public HandLight(GameObject body, GameObject lantern, GameObject flashlight, float scale)
        {
            this.scale = scale;
            upperArm = Carried.Bone(body, "LeftArm");
            forearm = Carried.Bone(body, "LeftForeArm");
            hand = Carried.Bone(body, "LeftHand");
            palm = Carried.Bone(body, "LeftHand_end");
            lanternSize = lantern.transform.lossyScale * scale;
            flashlightSize = flashlight.transform.lossyScale * scale;
            lanternTemplate = Template(lantern, body.transform);
            flashlightTemplate = Template(flashlight, body.transform);
        }

        /// <summary>The originals are destroyed when the player picks them up, so hidden copies are kept.</summary>
        private static GameObject Template(GameObject original, Transform body)
        {
            GameObject template = Object.Instantiate(original);
            template.SetActive(false);
            template.transform.SetParent(body, false);
            return template;
        }

        public LightKind Kind { get; private set; }

        public void Show(LightKind kind)
        {
            Kind = kind;
            if (model != null) Object.Destroy(model);
            model = null;
            if (kind == LightKind.None) return;

            bool lantern = kind == LightKind.Lantern;
            model = lantern ? Carried.Copy(lanternTemplate, hand, lanternSize)
                : Carried.Copy(flashlightTemplate, hand, flashlightSize);
            string main = lantern ? "LyktaLight" : "Spot Light";
            foreach (Light light in model.GetComponentsInChildren<Light>(true))
            {
                if (light.name == main) glow = light;
                else light.enabled = false;
            }
            if (lantern) glow.shadows = LightShadows.None;
            glow.range *= scale;
            // The light shines through floors and would give everyone away to Granny.
            glow.enabled = !(SceneWatcher.InHouse && Versus.GrannyMode.IsGranny);
            CoopLog.Info(
                $"{hand.root.name} holds a {kind}: size {model.transform.lossyScale.x:F2}, light {glow.intensity:F1}, "
                + $"range {glow.range:F0}");
        }

        /// <summary>Raises the arm and places the light in the hand. Runs after the animation.</summary>
        public void Pose(Quaternion facing, Quaternion look)
        {
            if (model == null) return;
            bool lantern = Kind == LightKind.Lantern;
            Vector3 aim = lantern ? facing * new Vector3(0, -0.1f, 1).normalized : look * Vector3.forward;
            Carried.Point(upperArm, forearm, facing * new Vector3(0, -0.9f, 0.45f));
            Carried.Point(forearm, hand, aim);
            Carried.Point(hand, palm, aim);

            Vector3 grip = hand.position + aim * (Carried.PalmReach * scale);
            if (lantern)
            {
                // The pivot is the top of the ring, and the model points along its Z axis.
                model.transform.SetPositionAndRotation(grip, facing * Quaternion.Euler(-90, 0, 0));
                glow.intensity =
                    LanternBrightness * (1 + 0.08f * Mathf.Sin(Time.time * 7) + 0.06f * Mathf.Sin(Time.time * 17));
            }
            else
            {
                // The lens faces backwards along the Z axis.
                model.transform.SetPositionAndRotation(grip + aim * (FlashlightGrip * model.transform.lossyScale.z),
                    Quaternion.LookRotation(-aim, Vector3.up));
            }
        }
    }
}
