using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// Cupboards that a player can stand in. They are barely deeper than the teammate model, so a player inside is
    /// hidden completely while the door is shut. Otherwise their hands and light would stick out.
    /// </summary>
    internal static class Cupboards
    {
        private const float Depth = 1.6f, HalfWidth = 0.85f, FloorTolerance = 1.2f;
        private const float InDoorway = 0.15f; // Someone right behind the door stands slightly inside the frame.

        private sealed class Cupboard
        {
            public string Name;
            public GameObject Door;
            public Animation Swing;
            public Vector3 Middle;      // Of the closed door, at floor height.
            public Vector3 Inward;
        }

        // The attic has another one with this door, but a shelf fills it.
        private static readonly (string Name, Vector3 Hinge, Vector3 Middle, Vector3 Inward)[] places =
        {
            ("bathroom wardrobe", new Vector3(18.05f, 22.5f, 2.37f), new Vector3(18.04f, 20.23f, 1.65f), Vector3.right),
            ("bedroom wardrobe", new Vector3(3.62f, 22.5f, -11.27f), new Vector3(2.90f, 20.23f, -11.27f), Vector3.back),
            ("cupboard by the stairs", new Vector3(-2.94f, 15.61f, 3.49f), new Vector3(-2.94f, 13.37f,
                4.22f), Vector3.left),
            ("garage locker", new Vector3(-7.08f, 3.98f, -5.57f), new Vector3(-6.44f, 1.65f, -5.56f), Vector3.back),
        };

        private static readonly List<Cupboard> cupboards = new List<Cupboard>();

        public static void Build()
        {
            cupboards.Clear();
            List<OpenCloseGarde1> doors = SceneIndex.Scripts<OpenCloseGarde1>();
            foreach (var place in places)
            {
                OpenCloseGarde1 door = doors.OrderBy(candidate => Vector3.Distance(candidate.transform.position,
                    place.Hinge)).FirstOrDefault();
                if (door == null || Vector3.Distance(door.transform.position, place.Hinge) > 0.5f)
                {
                    CoopLog.Warn($"The {place.Name} was not found");
                    continue;
                }
                cupboards.Add(new Cupboard { Name = place.Name, Door = door.gameObject,
                    Swing = door.GetComponent<Animation>(), Middle = place.Middle, Inward = place.Inward });
            }
            CoopLog.Info($"Players can hide in {cupboards.Count} cupboards");
        }

        /// <summary>The closed cupboard at this position, or null.</summary>
        public static string Hiding(Vector3 feet)
        {
            foreach (Cupboard cupboard in cupboards)
            {
                Vector3 from = feet - cupboard.Middle;
                float deep = Vector3.Dot(from, cupboard.Inward);
                if (deep < -InDoorway || deep > Depth || Mathf.Abs(from.y) > FloorTolerance) continue;
                from -= cupboard.Inward * deep;
                from.y = 0;
                if (from.magnitude < HalfWidth) return IsClosed(cupboard) ? cupboard.Name : null;
            }
            return null;
        }

        /// <summary>The game changes a door's state half a second after it starts to move.</summary>
        private static bool IsClosed(Cupboard cupboard) =>
            cupboard.Door != null && cupboard.Door.CompareTag("garde1Closed")
                && !cupboard.Swing.IsPlaying("Garde1Open") && !cupboard.Swing.IsPlaying("Garde1Close");
    }
}
