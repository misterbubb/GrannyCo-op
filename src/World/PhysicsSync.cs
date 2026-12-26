using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.Players;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// Syncs loose objects. The machine of the nearest player simulates an object and streams it while it moves, and
    /// the others follow.
    /// </summary>
    public static class PhysicsSync
    {
        private const float SendInterval = 0.08f;
        private const float FollowSeconds = 0.3f;
        private const float OwnershipMargin = 1.0f;
        private const int BytesPerBody = 33;

        private sealed class Body
        {
            public uint Key;
            public Rigidbody Rigid;
            public byte Owner;
            public bool Moving;
            public float FollowUntil;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private static readonly Dictionary<uint, Body> bodies = new Dictionary<uint, Body>();
        private static readonly List<uint> gone = new List<uint>();
        private static readonly ByteWriter moving = new ByteWriter();
        private static readonly ByteWriter resting = new ByteWriter();
        private static float nextSend;

        public static void Register() => Session.On(Msg.Bodies, (sender, reader) =>
        {
            if (!SceneWatcher.InHouse) return;
            while (reader.Remaining > 0) Receive(sender, reader);
        });

        public static void Build()
        {
            bodies.Clear();
            foreach (KeyValuePair<uint, GameObject> item in SceneIndex.Objects) TryAdd(item.Key, item.Value);
            CoopLog.Info($"Syncing {bodies.Count} loose objects");
        }

        public static void AddSpawned(uint key, GameObject root)
        {
            TryAdd(key, root);
            // Whoever dropped or fired it simulates its flight.
            if (bodies.TryGetValue(key, out Body body)) body.Owner = SceneIndex.Creator(key);
        }

        /// <summary>Loose objects near a position, moving or not.</summary>
        public static IEnumerable<(uint, Rigidbody)> Near(Vector3 place, float distance)
        {
            foreach (Body body in bodies.Values)
            {
                if (body.Rigid != null && body.Rigid.gameObject.activeInHierarchy
                    && Vector3.Distance(body.Rigid.position, place) < distance)
                {
                    yield return (body.Key, body.Rigid);
                }
            }
        }

        public static void FixedUpdate()
        {
            float now = Time.unscaledTime;
            foreach (Body body in bodies.Values)
            {
                if (now > body.FollowUntil || body.Rigid == null) continue;
                Transform transform = body.Rigid.transform;
                float blend = 1 - Mathf.Exp(-18 * Time.fixedDeltaTime);
                body.Rigid.position = Vector3.Lerp(transform.position, body.Position, blend);
                body.Rigid.rotation = Quaternion.Slerp(transform.rotation, body.Rotation, blend);
                if (body.Rigid.isKinematic) continue;
                body.Rigid.linearVelocity = Vector3.zero;
                body.Rigid.angularVelocity = Vector3.zero;
            }
        }

        public static void Update()
        {
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;
            moving.Clear();
            resting.Clear();
            gone.Clear();

            foreach (Body body in bodies.Values)
            {
                if (body.Rigid == null)
                {
                    gone.Add(body.Key);
                    continue;
                }
                bool awake = !body.Rigid.isKinematic && !body.Rigid.IsSleeping()
                    && body.Rigid.gameObject.activeInHierarchy;
                if (!awake && !body.Moving) continue;
                if (awake && !body.Moving) body.Owner = NearestPlayer(body);
                bool mine = body.Owner == Session.Local.Id && Time.unscaledTime > body.FollowUntil;
                body.Moving = awake;
                if (!mine) continue;

                // The resting position must arrive, so it is sent reliably.
                Write(awake ? moving : resting, body, awake);
            }

            Send(moving, false);
            Send(resting, true);
            foreach (uint key in gone) bodies.Remove(key);
        }

        private static void TryAdd(uint key, GameObject item)
        {
            // Hanging lamps and doors use hinges and look fine without sync.
            Rigidbody rigid = item.GetComponent<Rigidbody>();
            if (rigid == null || item.GetComponent<Joint>() != null
                || !SceneIndex.TryGetKey(item.m_CachedPtr, out uint _))
            {
                return;
            }
            bodies[key] = new Body { Key = key, Rigid = rigid, Owner = Session.HostId };
        }

        private static void Write(ByteWriter batch, Body body, bool awake)
        {
            if (batch.Length + BytesPerBody + 1 > ReliableLink.MaxMessage - 16) Send(batch, !awake);
            Transform transform = body.Rigid.transform;
            batch.UInt(body.Key).Bool(awake).Vector(transform.position).Rotation(transform.rotation);
        }

        private static void Send(ByteWriter batch, bool reliable)
        {
            if (batch.Length > 0) Session.Broadcast(Msg.Bodies, batch, reliable);
            batch.Clear();
        }

        private static void Receive(Player sender, ByteReader reader)
        {
            uint key = reader.UInt();
            bool awake = reader.Bool();
            Vector3 position = reader.Vector();
            Quaternion rotation = reader.Rotation();
            if (!bodies.TryGetValue(key, out Body body) || body.Rigid == null) return;

            // If two machines both claim an object, the lower player ID wins.
            bool contested = body.Moving && body.Owner == Session.Local.Id && Time.unscaledTime > body.FollowUntil;
            if (contested && sender.Id > Session.Local.Id) return;

            body.Owner = sender.Id;
            body.Position = position;
            body.Rotation = rotation;
            if (awake)
            {
                body.FollowUntil = Time.unscaledTime + FollowSeconds;
                return;
            }

            body.FollowUntil = 0;
            body.Moving = false;
            body.Rigid.position = position;
            body.Rigid.rotation = rotation;
            if (!body.Rigid.isKinematic) body.Rigid.Sleep();
        }

        private static byte NearestPlayer(Body body)
        {
            byte nearest = body.Owner;
            float best = PlayerSync.DistanceTo(body.Owner, body.Rigid.position) - OwnershipMargin;
            foreach (Player player in Session.Players)
            {
                float distance = PlayerSync.DistanceTo(player.Id, body.Rigid.position);
                if (distance < best)
                {
                    best = distance;
                    nearest = player.Id;
                }
            }
            return nearest;
        }
    }
}
