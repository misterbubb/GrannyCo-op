using System;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine.SceneManagement;

namespace GrannyCoop
{
    /// <summary>Sets up the co-op systems when the house loads and tears them down when it is left.</summary>
    public static class SceneWatcher
    {
        public const string HouseScene = "Scene";
        public const string MenuScene = "Menu";
        private const string FirstScene = "SplashScreen";

        /// <summary>True while the house is loaded for a co-op round and every system is ready.</summary>
        public static bool InHouse { get; private set; }

        /// <summary>Losing the session during a round leads back to the main menu.</summary>
        public static void Register() => Session.Ended += _ =>
        {
            if (!InHouse) return;
            InHouse = false;
            SceneManager.LoadScene(MenuScene);
        };

        /// <summary>Runs after the scene's objects exist and before any of their Start methods.</summary>
        public static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive)
            {
                // These scenes were loaded by the mod itself, behind the menu.
                if (scene.name == HouseScene) HouseModels.Take(scene);
                else if (scene.name == Forest.SceneName) Forest.OnLoaded(scene);
                return;
            }
            CoopLog.Info($"Scene loaded: {scene.name}");
            InHouse = false;
            WorldCapture.Reset();
            Spectator.Stop();

            if (scene.name == FirstScene)
            {
                HouseModels.Fetch();
            }
            else if (scene.name == MenuScene)
            {
                if (Session.InGame) Round.OnBackInMenu();
                CoopMenu.Attach(scene);
            }
            else if (scene.name == HouseScene && Session.InGame)
            {
                try
                {
                    EnterHouse(scene);
                }
                catch (Exception error)
                {
                    // A half-finished setup would desync, so leave the round instead.
                    CoopLog.Error($"Could not prepare the house: {error}");
                    Session.Leave();
                    SceneManager.LoadScene(MenuScene);
                }
            }
        }

        private static void EnterHouse(Scene scene)
        {
            SceneIndex.Build(scene);
            Prefabs.Build();
            Sounds.Build();
            HeldItems.Build();
            FieldSync.Build();
            PhysicsSync.Build();
            Cupboards.Build();
            PlayerSync.Build();
            Spectator.Build();
            WakeUp.Build();
            EnemySync.Build();
            Exits.Build();
            Voice.Acoustics.Build();
            Hud.Build();
            GrannyMode.Build();
            InHouse = true;
            Round.OnHouseReady();
        }
    }
}
