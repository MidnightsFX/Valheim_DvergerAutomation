using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DvergerAutomation {
    /// <summary>
    /// Two switches beside an open chest's panel, one for each machine that reaches into chests: the
    /// AutoSorter (crafting, building and auto-store) and the Seeking Table. Each shows its machine's piece
    /// icon, greyed and struck through while the chest is kept away from that machine. The choice belongs
    /// to the chest and holds for every player (see <see cref="StorageExclusion"/>).
    ///
    /// Only on built chests, boat holds and cart beds. The machines' own stores are working buffers, and
    /// the AutoSorter's deposit box and the Hopper's store have their own buttons in this spot. A switch
    /// is hidden while the server has its machine off, or boats or carts off for it.
    ///
    /// Square copies of Place stacks, like the [C] buttons, in the same place [C] takes, and pointer-only.
    /// </summary>
    internal static class ChestToggles {
        private const float IconInset = 5f;
        private const float StrikeWidth = 4f;
        private const float StrikeLength = 44f;
        private static readonly Color StrikeColor = new Color(0.85f, 0.18f, 0.12f, 0.95f);

        private sealed class Toggle {
            internal StorageExclusion.Use Use;
            internal string ObjectName;
            internal string Sprite;
            // Shown on the button when the bundle has no icon for it.
            internal string Letter;
            internal string TitleKey;
            internal string OnKey;
            internal string OffKey;

            internal GameObject Button;
            internal Image Icon;
            internal GameObject Strike;
            internal string Caption = "";
            // -1 until painted for the chest on screen, then 1 while it is kept away, 0 while it is not.
            internal int Painted = -1;
        }

        private static readonly Toggle Sorter = new Toggle {
            Use = StorageExclusion.Use.Sorter,
            ObjectName = "DA_ChestToggleSorter",
            Sprite = "DA_Autosorter.png",
            Letter = "A",
            TitleKey = "$DA_autosorter_name",
            OnKey = "$DA_exclude_sorter_on",
            OffKey = "$DA_exclude_sorter_off",
        };

        private static readonly Toggle Seeker = new Toggle {
            Use = StorageExclusion.Use.Seeker,
            ObjectName = "DA_ChestToggleSeeker",
            Sprite = "DA_SeekingTable.png",
            Letter = "S",
            TitleKey = "$DA_seek_name",
            OnKey = "$DA_exclude_seek_on",
            OffKey = "$DA_exclude_seek_off",
        };

        private static readonly Toggle[] All = { Sorter, Seeker };
        private static readonly List<RectTransform> Row = new List<RectTransform>();

        /// <summary>Place stacks, which the row lines up beside.</summary>
        private static RectTransform anchor;
        /// <summary>The chest the row was laid out for; null while none is open.</summary>
        private static Container placedFor;

        internal static void Attach(InventoryGui gui) {
            if (gui == null || gui.m_container == null || gui.m_stackAllButton == null) { return; }
            if (gui.m_container.Find(Sorter.ObjectName) != null) { return; }
            anchor = (RectTransform)gui.m_stackAllButton.transform;
            foreach (Toggle toggle in All) { Build(gui, toggle); }
            placedFor = null;
        }

        private static void Build(InventoryGui gui, Toggle toggle) {
            toggle.Button = FilterPopupUI.CreateButton(gui, toggle.ObjectName, anchor, () => OnClick(toggle));
            Transform parent = toggle.Button.transform;

            toggle.Icon = NewImage("DA_Icon", parent);
            RectTransform icon = toggle.Icon.rectTransform;
            icon.anchorMin = Vector2.zero;
            icon.anchorMax = Vector2.one;
            icon.offsetMin = new Vector2(IconInset, IconInset);
            icon.offsetMax = new Vector2(-IconInset, -IconInset);
            toggle.Icon.preserveAspect = true;
            toggle.Icon.sprite = DvergerAutomation.EmbeddedResourceBundle != null
                ? DvergerAutomation.EmbeddedResourceBundle.LoadAsset<Sprite>(toggle.Sprite)
                : null;
            toggle.Icon.enabled = toggle.Icon.sprite != null;
            toggle.Caption = toggle.Icon.sprite != null ? "" : toggle.Letter;

            // A plain quad: an Image with no sprite draws its colour.
            Image strike = NewImage("DA_Strike", parent);
            strike.color = StrikeColor;
            RectTransform line = strike.rectTransform;
            line.sizeDelta = new Vector2(StrikeWidth, StrikeLength);
            line.localRotation = Quaternion.Euler(0f, 0f, 45f);
            toggle.Strike = strike.gameObject;
            toggle.Strike.SetActive(false);
            toggle.Painted = -1;
        }

        private static Image NewImage(string name, Transform parent) {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// Shows the switches that apply to the open chest, and paints them from its ZDO. Driven from
        /// <c>InventoryGui.UpdateContainer</c>, so every frame the inventory is open; a couple of lookups
        /// unless the chest or its switches changed.
        /// </summary>
        internal static void Refresh(InventoryGui gui) {
            if (Sorter.Button == null || Seeker.Button == null) { return; }
            Container container = gui != null && gui.m_container.gameObject.activeSelf ? gui.m_currentContainer : null;
            bool sorter = Applies(container, StorageExclusion.Use.Sorter);
            bool seeker = Applies(container, StorageExclusion.Use.Seeker);

            if (container != placedFor || sorter != Sorter.Button.activeSelf || seeker != Seeker.Button.activeSelf) {
                placedFor = container;
                Row.Clear();
                if (sorter) { Row.Add((RectTransform)Sorter.Button.transform); }
                if (seeker) { Row.Add((RectTransform)Seeker.Button.transform); }
                // Before they show, so they never spend a frame on top of another mod's button.
                FilterPopupUI.PlaceRow(Row, anchor);
                Sorter.Button.SetActive(sorter);
                Seeker.Button.SetActive(seeker);
                Sorter.Painted = -1;
                Seeker.Painted = -1;
            }
            if (container == null) { return; }

            StorageExclusion.Use excluded = StorageExclusion.Read(container.m_nview);
            if (sorter) { Paint(Sorter, (excluded & StorageExclusion.Use.Sorter) != 0); }
            if (seeker) { Paint(Seeker, (excluded & StorageExclusion.Use.Seeker) != 0); }
        }

        /// <summary>
        /// The inventory closed: the next chest opened is laid out afresh, as another mod may have moved its
        /// buttons since. The row is left showing, to fade out with the panel as vanilla's buttons do.
        /// </summary>
        internal static void Closed() {
            placedFor = null;
        }

        // Whether this machine could reach the container at all, so its switch means something.
        private static bool Applies(Container container, StorageExclusion.Use use) {
            if (container == null) { return false; }
            bool sorter = use == StorageExclusion.Use.Sorter;
            if (!(sorter ? ValConfig.AutomationEnabled.Value : ValConfig.SeekEnabled.Value)) { return false; }
            switch (StorageRegistry.KindOf(container)) {
                case StorageRegistry.Kind.Chest:
                    return true;
                case StorageRegistry.Kind.Vehicle:
                    MonoBehaviour carrier = StorageRegistry.HolderOf<MonoBehaviour>(container);
                    if (carrier is Ship) { return sorter ? ValConfig.CraftFromBoats.Value : ValConfig.SeekFromBoats.Value; }
                    return carrier is Vagon && (sorter ? ValConfig.CraftFromCarts.Value : ValConfig.SeekFromCarts.Value);
                default:
                    return false;
            }
        }

        private static void Paint(Toggle toggle, bool excluded) {
            int state = excluded ? 1 : 0;
            if (toggle.Painted == state || Localization.instance == null) { return; }
            toggle.Painted = state;
            toggle.Icon.color = excluded ? FilterPopupUI.OffColor : Color.white;
            toggle.Strike.SetActive(excluded);
            Localization loc = Localization.instance;
            FilterPopupUI.Dress(toggle.Button, toggle.Caption, loc.Localize(toggle.TitleKey),
                loc.Localize(excluded ? toggle.OffKey : toggle.OnKey) + "\n" + loc.Localize("$DA_exclude_click"));
        }

        // Asks for the opposite of what the chest shows, rather than a flip, so a second click before a
        // guest's first has come back asks for the same thing again instead of undoing it.
        private static void OnClick(Toggle toggle) {
            InventoryGui gui = InventoryGui.instance;
            Container container = gui != null ? gui.m_currentContainer : null;
            if (!Applies(container, toggle.Use)) { return; }
            StorageExclusion.Request(container, toggle.Use, !StorageExclusion.Excludes(container, toggle.Use));
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Awake))]
    internal static class InventoryGui_Awake_ChestToggles_Patch {
        private static void Postfix(InventoryGui __instance) {
            ChestToggles.Attach(__instance);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.UpdateContainer))]
    internal static class InventoryGui_UpdateContainer_ChestToggles_Patch {
        private static void Postfix(InventoryGui __instance) {
            ChestToggles.Refresh(__instance);
        }
    }

    // UpdateContainer only runs while the inventory is up, so closing it is the last chance to drop the layout.
    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Hide))]
    internal static class InventoryGui_Hide_ChestToggles_Patch {
        private static void Postfix() {
            ChestToggles.Closed();
        }
    }
}
