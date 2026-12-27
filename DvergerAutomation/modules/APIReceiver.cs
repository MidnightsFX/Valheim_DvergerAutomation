using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DvergerAutomation {
    /// <summary>
    /// Where other mods' copies of API/API.cs call in, by name: a method here never changes its name or what it takes, and none
    /// may have an overload. Only types of the game, Unity and .NET cross over, since each copy of that file has its own.
    /// </summary>
    public static class APIReceiver {
        // 0 until the mod has started: BepInEx may load this file for whoever asks for it although the mod itself could not start.
        public static int GetApiVersion() => DvergerAutomation.HarmonyInstance != null ? API.ApiVersion : 0;

        public static List<GameObject> GetAutosorters() => ContainerNetwork.LoadedHubs().Select(hub => hub.gameObject).ToList();

        public static List<GameObject> GetAutosortersAt(Vector3 point) => ContainerNetwork.HubsCovering(point).Select(hub => hub.gameObject).ToList();

        public static List<Container> GetChests(GameObject autosorter) {
            AutomationHub hub = autosorter != null ? autosorter.GetComponentInParent<AutomationHub>() : null;
            return hub != null ? ContainerNetwork.ContainersOf(new[] { hub }) : new List<Container>();
        }

        public static List<Container> GetChestsAt(Vector3 point) => ContainerNetwork.ContainersOf(ContainerNetwork.HubsCovering(point));

        public static Dictionary<string, int> GetResources(List<Container> chests) {
            Dictionary<string, int> counts = new Dictionary<string, int>(ContainerNetwork.CountAllInPool(ContainerNetwork.StillLinked(chests)));
            StorageReserve.AddTo(counts);
            return counts;
        }

        public static string Prepare(List<Container> chests, Dictionary<string, int> items) {
            switch (Check(ContainerNetwork.StillLinked(chests), items)) {
                case StorageReserve.Readiness.Covered: return nameof(API.Supply.Ready);
                case StorageReserve.Readiness.Pending: return nameof(API.Supply.Waiting);
                default: return nameof(API.Supply.Short);
            }
        }

        public static bool Take(List<Container> chests, Dictionary<string, int> items) {
            List<Container> pool = ContainerNetwork.StillLinked(chests);
            if (Check(pool, items) != StorageReserve.Readiness.Covered) { return false; }
            foreach (KeyValuePair<string, int> item in items) { CraftFromStoragePatches.Spend(pool, item.Key, item.Value, -1); }
            return true;
        }

        public static GameObject AddSwitch(Transform window) => CraftFromStorageToggle.AttachTo(window);

        private static StorageReserve.Readiness Check(List<Container> pool, Dictionary<string, int> items) =>
            StorageReserve.Ensure(pool, items.Where(item => item.Value > 0).ToList());
    }
}
