using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Game
{
    /// <summary>
    /// Lets a player who was caught or has escaped watch through the eyes of teammates still in the house.
    /// </summary>
    public static class Spectator
    {
        private static WatchedView screen;
        private static byte watched;

        public static Camera View => screen.View;
        public static bool IsActive => screen != null && screen.Exists;

        public static void Build()
        {
            screen = null;
            WatchedView.Build();
        }

        public static void Start()
        {
            if (IsActive) return;
            screen = new WatchedView();
            LocalPlayer.View.GetComponent<AudioListener>().enabled = false;
            // The hands and the light would otherwise stay where this player was caught.
            LocalPlayer.Hands.SetActive(false);
            LightRoomsAround(View);
            BlackScreen.Fade(0, 1);
            watched = Session.Local.Id;
            Next();
        }

        public static void Stop()
        {
            if (!IsActive) return;
            PlayerSync.PuppetOf(watched)?.SetWatched(false);
            screen.Remove();
            screen = null;
            LocalPlayer.View.GetComponent<AudioListener>().enabled = true;
            LocalPlayer.Hands.SetActive(true);
            LightRoomsAround(LocalPlayer.View);
            BlackScreen.Fade(1, 0);
        }

        public static void Update()
        {
            if (!IsActive) return;
            byte before = watched;
            if (Session.Find(watched)?.Status != PlayerStatus.Alive
                || Input.GetMouseButtonDown(0) && !LocalPlayer.IsMenuOpen)
            {
                Next();
            }
            if (Input.GetKeyDown(KeyCode.Escape) && !LocalPlayer.IsMenuOpen) LocalPlayer.OpenMenu();
            Puppet target = PlayerSync.PuppetOf(watched);
            if (target != null) screen.Follow(target, watched != before);
        }

        /// <summary>The game disables lamps far from its camera, so point them at the one in use.</summary>
        internal static void LightRoomsAround(Camera camera)
        {
            foreach (LightCullerWithFade_CustomCamera lamp in SceneIndex.Scripts<LightCullerWithFade_CustomCamera>())
                if (lamp != null) lamp.targetCamera = camera;
        }

        private static void Next()
        {
            List<Player> candidates = new List<Player>();
            foreach (Player player in Session.Players)
                if (player != Session.Local && player.Status == PlayerStatus.Alive) candidates.Add(player);
            if (candidates.Count == 0) return;
            Player next = candidates.Find(player => player.Id > watched) ?? candidates[0];
            PlayerSync.PuppetOf(watched)?.SetWatched(false);
            watched = next.Id;
            PlayerSync.PuppetOf(watched)?.SetWatched(true);
            Hud.ShowWatching(next.Name, candidates.Count > 1);
        }
    }

    /// <summary>The black full-screen image the game uses to fade.</summary>
    public static class BlackScreen
    {
        public static void Fade(float opacity, float seconds) =>
            SceneIndex.Script<endDay>().blackScreenTexture.CrossFadeAlpha(opacity, seconds, true);
    }
}
