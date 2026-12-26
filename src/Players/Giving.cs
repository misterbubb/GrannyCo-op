using System.Linq;
using GrannyCoop.Net;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>
    /// Handing an item to a teammate. One player presses G to hold it out. For the others it becomes a real item that
    /// the game's own script can pick up, so item names, sounds and swapping work as usual.
    /// </summary>
    public static class Giving
    {
        private const KeyCode Key = KeyCode.G;
        private const float ReachSpeed = 5;

        // How far the hand moves in first person.
        private static readonly Vector3 stretch = new Vector3(-0.07f, 0.05f, 0.14f);

        internal static Vector3 Stretch(float reach) => stretch * Mathf.SmoothStep(0, 1, reach);

        private static GameObject hand;
        private static Vector3 handAtRest;
        private static float reach;

        /// <summary>True while this player holds an item out.</summary>
        public static bool IsOffering { get; private set; }

        public static void Register()
        {
            Session.On(Msg.TakeItem, (taker, reader) =>
            {
                byte item = reader.Byte();
                if (!SceneWatcher.InHouse) return;
                if (!HeldItems.Holds(item))
                {
                    CoopLog.Info($"{taker.Name} tried to take item {item}, which is gone");
                    Session.SendTo(taker.Id, Msg.TakeRefused, new ByteWriter().Byte(item));
                    return;
                }
                CoopLog.Info($"{taker.Name} took item {item} from this player");
                IsOffering = false;
                HeldItems.Empty();
                Hud.Announce($"{taker.Name} took it");
            });
            Session.On(Msg.TakeRefused, (giver, reader) =>
            {
                byte item = reader.Byte();
                CoopLog.Info($"{giver.Name} no longer had item {item}");
                if (!SceneWatcher.InHouse || !HeldItems.Holds(item)) return;
                HeldItems.Empty();
                Hud.Announce($"{giver.Name} no longer has it");
            });
        }

        public static void Build()
        {
            IsOffering = false;
            hand = null;
            reach = 0;
        }

        /// <summary>The local player has just picked up what a teammate was offering.</summary>
        internal static void OnTaken(Player giver, byte item)
        {
            CoopLog.Info($"Took item {item} from {giver.Name}");
            Session.SendTo(giver.Id, Msg.TakeItem, new ByteWriter().Byte(item));
        }

        public static void Update()
        {
            if (GrannyMode.IsGranny) return;
            byte item = HeldItems.Current;
            bool canGive = item != HeldItems.None && LocalPlayer.IsVisible && Session.Local.Status == PlayerStatus.Alive
                && Session.Players.Any(player => player != Session.Local && player.Status == PlayerStatus.Alive);
            if (!canGive)
            {
                IsOffering = false;
            }
            else if (Input.GetKeyDown(Key) && !LocalPlayer.IsMenuOpen)
            {
                IsOffering = !IsOffering;
                CoopLog.Info(IsOffering ? $"Holding out item {item}" : "Stopped holding the item out");
            }

            Hud.ShowGive(!canGive ? string.Empty : IsOffering ? "Holding it out   -   G to stop" : "G to Give");
            Player giver = LocalPlayer.IsVisible ? PlayerSync.OfferInView(LocalPlayer.View.transform) : null;
            Hud.ShowTake(giver == null ? string.Empty : $"E to take from {giver.Name}");
            MoveHand(HeldItems.HandModel(item));
        }

        /// <summary>Moves the first-person hand forward while the item is held out.</summary>
        private static void MoveHand(GameObject current)
        {
            if (current != hand)
            {
                if (hand != null) hand.transform.localPosition = handAtRest;
                hand = current;
                reach = 0;
                IsOffering = false; // Holding out one item doesn't offer the next one.
                if (hand != null) handAtRest = hand.transform.localPosition;
            }
            if (hand == null) return;
            float wanted = IsOffering ? 1 : 0;
            if (reach == wanted) return;
            reach = Mathf.MoveTowards(reach, wanted, ReachSpeed * Time.deltaTime);
            hand.transform.localPosition = handAtRest + Stretch(reach);
        }
    }
}
