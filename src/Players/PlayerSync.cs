using System;
using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Players
{
    [Flags]
    public enum PlayerFlags : byte { Visible = 1, Crouching = 2, Lantern = 4, Flashlight = 8, Offering = 16 }

    /// <summary>Sends the local player's movement and shows everyone else's.</summary>
    public static class PlayerSync
    {
        private const float SendInterval = 1 / 30f;

        private static readonly Dictionary<byte, Puppet> puppets = new Dictionary<byte, Puppet>();
        private static readonly ByteWriter state = new ByteWriter();
        private static float nextSend;

        public static void Register()
        {
            Session.On(Msg.PlayerState, (sender, reader) =>
            {
                if (SceneWatcher.InHouse) PuppetOf(sender.Id)?.Read(reader);
            });
            Session.PlayerLeft += player => { if (puppets.Remove(player.Id, out Puppet puppet)) puppet.Remove(); };
        }

        public static void Build()
        {
            puppets.Clear();
            LocalPlayer.Build();
            Giving.Build();
            WindowClimb.Build();
            foreach (Player player in Session.Players)
                if (player != Session.Local) puppets[player.Id] = new Puppet(player);
        }

        public static Puppet PuppetOf(byte player) => puppets.TryGetValue(player, out Puppet puppet) ? puppet : null;

        /// <summary>A new day starts, so nobody lies on the floor any more.</summary>
        public static void OnNewDay()
        {
            foreach (Puppet puppet in puppets.Values) puppet.GetUp();
        }

        /// <summary>The teammate offering the item that this view is looking at, or null.</summary>
        public static Player OfferInView(Transform view)
        {
            foreach (KeyValuePair<byte, Puppet> teammate in puppets)
                if (teammate.Value.IsOfferInView(view)) return Session.Find(teammate.Key);
            return null;
        }

        public static float DistanceTo(byte player, Vector3 point)
        {
            if (player == Session.Local.Id) return Vector3.Distance(LocalPlayer.Feet, point);
            Puppet puppet = PuppetOf(player);
            return puppet == null || !puppet.HasPosition ? float.PositiveInfinity
                : Vector3.Distance(puppet.Feet, point);
        }

        public static void Update()
        {
            foreach (Puppet puppet in puppets.Values) puppet.Update();
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;

            PlayerFlags flags = 0;
            if (LocalPlayer.IsVisible && Session.Local.Status == PlayerStatus.Alive) flags |= PlayerFlags.Visible;
            if (LocalPlayer.IsCrouching) flags |= PlayerFlags.Crouching;
            if (LocalPlayer.HasLantern) flags |= PlayerFlags.Lantern;
            if (LocalPlayer.HasFlashlight) flags |= PlayerFlags.Flashlight;
            if (Giving.IsOffering) flags |= PlayerFlags.Offering;
            state.Clear().Byte((byte)flags).Vector(LocalPlayer.Feet).Float(LocalPlayer.Yaw).Float(LocalPlayer.Pitch)
                .Byte(HeldItems.Current);
            ViewTrack.Write(state);
            Session.Broadcast(Msg.PlayerState, state, false);
        }

        public static void LateUpdate()
        {
            Camera viewer = Game.Spectator.IsActive ? Game.Spectator.View : LocalPlayer.View;
            foreach (Puppet puppet in puppets.Values) puppet.LateUpdate(viewer);
        }
    }
}
