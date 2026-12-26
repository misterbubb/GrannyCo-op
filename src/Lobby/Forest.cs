using System;
using GrannyCoop.UI;
using UnityEngine;
using UnityEngine.PostProcessing;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GrannyCoop.Lobby
{
    /// <summary>
    /// The forest scene from the game's intro, loaded behind the main menu as the lobby, and the camera move that
    /// leads there: the menu camera turns away into the dark, and the same turn ends outside.
    /// </summary>
    internal static class Forest
    {
        public const string SceneName = "ForestScene";

        private enum Move { None, LeaveHall, Arrive, LeaveForest, ReturnToHall, Ambush }

        /// <summary>The size of a player here relative to the house.</summary>
        public const float Scale = 0.32f;

        private const float TurnAngle = 80;
        private const float LeaveSeconds = 0.8f;
        private const float ArriveSeconds = 1.5f;
        private const float DarkSeconds = 0.22f;
        private const float HallStep = 0.35f;
        private const float FieldOfView = 48;
        private const float BlinkSeconds = 0.22f;
        private const float PatienceSeconds = 15;
        private const float FillLight = 7;
        public const float GroundLevel = -2.5f; // The lawn in front of the house is flat.

        private static readonly string[] stage = { "Trees", "EndSceneHouse", "MoonLight", "Terrain", "GroundFog" };
        private static readonly Vector3 viewpoint = new Vector3(13.2f, -1.5f, 77.1f);
        private static readonly Vector3 viewCentre = new Vector3(17.0f, -1.05f, 69f);
        private static readonly Vector3 fillPosition = new Vector3(14.5f, -0.9f, 75.6f);
        private static readonly Vector3 fillCentre = new Vector3(14.3f, -1.7f, 72.1f);

        /// <summary>From the soft light to the middle of the group.</summary>
        public static Vector3 FillWay => fillCentre - fillPosition;

        private static readonly GameObject[] roots = new GameObject[stage.Length];
        private static Scene menu, forest;
        private static Camera hallCamera;
        private static Vector3 hallPosition;
        private static Quaternion hallRotation;
        private static Image darkness;
        private static Action blink;
        private static float blinkTime;
        private static Move move;
        private static float time;
        private static bool loading;
        private static Action whenDone, whenLost;
        private static float waited;

        public static Camera View { get; private set; }

        /// <summary>The forest is visible and the camera has stopped moving.</summary>
        public static bool IsOpen { get; private set; }
        public static bool IsBusy => move != Move.None;

        /// <summary>Starts loading the forest behind the main menu, so that it is ready at the first click.</summary>
        public static void Load(Scene mainMenu)
        {
            menu = mainMenu;
            hallCamera = GameObject.Find("Camera").GetComponent<Camera>();
            hallPosition = hallCamera.transform.position;
            hallRotation = hallCamera.transform.rotation;
            View = null;
            IsOpen = false;
            move = Move.None;
            whenDone = null;
            blink = null;
            blinkTime = 0;

            GameObject cover = Style.CreateCanvas("CoopDarkness", 200);
            darkness = Style.CreateImage(cover.transform, null);
            Style.Stretch(darkness.rectTransform);
            Darken(0);

            loading = true;
            SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
        }

        /// <summary>Called when the forest has loaded, before its intro starts to play.</summary>
        public static void OnLoaded(Scene scene)
        {
            if (!loading) return;
            loading = false;
            forest = scene;
            playerWalkForest intro = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "PlayerCam1")
                {
                    CopyCamera(root);
                    intro = root.GetComponent<playerWalkForest>();
                }
                root.SetActive(false);
                int place = Array.IndexOf(stage, root.name);
                if (place >= 0) roots[place] = root;
                if (root.name == "GrannyParent (1)") Visitor.Prepare(root.transform.Find("GrannyTest6").lossyScale.x);
            }
            Decor.Prepare(roots[2].GetComponent<Light>(), roots[1].transform.Find("Point Light").GetComponent<Light>(),
                CreateFill(roots[1]), roots[4]);
            for (int i = 0; i < stage.Length; i++) if (roots[i] == null) CoopLog.Warn($"The forest has no {stage[i]}");
            Lobby.Ambush.Prepare(intro, View, darkness.transform.parent);
            CoopLog.Info("The lobby is ready");
        }

        private static void CopyCamera(GameObject original)
        {
            GameObject holder = new GameObject("Lobby camera");
            View = holder.AddComponent<Camera>();
            View.CopyFrom(original.GetComponent<Camera>());
            View.fieldOfView = FieldOfView;
            View.enabled = false;
            PostProcessingBehaviour effects = holder.AddComponent<PostProcessingBehaviour>();
            effects.profile = original.GetComponent<PostProcessingBehaviour>().profile;
        }

        /// <summary>A soft front light on the waiting players. The moon and the lamp are both behind them.</summary>
        private static Light CreateFill(GameObject parent)
        {
            Light light = new GameObject("Fill").AddComponent<Light>();
            light.transform.SetParent(parent.transform, true);
            light.transform.position = fillPosition;
            light.transform.rotation = Quaternion.LookRotation(FillWay);
            light.type = LightType.Spot;
            light.spotAngle = 75;
            light.range = 14;
            light.intensity = FillLight;
            // On low graphics the engine drops the least important lights.
            light.renderMode = LightRenderMode.ForcePixel;
            return light;
        }

        /// <summary>Moves the camera outside. Does nothing if it is already there or on its way.</summary>
        /// <param name="lost">Called instead if the forest never loads.</param>
        public static void Open(bool fromHall, Action done, Action lost)
        {
            if (IsOpen || move == Move.LeaveHall || move == Move.Arrive) return;
            whenDone = done;
            whenLost = lost;
            waited = 0;
            Begin(fromHall ? Move.LeaveHall : Move.Arrive);
            if (!fromHall) Darken(1);
        }

        public static void Close(Action done)
        {
            if (!IsOpen) return;
            StopWaiting();
            whenDone = done;
            Begin(Move.LeaveForest);
        }

        /// <summary>Plays the transition into the house.</summary>
        public static void Leave(Action done)
        {
            StopWaiting();
            whenDone = done;
            Lobby.Ambush.Begin(View);
            Begin(Move.Ambush);
        }

        private static void StopWaiting()
        {
            IsOpen = false;
            blink = null;
            blinkTime = 0;
            Visitor.SendAway();
        }

        private static void Begin(Move next)
        {
            move = next;
            time = 0;
        }

        public static void Update()
        {
            if (hallCamera == null) return;
            if (move == Move.Arrive && View == null)
            {
                // Stay dark until the forest has loaded.
                waited += Time.unscaledDeltaTime;
                if (waited > PatienceSeconds) GiveUp();
                return;
            }
            if (move == Move.Arrive && !View.enabled) Show(true);
            time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            switch (move)
            {
                case Move.LeaveHall:
                {
                    float part = Mathf.Clamp01(time / LeaveSeconds);
                    PlaceInHall(part * part);
                    Darken((time - LeaveSeconds + DarkSeconds) / DarkSeconds);
                    if (part >= 1) Begin(Move.Arrive);
                    break;
                }
                case Move.Arrive:
                {
                    float part = Mathf.Clamp01(time / ArriveSeconds), left = 1 - part;
                    PlaceOutside(-TurnAngle * left * left * left, left * left * left);
                    Darken(1 - time / (DarkSeconds * 2));
                    if (part >= 1)
                    {
                        IsOpen = true;
                        Finish();
                    }
                    break;
                }
                case Move.LeaveForest:
                {
                    float part = Mathf.Clamp01(time / LeaveSeconds);
                    PlaceOutside(-TurnAngle * part * part, part * part);
                    Darken((time - LeaveSeconds + DarkSeconds) / DarkSeconds);
                    if (part >= 1)
                    {
                        Show(false);
                        Begin(Move.ReturnToHall);
                    }
                    break;
                }
                case Move.ReturnToHall:
                {
                    float part = Mathf.Clamp01(time / ArriveSeconds), left = 1 - part;
                    PlaceInHall(left * left * left);
                    Darken(1 - time / (DarkSeconds * 2));
                    if (part >= 1) Finish();
                    break;
                }
                case Move.Ambush:
                {
                    bool over = Lobby.Ambush.Play(time, View.transform, out float darkness);
                    Darken(darkness);
                    if (!over) break; // Can't be skipped, so that everyone gets to the house together.
                    CoopLog.Info($"Granny's scene played to its end after {time:0.0} s");
                    Darken(1);
                    Finish();
                    Darken(0); // The game's loading screen takes over.
                    break;
                }
                case Move.None:
                    if (!IsOpen) break;
                    PlaceOutside(0, 0);
                    Blink();
                    break;
            }
        }

        /// <summary>Applies a change behind a short fade.</summary>
        public static void ChangeInTheDark(Action change)
        {
            if (blink != null || blinkTime > 0) return;
            blink = change;
            blinkTime = 0;
        }

        private static void Blink()
        {
            if (blink == null && blinkTime <= 0) return;
            float before = blinkTime;
            blinkTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Darken(blinkTime < BlinkSeconds ? blinkTime / BlinkSeconds : 2 - blinkTime / BlinkSeconds);
            if (before < BlinkSeconds && blinkTime >= BlinkSeconds)
            {
                Darken(1);
                Action change = blink;
                blink = null;
                change?.Invoke();
            }
            if (blinkTime >= BlinkSeconds * 2) blinkTime = 0;
        }

        /// <summary>Return to the menu if the forest does not load.</summary>
        private static void GiveUp()
        {
            CoopLog.Error("The forest did not load, so there is no lobby");
            move = Move.None;
            whenDone = null;
            PlaceInHall(0);
            Darken(0);
            whenLost?.Invoke();
        }

        private static void Finish()
        {
            move = Move.None;
            Action done = whenDone;
            whenDone = null;
            done?.Invoke();
        }

        private static void PlaceInHall(float part)
        {
            Transform camera = hallCamera.transform;
            camera.position = hallPosition + hallRotation * Vector3.forward * (HallStep * part);
            camera.rotation = Quaternion.AngleAxis(TurnAngle * part, Vector3.up) * hallRotation;
        }

        private static void PlaceOutside(float turn, float back)
        {
            // Slight handheld camera movement.
            float now = Time.unscaledTime;
            Vector3 drift = new Vector3(Mathf.Sin(now * 0.43f), Mathf.Sin(now * 0.61f), 0) * 0.018f;
            Quaternion look = Quaternion.LookRotation(viewCentre - viewpoint);
            View.transform.position = viewpoint + look * (drift + Vector3.back * back * 1.2f);
            View.transform.rotation = Quaternion.AngleAxis(turn, Vector3.up) * look;
        }

        /// <summary>
        /// Switches between the menu and the forest, including fog and ambient light, which belong to the active
        /// scene.
        /// </summary>
        private static void Show(bool outside)
        {
            foreach (GameObject root in roots) if (root != null) root.SetActive(outside);
            SceneManager.SetActiveScene(outside ? forest : menu);
            hallCamera.enabled = !outside;
            View.enabled = outside;
            if (!outside) return;
            Decor.Show(LobbyRules.ThemeNumber);
            Visitor.SendAway();
        }

        private static void Darken(float amount)
        {
            darkness.color = new Color(0, 0, 0, Mathf.Clamp01(amount));
            darkness.enabled = amount > 0;
        }

        /// <summary>The same position at ground level.</summary>
        public static Vector3 OnGround(Vector3 spot)
        {
            spot.y = GroundLevel + 1;
            spot.y = Physics.Raycast(spot, Vector3.down, out RaycastHit ground, 2, 1, QueryTriggerInteraction.Ignore)
                ? ground.point.y : GroundLevel;
            return spot;
        }
    }
}
