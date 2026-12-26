using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.AI;

namespace GrannyCoop.Enemies
{
    /// <summary>What a creature is doing about the player it is after.</summary>
    public enum Mood : byte { Calm, Searching, Chasing, Catching }

    /// <summary>
    /// A creature in the house. Its script runs on the machine of the player it is after. Every other machine shows a
    /// mirror of it.
    /// </summary>
    public abstract class Enemy
    {
        private const float FollowRate = 14;
        private const float TeleportDistance = 5;

        protected readonly NavMeshAgent agent;
        private Vector3 targetPosition;
        private Quaternion targetRotation;
        private bool hasTarget;

        protected Enemy(byte id, MonoBehaviour script)
        {
            Id = id;
            Script = script;
            agent = script.GetComponentInParent<NavMeshAgent>()
                ?? script.gameObject.GetComponentInChildren<NavMeshAgent>(true);
            Body = agent != null ? agent.transform : script.transform;
        }

        public byte Id { get; }
        public MonoBehaviour Script { get; }
        public Transform Body { get; }
        public byte Owner { get; private set; } = Session.HostId;
        public bool IsMine => Owner == Session.Local.Id;

        /// <summary>As reported by the owner.</summary>
        public Mood Mood { get; private set; }

        public bool Hunting => Mood != Mood.Calm;

        public bool IsPresent => Body != null && Body.gameObject.activeInHierarchy;

        /// <summary>Whether the creature's own script should run on this machine.</summary>
        public virtual bool ShouldThink => IsMine;

        protected abstract bool IsHunting { get; }
        protected virtual Mood CurrentMood => IsHunting ? Mood.Chasing : Mood.Calm;
        protected abstract void WriteAnimation(ByteWriter writer);
        protected abstract void ReadAnimation(ByteReader reader);

        /// <summary>Called on the machine that hands the creature over.</summary>
        protected virtual void OnLost() { }

        /// <summary>Called on the machine that takes the creature over, once it can move.</summary>
        protected virtual void OnGained() { }

        /// <summary>Assigns the creature to one player for the whole round.</summary>
        public void Reserve(byte owner) => Owner = owner;

        public void SetOwner(byte owner)
        {
            if (owner == Owner) return;
            bool wasMine = IsMine;
            Owner = owner;
            Mood = Mood.Calm;
            hasTarget = false;
            if (wasMine) OnLost();
            if (!IsMine) return;
            if (agent != null)
            {
                agent.enabled = true;
                agent.Warp(Body.position);
            }
            if (IsPresent) OnGained();
        }

        public void Write(ByteWriter writer)
        {
            Mood = CurrentMood;
            writer.Byte(Id).Byte((byte)Mood).Vector(Body.position).Float(Body.eulerAngles.y);
            WriteAnimation(writer);
        }

        public void Read(Player sender, ByteReader reader)
        {
            Mood mood = (Mood)reader.Byte();
            Vector3 position = reader.Vector();
            Quaternion rotation = Quaternion.Euler(0, reader.Float(), 0);
            if (sender.Id != Owner)
            {
                SkipAnimation(reader);
                return;
            }

            Mood = mood;
            if (!hasTarget || Vector3.Distance(Body.position, position) > TeleportDistance)
                Body.SetPositionAndRotation(position, rotation);
            targetPosition = position;
            targetRotation = rotation;
            hasTarget = true;
            if (IsPresent) ReadAnimation(reader);
            else SkipAnimation(reader);
        }

        /// <summary>Moves a mirrored creature towards the last position its owner sent.</summary>
        public virtual void Follow()
        {
            if (ShouldThink || Body == null) return;
            if (agent != null && agent.enabled) agent.enabled = false;
            if (!hasTarget) return;
            float blend = 1 - Mathf.Exp(-FollowRate * Time.deltaTime);
            Body.SetPositionAndRotation(Vector3.Lerp(Body.position, targetPosition, blend),
                Quaternion.Slerp(Body.rotation, targetRotation, blend));
        }

        protected abstract void SkipAnimation(ByteReader reader);
    }
}
