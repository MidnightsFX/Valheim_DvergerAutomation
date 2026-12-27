using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DvergerAutomation {

    /// <summary>
    /// Reads and spends what is in the chests Dvergr Automation's Autosorters link. Copy this file into your mod as it is: it
    /// needs no reference to the other mod, and without that mod every call does nothing. README.md beside it has examples.
    ///
    /// Everything is as the local player has it. The chests are those they may open, a dedicated server has none, and there are
    /// none while the server has the Autosorter off or the player has crafting from storage switched off.
    ///
    /// Items go by their shared name, such as "$item_bronze", as the game's own inventories count them. Enchanted gear is never
    /// counted or taken.
    ///
    /// Call from the game's main thread. Every list and dictionary returned is a copy that is yours to keep and change.
    /// </summary>
    public static class API {
        /// <summary>The API version of this file.</summary>
        public const int ApiVersion = 1;

        /// <summary>The mod's GUID, for a soft dependency.</summary>
        public const string PluginGUID = "MidngightsFX.DvergerAutomation";

        /// <summary>Whether materials can be taken out of chests at once.</summary>
        public enum Supply {
            /// <summary>The chests do not hold enough.</summary>
            Short,
            /// <summary>There is enough, but some is in a chest another player's game runs. It has been sent for: ask again next frame.</summary>
            Waiting,
            /// <summary><see cref="Take"/> will succeed if called now.</summary>
            Ready,
        }

        private static readonly MethodInfo GetApiVersionMethod;
        private static readonly MethodInfo GetAutosortersMethod;
        private static readonly MethodInfo GetAutosortersAtMethod;
        private static readonly MethodInfo GetChestsMethod;
        private static readonly MethodInfo GetChestsAtMethod;
        private static readonly MethodInfo GetResourcesMethod;
        private static readonly MethodInfo PrepareMethod;
        private static readonly MethodInfo TakeMethod;
        private static readonly MethodInfo AddSwitchMethod;

        static API() {
            Type receiver = Type.GetType("DvergerAutomation.APIReceiver, DvergerAutomation");
            if (receiver == null) { return; }

            GetApiVersionMethod = receiver.GetMethod("GetApiVersion");
            GetAutosortersMethod = receiver.GetMethod("GetAutosorters");
            GetAutosortersAtMethod = receiver.GetMethod("GetAutosortersAt");
            GetChestsMethod = receiver.GetMethod("GetChests");
            GetChestsAtMethod = receiver.GetMethod("GetChestsAt");
            GetResourcesMethod = receiver.GetMethod("GetResources");
            PrepareMethod = receiver.GetMethod("Prepare");
            TakeMethod = receiver.GetMethod("Take");
            AddSwitchMethod = receiver.GetMethod("AddSwitch");
        }

        /// <summary>True when Dvergr Automation is installed, has started and has this API.</summary>
        public static bool IsAvailable => InstalledApiVersion > 0;

        /// <summary>
        /// The API version of the installed mod, 0 when there is none, it has not started or it is older than the API. A call that
        /// is newer than the installed mod does nothing.
        /// </summary>
        public static int InstalledApiVersion => GetApiVersionMethod == null ? 0 : (int)GetApiVersionMethod.Invoke(null, null);

        /// <summary>Every Autosorter loaded around the player, those without the core they need included.</summary>
        public static List<GameObject> GetAutosorters() =>
            (List<GameObject>)Call(GetAutosortersMethod) ?? new List<GameObject>();

        /// <summary>The working Autosorters whose range covers a point.</summary>
        public static List<GameObject> GetAutosorters(Vector3 point) =>
            (List<GameObject>)Call(GetAutosortersAtMethod, point) ?? new List<GameObject>();

        /// <summary>The chests one Autosorter links, boats and carts in its range among them.</summary>
        /// <param name="autosorter">The piece, or any object on it.</param>
        public static List<Container> GetChests(GameObject autosorter) =>
            (List<Container>)Call(GetChestsMethod, autosorter) ?? new List<Container>();

        /// <summary>
        /// The chests of all Autosorters whose range covers a point, each once however many link it. At a crafting station's
        /// position these are the chests that station crafts from.
        /// </summary>
        public static List<Container> GetChests(Vector3 point) =>
            (List<Container>)Call(GetChestsAtMethod, point) ?? new List<Container>();

        /// <summary>
        /// How much of each item linked chests hold together. A chest given twice counts once, and one that is no longer linked
        /// does not count.
        /// </summary>
        public static Dictionary<string, int> GetResources(List<Container> chests) =>
            (Dictionary<string, int>)Call(GetResourcesMethod, chests) ?? new Dictionary<string, int>();

        /// <summary>How much of each item the chests one Autosorter links hold.</summary>
        public static Dictionary<string, int> GetResources(GameObject autosorter) => GetResources(GetChests(autosorter));

        /// <summary>How much of each item the chests of all Autosorters that cover a point hold.</summary>
        public static Dictionary<string, int> GetResources(Vector3 point) => GetResources(GetChests(point));

        /// <summary>
        /// Whether these items can be taken from the chests, and sends for what another player's game has to hand over first. What
        /// was sent for goes back by itself when nothing takes it within a few seconds. Cheap to call every frame while waiting.
        /// </summary>
        /// <param name="items">What the chests are to supply. Leave out what the player carries.</param>
        public static Supply Prepare(List<Container> chests, Dictionary<string, int> items) =>
            Enum.TryParse((string)Call(PrepareMethod, chests, items), out Supply supply) ? supply : Supply.Short;

        /// <summary>
        /// Takes items out of the chests for good: all of them, or none and false unless <see cref="Prepare"/> says Ready. Never
        /// remove items from a linked chest yourself: when another player's game runs it, the change is lost or undoes theirs.
        /// </summary>
        public static bool Take(List<Container> chests, Dictionary<string, int> items) =>
            (bool)(Call(TakeMethod, chests, items) ?? false);

        /// <summary>
        /// Adds the mod's button that turns crafting from storage on and off for the player to a window of yours, or finds the one
        /// there already. It is 64 units square and keeps itself up to date. Where it goes is up to you.
        /// </summary>
        /// <returns>The button, or null when there is none to add.</returns>
        public static GameObject AddSwitch(Transform window) => (GameObject)Call(AddSwitchMethod, window);

        private static object Call(MethodInfo method, params object[] args) {
            return method == null || !IsAvailable ? null : method.Invoke(null, args);
        }
    }
}
