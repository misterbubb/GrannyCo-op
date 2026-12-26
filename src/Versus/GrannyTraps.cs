using System.Collections.Generic;
using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// The bear traps of a player Granny. They are the game's own traps. She holds a key to place one and only has a
    /// few, but gets a trap back once it has snapped or was picked up. All traps are cleared at the end of a day.
    /// </summary>
    internal static class GrannyTraps
    {
        private const KeyCode Key = KeyCode.F; // The same key that opens a trap in the game.
        private const float InFront = 2.0f;
        private const float TrapSize = 0.7f;            // Half the width of a trap.
        private const float TakeSeconds = 1, TakeReach = 3.4f, TakeAngle = 40;
        private const float KneelSeconds = 0.3f, KneelDepth = 1.5f;
        private const float BetweenTraps = 5;
        private const float NearHidingPlace = 0.8f, NearCrawlspace = 1.2f;
        private const float SnappedSeconds = 10, StuckReach = 3;
        private const float KeepAlive = 1000;
        private const int Walls = 1;

        private sealed class Trap
        {
            public GameObject Object;
            public BearTrap Script;
            public float LastNeeded;    // The last time someone stood in it after it snapped.
            public bool HasSnapped;
        }

        private readonly struct Exit
        {
            public readonly Vector3 Place;
            public readonly float Radius;

            public Exit(Vector3 place, float radius)
            {
                Place = place;
                Radius = radius;
            }
        }

        private static readonly List<Trap> traps = new List<Trap>();
        private static readonly List<BoxCollider> beds = new List<BoxCollider>(), crawlspaces = new List<BoxCollider>();
        private static readonly List<Exit> exits = new List<Exit>();
        private static EnemyAIGranny ai;
        private static Image bar;
        private static GameObject model;        // The trap in her hands while she places it.
        private static AnimationState jaws;
        private static Trap taken;
        private static bool isWorking;
        private static float progress, kneel;
        private static Vector3 spot, viewRest;
        private static Quaternion turn, viewRestTurn;

        /// <summary>Kneeling, or getting up again.</summary>
        public static bool IsKneeling => kneel > 0;

        /// <summary>Busy with a trap and unable to move.</summary>
        public static bool IsWorking => isWorking;

        private static int Left => Mathf.RoundToInt(GrannyMode.Settings.Traps) - traps.Count;

        public static void Build()
        {
            ai = SceneIndex.Script<EnemyAIGranny>();
            traps.Clear();
            model = null;
            taken = null;
            isWorking = false;
            kneel = 0;

            removeBeartrap opener = SceneIndex.Script<removeBeartrap>();
            bar = opener.removeBar;
            opener.enabled = false; // It would reset the progress bar.
            bar.fillAmount = 0;

            beds.Clear();
            crawlspaces.Clear();
            foreach (bedTrigger place in SceneIndex.Scripts<bedTrigger>()) Add(beds, place);
            foreach (hideTrigger place in SceneIndex.Scripts<hideTrigger>()) Add(crawlspaces, place);
            foreach (crawlHoleTrigger place in SceneIndex.Scripts<crawlHoleTrigger>()) Add(crawlspaces, place);
            exits.Clear();
            foreach (KeyValuePair<uint, GameObject> item in SceneIndex.Objects)
                if (item.Value.name == "exitdoor") exits.Add(new Exit(item.Value.transform.position, 6));
            foreach (PlayerWindowController window in SceneIndex.Scripts<PlayerWindowController>())
                exits.Add(new Exit(window.transform.position, 4));
            foreach (CanJumpIn window in SceneIndex.Scripts<CanJumpIn>())
                exits.Add(new Exit(window.transform.position, 4));
            foreach (escapeSpiderCellarTrigger cellar in SceneIndex.Scripts<escapeSpiderCellarTrigger>())
                exits.Add(new Exit(cellar.transform.position, 6));
            foreach (elevatorController elevator in SceneIndex.Scripts<elevatorController>())
                exits.Add(new Exit(elevator.transform.position, 5));
            exits.Add(new Exit(Exits.WallHole, 6));
            CoopLog.Info(
                $"Granny has {Left} traps, and keeps them away from {beds.Count} hiding places, {crawlspaces.Count} "
                + $"crawlspaces and {exits.Count} ways out: "
                + $"{string.Join(" ", exits.ConvertAll(exit => exit.Place.ToString()))}");
        }

        private static void Add(List<BoxCollider> areas, Component place)
        {
            BoxCollider area = place.GetComponent<BoxCollider>();
            if (area != null) areas.Add(area);
        }

        /// <summary>The game removes its own traps after two minutes. These stay until they snap.</summary>
        public static void KeepSet(BearTrap trap)
        {
            if (GrannyMode.IsOn && !trap.beartrapOn && trap.timer < KeepAlive / 2) trap.timer = KeepAlive;
        }

        /// <summary>
        /// Another machine removed this trap. If the local player was caught in it, a teammate has freed them.
        /// </summary>
        public static void OnRemoved(GameObject item)
        {
            BearTrap trap = item.GetComponent<BearTrap>();
            if (trap == null || !trap.playerStuck) return;
            CoopLog.Info("A teammate opened the trap this player was in");
            LocalPlayer.GetOutOfTrap(trap);
        }

        /// <summary>The snap animation only plays on the other machines, so mark their copy as shut.</summary>
        public static void OnAnimated(Component target, string clip)
        {
            if (clip != "Beartrap") return;
            BearTrap trap = target.GetComponent<BearTrap>();
            if (trap != null) trap.beartrapOn = true;
        }

        /// <param name="isFree">True if she is free to start placing a trap.</param>
        public static void Update(bool isFree)
        {
            Watch();
            kneel = Mathf.Clamp01(kneel + (isWorking ? 1 : -1) * Time.deltaTime / KneelSeconds);
            if (isWorking)
            {
                Work();
                return;
            }

            Trap near = isFree ? TrapInFront() : null;
            Hud.ShowTraps(!isFree ? string.Empty
                : near != null ? "Hold F to take the trap back"
                : Left > 0 ? $"Hold F to set a trap   ({Left})" : "All your traps are set");
            if (!isFree || kneel > 0 || !Input.GetKeyDown(Key)) return;
            if (near != null)
            {
                spot = near.Object.transform.position;
                taken = near;
            }
            else
            {
                if (Left <= 0) return;
                string problem = FindSpot();
                if (problem != null)
                {
                    CoopLog.Trace($"No trap at {spot}: {problem}");
                    Hud.Announce(problem);
                    return;
                }
                taken = null;
                CreateModel();
            }
            isWorking = true;
            progress = 0;
            Transform view = LocalPlayer.View.transform;
            viewRest = view.localPosition;
            viewRestTurn = view.localRotation;
            LocalPlayer.SetControl(false);
            Hud.ShowTraps(string.Empty);
        }

        private static void Work()
        {
            bool isGone = taken != null && (taken.Object == null || HasSnapped(taken));
            if (!Input.GetKey(Key) || isGone)
            {
                Stop();
                return;
            }
            progress += Time.deltaTime / Mathf.Max(0.1f, taken != null ? TakeSeconds : GrannyMode.Settings.TrapSeconds);
            bar.gameObject.SetActive(true);
            bar.fillAmount = Mathf.Clamp01(progress);
            if (jaws != null) jaws.time = jaws.length * 0.98f * (1 - Mathf.SmoothStep(0, 1, progress));
            if (progress < 1) return;
            if (taken != null) Remove(taken, "Granny took a trap back"); else Set();
            Stop();
        }

        /// <summary>Cancels the current action. She still has to get up.</summary>
        private static void Stop()
        {
            isWorking = false;
            taken = null;
            jaws = null;
            if (model != null) Object.Destroy(model);
            model = null;
            bar.fillAmount = 0;
            LocalPlayer.SetControl(true);
        }

        /// <summary>Granny was knocked out, or the day is over.</summary>
        public static void Cancel()
        {
            if (isWorking) Stop();
            if (kneel > 0) RestView();
            kneel = 0;
            Hud.ShowTraps(string.Empty);
        }

        private static GameObject Original =>
            PlayerPrefs.GetInt("NightMareOnOff") == 1 ? ai.bearTrapOrganic : ai.bearTrap;

        /// <summary>A trap model for display, forced open.</summary>
        private static void CreateModel()
        {
            model = Object.Instantiate(Original, spot, turn);
            foreach (MonoBehaviour script in model.GetComponentsInChildren<MonoBehaviour>(true))
                Object.DestroyImmediate(script);
            foreach (Collider part in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(part);
            Object.DestroyImmediate(model.GetComponent<Rigidbody>());
            Animation animation = model.GetComponent<Animation>();
            jaws = animation["Beartrap"];
            if (jaws == null) return;
            animation.Play("Beartrap");
            jaws.speed = 0;
            jaws.time = jaws.length * 0.98f;
        }

        private static void Set()
        {
            WorldCapture.EnterScope();
            GameObject item = Object.Instantiate(Original, spot + Vector3.up * 0.04f, turn);
            BearTrap script = item.GetComponent<BearTrap>();
            if (script.BeartrapOnFloor != null) item.GetComponent<AudioSource>().PlayOneShot(script.BeartrapOnFloor, 1);
            WorldCapture.ExitScope();
            traps.Add(new Trap { Object = item, Script = script });
            CoopLog.Info($"Granny set a trap at {spot}, {Left} left");
        }

        private static void Remove(Trap trap, string why)
        {
            CoopLog.Info($"{why}, at {trap.Object.transform.position}");
            WorldCapture.EnterScope();
            Object.Destroy(trap.Object);
            WorldCapture.ExitScope();
            traps.Remove(trap);
        }

        private static bool HasSnapped(Trap trap) =>
            trap.Script.beartrapOn || trap.Object.CompareTag("BearTrapActivated");

        /// <summary>A snapped trap stays until nobody is in it, and then goes back to Granny.</summary>
        private static void Watch()
        {
            for (int i = traps.Count - 1; i >= 0; i--)
            {
                Trap trap = traps[i];
                if (trap.Object == null)
                {
                    traps.RemoveAt(i);
                    CoopLog.Info($"One of Granny's traps is gone, {Left} left to set");
                    continue;
                }
                if (!HasSnapped(trap)) continue;
                if (!trap.HasSnapped)
                {
                    trap.HasSnapped = true;
                    trap.LastNeeded = Time.time;
                    bool caught = trap.Object.CompareTag("BearTrapActivated") || IsSomeoneAt(trap);
                    CoopLog.Info(
                        $"A trap snapped at {trap.Object.transform.position}, "
                        + $"{(caught ? "with someone in it" : "but it is empty")}");
                    Hud.Announce(caught ? "Someone is in your trap" : "One of your traps snapped");
                    if (caught) GrannyVoice.OnTrapped();
                }
                if (IsSomeoneAt(trap)) trap.LastNeeded = Time.time;
                else if (Time.time - trap.LastNeeded > SnappedSeconds)
                    Remove(trap, "A snapped trap goes back to Granny");
            }
        }

        private static bool IsSomeoneAt(Trap trap)
        {
            foreach (Player player in Session.Players)
            {
                if (player.Status == PlayerStatus.Alive && PlayerSync.PuppetOf(player.Id)?.IsDown == false
                    && PlayerSync.DistanceTo(player.Id, trap.Object.transform.position) < StuckReach)
                {
                    return true;
                }
            }
            return false;
        }

        private static Trap TrapInFront()
        {
            Trap found = null;
            float nearest = TakeReach;
            foreach (Trap trap in traps)
            {
                if (trap.HasSnapped) continue;
                Vector3 way = trap.Object.transform.position - LocalPlayer.Feet;
                if (Mathf.Abs(way.y) > 1.5f) continue;
                way.y = 0;
                if (way.magnitude >= nearest || Vector3.Angle(Forward, way) > TakeAngle) continue;
                nearest = way.magnitude;
                found = trap;
            }
            return found;
        }

        private static Vector3 Forward => Quaternion.Euler(0, LocalPlayer.Yaw, 0) * Vector3.forward;

        /// <summary>
        /// Finds the position in front of her. Returns the reason why a trap can't go there, or null.
        /// </summary>
        private static string FindSpot()
        {
            Vector3 feet = LocalPlayer.Feet, forward = Forward, side = Vector3.Cross(Vector3.up, forward);
            turn = Quaternion.LookRotation(forward);
            spot = feet + forward * InFront;
            if (!FloorAt(spot, feet.y, out Vector3 middle)) return "No room for a trap here";
            spot = middle;
            Vector3 up = Vector3.up * 0.5f;
            if (IsBlocked(feet + up, spot + up)) return "No room for a trap here";
            foreach ((float ahead, float right) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
            {
                Vector3 corner = spot + (forward * ahead + side * right) * TrapSize;
                if (IsBlocked(spot + up, corner + up)) return "No room for a trap here";
                if (!FloorAt(corner, spot.y, out Vector3 ground) || Mathf.Abs(ground.y - spot.y) > 0.12f)
                    return "The floor is not flat here";
            }
            foreach (BoxCollider bed in beds)
                if (DistanceTo(bed, spot) < NearHidingPlace) return "Too close to a hiding place";
            foreach (BoxCollider hole in crawlspaces)
                if (DistanceTo(hole, spot) < NearCrawlspace) return "Too close to a crawlspace";
            foreach (Exit exit in exits)
            {
                Vector3 way = exit.Place - spot;
                if (Mathf.Abs(way.y) < 5 && new Vector2(way.x, way.z).magnitude < exit.Radius)
                    return "Too close to a way out";
            }
            foreach (Trap trap in traps)
            {
                if (Vector3.Distance(trap.Object.transform.position, spot) < BetweenTraps)
                    return "Too close to another trap";
            }
            return null;
        }

        private static bool FloorAt(Vector3 place, float level, out Vector3 floor)
        {
            place.y = level + 1.2f;
            bool found = Physics.Raycast(place, Vector3.down, out RaycastHit hit, 1.9f, Walls,
                QueryTriggerInteraction.Ignore);
            floor = found ? hit.point : place;
            return found && hit.normal.y > 0.95f && Mathf.Abs(hit.point.y - level) < 0.6f;
        }

        private static bool IsBlocked(Vector3 from, Vector3 to) =>
            Physics.Linecast(from, to, Walls, QueryTriggerInteraction.Ignore);

        /// <summary>Distance from a point on the floor to an area, or 0 inside it.</summary>
        private static float DistanceTo(BoxCollider area, Vector3 floor)
        {
            Vector3 point = floor + Vector3.up * 0.5f,
                local = area.transform.InverseTransformPoint(point) - area.center, half = area.size * 0.5f;
            half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
            Vector3 closest = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, -half.y, half.y),
                Mathf.Clamp(local.z, -half.z, half.z));
            return Vector3.Distance(area.transform.TransformPoint(closest + area.center), point);
        }

        /// <summary>
        /// Moves the camera down to the trap and back up. Runs last, after everything else has moved the camera.
        /// </summary>
        public static void LateUpdate()
        {
            if (kneel <= 0 && !isWorking) return;
            RestView();
            Transform view = LocalPlayer.View.transform;
            float down = Mathf.SmoothStep(0, 1, kneel);
            view.position += Vector3.down * (KneelDepth * down);
            view.rotation = Quaternion.Slerp(view.rotation,
                Quaternion.LookRotation(spot + Vector3.up * 0.2f - view.position), down * 0.9f);
        }

        private static void RestView()
        {
            Transform view = LocalPlayer.View.transform;
            view.localPosition = viewRest;
            view.localRotation = viewRestTurn;
        }
    }
}
