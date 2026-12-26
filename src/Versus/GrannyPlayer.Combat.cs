using System.Collections.Generic;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    internal static partial class GrannyPlayer
    {
        /// <summary>
        /// She speeds up for as long as she can see someone, so survivors have to break her line of sight.
        /// </summary>
        private static void Look()
        {
            Transform view = LocalPlayer.View.transform;
            byte seen = GrannyMode.Nobody;
            float nearest = SightRange;
            foreach (Player player in Session.Players)
            {
                Puppet survivor = CanBeCaught(player) ? PlayerSync.PuppetOf(player.Id) : null;
                if (survivor == null || !survivor.IsShown) continue;
                Vector3 chest = survivor.Feet + Vector3.up * ChestHeight, way = chest - view.position;
                if (way.magnitude >= nearest || Vector3.Angle(view.forward, way) > SightAngle
                    || IsBlocked(view.position, chest))
                {
                    continue;
                }
                nearest = way.magnitude;
                seen = player.Id;
            }

            if (seen != GrannyMode.Nobody)
            {
                lastSeen = Time.time;
                if (seen != target) SetTarget(seen);
            }
            else if (target != GrannyMode.Nobody && Time.time - lastSeen > LoseSeconds)
            {
                LoseTarget();
                GrannyVoice.OnLost();
            }

            float change = seen != GrannyMode.Nobody ? 1 : Time.time - lastSeen < SightMemory ? 0 : -CoolDownRate;
            chase = Mathf.Clamp(chase + change * Time.deltaTime, 0, GrannyMode.Settings.ChaseSeconds);
        }

        private static void SetTarget(byte player)
        {
            CoopLog.Trace(
                $"Chasing {Session.Find(player)?.Name}, {PlayerSync.DistanceTo(player, LocalPlayer.Feet):F1} away");
            if (target == GrannyMode.Nobody) GrannyVoice.OnSeen();
            target = player;
            Session.Broadcast(Msg.Chased, new ByteWriter().Byte(player));
        }

        private static void LoseTarget()
        {
            if (target == GrannyMode.Nobody) return;
            CoopLog.Trace($"Lost {Session.Find(target)?.Name} with {chase:F1} s of speed built up");
            target = GrannyMode.Nobody;
            Session.Broadcast(Msg.Chased, new ByteWriter().Byte(GrannyMode.Nobody));
        }

        /// <summary>Everyone counts as alive again once a day ends, even though nobody is up yet.</summary>
        private static bool CanBeCaught(Player player) => player.Status == PlayerStatus.Alive && !Round.DayIsEnding
            && PlayerSync.PuppetOf(player.Id)?.IsDown == false;

        private static bool IsBlocked(Vector3 from, Vector3 to) =>
            Physics.Linecast(from, to, Walls, QueryTriggerInteraction.Ignore);

        private static void Swing()
        {
            float blow = swungAt + BlowSeconds;
            if (!struck && Time.time >= blow)
            {
                struck = true;
                Strike();
            }
            if (!struck || Time.time < recoverUntil || LocalPlayer.IsMenuOpen || !Input.GetMouseButtonDown(0)) return;
            swungAt = Time.time;
            struck = false;
            PlaySwing();
        }

        private static void PlaySwing()
        {
            shownClip = "Hit";
            animation["Hit"].speed = SwingSpeed;
            animation["Hit"].time = 0;
            animation.CrossFade("Hit", 0.08f);
        }

        /// <summary>
        /// Hits the nearest survivor in front of her. Someone hiding has to be searched for instead.
        /// </summary>
        private static void Strike()
        {
            recoverUntil = Time.time + GrannyMode.Settings.MissSeconds;
            Player victim = null;
            float nearest = float.PositiveInfinity;
            foreach (Player player in Session.Players)
            {
                if (!CanBeCaught(player) || !Reaches(player, out float distance) || distance >= nearest) continue;
                nearest = distance;
                victim = player;
            }
            if (victim == null)
            {
                CoopLog.Trace($"Swung and missed: {WhyNot()}");
                return;
            }
            CoopLog.Info($"Hit {victim.Name}, {nearest:F1} away, {chase:F1} s into the chase");
            Catch(new Knockdown { Victim = victim.Id, Feet = PlayerSync.PuppetOf(victim.Id).Feet,
                From = LocalPlayer.Feet, Distance = nearest });
        }

        private static void Catch(Knockdown how)
        {
            LoseTarget();
            Session.Broadcast(Msg.Struck, Write(how));
            GrannyEnding.Remember(how.Victim);
            GrannyVoice.OnCatch();
            PlayerSync.PuppetOf(how.Victim).KnockDown(how);
            SceneIndex.Script<playerCaught>().soundHolder.GetComponent<soundEffects>().playerGetHit();
        }

        private static ByteWriter Write(Knockdown how)
        {
            ByteWriter writer = new ByteWriter();
            how.Write(writer);
            return writer;
        }

        /// <summary>Logs why each survivor was not hit.</summary>
        private static string WhyNot()
        {
            List<string> reasons = new List<string>();
            foreach (Player player in Session.Players)
            {
                Puppet survivor = PlayerSync.PuppetOf(player.Id);
                if (survivor == null || player.Status != PlayerStatus.Alive) continue;
                Vector3 way = survivor.Feet - LocalPlayer.Feet, level = new Vector3(way.x, 0, way.z);
                float angle = Vector3.Angle(Quaternion.Euler(0, LocalPlayer.Yaw, 0) * Vector3.forward, level);
                bool blocked = IsBlocked(LocalPlayer.View.transform.position, survivor.Feet + Vector3.up * ChestHeight);
                string state = survivor.IsClimbing ? "in the window"
                    : survivor.IsShown ? "visible" : $"in camera {survivor.Views.Camera}";
                if (blocked) state += ", behind something";
                reasons.Add($"{player.Name} {state}, {level.magnitude:F1} away, {way.y:F1} higher, {angle:F0} degrees "
                    + "off");
            }
            return reasons.Count == 0 ? "nobody is left" : string.Join("; ", reasons);
        }
    }
}
