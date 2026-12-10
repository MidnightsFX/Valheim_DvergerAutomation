using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DvergerAutomation {
    /// <summary>
    /// One clickable cell in a [C] popup: an icon, or a text switch. Each popup derives its own cell type
    /// to carry whatever the click acts on.
    /// </summary>
    internal class FilterCell {
        internal GameObject Root;
        internal GameObject Lit;
        internal Image Icon;
        /// <summary>A second picture, on a <see cref="FilterPopupUI.PairCell{T}"/> only: what the first becomes.</summary>
        internal Image Second;
        internal TMP_Text Label;
        internal UITooltip Tooltip;
    }

    /// <summary>
    /// The parts the mod's buttons on the container panel are built from: the deposit button itself, and
    /// both [C] popups - the AutoSorter's deposit filter (<see cref="DepositFilterPanel"/>) and the Hopper's
    /// station and conversion picker (<see cref="HopperTargetPanel"/>). A square [C] button beside the
    /// deposit button, and a column of small plates of clickable cells hanging off it, laid out like
    /// MyLittleUI's crafting filter.
    ///
    /// Everything is cloned from vanilla objects, so there is no art in the asset bundle for it: the
    /// button is Place stacks, the plates are the repair button's wood plate (as MyLittleUI does), the
    /// cells are the inventory grid's own slot, and a list's scrollbar is the recipe list's.
    /// </summary>
    internal static class FilterPopupUI {
        private const float ButtonSize = 40f;
        /// <summary>
        /// Gap between the deposit button and [C]. The container's wood frame reaches 10px past the panel's
        /// rect, and Place stacks stops about 1px short of it, so this puts [C] clear of the frame.
        /// </summary>
        private const float ButtonGap = 16f;
        private const float PopupGap = 6f;
        /// <summary>Gap between our button and another mod's button it has been moved past. No frame to clear there.</summary>
        private const float ClearGap = 6f;
        /// <summary>
        /// How far past the container panel's rect a button has to start to clear its wood frame, which
        /// reaches 10px past it. About where [C] lands by default, and where QuickStackStore starts its column.
        /// </summary>
        private const float OutsideFrame = 14f;
        /// <summary>Bounds <see cref="MovePastOthers"/>'s search, each pass of which moves strictly further right.</summary>
        private const int ClearPasses = 8;

        private static readonly Vector3[] Corners = new Vector3[4];

        // Plate and cell metrics, MyLittleUI's: 32px slots on a 34px pitch, three to a row.
        internal const float PlateWidth = 120f;
        internal const float PlateGap = 4f;
        internal const float PadX = 8f;
        internal const float PadY = 6f;
        private const float CellSize = 32f;
        private const float CellPitch = 34f;
        private const int PerRow = 3;
        internal const float SwitchHeight = 28f;

        // A list plate's scrollbar, and the gap left between it and the rows.
        private const float ScrollbarWidth = 8f;
        private const float ScrollbarGap = 3f;
        // Unity's default barely moves a list under Valheim's input; this is what other Valheim mods settle on.
        private const float ScrollSensitivity = 200f;

        // Icon and label tint while a cell is off. Matches the craft-from-storage switch's off state.
        internal static readonly Color OffColor = new Color(0.42f, 0.42f, 0.42f, 1f);

        // ---- the [C] button ----------------------------------------------------

        /// <summary>
        /// A copy of Place stacks, parented into the container panel, hidden, and calling
        /// <paramref name="onClick"/>. The deposit button and every [C] are made this way, so all carry the
        /// vanilla button sprite, label styling, click sound and a tooltip. With
        /// <paramref name="keepGamepad"/> the copy also keeps Place stacks' controller binding and hint
        /// glyph; otherwise it is pointer-only.
        /// </summary>
        internal static GameObject CloneStackAllButton(InventoryGui gui, string name, UnityAction onClick, bool keepGamepad = false) {
            // worldPositionStays false: the two-argument overload keeps the clone's world transform by
            // rewriting its local scale and position, which is never what a UI element parented into a
            // different panel wants.
            GameObject go = Object.Instantiate(gui.m_stackAllButton.gameObject, gui.m_container, false);
            go.name = name;
            go.SetActive(false);

            // Place stacks binds the right stick (Take All has the left) and owns the hint glyph that
            // advertises it. The deposit button keeps both: it takes over Place stacks' slot and Refresh
            // hides the original while ours is up, and a hidden UIGamePad gets no Update, so the binding
            // is handed across rather than contested. Anything else cloned from here is on screen
            // alongside the deposit button and would be a second claimant to the same stick.
            UIGamePad pad = go.GetComponent<UIGamePad>();
            GameObject hint = null;
            if (keepGamepad) {
                hint = pad != null ? pad.m_hint : null;
            } else {
                if (pad != null) { Object.Destroy(pad); }
                foreach (Transform child in go.transform) {
                    if (child.name.StartsWith("gamepad_hint")) { Object.Destroy(child.gameObject); }
                }
            }

            // Instantiate carries serialized listeners only, and InventoryGui adds OnStackAll at runtime,
            // so the copy's onClick arrives empty. Cleared anyway rather than relying on that.
            Button click = go.GetComponent<Button>();
            click.onClick.RemoveAllListeners();
            click.onClick.AddListener(onClick);

            // A kept gamepad hint is left alone: its "$KEY_RStick" is meant to go through the game's
            // localization, which turns it into the controller's glyph and swaps the glyph when the input
            // layout changes, exactly as it does for the original.
            foreach (TMP_Text text in go.GetComponentsInChildren<TMP_Text>(includeInactive: true)) {
                if (hint != null && text.transform.IsChildOf(hint.transform)) { continue; }
                DetachFromLocalization(text);
            }
            go.transform.SetAsLastSibling();
            AddTooltip(gui, go);
            return go;
        }

        /// <summary>
        /// Keeps the game from writing a cloned label's old text back over whatever is written there. A
        /// clone made from InventoryGui.Awake runs before the inventory's Localize component has had its
        /// Start, so a copied label can still read "$inventory_stackall". Start's pass would localize it
        /// and cache that token as the label's original text, and every UIInputHint that toggles afterwards
        /// (RefreshLocalization) re-applies cached originals to all visible labels. A label with no '$' in
        /// it is never cached, and dropping any entry already made covers the case where Start has run.
        /// </summary>
        internal static void DetachFromLocalization(TMP_Text text) {
            if (text == null) { return; }
            if (text.text != null && text.text.Contains("$")) { text.text = ""; }
            Localization.instance?.RemoveTextFromCache(text);
        }

        /// <summary>
        /// Place stacks has no tooltip of its own, so one is added and pointed at the tooltip prefab the
        /// repair button already carries. Skipped rather than improvised if that is not there.
        /// </summary>
        private static void AddTooltip(InventoryGui gui, GameObject go) {
            UITooltip template = gui.m_repairButton != null ? gui.m_repairButton.GetComponent<UITooltip>() : null;
            if (template == null || template.m_tooltipPrefab == null) { return; }

            UITooltip tooltip = go.AddComponent<UITooltip>();
            tooltip.m_tooltipPrefab = template.m_tooltipPrefab;
        }

        /// <summary>
        /// Builds a hidden [C] next to the deposit button. Called once per InventoryGui, from
        /// <see cref="DepositAll.Attach"/>.
        /// </summary>
        internal static GameObject CreateButton(InventoryGui gui, string name, RectTransform deposit, UnityAction onClick) {
            GameObject go = CloneStackAllButton(gui, name, onClick);
            RectTransform rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            PlaceBeside(rect, deposit);

            // The template's label is sized for a two-word caption; one letter reads better larger.
            TMP_Text label = Label(go);
            if (label != null) {
                label.enableAutoSizing = false;
                label.fontSize = 20f;
            }
            return go;
        }

        /// <summary>
        /// Puts [C] just outside the container panel, level with the deposit button, by reading that
        /// button's own rect - so a mod that moved Place stacks (and with it our clone) moves [C] too.
        /// Only followed for a point-anchored button; a stretched one is in a coordinate space where this
        /// arithmetic means nothing, and then [C] is left where the template put it.
        /// </summary>
        private static void PlaceBeside(RectTransform rect, RectTransform deposit) {
            if (deposit.anchorMin != deposit.anchorMax) { return; }
            rect.anchorMin = deposit.anchorMin;
            rect.anchorMax = deposit.anchorMax;
            rect.pivot = new Vector2(0f, 0.5f);

            Vector2 size = deposit.sizeDelta;
            Vector2 rightMiddle = deposit.anchoredPosition
                + new Vector2((1f - deposit.pivot.x) * size.x, (0.5f - deposit.pivot.y) * size.y);
            rect.anchoredPosition = rightMiddle + new Vector2(ButtonGap, 0f);
        }

        /// <summary>
        /// Puts [C] beside the deposit button, then further right past any other mod's button already
        /// there, and brings <paramref name="popup"/> (when built) along. QuickStackStore moves Take All
        /// and hangs a column of its own buttons (Quick Stack, Take All, Store All, Restock, Sort) off the
        /// container panel's right edge, exactly where [C] and its popup go; past that column there is
        /// still room for both before the crafting panel's repair column, at the largest GUI scale.
        ///
        /// Called each time [C] comes up for a container, after the deposit button has been placed the
        /// same way (<see cref="DepositAll.Refresh"/>). Vanilla's only buttons on the panel are Take All and
        /// Place stacks, both left of [C], so without such a mod this is just <see cref="PlaceBeside"/>.
        /// </summary>
        internal static void Place(GameObject button, RectTransform deposit, RectTransform popup) {
            RectTransform rect = (RectTransform)button.transform;
            PlaceBeside(rect, deposit);
            // The popup hangs off [C]'s right edge, down beside the panel, so that has to be clear too.
            MovePastOthers(rect, PopupGap + PlateWidth, hangs: true);
            if (popup != null) { AlignPopup(popup, rect); }
        }

        /// <summary>
        /// Lines square buttons up left to right where [C] goes beside <paramref name="anchor"/>, then moves
        /// the whole row right past any other mod's buttons, as <see cref="Place"/> does for [C].
        /// </summary>
        internal static void PlaceRow(List<RectTransform> row, RectTransform anchor) {
            if (row.Count == 0) { return; }
            RectTransform first = row[0];
            PlaceBeside(first, anchor);
            MovePastOthers(first, (row.Count - 1) * (ButtonSize + ClearGap), hangs: false);
            for (int i = 1; i < row.Count; ++i) {
                RectTransform rect = row[i];
                rect.anchorMin = first.anchorMin;
                rect.anchorMax = first.anchorMax;
                rect.pivot = first.pivot;
                rect.anchoredPosition = first.anchoredPosition + new Vector2(i * (ButtonSize + ClearGap), 0f);
            }
        }

        /// <summary>
        /// Moves one of our buttons on the container panel right, past any other mod's button that
        /// overlaps it - or overlaps the <paramref name="beside"/> width to its right, from its top down
        /// to the panel's foot when something <paramref name="hangs"/> there. It is never left straddling
        /// the panel's right edge, where it would sit on the wood frame: past that it starts just outside.
        ///
        /// Run as one of our buttons comes up for a container. Another mod lays its buttons out and shows
        /// them in InventoryGui.Show, which always runs before the UpdateContainer that brings ours up.
        /// </summary>
        internal static void MovePastOthers(RectTransform rect, float beside, bool hangs) {
            RectTransform panel = rect.parent as RectTransform;
            if (panel == null) { return; }
            float outside = panel.rect.xMax + OutsideFrame;

            for (int pass = 0; pass < ClearPasses; ++pass) {
                Rect self = RectIn(panel, rect);
                float bottom = hangs ? Mathf.Min(self.yMin, panel.rect.yMin) : self.yMin;
                Rect area = Rect.MinMaxRect(self.xMin, bottom, self.xMax + beside, self.yMax);

                float clear = float.NegativeInfinity;
                for (int i = 0; i < panel.childCount; ++i) {
                    if (!(panel.GetChild(i) is RectTransform other) || other == rect) { continue; }
                    // Ours: the deposit button, both [C]s and both popups.
                    if (!other.gameObject.activeSelf || other.name.StartsWith("DA_")) { continue; }
                    if (other.GetComponent<Button>() == null) { continue; }

                    Rect taken = RectIn(panel, other);
                    if (taken.Overlaps(area)) { clear = Mathf.Max(clear, taken.xMax); }
                }
                if (float.IsNegativeInfinity(clear)) { return; }

                float left = clear + ClearGap;
                if (left < outside && left + self.width > panel.rect.xMax) { left = outside; }
                rect.anchoredPosition += new Vector2(left - self.xMin, 0f);
            }
        }

        /// <summary>A child's rect in <paramref name="space"/>'s local coordinates, whatever its anchors and pivot.</summary>
        private static Rect RectIn(RectTransform space, RectTransform child) {
            child.GetWorldCorners(Corners);
            Vector3 min = space.InverseTransformPoint(Corners[0]);
            Vector3 max = space.InverseTransformPoint(Corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>Sets [C]'s caption and tooltip, already localized.</summary>
        internal static void Dress(GameObject button, string caption, string title, string text) {
            TMP_Text label = Label(button);
            if (label != null) { label.text = caption; }
            UITooltip tooltip = button.GetComponent<UITooltip>();
            if (tooltip != null) { tooltip.Set(title, text); }
        }

        private static TMP_Text Label(GameObject go) {
            Transform root = go.transform.Find("Text");
            return root != null ? root.GetComponent<TMP_Text>() : null;
        }

        // ---- the popup ---------------------------------------------------------

        /// <summary>
        /// An empty, hidden popup to the right of [C], top edges level, growing downwards. There is room
        /// for it there at every GUI scale: nothing of vanilla's sits between the container panel and the
        /// crafting panel's repair column, and <see cref="Place"/> has already moved [C] past any other
        /// mod's buttons. Null when the GUI has no inventory slot to clone cells from.
        /// </summary>
        internal static RectTransform CreatePopup(InventoryGui gui, GameObject button, string name) {
            if (gui == null || button == null) { return null; }
            if (gui.m_playerGrid == null || gui.m_playerGrid.m_elementPrefab == null) {
                Logger.LogWarning($"No inventory slot to clone; {name} cannot be shown.");
                return null;
            }

            GameObject root = new GameObject(name, typeof(RectTransform));
            // A new GameObject starts on Default; everything cloned into it is on the GUI's layer.
            root.layer = gui.m_container.gameObject.layer;
            root.SetActive(false);
            RectTransform popup = (RectTransform)root.transform;
            popup.SetParent(gui.m_container, false);
            AlignPopup(popup, (RectTransform)button.transform);
            popup.SetAsLastSibling();
            return popup;
        }

        /// <summary>Hangs the popup off [C]'s right edge, top edges level.</summary>
        private static void AlignPopup(RectTransform popup, RectTransform anchor) {
            popup.anchorMin = anchor.anchorMin;
            popup.anchorMax = anchor.anchorMax;
            popup.pivot = new Vector2(0f, 1f);
            popup.anchoredPosition = anchor.anchoredPosition
                + new Vector2((1f - anchor.pivot.x) * ButtonSize + PopupGap, (1f - anchor.pivot.y) * ButtonSize);
        }

        /// <summary>Sizes the popup to the plates stacked into it; <paramref name="y"/> is where the next one would have gone.</summary>
        internal static void Finish(RectTransform popup, float y) {
            popup.sizeDelta = new Vector2(PlateWidth, y - PlateGap);
        }

        /// <summary>
        /// A copy of the repair button's wood plate, stacked under the previous one. It keeps its raycast
        /// target, so a click that misses a cell lands on the plate rather than on the drop-item catcher
        /// behind the whole inventory.
        /// </summary>
        internal static RectTransform Plate(InventoryGui gui, RectTransform popup, ref float y, float height) {
            GameObject go;
            if (gui.m_repairPanel != null) {
                go = Object.Instantiate(gui.m_repairPanel.gameObject, popup, false);
            } else {
                go = new GameObject("plate", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(popup, false);
                go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            }
            go.name = "DA_FilterPlate";
            // Vanilla hides the template whenever the open station cannot repair, and a clone of a hidden
            // object starts hidden.
            go.SetActive(true);

            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -y);
            rect.sizeDelta = new Vector2(PlateWidth, height);
            rect.localScale = Vector3.one;

            y += height + PlateGap;
            return rect;
        }

        /// <summary>A plate sized for <paramref name="count"/> icons, three to a row.</summary>
        internal static RectTransform IconPlate(InventoryGui gui, RectTransform popup, ref float y, int count) {
            int rows = (count + PerRow - 1) / PerRow;
            return Plate(gui, popup, ref y, PadY * 2f + rows * CellPitch - (CellPitch - CellSize));
        }

        /// <summary>The <paramref name="index"/>th icon on an <see cref="IconPlate"/>, in reading order.</summary>
        internal static T IconCell<T>(InventoryGui gui, RectTransform plate, int index, Sprite icon) where T : FilterCell, new() {
            T cell = NewCell<T>(gui, plate,
                new Vector2(PadX + (index % PerRow) * CellPitch, -PadY - (index / PerRow) * CellPitch),
                new Vector2(CellSize, CellSize));
            if (cell.Icon != null) {
                cell.Icon.sprite = icon;
                cell.Icon.gameObject.SetActive(icon != null);
            }
            return cell;
        }

        /// <summary>
        /// A full-width cell that is a label rather than a picture: the slot's stack-count text, stretched
        /// over the cell.
        /// </summary>
        internal static T TextCell<T>(InventoryGui gui, RectTransform plate, float top, float height, string text) where T : FilterCell, new() {
            T cell = NewCell<T>(gui, plate, new Vector2(PadX, -top), new Vector2(PlateWidth - PadX * 2f, height));
            if (cell.Icon != null) { cell.Icon.gameObject.SetActive(false); }
            if (cell.Label != null) {
                RectTransform label = cell.Label.rectTransform;
                label.anchorMin = Vector2.zero;
                label.anchorMax = Vector2.one;
                label.pivot = new Vector2(0.5f, 0.5f);
                label.anchoredPosition = Vector2.zero;
                label.sizeDelta = Vector2.zero;
                cell.Label.alignment = TextAlignmentOptions.Center;
                cell.Label.text = text;
                cell.Label.gameObject.SetActive(true);
            }
            return cell;
        }

        /// <summary>
        /// A wood plate holding a list of full-width rows, <paramref name="maxVisible"/> of them at a time.
        /// Rows are parented to <paramref name="content"/> and placed with <see cref="PairCell{T}"/>, at most
        /// <paramref name="rowWidth"/> wide. A longer list scrolls: by wheel anywhere over the plate, and by
        /// a copy of the recipe list's scrollbar when the GUI has one. Returns the plate, which carries the
        /// ScrollRect when there is one.
        ///
        /// The ScrollRect sits on the plate itself rather than the viewport. A wheel event goes to whatever
        /// the pointer is over and bubbles up, and between rows that is the plate's own wood, which keeps
        /// its raycast target. The viewport clips with a RectMask2D, which clips raycasts too, so a row
        /// scrolled out of sight cannot be clicked.
        /// </summary>
        internal static RectTransform ListPlate(InventoryGui gui, RectTransform popup, ref float y, int rows, int maxVisible,
            out RectTransform content, out float rowWidth) {
            float viewHeight = RowsHeight(Mathf.Clamp(rows, 1, maxVisible));
            RectTransform plate = Plate(gui, popup, ref y, PadY * 2f + viewHeight);
            rowWidth = PlateWidth - PadX * 2f;

            RectTransform viewport = NewRect(gui, "DA_ListViewport", plate);
            viewport.anchorMin = new Vector2(0f, 1f);
            viewport.anchorMax = new Vector2(0f, 1f);
            viewport.pivot = new Vector2(0f, 1f);
            viewport.anchoredPosition = new Vector2(PadX, -PadY);
            viewport.sizeDelta = new Vector2(rowWidth, viewHeight);
            viewport.gameObject.AddComponent<RectMask2D>();

            content = NewRect(gui, "DA_ListContent", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, RowsHeight(Mathf.Max(rows, 1)));

            if (rows <= maxVisible) { return plate; }

            ScrollRect scroll = plate.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = ScrollSensitivity;

            Scrollbar bar = CloneScrollbar(gui, plate, viewHeight);
            if (bar != null) {
                scroll.verticalScrollbar = bar;
                scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
                rowWidth -= ScrollbarWidth + ScrollbarGap;
            }
            return plate;
        }

        /// <summary>Height of <paramref name="rows"/> rows on the cell pitch, without the gap under the last.</summary>
        private static float RowsHeight(int rows) {
            return rows * CellPitch - (CellPitch - CellSize);
        }

        private static RectTransform NewRect(InventoryGui gui, string name, Transform parent) {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = gui.m_container.gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        /// <summary>
        /// A copy of the crafting panel's recipe-list scrollbar, down the plate's right edge. Null when the
        /// GUI has none - a mod that replaces the crafting panel - and the list then scrolls by wheel only.
        /// </summary>
        private static Scrollbar CloneScrollbar(InventoryGui gui, RectTransform plate, float height) {
            if (gui.m_recipeListScroll == null) { return null; }

            GameObject go = Object.Instantiate(gui.m_recipeListScroll.gameObject, plate, false);
            go.name = "DA_ListScrollbar";
            go.SetActive(true);
            // Pointer-only, like the rest of the popup: no controller binding or selection to fight over.
            foreach (UIGamePad pad in go.GetComponentsInChildren<UIGamePad>(includeInactive: true)) { Object.Destroy(pad); }

            Scrollbar bar = go.GetComponent<Scrollbar>();
            if (bar == null) {
                Object.Destroy(go);
                return null;
            }
            bar.onValueChanged.RemoveAllListeners();
            bar.direction = Scrollbar.Direction.BottomToTop;
            Navigation navigation = bar.navigation;
            navigation.mode = Navigation.Mode.None;
            bar.navigation = navigation;

            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-PadX, -PadY);
            rect.sizeDelta = new Vector2(ScrollbarWidth, height);
            rect.localScale = Vector3.one;
            return bar;
        }

        /// <summary>
        /// The <paramref name="index"/>th row of a <see cref="ListPlate"/>: <paramref name="from"/> on the left,
        /// <paramref name="to"/> on the right and <paramref name="between"/> centred between them. The slot's
        /// lit frame spans the whole row. Either picture may be null, and is then left out.
        /// </summary>
        internal static T PairCell<T>(InventoryGui gui, RectTransform content, int index, float width, Sprite from, Sprite to, string between)
            where T : FilterCell, new() {
            T cell = NewCell<T>(gui, content, new Vector2(0f, -index * CellPitch), new Vector2(width, CellSize));
            if (cell.Icon != null) {
                RectTransform icon = cell.Icon.rectTransform;
                // The size the icon has in a square cell, as IconCell shows it, whatever its anchors.
                Vector2 size = Vector2.Scale(new Vector2(CellSize, CellSize), icon.anchorMax - icon.anchorMin) + icon.sizeDelta;
                size = Vector2.Min(size, new Vector2(CellSize, CellSize));

                GameObject product = Object.Instantiate(cell.Icon.gameObject, cell.Root.transform, false);
                product.name = "icon_product";
                // Drawn where the first icon is, under the lit frame rather than on top of it.
                product.transform.SetSiblingIndex(icon.GetSiblingIndex() + 1);
                cell.Second = product.GetComponent<Image>();

                PinIcon(icon, size, 0f);
                PinIcon(cell.Second.rectTransform, size, 1f);
                cell.Icon.sprite = from;
                cell.Icon.gameObject.SetActive(from != null);
                cell.Second.sprite = to;
                product.SetActive(to != null);
            }
            if (cell.Label != null) {
                RectTransform label = cell.Label.rectTransform;
                label.anchorMin = Vector2.zero;
                label.anchorMax = Vector2.one;
                label.pivot = new Vector2(0.5f, 0.5f);
                label.offsetMin = new Vector2(CellSize, 0f);
                label.offsetMax = new Vector2(-CellSize, 0f);
                cell.Label.alignment = TextAlignmentOptions.Center;
                cell.Label.text = between;
                cell.Label.gameObject.SetActive(true);
            }
            return cell;
        }

        // Centres an icon in the square at one end of a row: side 0 is the left end, 1 the right.
        private static void PinIcon(RectTransform icon, Vector2 size, float side) {
            icon.anchorMin = new Vector2(side, 0.5f);
            icon.anchorMax = new Vector2(side, 0.5f);
            icon.pivot = new Vector2(0.5f, 0.5f);
            icon.anchoredPosition = new Vector2(side == 0f ? CellSize * 0.5f : -CellSize * 0.5f, 0f);
            icon.sizeDelta = size;
        }

        /// <summary>An item's inventory icon, or null for an item that has no icons to give.</summary>
        internal static Sprite ItemIcon(ItemDrop item) {
            ItemDrop.ItemData data = item != null ? item.m_itemData : null;
            if (data == null || data.m_shared == null || data.m_shared.m_icons == null) { return null; }
            return data.GetIcon();
        }

        /// <summary>
        /// A copy of the inventory grid's slot, stripped down the way MyLittleUI strips it for its filter:
        /// the icon stays, the orange queued-item frame becomes the lit state, the stack-count text is kept
        /// hidden for text cells to use as a label, and everything else goes. The slot already carries a
        /// Button (with its hover tint) and a UITooltip, so both are reused.
        /// </summary>
        private static T NewCell<T>(InventoryGui gui, RectTransform plate, Vector2 position, Vector2 size) where T : FilterCell, new() {
            GameObject go = Object.Instantiate(gui.m_playerGrid.m_elementPrefab, plate, false);
            go.name = "DA_FilterCell";
            go.SetActive(true);

            T cell = new T { Root = go };
            for (int i = go.transform.childCount - 1; i >= 0; --i) {
                Transform child = go.transform.GetChild(i);
                switch (child.name) {
                    case "icon":
                        cell.Icon = child.GetComponent<Image>();
                        child.gameObject.SetActive(true);
                        break;
                    case "queued":
                        cell.Lit = child.gameObject;
                        break;
                    case "amount":
                        cell.Label = child.GetComponent<TMP_Text>();
                        child.gameObject.SetActive(false);
                        break;
                    default:
                        Object.Destroy(child.gameObject);
                        break;
                }
            }

            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;

            Button click = go.GetComponent<Button>();
            if (click == null) { click = go.AddComponent<Button>(); }
            click.onClick.RemoveAllListeners();

            // The slot's own tooltip is the big item card; the repair button's is the plain title-and-text
            // one this wants.
            cell.Tooltip = go.GetComponent<UITooltip>();
            if (cell.Tooltip == null) { cell.Tooltip = go.AddComponent<UITooltip>(); }
            UITooltip plain = gui.m_repairButton != null ? gui.m_repairButton.GetComponent<UITooltip>() : null;
            if (plain != null) { cell.Tooltip.m_tooltipPrefab = plain.m_tooltipPrefab; }

            // Inventory slots click silently; these are buttons, so they borrow Place stacks' click sound.
            ButtonSfx template = gui.m_stackAllButton != null ? gui.m_stackAllButton.GetComponent<ButtonSfx>() : null;
            if (template != null && go.GetComponent<ButtonSfx>() == null) {
                ButtonSfx sfx = go.AddComponent<ButtonSfx>();
                sfx.m_sfxPrefab = template.m_sfxPrefab;
                sfx.m_sfxPrefabVibrationOnly = template.m_sfxPrefabVibrationOnly;
            }

            return cell;
        }

        /// <summary>Wires a cell's click. Cells arrive with their slot's listeners already cleared.</summary>
        internal static void OnClick(FilterCell cell, UnityAction action) {
            cell.Root.GetComponent<Button>().onClick.AddListener(action);
        }

        // ---- state -------------------------------------------------------------

        /// <summary>
        /// Lights or darkens a cell. Partial keeps the frame lit and greys the icon: some of it is in,
        /// some of it is not.
        /// </summary>
        internal static void Paint(FilterCell cell, CategoryState state) {
            bool lit = state != CategoryState.Off;
            if (cell.Lit != null && cell.Lit.activeSelf != lit) { cell.Lit.SetActive(lit); }
            if (cell.Icon != null) { cell.Icon.color = state == CategoryState.On ? Color.white : OffColor; }
            if (cell.Second != null) { cell.Second.color = state == CategoryState.On ? Color.white : OffColor; }
            if (cell.Label != null) { cell.Label.color = lit ? Color.white : OffColor; }
        }
    }
}
