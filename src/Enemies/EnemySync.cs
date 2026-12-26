using System;
using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.Versus;
using GrannyCoop.World;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace GrannyCoop.Enemies
{
    /// <summary>Streams the creatures and lets the host decide which machine runs each of them.</summary>
    public static class EnemySync
    {
        private const float SendInterval = 1 / 15f;
        private const float DecideInterval = 0.5f;
        private const float SwitchCooldown = 1.5f;
        private const float NearerBy = 3;
        // So she does not run past someone right next to her.
        private const float CloseDistance = 5, NearerByWhenClose = 1;
        private const float RefusalLogInterval = 2;

        private static readonly List<Enemy> enemies = new List<Enemy>();
        private static readonly Dictionary<IntPtr, Enemy> byScript = new Dictionary<IntPtr, Enemy>();
        private static readonly Dictionary<Enemy, float> lastSwitch = new Dictionary<Enemy, float>();
        private static readonly ByteWriter states = new ByteWriter();
        private static Granny granny;
        internal static Granny Granny => granny;
        private static float nextSend, nextDecision, nextRefusalLog;
        private static string lastRefusal;

        public static void Register()
        {
            Session.On(Msg.EnemyState, (sender, reader) =>
            {
                if (!SceneWatcher.InHouse) return;
                while (reader.Remaining > 0) enemies[reader.Byte()].Read(sender, reader);
            });
            Session.On(Msg.EnemyOwner, (_, reader) =>
            {
                if (!SceneWatcher.InHouse) return;
                Enemy enemy = enemies[reader.Byte()];
                byte owner = reader.Byte();
                CoopLog.Info($"{enemy.Script.name} is now run by {Session.Find(owner)?.Name}");
                enemy.SetOwner(owner);
            });
            Session.On(Msg.EnemyClaim, (sender, reader) =>
            {
                if (SceneWatcher.InHouse && Session.IsHost)
                    ConsiderClaim(enemies[reader.Byte()], sender, (Notice)reader.Byte(), reader.Float());
            });
            Session.On(Msg.Noise, (sender, reader) =>
            {
                if (!SceneWatcher.InHouse) return;
                Vector3 place = reader.Vector();
                if (GrannyMode.IsGranny) NoiseMarkers.Hear(place, sender.Name);
                else if (GrannyMode.IsOn) return;
                else if (granny.IsMine) granny.Hear(place);
                // Ownership has just changed and the sender did not know yet, so pass it on.
                else if (sender.Id != granny.Owner)
                    Session.SendTo(granny.Owner, Msg.Noise, new ByteWriter().Vector(place));
            });
        }

        public static void Build()
        {
            enemies.Clear();
            byScript.Clear();
            lastSwitch.Clear();
            lastRefusal = null;
            nextRefusalLog = 0;

            granny = new Granny(0, SceneIndex.Script<EnemyAIGranny>());
            Add(granny);
            if (GrannyMode.IsOn) granny.Reserve(GrannyMode.GrannyId);
            Add(new SpiderMother(NextId, SceneIndex.Script<MomSpiderHead>()));
            foreach (spiderControll spider in SceneIndex.Scripts<spiderControll>())
                Add(new AtticSpider(NextId, spider));
            foreach (ratController rat in SceneIndex.Scripts<ratController>())
                Add(new AnimatorEnemy(NextId, rat, () => false));
            foreach (LittleSantaController santa in SceneIndex.Scripts<LittleSantaController>())
                Add(new AnimatorEnemy(NextId, santa, () => false, blendsBySpeed: true));
            foreach (SkeletonWanderer skeleton in SceneIndex.Scripts<SkeletonWanderer>())
                Add(new AnimatorEnemy(NextId, skeleton, () => false, blendsBySpeed: true));
            CoopLog.Info($"Syncing {enemies.Count} creatures");
        }

        private static byte NextId => (byte)enemies.Count;

        private static void Add(Enemy enemy)
        {
            enemies.Add(enemy);
            byScript[enemy.Script.Pointer] = enemy;
        }

        /// <summary>Checked before a creature's script runs. Unknown scripts always run.</summary>
        public static bool ShouldThink(Il2CppObjectBase script) =>
            !Session.InGame || !byScript.TryGetValue(script.Pointer, out Enemy enemy) || enemy.ShouldThink;

        public static void Update()
        {
            granny.Watch();
            foreach (Enemy enemy in enemies) enemy.Follow();
            if (Session.IsHost && Time.unscaledTime > nextDecision)
            {
                nextDecision = Time.unscaledTime + DecideInterval;
                foreach (Enemy enemy in enemies) Decide(enemy);
            }

            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;
            states.Clear();
            foreach (Enemy enemy in enemies) if (enemy.IsMine && enemy.IsPresent) enemy.Write(states);
            if (states.Length > 0) Session.Broadcast(Msg.EnemyState, states, false);
        }

        /// <summary>Granny follows whoever she notices. The other creatures follow the nearest player.</summary>
        private static void Decide(Enemy enemy)
        {
            if (GrannyMode.IsOn && enemy == granny) return;
            Player owner = Session.Find(enemy.Owner);
            bool ownerPlays = owner != null && owner.Status == PlayerStatus.Alive;
            if (ownerPlays && (enemy == granny || enemy.Hunting || !enemy.IsPresent)) return;

            Player nearest = null;
            float best = ownerPlays ? PlayerSync.DistanceTo(owner.Id, enemy.Body.position) - NearerBy
                : float.PositiveInfinity;
            foreach (Player player in Session.Players)
            {
                if (player.Status != PlayerStatus.Alive) continue;
                float distance = PlayerSync.DistanceTo(player.Id, enemy.Body.position);
                if (nearest != null && distance >= best || nearest == null && ownerPlays && distance >= best) continue;
                nearest = player;
                best = distance;
            }
            if (nearest != null && nearest != owner) Assign(enemy, nearest);
        }

        /// <summary>
        /// Granny noticed someone other than her current target. While she still sees the target she only switches to
        /// someone clearly nearer. Once it is out of sight she goes for anyone she can see.
        /// </summary>
        private static void ConsiderClaim(Enemy enemy, Player claimant, Notice notice, float distance)
        {
            if (GrannyMode.IsOn && enemy == granny || claimant.Status != PlayerStatus.Alive
                || claimant.Id == enemy.Owner)
            {
                return;
            }
            Player owner = Session.Find(enemy.Owner);
            string claim = $"{claimant.Name} ({notice}, {distance:F1} away)";
            if (owner == null || owner.Status != PlayerStatus.Alive)
            {
                CoopLog.Info($"{enemy.Script.name} turns to {claim}: nobody else is left to go after");
                Assign(enemy, claimant);
                return;
            }

            float ownerDistance = PlayerSync.DistanceTo(owner.Id, enemy.Body.position);
            string current = $"{owner.Name} ({enemy.Mood}, {ownerDistance:F1} away)";
            string refusal = null;
            if (enemy.Mood == Mood.Catching)
            {
                refusal = "she is catching them";
            }
            else if (lastSwitch.TryGetValue(enemy, out float when) && Time.unscaledTime - when < SwitchCooldown)
            {
                refusal = "she has only just turned";
            }
            else if (enemy.Mood == Mood.Chasing
                && distance + (distance < CloseDistance ? NearerByWhenClose : NearerBy) >= ownerDistance)
            {
                refusal = "not near enough";
            }
            if (refusal != null)
            {
                // Claims are repeated for as long as she sees the player.
                string subject = claimant.Name + refusal;
                if (subject == lastRefusal && Time.unscaledTime < nextRefusalLog) return;
                lastRefusal = subject;
                nextRefusalLog = Time.unscaledTime + RefusalLogInterval;
                CoopLog.Info($"{enemy.Script.name} stays with {current} and leaves {claim}: {refusal}");
                return;
            }
            CoopLog.Info($"{enemy.Script.name} turns from {current} to {claim}");
            Assign(enemy, claimant);
        }

        private static void Assign(Enemy enemy, Player owner)
        {
            lastSwitch[enemy] = Time.unscaledTime;
            ByteWriter message = new ByteWriter().Byte(enemy.Id).Byte(owner.Id);
            Session.Broadcast(Msg.EnemyOwner, message);
            Session.SendTo(Session.HostId, Msg.EnemyOwner, message);
        }
    }
}
