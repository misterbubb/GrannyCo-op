using System;
using GrannyCoop.Net;
using UnityEngine;

namespace GrannyCoop.Enemies
{
    /// <summary>A creature that uses an Animator: the rats, the skeleton and Little Santa.</summary>
    public class AnimatorEnemy : Enemy
    {
        private const float FadeSeconds = 0.15f;

        private readonly Animator animator;
        private readonly Func<bool> isHunting;
        private readonly bool blendsBySpeed;
        private int shownState;
        private Vector3 lastPosition;

        /// <param name="blendsBySpeed">True if the Animator has a Speed parameter to blend by.</param>
        public AnimatorEnemy(byte id, MonoBehaviour script, Func<bool> isHunting, bool blendsBySpeed =
            false) : base(id, script)
        {
            animator = script.gameObject.GetComponentInChildren<Animator>(true)
                ?? script.GetComponentInParent<Animator>();
            this.isHunting = isHunting;
            this.blendsBySpeed = blendsBySpeed;
        }

        public override void Follow()
        {
            base.Follow();
            if (!blendsBySpeed || ShouldThink || Time.deltaTime <= 0 || !IsPresent) return;
            float speed = Vector3.Distance(Body.position, lastPosition) / Time.deltaTime;
            lastPosition = Body.position;
            animator.SetFloat("Speed", speed, 0.15f, Time.deltaTime);
        }

        protected override bool IsHunting => isHunting();

        /// <summary>
        /// The two wandering creatures enable their agent some time after loading. That only works where they are
        /// run.
        /// </summary>
        protected override void OnGained()
        {
            if (!blendsBySpeed || agent == null) return;
            agent.updatePosition = true;
            agent.updateRotation = true;
            agent.isStopped = false;
            CoopLog.Trace(
                $"{Script.name} walks on from {Body.position}, {(agent.isOnNavMesh ? "on" : "off")} the floor it "
                + "knows");
        }

        protected override void WriteAnimation(ByteWriter writer) =>
            writer.Int(animator.GetCurrentAnimatorStateInfo(0).fullPathHash).Float(animator.speed);

        protected override void ReadAnimation(ByteReader reader)
        {
            int state = reader.Int();
            animator.speed = reader.Float();
            if (state == shownState || !animator.isActiveAndEnabled) return;
            shownState = state;
            animator.CrossFade(state, FadeSeconds, 0);
        }

        protected override void SkipAnimation(ByteReader reader) => reader.Skip(8);
    }

    /// <summary>The attic spider. Once dead it stays dead for everyone.</summary>
    public sealed class AtticSpider : AnimatorEnemy
    {
        private const float NestSize = 3;

        private readonly spiderControll spider;

        public AtticSpider(byte id, spiderControll spider) : base(id, spider, () => spider.huntPlayer) =>
            this.spider = spider;

        /// <summary>The script only has to clear the body away.</summary>
        public override bool ShouldThink => spider.spiderDead || base.ShouldThink;

        /// <summary>Its target is gone, so it returns to its nest.</summary>
        protected override void OnGained()
        {
            if (spider.spiderDead || spider.huntPlayer || spider.foodTime || spider.spiderStartEat) return;
            if (Vector3.Distance(Body.position, spider.spiderStartPosition.position) < NestSize) return;
            spider.spiderInNest = false;
            spider.spiderRunToNest = true;
        }
    }

    /// <summary>A creature that uses legacy animation clips: Granny and the spider mother.</summary>
    public abstract class ClipEnemy : Enemy
    {
        private const byte NoClip = 255;

        private readonly Animation animation;
        private readonly string[] clips;
        private byte shownClip = NoClip;

        protected ClipEnemy(byte id, MonoBehaviour script, Animation animation, params string[] clips) : base(id,
            script)
        {
            this.animation = animation;
            this.clips = clips;
        }

        protected override void WriteAnimation(ByteWriter writer)
        {
            byte current = NoClip;
            float strongest = 0;
            for (byte i = 0; i < clips.Length; i++)
            {
                if (!animation.IsPlaying(clips[i])) continue;
                float weight = animation[clips[i]].weight;
                if (weight < strongest) continue;
                strongest = weight;
                current = i;
            }
            writer.Byte(current).Float(current == NoClip ? 1 : animation[clips[current]].speed);
        }

        protected override void ReadAnimation(ByteReader reader)
        {
            byte clip = reader.Byte();
            float speed = reader.Float();
            if (clip >= clips.Length) return;
            animation[clips[clip]].speed = speed;
            if (clip == shownClip && animation.IsPlaying(clips[clip])) return;
            shownClip = clip;
            animation.CrossFade(clips[clip]);
            OnShown(clips[clip]);
        }

        /// <summary>Plays a new clip on a mirrored creature.</summary>
        protected virtual void OnShown(string clip) { }

        protected override void SkipAnimation(ByteReader reader) => reader.Skip(5);
    }

    public sealed class SpiderMother : ClipEnemy
    {
        private readonly MomSpiderHead head;

        public SpiderMother(byte id, MomSpiderHead head)
            : base(id, head, head.gameObject.GetComponentInChildren<Animation>(true), "idle", "walk", "eat",
                "gethit") => this.head = head;

        protected override bool IsHunting => head.Hunting;

        /// <summary>Forget the local player, or she would attack at once the next time she is near.</summary>
        protected override void OnLost()
        {
            if (head.Hunting)
            {
                momSpiderSounds music = head.momSpiderHuntingMusic.GetComponent<momSpiderSounds>();
                music.fadeUp = false;
                music.fadeDown = true;
            }
            head.Hunting = false;
            head.seePlayer = false;
            head.playerClose = false;
            head.keepGoing = false;
            head.momHaveScreamed = false;
            head.getShot = false;
        }

        protected override void OnGained()
        {
            if (!head.Hunting) head.newNav();
        }

        protected override void OnShown(string clip)
        {
            if (clip != "gethit") return;
            head.momGetShotSound.SetActive(false);
            // The object plays its sound when activated and deactivates itself again.
            head.momGetShotSound.SetActive(true);
        }
    }
}
