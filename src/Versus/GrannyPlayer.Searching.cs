using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    internal static partial class GrannyPlayer
    {
        /// <summary>Collects the trigger areas the game uses to offer hiding places.</summary>
        private static void FindHidingPlaces()
        {
            hidingPlaces.Clear();
            foreach (bedTrigger trigger in SceneIndex.Scripts<bedTrigger>())
            {
                Camera camera = trigger.transform.parent.gameObject.GetComponentInChildren<Camera>(true);
                Vector3 inside = camera.transform.position;
                bool isIn(Transform place) => Vector3.Distance(place.position, inside) < 1;
                Transform outside = isIn(ai.coffintargetTemp4) ? ai.PlayerCoffinPos
                    : isIn(ai.coffintargetTempBY) ? ai.PlayerCoffinBYPos
                    : isIn(ai.cartargetTemp) ? ai.PlayerCarPos : null;
                hidingPlaces.Add(new HidingPlace
                {
                    Area = trigger.GetComponent<BoxCollider>(), Inside = camera.transform,
                        Camera = GameCameras.NumberOf(camera), Outside = outside,
                    Prompt = outside == null ? "E to look under the bed"
                        : outside == ai.PlayerCarPos ? "E to search the car" : "E to open the coffin",
                });
            }
            CoopLog.Info(
                $"Granny can search {hidingPlaces.Count} hiding places, cameras "
                + $"{string.Join(", ", hidingPlaces.ConvertAll(place => place.Camera.ToString()))}");
        }

        /// <summary>The prompt also appears for empty hiding places, so a wrong guess costs time.</summary>
        /// <returns>True while there is one to search.</returns>
        private static bool OfferSearch(bool atDoor)
        {
            HidingPlace near =
                atDoor || GrannyTraps.IsKneeling || Round.DayIsEnding || !struck || Time.time < recoverUntil ? null
                : hidingPlaces.Find(place =>
                    IsInside(place.Area, LocalPlayer.Feet + Vector3.up * 0.8f) && IsFacing(place.Inside.position));
            Hud.ShowGive(near?.Prompt ?? string.Empty);
            if (near == null || LocalPlayer.IsMenuOpen || !Input.GetKeyDown(KeyCode.E)) return near != null;

            CoopLog.Info(
                $"Granny searches camera {near.Camera}, {Flat(near.Inside.position - LocalPlayer.Feet).magnitude:F1} "
                + $"away: {near.Prompt}. She is at {LocalPlayer.Feet}, it is at {near.Inside.position}");
            Hud.ShowGive(string.Empty);
            Hud.ShowTraps(string.Empty);
            HideDoorButton();
            searched = near;
            phase = Phase.Searching;
            searchStarted = Time.time;
            searchPlayed = -1;
            backUp = HoldLook;
            searchFrom = LocalPlayer.Feet;
            searchStand = searchFrom;
            Vector3 toGranny = Flat(searchFrom - near.Inside.position);
            if (near.Outside == null && toGranny.magnitude > BedDistance)
            {
                Vector3 closer = near.Inside.position + toGranny.normalized * BedDistance;
                closer.y = searchFrom.y;
                if (!IsBlocked(searchFrom + Vector3.up * 0.8f, closer + Vector3.up * 0.8f)) searchStand = closer;
            }
            Transform view = LocalPlayer.View.transform;
            searchLook = view.rotation;
            viewRest = view.localPosition;
            viewRestTurn = view.localRotation;
            SetSpeed(0);
            LocalPlayer.SetControl(false);
            legs.enabled = false;
            string clip = near.Outside == null ? "lookBed" : "Look";
            shownClip = clip;
            animation[clip].time = 0;
            animation[clip].speed = 1;
            animation.CrossFade(clip, 0.1f);
            return true;
        }

        private static bool IsFacing(Vector3 place)
        {
            Vector3 way = Flat(place - LocalPlayer.Feet);
            return way.magnitude < SearchReach
                && Vector3.Angle(Quaternion.Euler(0, LocalPlayer.Yaw, 0) * Vector3.forward, way) < SearchAngle;
        }

        /// <summary>
        /// Whether a point is inside a trigger. Unity's own method was stripped, and the loader's replacement always
        /// returns true.
        /// </summary>
        private static bool IsInside(BoxCollider area, Vector3 point)
        {
            Vector3 from = area.transform.InverseTransformPoint(point) - area.center, half = area.size * 0.5f;
            return Mathf.Abs(from.x) <= Mathf.Abs(half.x) && Mathf.Abs(from.y) <= Mathf.Abs(half.y)
                && Mathf.Abs(from.z) <= Mathf.Abs(half.z);
        }

        private static Vector3 Flat(Vector3 way) => new Vector3(way.x, 0, way.z);

        private static void Search()
        {
            float time = Time.time - searchStarted, before = searchPlayed;
            searchPlayed = time;
            LocalPlayer.Object.transform.position = Vector3.Lerp(searchFrom, searchStand,
                Mathf.SmoothStep(0, 1, time / 0.3f)) + Vector3.up * LocalPlayer.PivotToFeet;
            MoveBody();
            if (before < Decide && time >= Decide)
            {
                Player hidden = Occupant(searched);
                if (hidden != null)
                {
                    Find(hidden);
                    backUp = StareSeconds;
                }
                else
                {
                    CoopLog.Info("Nobody is in there");
                    GrannyVoice.OnNobodyThere();
                }
                // The victim falls in front of her.
                if (hidden != null && searched.Outside != null)
                {
                    EndSearch();
                    phase = Phase.Hunting;
                    return;
                }
            }
            // The end of this animation moves her across the room, so it is cut short.
            if (time >= HoldLook && time < backUp) animation[shownClip].speed = 0;
            if (before < backUp && time >= backUp) Show("idle");
            if (time < backUp + StandUpSeconds) return;
            EndSearch();
            phase = Phase.Hunting;
            recoverUntil = Time.time + SlowAfterSearch;
        }

        private static Player Occupant(HidingPlace place)
        {
            foreach (Player player in Session.Players)
            {
                if (CanBeCaught(player) && !PlayerSync.PuppetOf(player.Id).IsShown
                    && PlayerSync.PuppetOf(player.Id).Views.Camera == place.Camera)
                {
                    return player;
                }
            }
            return null;
        }

        private static void Find(Player hidden)
        {
            Vector3 own = LocalPlayer.Feet, feet = searched.Outside == null ? own
                : searched.Outside.position + Vector3.down * LocalPlayer.PivotToFeet;
            CoopLog.Info($"Found {hidden.Name}");
            Catch(new Knockdown { Victim = hidden.Id, UnderBed = searched.Outside == null, Feet = feet,
                Eyes = searched.Inside.position, From = own,
                Distance = Flat(searched.Inside.position - own).magnitude });
        }

        /// <summary>
        /// Turns the view to the hiding place. Returns false if her body is not attached to the camera.
        /// </summary>
        private static bool LookIn(Transform view)
        {
            float time = Time.time - searchStarted;
            bool bed = searched.Outside == null;
            if (bed)
            {
                // Near the floor the camera follows her head.
                head.localScale = Vector3.one * 0.001f;
                float down = Mathf.SmoothStep(0, 1, time / 0.3f)
                    * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(backUp, backUp + StandUpSeconds, time)));
                view.localPosition = viewRest;
                view.position =
                    Vector3.Lerp(view.position, head.position + body.forward * 0.35f + Vector3.up * 0.15f, down);
            }
            view.rotation = Quaternion.Slerp(searchLook,
                Quaternion.LookRotation(searched.Inside.position - view.position),
                Mathf.SmoothStep(0, 1, time / 0.35f));
            return !bed;
        }

        private static void EndSearch()
        {
            Transform view = LocalPlayer.View.transform, self = LocalPlayer.Object.transform,
                pivot = controller.m_Camera;
            Vector3 look = view.eulerAngles;
            self.rotation = Quaternion.Euler(0, look.y, 0);
            view.localPosition = viewRest;
            view.localRotation = viewRestTurn;
            // The mouse controls the pitch of this transform.
            pivot.localRotation = Quaternion.Euler(Mathf.DeltaAngle(0, look.x), 0, 0);
            // Otherwise the next mouse movement would snap back to the old direction.
            controller.m_MouseLook.Init(self, pivot);
            UseLegs();
            LocalPlayer.SetControl(true);
            lastFeet = LocalPlayer.Feet;
            shownClip = null;
        }

        private static bool Reaches(Player player, out float distance)
        {
            distance = float.PositiveInfinity;
            Puppet survivor = PlayerSync.PuppetOf(player.Id);
            if (survivor == null || !survivor.IsShown || survivor.IsClimbing) return false;

            Vector3 way = survivor.Feet - LocalPlayer.Feet;
            if (Mathf.Abs(way.y) > MaxHeightDifference) return false;
            way.y = 0;
            distance = way.magnitude;
            Vector3 forward = Quaternion.Euler(0, LocalPlayer.Yaw, 0) * Vector3.forward;
            if (distance > GrannyMode.Settings.Reach || distance > 0.8f && Vector3.Angle(forward, way) > SwingAngle)
                return false;
            return !IsBlocked(LocalPlayer.View.transform.position, survivor.Feet + Vector3.up * ChestHeight);
        }
    }
}
