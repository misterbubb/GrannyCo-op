using System.Collections.Generic;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Lets a player Granny walk through loose objects, as the AI Granny does. Otherwise she would knock things over,
    /// get blocked by them and trigger her own traps. Runs on every machine. Trigger colliders are not affected, so
    /// darts, freeze traps and explosions still work.
    /// </summary>
    internal static class GrannyCollision
    {
        private const float Interval = 0.2f, Reach = 6;

        private static readonly List<Collider> hers = new List<Collider>();
        private static readonly HashSet<uint> known = new HashSet<uint>();
        private static EnemyAIGranny ai;
        private static float next;

        public static void Build()
        {
            ai = SceneIndex.Script<EnemyAIGranny>();
            known.Clear();
            next = 0;
        }

        public static void Update()
        {
            if (Time.time < next || !ai.gameObject.activeInHierarchy) return;
            next = Time.time + Interval;

            hers.Clear();
            AddSolid(ai.gameObject, hers);
            if (GrannyMode.IsGranny) AddSolid(LocalPlayer.Object, hers);
            if (hers.Count == 0) return;

            // Unity forgets ignored collisions when a collider is disabled, so this is repeated.
            foreach ((uint key, Rigidbody thing) in PhysicsSync.Near(ai.transform.position, Reach))
            {
                bool isTrap = thing.GetComponent<BearTrap>() != null;
                if (thing.isKinematic && !isTrap) continue; // Still attached to its place, or part of the house.
                List<Collider> parts = new List<Collider>();
                AddSolid(thing.gameObject, parts);
                foreach (Collider part in parts)
                    foreach (Collider her in hers) Physics.IgnoreCollision(her, part, true);
                if (known.Add(key))
                {
                    CoopLog.Trace(
                        $"Granny can walk through {thing.name}{(isTrap ? $" at {thing.position}" : string.Empty)}: "
                        + $"{parts.Count} solid parts");
                }
            }
        }

        private static void AddSolid(GameObject root, List<Collider> parts)
        {
            foreach (Collider part in root.GetComponentsInChildren<Collider>(false))
                if (part.enabled && !part.isTrigger) parts.Add(part);
        }
    }
}
