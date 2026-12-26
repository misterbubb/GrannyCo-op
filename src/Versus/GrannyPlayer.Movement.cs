using System;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    internal static partial class GrannyPlayer
    {
        private static void Walk()
        {
            GrannyModeSettings numbers = GrannyMode.Settings;
            float speed = Mathf.Lerp(numbers.WalkSpeed, numbers.ChaseSpeed, chase / numbers.ChaseSeconds);
            if (Time.time < recoverUntil) speed = numbers.MissSpeed;
            SetSpeed(LocalPlayer.IsMenuOpen || GrannyTraps.IsWorking ? 0 : speed);
            if (GrannyBounds.Correct(LocalPlayer.Feet, out Vector3 allowed))
            {
                legs.enabled = false; // The controller would overwrite the position.
                LocalPlayer.Object.transform.position = allowed + Vector3.up * LocalPlayer.PivotToFeet;
                UseLegs();
            }
            MoveBody();
        }

        /// <summary>Moves her body to the player and picks the matching animation.</summary>
        private static void MoveBody()
        {
            Vector3 feet = LocalPlayer.Feet, step = feet - lastFeet;
            lastFeet = feet;
            step.y = 0;
            if (Time.deltaTime > 0)
                moving = Mathf.Lerp(moving, step.magnitude / Time.deltaTime, 1 - Mathf.Exp(-12 * Time.deltaTime));
            body.SetPositionAndRotation(feet, Quaternion.Euler(0, LocalPlayer.Yaw, 0));

            if (phase == Phase.Searching || shownClip == "Hit" && animation.IsPlaying(shownClip)) return;
            if (moving > 0.5f)
            {
                animation["Walk"].speed = moving * WalkClipPerUnit;
                Show("Walk");
            }
            else
            {
                Show("idle");
            }
        }

        private static void Show(string clip)
        {
            if (shownClip == clip) return;
            shownClip = clip;
            animation.CrossFade(clip, 0.2f);
        }

        private static void SetSpeed(float speed)
        {
            controller.m_WalkSpeed = speed;
            controller.m_RunSpeed = speed; // The right Shift key switches to this one.
        }

        /// <summary>
        /// Doors work as they do for anyone. All other uses of the E key are left to the survivors: the window, the
        /// sauna bolt, levers, the elevator and the puzzles.
        /// </summary>
        /// <returns>True if she is looking at a door.</returns>
        private static bool UseDoors()
        {
            for (int i = swingingDoors.Count - 1; i >= 0; i--)
            {
                if (Time.time < swingingDoors[i].Until) continue;
                if (swingingDoors[i].Door != null) Physics.IgnoreCollision(legs, swingingDoors[i].Door, false);
                swingingDoors.RemoveAt(i);
            }

            Transform ray = doors.transform;
            bool found = Physics.Raycast(ray.position, ray.forward, out RaycastHit hit, DoorReach, ~(1 << PlayerLayer));
            string tag = found ? hit.collider.gameObject.tag : string.Empty;
            bool isDoor = Array.Exists(doorTags, start => tag.StartsWith(start, StringComparison.Ordinal));
            if (!isDoor)
            {
                HideDoorButton();
                return false;
            }
            OpenCloseDoorVind hers = tag == "innerdoorLocked" ? hit.collider.GetComponent<OpenCloseDoorVind>() : null;
            if (hers != null)
            {
                // The game's script would only rattle at it.
                doors.enabled = false;
                doors.openTheDoor = false;
                doors.openDoorButton.SetActive(true);
                if (LocalPlayer.IsMenuOpen || !Input.GetKeyDown(KeyCode.E) || hers.DoorMoving) return true;
                CoopLog.Info($"Granny opens {hers.name} at {hers.transform.position} with her key");
                WorldCapture.EnterScope();
                hers.GetComponent<Animation>().Play("InnerdoorOpen");
                WorldCapture.ExitScope();
                WalkThrough(hit.collider.gameObject);
                return true;
            }
            doors.enabled = true;
            if (LocalPlayer.IsMenuOpen || !Input.GetKeyDown(KeyCode.E)
                || tag.EndsWith("Locked", StringComparison.Ordinal))
            {
                return true;
            }
            WalkThrough(hit.collider.gameObject);
            return true;
        }

        /// <summary>Lets a moving door pass through whoever opened it instead of pinning them to the wall.</summary>
        private static void WalkThrough(GameObject leaf)
        {
            foreach (Collider door in leaf.GetComponents<Collider>())
            {
                if (door.isTrigger) continue;
                Physics.IgnoreCollision(legs, door, true);
                swingingDoors.Add((door, Time.time + DoorSwingSeconds));
            }
        }

        private static void HideDoorButton()
        {
            if (!doors.enabled && !doors.openDoorButton.activeSelf) return;
            doors.enabled = false;
            doors.openTheDoor = false;
            doors.openDoorButton.SetActive(false);
        }

        /// <summary>
        /// Survivors can lock her in. With the steam on she passes out, without it the bolt gives way after a while.
        /// </summary>
        private static void SitInSauna()
        {
            if (!ai.bastuBomNere || !IsInside(sauna, LocalPlayer.Feet + Vector3.up))
            {
                saunaSeconds = 0;
                steamSeconds = 0;
                return;
            }
            saunaSeconds += Time.deltaTime;
            if (ai.bastuswitchOn) steamSeconds += Time.deltaTime;
            if (steamSeconds >= SteamSeconds && !IsSteamed)
            {
                CoopLog.Info("The steam in the sauna got to Granny");
                ai.seePlayer = false; // The AI step for this must not notice the player inside her.
                ai.grannyIsFollow = false;
                ai.grannyInBastu = true;
                ai.bastuTimer = 0;
                IsSteamed = true;
            }
            else if (saunaSeconds >= BoltHoldsSeconds && ai.bastuDoor.CompareTag("bastudoorLocked"))
            {
                CoopLog.Info("The bolt of the sauna gave way");
                WorldCapture.EnterScope();
                ai.bastuDoor.tag = "innerdoorClosed";
                WorldCapture.ExitScope();
                Hud.Announce("The bolt gave way");
            }
        }
    }
}
