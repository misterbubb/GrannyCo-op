using GrannyCoop.Game;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// The game over scenes from Granny's point of view. The original scenes play as usual, while a second camera
    /// sits in Granny's head and a skeleton takes the place of the victim.
    /// </summary>
    internal static class GrannyEnding
    {
        private enum Scene { None, Attic, Guillotine, Garage, Cellar }

        private const float TurnSpeed = 4;
        private const float SteepestLook = 68;

        // Camera offset for the head bone, whose axes point down the neck and out of the face.
        private const float EyesAbove = 0.35f, EyesInFront = 0.22f;

        // In the cellar scene she only appears for the final blow, so she walks up before that.
        private const float WalkUp = 6, WalkSeconds = 7.2f, StepsPerSecond = 1.7f;

        private static Scene scene;
        private static playerDead endings;
        private static Transform head, victimEyes;
        private static GameObject holder;
        private static byte victim;
        private static float edgeHeight, lyingSince;
        private static bool turned;
        private static Animation swinging;

        public static void Build()
        {
            scene = Scene.None;
            victim = GrannyMode.Nobody;
            endings = SceneIndex.Script<playerDead>();
        }

        /// <summary>The scene uses the last player she caught.</summary>
        public static void Remember(byte player) => victim = player;

        public static void Update()
        {
            if (scene != Scene.None || !Round.IsGameOver) return;
            Scene playing =
                endings.GameOverScene4.activeInHierarchy ? Scene.Attic : endings.endSceneRunning2 ? Scene.Guillotine
                : endings.endSceneRunning3 ? Scene.Garage : endings.endSceneRunning ? Scene.Cellar : Scene.None;
            if (playing != Scene.None) Begin(playing);
        }

        private static void Begin(Scene playing)
        {
            scene = playing;
            turned = false;
            swinging = null;
            lyingSince = -1;
            GameObject stage = playing == Scene.Attic ? endings.GameOverScene4
                : playing == Scene.Guillotine ? endings.endScene2
                : playing == Scene.Garage ? endings.PlayerendScene3 : endings.cam1;
            GameObject granny = playing == Scene.Garage ? endings.grannyInCar
                : playing == Scene.Cellar ? SceneIndex.Script<EnemyAIGranny>().animationHolder : stage;
            victimEyes = stage.GetComponentInChildren<Camera>(true).transform;
            head = Carried.Bone(granny, "Bip01 Head");
            edgeHeight = victimEyes.position.y;
            if (PlayerSync.PuppetOf(victim) == null)
            {
                foreach (Net.Player player in Net.Session.Players)
                    if (PlayerSync.PuppetOf(player.Id) != null) victim = player.Id;
            }
            if (playing == Scene.Cellar)
            {
                // The game leaves her standing at the top. Here she is the one who pushes the player.
                Animation body = granny.GetComponent<Animation>();
                body["Hit"].speed = 1.25f;
                body["Hit"].time = 0.2f;
                body.CrossFade("Hit", 0.05f);
                swinging = body;
            }

            holder = GrannyPlayer.CreateView("Granny's view of the ending").gameObject;
            GrannyPlayer.Cover(null);
            CoopLog.Info(
                $"Game over scene {playing} through Granny's eyes, with {Net.Session.Find(victim)?.Name}. Her head is "
                + $"at {head.position}, theirs at {victimEyes.position}");
        }

        public static void LateUpdate()
        {
            if (scene == Scene.None) return;
            if (scene == Scene.Cellar && lyingSince < 0 && endings.cam2.activeInHierarchy)
            {
                // After the fall the victim lies on the cellar floor.
                lyingSince = Time.time;
                victimEyes = endings.cam2.transform;
                head = Carried.Bone(endings.grannyOverPlayer, "Bip01 Head");
                turned = false;
            }
            if (swinging != null && !swinging.IsPlaying("Hit"))
            {
                swinging.CrossFade("idle", 0.3f);
                swinging = null;
            }
            ShowVictim();
            LookOut();
            if (!endings.gameOverText.activeInHierarchy) return;
            // For Granny this is a win.
            endings.gameOverText.SetActive(false);
            GrannyPlayer.Cover("Nobody got out");
        }

        private static void ShowVictim()
        {
            Puppet puppet = PlayerSync.PuppetOf(victim);
            if (puppet == null) return;
            Vector3 eyes = victimEyes.position, along = Vector3.up, chest = Vector3.left;
            float ground = GroundBelow(eyes);
            switch (scene)
            {
                case Scene.Attic:
                    // Stands on the edge until the push, then the body follows the camera.
                    along = Vector3.Slerp(Vector3.up, victimEyes.up, (edgeHeight - eyes.y - 0.2f) / 3);
                    ground = float.NegativeInfinity;
                    break;
                case Scene.Guillotine:
                    along = new Vector3(0.74f, 0, 0.67f); // The direction of the machine in the yard.
                    chest = Vector3.down;
                    ground = float.NegativeInfinity;
                    break;
                case Scene.Cellar when lyingSince >= 0:
                    along = new Vector3(0.95f, 0, 0.3f);
                    chest = Vector3.up;
                    break;
                case Scene.Cellar:
                    along = victimEyes.up;
                    chest = victimEyes.forward;
                    break;
            }
            puppet.Stage(eyes, along, chest, victimEyes.forward, ground);
        }

        private static float GroundBelow(Vector3 place) =>
            Physics.Raycast(place, Vector3.down, out RaycastHit hit, 12, 1, QueryTriggerInteraction.Ignore)
                ? hit.point.y : place.y - Puppet.EyeHeight;

        private static void LookOut()
        {
            Transform view = holder.transform;
            Vector3 eyes = head.position - head.right * EyesAbove + head.up * EyesInFront;
            head.localScale = Vector3.one * 0.001f; // Hide the head, because the camera sits inside it.
            if (scene == Scene.Cellar && lyingSince >= 0 && !endings.grannyOverPlayer.activeInHierarchy)
                eyes = ComeCloser(eyes);
            view.position = eyes;

            Vector3 way = victimEyes.position - eyes;
            float level = new Vector2(way.x, way.z).magnitude,
                down = Mathf.Min(Mathf.Atan2(-way.y, level) * Mathf.Rad2Deg, SteepestLook);
            Quaternion look = Quaternion.Euler(down, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0)
                * Quaternion.Euler(Mathf.Sin(Time.time * 0.9f) * 0.7f, Mathf.Sin(Time.time * 0.6f) * 0.9f, 0);
            view.rotation =
                turned ? Quaternion.Slerp(view.rotation, look, 1 - Mathf.Exp(-TurnSpeed * Time.deltaTime)) : look;
            turned = true;
        }

        private static Vector3 ComeCloser(Vector3 there)
        {
            Vector3 back = -endings.grannyOverPlayer.transform.forward;
            back.y = 0;
            back.Normalize();
            float room = Physics.SphereCast(there, 0.4f, back, out RaycastHit wall, WalkUp, 1,
                QueryTriggerInteraction.Ignore) ? Mathf.Max(0, wall.distance - 0.3f) : WalkUp;
            float time = Time.time - lyingSince, left = 1 - Mathf.Clamp01(time / WalkSeconds);
            float bob = left > 0 ? Mathf.Abs(Mathf.Sin(time * StepsPerSecond * Mathf.PI)) * 0.09f : 0;
            return there + back * (room * left) + Vector3.down * bob;
        }
    }
}
