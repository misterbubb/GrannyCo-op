using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop
{
    [BepInPlugin(Id, "Granny Co-op", "1.0.5")]
    [BepInProcess("Granny.exe")]
    public sealed class Plugin : BasePlugin
    {
        private const string Id = "misterbubb.granny.coop";

        public override void Load()
        {
            CoopConfig.Load(Config);
            CoopLog.Open(Log);
            EngineErrors.Listen();
            EngineHooks.Install();
            GamePatches.Install(Id);

            WorldReplay.Register();
            FieldSync.Register();
            PhysicsSync.Register();
            PlayerSync.Register();
            Giving.Register();
            EnemySync.Register();
            Round.Register();
            GrannyMode.Register();
            SceneWatcher.Register();
            LobbyRules.Register();
            CoopMenu.Register();
            Voice.VoiceChat.Register();
            AddComponent<Runner>();
            CoopLog.Info("Granny Co-op is ready");
        }
    }

    /// <summary>Forwards Unity's update callbacks. Kept minimal because it is registered as an IL2CPP type.</summary>
    public sealed class Runner : MonoBehaviour
    {
        public Runner(IntPtr pointer) : base(pointer) { }

        // Keep running without focus, or everyone else would see this player freeze.
        private void Awake() => Application.runInBackground = true;
        private void Update() => MainLoop.Run(MainLoop.Update);
        private void FixedUpdate() => MainLoop.Run(MainLoop.FixedUpdate);
        private void LateUpdate() => MainLoop.Run(MainLoop.LateUpdate);
    }

    /// <summary>Everything the mod does each frame, in order.</summary>
    internal static class MainLoop
    {
        private static string lastError;

        public static void Update()
        {
            SteamApi.Prepare();
            Session.Poll();
            FriendHouses.Describe();
            CoopMenu.Update();
            Voice.VoiceChat.Update();
            if (!SceneWatcher.InHouse) return;
            HeldItems.Update();
            Giving.Update();
            PlayerSync.Update();
            Round.Update();
            GrannyMode.Update();
            EnemySync.Update();
            Exits.Update();
            Spectator.Update();
            Hud.Update();
        }

        public static void FixedUpdate()
        {
            if (SceneWatcher.InHouse) PhysicsSync.FixedUpdate();
        }

        public static void LateUpdate()
        {
            CoopMenu.LateUpdate();
            if (!SceneWatcher.InHouse) return;
            WorldCapture.Flush();
            FieldSync.Update();
            PhysicsSync.Update();
            WakeUp.LateUpdate();
            PlayerSync.LateUpdate();
            GrannyMode.LateUpdate();
        }

        /// <summary>Logs a repeating exception once instead of every frame.</summary>
        public static void Run(Action step)
        {
            try
            {
                step();
            }
            catch (Exception error)
            {
                string text = error.ToString();
                if (text == lastError) return;
                lastError = text;
                CoopLog.Error(text);
            }
        }
    }
}
