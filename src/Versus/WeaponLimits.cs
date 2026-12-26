using System.Collections.Generic;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// Limits the weapons against a player Granny. In the base game the dart and the freeze trap can be reused right
    /// away. Every machine sees the same hits and counts them itself. Only the pepper spray has to be synced, because
    /// the game counts it per player.
    /// </summary>
    internal static class WeaponLimits
    {
        private const string DartPrefab = "ShootArrowParent", DartTag = "arrow", TrapTag = "freezetrap",
            NoTag = "Untagged";
        private const float DropHeight = 1.5f;
        private const float SeesTrapWithin = 30;

        private static readonly List<GrannyGoneText> signs = new List<GrannyGoneText>();
        private static readonly List<freezeTrap> emptyTraps = new List<freezeTrap>();
        private static EnemyAIGranny ai;
        private static InventoryController pockets;
        private static checkSprayCounter can;
        private static bool wasShot, wasFrozen, wasGone, dartIsDue;
        private static int darts, freezes; // Used today.
        private static float sprays;
        private static Vector3 dartPlace;

        public static void Register() => Session.On(Msg.Sprayed, (sender, reader) =>
        {
            int used = reader.Byte();
            if (!SceneWatcher.InHouse || !GrannyMode.IsOn || sender == Session.Local || can == null) return;
            can.sprayCounter = sprays = Mathf.Max(0, can.sprayCounter - used);
            CoopLog.Info($"{sender.Name} used the pepper spray, {sprays} left");
        });

        public static void Build()
        {
            signs.Clear();
            emptyTraps.Clear();
            wasShot = wasFrozen = wasGone = dartIsDue = false;
            darts = freezes = 0;
            if (!GrannyMode.IsOn) return;
            ai = SceneIndex.Script<EnemyAIGranny>();
            pockets = SceneIndex.Script<InventoryController>();
            can = SceneIndex.Script<checkSprayCounter>();
            foreach (GameObject sign in new[]
            {
                ai.grannyGoneEasyText1, ai.grannyGoneNormalText1, ai.grannyGoneHardText1, ai.grannyGoneExtremeText1,
                ai.grannyGoneEasyShotText, ai.grannyGoneNormalShotText, ai.grannyGoneHardShotText,
                ai.grannyGoneExtremeShotText,
            })
            {
                if (sign != null) signs.Add(sign.GetComponent<GrannyGoneText>());
            }
            if (GrannyMode.Settings.Sprays > 0) can.sprayCounter = GrannyMode.Settings.Sprays;
            sprays = can.sprayCounter;

            int shells = LimitShells(GameObject.Find("Ammo_Garage")?.transform);
            // Activated together with the shotgun.
            Transform more = SceneIndex.Script<DeliverShotgunParts>().moreAmmo?.transform;
            for (int i = 0; more != null && i < more.childCount; i++) shells += LimitShells(more.GetChild(i));
            CoopLog.Info(
                $"Against Granny there are {shells} shells and {sprays} sprays in the house, "
                + $"{GrannyMode.Settings.Darts} dart hits and {GrannyMode.Settings.Freezes} freezes a day");
        }

        /// <summary>Removes surplus shells from one pile. Returns how many are left.</summary>
        private static int LimitShells(Transform heap)
        {
            if (heap == null) return 0;
            int most = (int)GrannyMode.Settings.Shells, left = 0;
            for (int i = 0; i < heap.childCount; i++)
            {
                if (most <= 0 || left < most) left++;
                else heap.GetChild(i).gameObject.SetActive(false);
            }
            return left;
        }

        public static void Update()
        {
            foreach (GrannyGoneText sign in signs)
            {
                // The game shows a picture with the knockout time of the difficulty, which does not apply here.
                if (sign == null) continue;
                sign.textOnOff = false;
                if (sign.text != null && sign.text.enabled) sign.text.enabled = false;
            }
            ShareSpray();
            if (ai.hitByArrow && !wasShot) OnDart();
            if (ai.freeze && !wasFrozen) OnFreeze();
            bool isGone = ai.hitByArrow || ai.hitByGun || ai.hitByCar || ai.freeze || ai.bastuKilled;
            if (isGone && !wasGone && !GrannyMode.IsGranny)
                Hud.Announce($"Granny is gone for {Mathf.CeilToInt(GrannyMode.KnockoutLeft)} seconds");
            wasShot = ai.hitByArrow;
            wasFrozen = ai.freeze;
            wasGone = isGone;

            foreach (freezeTrap trap in emptyTraps)
            {
                if (trap == null) continue;
                trap.trapActivated = false;
                // The game would re-arm it after a few seconds.
                if (trap.gameObject.CompareTag(TrapTag)) trap.gameObject.tag = NoTag;
            }
            if (dartIsDue && Session.IsHost && Round.HasBegun && !Round.DayIsEnding) ReturnDart();
        }

        public static void OnNewDay()
        {
            foreach (freezeTrap trap in emptyTraps)
                if (trap != null) trap.gameObject.tag = TrapTag;
            emptyTraps.Clear();
            dartIsDue = GrannyMode.Settings.Darts > 0 && darts >= GrannyMode.Settings.Darts;
            darts = freezes = 0;
        }

        private static void ShareSpray()
        {
            int used = Mathf.RoundToInt(sprays - can.sprayCounter);
            if (used <= 0) return;
            sprays = can.sprayCounter;
            CoopLog.Info($"This player used the pepper spray, {sprays} left");
            Session.Broadcast(Msg.Sprayed, new ByteWriter().Byte((byte)used));
        }

        /// <summary>There is only one dart. Without this it could be pulled out of her and fired again.</summary>
        private static void OnDart()
        {
            darts++;
            dartPlace = EnemySync.Granny.Body.position + Vector3.up * DropHeight;
            bool isLast = GrannyMode.Settings.Darts > 0 && darts >= GrannyMode.Settings.Darts;
            CoopLog.Info(
                $"Granny was hit by dart {darts} of the day at "
                + $"{dartPlace}{(isLast ? ", which stays away until tomorrow" : string.Empty)}");
            if (!isLast) return;
            foreach (GameObject dart in GameObject.FindGameObjectsWithTag(DartTag)) Object.Destroy(dart);
            if (pockets.havearmborst && Session.Local.Status == PlayerStatus.Alive)
                Hud.Think("She took the dart with her. It may turn up again tomorrow");
        }

        private static void OnFreeze()
        {
            freezes++;
            bool isLast = GrannyMode.Settings.Freezes > 0 && freezes >= GrannyMode.Settings.Freezes;
            CoopLog.Info(
                $"Granny was frozen for time {freezes} of the "
                + $"day{(isLast ? ", so the trap is empty until tomorrow" : string.Empty)}");
            if (!isLast) return;
            foreach (freezeTrap trap in Resources.FindObjectsOfTypeAll<freezeTrap>())
                if (trap.gameObject.activeInHierarchy) emptyTraps.Add(trap);
            if (Session.Local.Status == PlayerStatus.Alive
                && Vector3.Distance(LocalPlayer.Feet, EnemySync.Granny.Body.position) < SeesTrapWithin)
            {
                Hud.Think("The trap is empty. It needs until tomorrow");
            }
        }

        /// <summary>Host only: puts the dart back where she was hit.</summary>
        private static void ReturnDart()
        {
            dartIsDue = false;
            GameObject prefab = Prefabs.Find(DartPrefab);
            if (prefab == null)
            {
                CoopLog.Warn("There is no dart to bring back");
                return;
            }
            WorldCapture.EnterScope();
            try
            {
                Object.Instantiate(prefab, dartPlace, Quaternion.identity);
            }
            finally
            {
                WorldCapture.ExitScope();
            }
            CoopLog.Info($"The dart is back at {dartPlace}");
        }
    }
}
