using System.Collections.Generic;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>
    /// The cameras a player can look through: their own eyes, and one for every bed, coffin, car seat and cutscene.
    /// The list is the same on every machine, so the index is used as network ID.
    /// </summary>
    internal static class GameCameras
    {
        public const byte None = 255;

        private static readonly List<Camera> cameras = new List<Camera>();

        /// <summary>The index of the normal first-person camera.</summary>
        public static byte Eyes { get; private set; }

        public static void Build(Transform player)
        {
            cameras.Clear();
            Eyes = None;
            foreach (Camera camera in SceneIndex.Scripts<Camera>())
            {
                // Water reflection cameras are disabled, and the ones in the creatures' heads have a lower depth.
                if (!camera.enabled || camera.depth < 0) continue;
                if (camera.transform.root == player) Eyes = (byte)cameras.Count;
                cameras.Add(camera);
            }
            if (Eyes == None) throw new System.InvalidOperationException("The player has no camera");
            CoopLog.Info($"Found {cameras.Count} cameras, the player's own is number {Eyes}");
        }

        /// <summary>Returns None if it is not in the list.</summary>
        public static byte NumberOf(Camera camera)
        {
            for (int i = 0; i < cameras.Count; i++) if (cameras[i] == camera) return (byte)i;
            return None;
        }

        public static Camera Find(byte number) => number < cameras.Count ? cameras[number] : null;

        /// <summary>The camera currently filling this player's screen.</summary>
        public static byte Active
        {
            get
            {
                for (int i = 0; i < cameras.Count; i++)
                    if (i != Eyes && cameras[i] != null && cameras[i].isActiveAndEnabled) return (byte)i;
                return cameras[Eyes] != null && cameras[Eyes].isActiveAndEnabled ? Eyes : None;
            }
        }
    }
}
