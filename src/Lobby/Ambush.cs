using GrannyCoop.UI;
using GrannyCoop.Versus;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.PostProcessing;
using UnityEngine.UI;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// The transition from the lobby into the house, based on the end of the game's intro: the view swings round,
    /// Granny stands right behind, strikes, and the next thing the players see is a bed.
    /// </summary>
    internal static class Ambush
    {
        // Seconds from the start.
        private const float MusicGone = 0.9f;
        private const float LightsOut = 0.95f;
        private const float TurnStart = 1.05f;
        private const float ScareAt = 1.2f;
        private const float TurnEnd = 1.5f;
        private const float SwingAt = 2.3f;
        private const float BlowAt = SwingAt + 0.9f;
        private const float DarkStart = BlowAt + 1.0f;
        private const float DarkEnd = DarkStart + 0.45f;
        private const float End = DarkEnd + 0.35f;

        private static readonly (float Off, float On)[] flickers = { (0.3f, 0.38f), (0.55f, 0.68f) };

        private const float GrannyDistance = 0.88f;
        private const float EyeHeight = 1.3f;
        private const float FocusOnGroup = 5.4f;

        // The fall, taken from the intro: seconds after the blow, drop, and rotation relative to the last look at
        // Granny.
        private static readonly (float Time, float Drop, Quaternion Turn)[] fall =
        {
            (-0.2f, 0, Quaternion.identity),
            (-0.1f, 0.04f, new Quaternion(0.0046f, -0.0607f, -0.0002f, 0.9981f)),
            (0.1f, 0.12f, new Quaternion(-0.1121f, 0.1529f, -0.0581f, 0.9801f)),
            (0.3f, 0.21f, new Quaternion(-0.4621f, 0.4370f, -0.0791f, 0.7676f)),
            (0.5f, 0.25f, new Quaternion(-0.6987f, 0.3678f, -0.1353f, 0.5985f)),
            (0.7f, 0.42f, new Quaternion(-0.7439f, 0.4312f, -0.1592f, 0.4852f)),
            (0.9f, 1.08f, new Quaternion(-0.5774f, 0.5357f, -0.4695f, 0.3991f)),
            (1.1f, 1.20f, new Quaternion(-0.6227f, 0.4857f, -0.4053f, 0.4605f)),
        };

        private static AudioClip scare, blow;
        private static AudioMixerGroup mixer;
        private static Light torch;
        private static Image blood;
        private static PostProcessingProfile effects;

        private static GameObject granny;
        private static bool fromGranny;
        private static AudioSource voice, music;
        private static float musicVolume, before;
        private static Vector3 start, end;
        private static Quaternion startLook, endLook;

        /// <param name="intro">The intro script. It never runs here, but holds all references needed.</param>
        /// <param name="cover">The canvas that also darkens the screen.</param>
        public static void Prepare(playerWalkForest intro, Camera view, Transform cover)
        {
            scare = intro.jumpScareSound;
            blow = intro.GrannyHit;
            effects = intro.PlayerInForest;
            mixer = intro.GetComponent<AudioSource>().outputAudioMixerGroup;

            Light original = intro.gameObject.GetComponentInChildren<Light>(true);
            torch = new GameObject("Torch").AddComponent<Light>();
            torch.transform.SetParent(view.transform, false);
            torch.type = LightType.Spot;
            torch.color = original.color;
            torch.intensity = original.intensity;
            torch.range = original.range;
            torch.spotAngle = original.spotAngle;
            torch.renderMode = LightRenderMode.ForcePixel;
            torch.enabled = false;

            Image source = intro.bloodScreenHolder.GetComponent<Image>();
            blood = Style.CreateImage(cover, source.sprite);
            Style.Stretch(blood.rectTransform);
            blood.color = source.color;
            blood.transform.SetAsFirstSibling(); // Keep it behind the fade.
            blood.enabled = false;
            Focus(FocusOnGroup);
        }

        public static void Begin(Camera view)
        {
            before = 0;
            fromGranny = GrannyMode.IsGranny;
            start = view.transform.position;
            startLook = view.transform.rotation;
            Vector3 back = view.transform.forward;
            back.y = 0;
            back = -back.normalized;
            endLook = Quaternion.LookRotation(back);
            Vector3 feet = Forest.OnGround(start + back * GrannyDistance);
            end = new Vector3(start.x, feet.y + EyeHeight, start.z);

            granny = Visitor.Summon(feet, Quaternion.LookRotation(-back));
            if (fromGranny) GrannyAmbush.Begin(view, granny, feet, back, GrannyDistance);
            granny?.SetActive(false);
            voice = view.gameObject.AddComponent<AudioSource>();
            voice.outputAudioMixerGroup = mixer;
            foreach (stopMusik player in Resources.FindObjectsOfTypeAll<stopMusik>())
                music = player.GetComponent<AudioSource>();
            musicVolume = music == null ? 0 : music.volume;
            CoopLog.Info(
                "Granny is behind the players at "
                + $"{feet}{(granny == null ? ", BUT SHE COULD NOT BE CREATED" : string.Empty)}");
        }

        /// <summary>
        /// Plays the scene at a point in time. Returns how dark the screen should be, and true once it is over.
        /// </summary>
        public static bool Play(float time, Transform view, out float darkness)
        {
            if (music != null) music.volume = musicVolume * Mathf.Clamp01(1 - time / MusicGone);

            // The lamp goes out, leaving only the flashlight.
            bool lit = time < LightsOut;
            // The player Granny's view is still fading in during the second flicker.
            foreach ((float off, float on) in flickers)
                if (time >= off && time < on && !(fromGranny && off > flickers[0].Off)) lit = false;
            Decor.SwitchLights(lit || time >= ScareAt);
            if (Passes(flickers[0].Off, time))
            {
                TakeGrannyOut();
                if (fromGranny)
                {
                    GrannyAmbush.Arrive(time);
                    Focus(GrannyDistance);
                }
            }

            if (Passes(TurnStart, time))
            {
                granny?.SetActive(true);
                Focus(GrannyDistance);
            }
            if (Passes(ScareAt, time) && !fromGranny) voice.PlayOneShot(scare);
            if (Passes(SwingAt, time))
            {
                Animation body = granny?.GetComponent<Animation>();
                if (body != null) body.CrossFade("Hit");
                voice.PlayOneShot(blow);
            }
            float part = Mathf.Clamp01((time - TurnStart) / (TurnEnd - TurnStart)),
                eased = part * part * (3 - 2 * part);
            darkness = Mathf.InverseLerp(DarkStart, DarkEnd, time);
            if (fromGranny)
            {
                GrannyAmbush.Play(before, time, eased, BlowAt + fall[0].Time);
                darkness = Mathf.Max(darkness, GrannyAmbush.Blink(time, flickers[0].Off, flickers[0].On));
                before = time;
                return time >= End;
            }

            torch.enabled = time >= ScareAt;
            if (Passes(BlowAt, time)) blood.enabled = true;
            if (time >= DarkEnd) blood.enabled = false; // It would otherwise show on top of the loading screen.
            before = time;

            // Turn through the side, because the shortest way is ambiguous near 180 degrees.
            Quaternion side = Quaternion.AngleAxis(90, Vector3.up) * endLook;
            Quaternion look = eased < 0.5f ? Quaternion.Slerp(startLook, side, eased * 2)
                : Quaternion.Slerp(side, endLook, eased * 2 - 1);
            Quaternion tremble = part < 1 ? Quaternion.identity
                : Quaternion.Euler(Mathf.Sin(time * 11) * 0.5f, Mathf.Sin(time * 7.3f) * 0.6f,
                Mathf.Sin(time * 5.1f) * 0.9f);
            Fall(time - BlowAt, out float drop, out Quaternion turn);
            view.position = Vector3.Lerp(start, end, eased) + Vector3.down * drop;
            view.rotation = look * tremble * turn;
            return time >= End;
        }

        /// <summary>The lamp flickers, and one player of the group is gone when it comes back.</summary>
        private static void TakeGrannyOut()
        {
            foreach (Guest guest in CoopMenu.Guests)
                if (GrannyMode.IsOn && guest.Player?.Id == GrannyMode.GrannyId) guest.Hide();
        }

        public static void LateUpdate()
        {
            if (fromGranny) GrannyAmbush.LateUpdate();
        }

        private static bool Passes(float moment, float time) => before < moment && time >= moment;

        private static void Fall(float time, out float drop, out Quaternion turn)
        {
            int next = 1;
            while (next < fall.Length - 1 && time > fall[next].Time) next++;
            float part = Mathf.InverseLerp(fall[next - 1].Time, fall[next].Time, time);
            drop = Mathf.Lerp(fall[next - 1].Drop, fall[next].Drop, part);
            turn = Quaternion.Slerp(fall[next - 1].Turn, fall[next].Turn, part);
        }

        /// <summary>The intro's depth of field, if the player has image effects on.</summary>
        private static void Focus(float distance)
        {
            DepthOfFieldModel.Settings settings = effects.depthOfField.settings;
            settings.focusDistance = distance;
            effects.depthOfField.settings = settings;
        }
    }
}
