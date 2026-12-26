using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GrannyCoop.Net;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// What a player is carrying. InventoryController has one flag and one hand model per item, such as haveHammare
    /// and hammare. The index in this list is the item's network ID.
    /// </summary>
    public static class HeldItems
    {
        public const byte None = 255;
        private const float TakeRaceSeconds = 1.5f;

        private sealed class Item
        {
            public FieldRef<bool> Held;
            public PropertyInfo HandModel;
            public PropertyInfo Dropped;
        }

        private static readonly List<Item> items = FindItems();
        private static readonly Dictionary<uint, float> recentTakes = new Dictionary<uint, float>();
        private static InventoryController inventory;
        private static GameObject dropped;
        private static bool mustEmpty;

        public static void Build()
        {
            inventory = SceneIndex.Script<InventoryController>();
            recentTakes.Clear();
            mustEmpty = false;

            // An item missing from this list would not appear for the others when dropped.
            string[] missing = (from item in items
                                let prefab = (Transform)item.Dropped.GetValue(inventory)
                                where prefab == null || !Prefabs.TryGetName(prefab.m_CachedPtr, out _)
                                select item.Dropped.Name).ToArray();
            if (missing.Length > 0)
                throw new InvalidOperationException($"No prefab found for: {string.Join(", ", missing)}");
            CoopLog.Info($"All {items.Count} items can be carried and dropped");
        }

        public static byte Current
        {
            get
            {
                for (int i = 0; i < items.Count; i++) if (items[i].Held.Get(inventory)) return (byte)i;
                return None;
            }
        }

        public static GameObject HandModel(byte item) =>
            item < items.Count ? (GameObject)items[item].HandModel.GetValue(inventory) : null;

        /// <summary>The world version of the item, in its real size.</summary>
        public static GameObject Prefab(byte item) => ((Transform)items[item].Dropped.GetValue(inventory)).gameObject;

        public static bool Holds(byte item) => !mustEmpty && item != None && Current == item;

        internal static void NoteLocalTake(uint obj) => recentTakes[obj] = Time.unscaledTime;

        /// <summary>
        /// Two players can grab the same item at the same moment. The one with the lower ID keeps it.
        /// </summary>
        internal static void OnRemoteTake(Player taker, uint obj)
        {
            if (!recentTakes.Remove(obj, out float when) || Time.unscaledTime - when > TakeRaceSeconds) return;
            if (taker.Id > Session.Local.Id) return;
            CoopLog.Info($"{taker.Name} was first to take {SceneIndex.Describe(obj)}");
            Empty();
        }

        /// <summary>
        /// Removes the carried item because a teammate has it now. Takes effect on the next update.
        /// </summary>
        internal static void Empty() => mustEmpty = true;

        /// <summary>Called for every item dropped by the player's own game.</summary>
        internal static void NoteDropped(GameObject item) => dropped ??= item;

        /// <summary>
        /// Lets the game drop the item, which also resets everything tied to it, and removes it before anyone sees
        /// it. A dart in the crossbow does fall down.
        /// </summary>
        public static void Update()
        {
            if (!mustEmpty) return;
            mustEmpty = false;
            if (Current == None) return;
            dropped = null;
            inventory.CheckInventory();
            if (dropped == null)
            {
                CoopLog.Error("The game dropped nothing");
                return;
            }
            WorldCapture.EnterScope();
            UnityEngine.Object.Destroy(dropped);
            WorldCapture.ExitScope();
        }

        private static List<Item> FindItems()
        {
            const string prefix = "have";
            PropertyInfo[] properties = typeof(InventoryController).GetProperties();
            return (from flag in properties
                    where flag.PropertyType == typeof(bool) && flag.Name.StartsWith(prefix)
                    let model = properties.FirstOrDefault(other => other.PropertyType == typeof(GameObject)
                        && other.Name.Equals(flag.Name.Substring(prefix.Length), StringComparison.OrdinalIgnoreCase))
                    where model != null
                    let dropped = properties.FirstOrDefault(other => other.PropertyType == typeof(Transform)
                        && other.Name.Equals("new" + flag.Name.Substring(prefix.Length),
                            StringComparison.OrdinalIgnoreCase))
                    where dropped != null
                    orderby flag.Name
                    select new Item { Held = new FieldRef<bool>(typeof(InventoryController), flag.Name),
                        HandModel = model, Dropped = dropped }).ToList();
        }
    }
}
