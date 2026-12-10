using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DvergerAutomation {
    /// <summary>
    /// The [C] button beside the Hopper's Deposit Materials, and the picker it opens.
    ///
    /// The top plate has one icon per type of station on the Smelter component within the hopper's reach -
    /// smelters, kilns, blast furnaces, windmills, spinning wheels, eitr refineries and modded ones. A lit
    /// icon is serviced; a dark one is left alone. Under it, a list of what the lit stations convert, one
    /// row per conversion (input » product), each switched on or off for this hopper. Product goes back
    /// into the hopper and is fed in again wherever a station takes it, so switching a step off is how a
    /// chain stops at an intermediate product.
    ///
    /// Unlike the AutoSorter's deposit filter this is not the player's own setting. It belongs to the
    /// hopper - stored on its ZDO through <see cref="HopperHub.RequestTarget"/> and
    /// <see cref="HopperHub.RequestConversion"/> - because the hopper is serviced by whichever client owns
    /// it, and every one of them has to service the same stations the same way.
    ///
    /// The popup is rebuilt each time it opens, since what is in range differs between hoppers and
    /// changes as stations are built, and the conversions are read from the live stations, so a mod that
    /// changes them shows on the next opening. A targeted type with nothing in range is not shown, and
    /// stays targeted; a conversion not listed keeps whatever was chosen for it.
    /// </summary>
    internal static class HopperTargetPanel {
        private const string ButtonName = "DA_HopperTargetButton";
        private const string PopupName = "DA_HopperTargetPopup";
        private const float NoteHeight = 40f;
        /// <summary>Conversion rows on show at once; a longer list scrolls.</summary>
        private const int MaxListRows = 8;
        private const string Arrow = "»";

        /// <summary>One type of station in range, and the stations of it.</summary>
        private sealed class Station {
            internal string Type;
            internal string NameKey;
            internal Sprite Icon;
            internal readonly List<Smelter> Instances = new List<Smelter>();
        }

        /// <summary>One conversion the lit stations run, and the names of the station types that run it.</summary>
        private sealed class Row {
            internal HopperNetwork.Conversion Conversion;
            internal readonly List<string> StationNameKeys = new List<string>();
        }

        private sealed class Cell : FilterCell {
            // At most one of these is set; neither on the "nothing in range" note.
            internal Station Station;
            internal Row Row;
        }

        private static GameObject button;
        /// <summary>The deposit button [C] is placed beside.</summary>
        private static RectTransform deposit;
        private static RectTransform popup;
        /// <summary>The station icons (and the note when there are none).</summary>
        private static readonly List<Cell> Cells = new List<Cell>();
        /// <summary>The conversion rows, rebuilt on their own when the lit stations change.</summary>
        private static readonly List<Cell> Rows = new List<Cell>();

        /// <summary>The hopper whose store is open, so [C] is on screen. Null the rest of the time.</summary>
        private static HopperHub hub;
        /// <summary>The stations in range when the popup was built. Kept while it is open, for the rows.</summary>
        private static List<Station> surveyed;
        /// <summary>The conversion list's plate, where it starts, and the target list its rows were built from.</summary>
        private static RectTransform listPlate;
        private static float listTop;
        private static string builtTargets;
        /// <summary>The conversion choices the rows were last painted from, so a change from elsewhere repaints them.</summary>
        private static string paintedConversions;

        // ---- the [C] button ----------------------------------------------------

        /// <summary>Builds [C] next to the deposit button. Called from <see cref="DepositAll.Attach"/>, once per InventoryGui.</summary>
        internal static void Attach(InventoryGui gui, RectTransform depositButton) {
            if (gui.m_container.Find(ButtonName) != null) { return; }

            button = FilterPopupUI.CreateButton(gui, ButtonName, depositButton, OnButton);
            deposit = depositButton;
            popup = null;
            Cells.Clear();
            Rows.Clear();
            hub = null;
        }

        /// <summary>
        /// Shows [C] while a hopper's store is open, and hides it and the popup the rest of the time.
        /// Driven every frame from <see cref="DepositAll.Refresh"/>: a reference compare, plus two string
        /// compares while the popup is open to catch a change that came from another player.
        /// </summary>
        internal static void Show(HopperHub current) {
            if (button == null) { return; }

            // By reference: a hopper destroyed since it was last open compares equal to null under Unity's
            // ==, and would leave [C] up over the next ordinary chest.
            if (!ReferenceEquals(current, hub)) {
                // Another hopper, or none. An open popup would be listing the wrong one's stations.
                hub = current;
                Close();
                bool show = current != null;
                // Before it shows, so it never spends a frame on top of another mod's button.
                if (show) { FilterPopupUI.Place(button, deposit, null); }
                if (button.activeSelf != show) { button.SetActive(show); }
                if (show) { Repaint(); }
                return;
            }

            if (popup == null || hub == null) { return; }
            if (hub.TargetList != builtTargets) {
                // The rows follow the lit stations, so a station switched on or off - here, or by another
                // player - changes which are listed. Only the list is rebuilt: the icon just clicked stays.
                BuildConversions(InventoryGui.instance);
                Repaint();
            } else if (hub.ConversionsOff != paintedConversions) {
                Repaint();
            }
        }

        /// <summary>Closes the popup, so it starts closed the next time the inventory opens.</summary>
        internal static void Close() {
            if (popup != null) { UnityEngine.Object.Destroy(popup.gameObject); }
            popup = null;
            listPlate = null;
            surveyed = null;
            Cells.Clear();
            Rows.Clear();
        }

        private static void OnButton() {
            if (popup != null) {
                Close();
            } else if (hub != null) {
                Build(InventoryGui.instance);
            }
            Repaint();
        }

        private static void Toggle(string type) {
            if (hub == null) { return; }
            if (!PrivateArea.CheckAccess(hub.transform.position)) { return; }
            hub.RequestTarget(type, !hub.IsTarget(type));
            // Lands at once when this client owns the hopper, which it does while the store is open;
            // otherwise Show repaints once the owner's write reaches this client. Either way Show then
            // rebuilds the conversion rows.
            Repaint();
        }

        private static void ToggleConversion(string key) {
            if (hub == null) { return; }
            if (!PrivateArea.CheckAccess(hub.transform.position)) { return; }
            hub.RequestConversion(key, !hub.ConversionOn(key));
            Repaint();
        }

        // ---- the popup ---------------------------------------------------------

        /// <summary>
        /// One plate of station icons, three to a row, or a single note in its place when there is
        /// nothing in range at all; then the conversion list.
        /// </summary>
        private static void Build(InventoryGui gui) {
            Close();
            popup = FilterPopupUI.CreatePopup(gui, button, PopupName);
            if (popup == null) { return; }

            surveyed = Survey(hub);
            float y = 0f;
            if (surveyed.Count == 0) {
                BuildNote(gui, ref y);
            } else {
                RectTransform plate = FilterPopupUI.IconPlate(gui, popup, ref y, surveyed.Count);
                for (int i = 0; i < surveyed.Count; ++i) {
                    Cell cell = FilterPopupUI.IconCell<Cell>(gui, plate, i, surveyed[i].Icon);
                    cell.Station = surveyed[i];
                    string type = surveyed[i].Type;
                    FilterPopupUI.OnClick(cell, () => Toggle(type));
                    Cells.Add(cell);
                }
            }
            listTop = y;
            BuildConversions(gui);
            popup.gameObject.SetActive(true);
        }

        /// <summary>
        /// The conversion list under the station icons, in place of the one before. Keeps how far it was
        /// scrolled, so switching a station does not throw the player back to the top.
        /// </summary>
        private static void BuildConversions(InventoryGui gui) {
            if (popup == null || hub == null || gui == null) { return; }

            float scrolled = 0f;
            if (listPlate != null) {
                ScrollRect previous = listPlate.GetComponent<ScrollRect>();
                if (previous != null && previous.content != null) { scrolled = previous.content.anchoredPosition.y; }
                // Hidden first: destruction waits for the end of the frame, and a hidden row also takes its
                // tooltip down with it now.
                listPlate.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(listPlate.gameObject);
            }
            listPlate = null;
            Rows.Clear();
            builtTargets = hub.TargetList;

            List<Row> rows = ConversionRows(hub);
            float y = listTop;
            if (rows.Count > 0) {
                listPlate = FilterPopupUI.ListPlate(gui, popup, ref y, rows.Count, MaxListRows, out RectTransform content, out float width);
                for (int i = 0; i < rows.Count; ++i) {
                    HopperNetwork.Conversion conversion = rows[i].Conversion;
                    Cell cell = FilterPopupUI.PairCell<Cell>(gui, content, i, width,
                        FilterPopupUI.ItemIcon(conversion.FromItem), FilterPopupUI.ItemIcon(conversion.ToItem), Arrow);
                    cell.Row = rows[i];
                    string key = conversion.Key;
                    FilterPopupUI.OnClick(cell, () => ToggleConversion(key));
                    Rows.Add(cell);
                }

                ScrollRect scroll = listPlate.GetComponent<ScrollRect>();
                if (scroll != null && scroll.viewport != null) {
                    float most = Mathf.Max(0f, content.rect.height - scroll.viewport.rect.height);
                    content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Clamp(scrolled, 0f, most));
                }
            }
            FilterPopupUI.Finish(popup, y);
        }

        /// <summary>"Nothing in range", with a tooltip saying how far the hopper reaches. Dark, and not clickable.</summary>
        private static void BuildNote(InventoryGui gui, ref float y) {
            Localization loc = Localization.instance;
            RectTransform plate = FilterPopupUI.Plate(gui, popup, ref y, FilterPopupUI.PadY * 2f + NoteHeight);
            Cell note = FilterPopupUI.TextCell<Cell>(gui, plate, FilterPopupUI.PadY, NoteHeight,
                loc.Localize("$DA_hopper_targets_none"));
            if (note.Label != null) {
                note.Label.enableAutoSizing = true;
                note.Label.fontSizeMin = 10f;
                note.Label.fontSizeMax = note.Label.fontSize;
            }
            if (note.Tooltip != null) {
                note.Tooltip.Set(loc.Localize("$DA_hopper_targets"),
                    loc.Localize("$DA_hopper_targets_none_desc", Mathf.RoundToInt(hub.EffectiveRadius).ToString()));
            }
            // A disabled Button gets no clicks, so no hover tint and no click sound; the tooltip is its
            // own pointer handler and still shows.
            Button click = note.Root.GetComponent<Button>();
            if (click != null) { click.enabled = false; }
            FilterPopupUI.Paint(note, CategoryState.Off);
        }

        /// <summary>
        /// The station types in the hopper's reach: the default three first, in the order they chain
        /// (wood, coal, bars), then everything else by name.
        /// </summary>
        private static List<Station> Survey(HopperHub target) {
            Dictionary<string, Station> byType = new Dictionary<string, Station>();
            List<Smelter> inRange = new List<Smelter>();
            target.StationsInRange(inRange);
            foreach (Smelter smelter in inRange) {
                string type = HopperHub.StationType(smelter);
                if (!byType.TryGetValue(type, out Station station)) {
                    station = new Station { Type = type, NameKey = NameOf(smelter), Icon = IconOf(smelter) };
                    byType[type] = station;
                }
                station.Instances.Add(smelter);
            }

            List<Station> list = new List<Station>(byType.Values);
            Localization loc = Localization.instance;
            list.Sort((a, b) => {
                int rank = DefaultRank(a).CompareTo(DefaultRank(b));
                if (rank != 0) { return rank; }
                return string.Compare(loc.Localize(a.NameKey), loc.Localize(b.NameKey), StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        private static int DefaultRank(Station station) {
            int index = Array.IndexOf(HopperHub.DefaultTargets, station.Type);
            return index < 0 ? int.MaxValue : index;
        }

        /// <summary>The station's display name token, falling back to its piece's and then its prefab name.</summary>
        private static string NameOf(Smelter smelter) {
            if (!string.IsNullOrEmpty(smelter.m_name)) { return smelter.m_name; }
            Piece piece = smelter.GetComponentInParent<Piece>();
            if (piece != null && !string.IsNullOrEmpty(piece.m_name)) { return piece.m_name; }
            return HopperHub.StationType(smelter);
        }

        /// <summary>
        /// The station's build-menu icon. A modded station that is not a buildable piece has none, so it
        /// falls back to the icon of the first thing it makes.
        /// </summary>
        private static Sprite IconOf(Smelter smelter) {
            Piece piece = smelter.GetComponentInParent<Piece>();
            if (piece != null && piece.m_icon != null) { return piece.m_icon; }
            if (smelter.m_conversion != null) {
                foreach (Smelter.ItemConversion conversion in smelter.m_conversion) {
                    Sprite icon = FilterPopupUI.ItemIcon(conversion?.m_to);
                    if (icon != null) { return icon; }
                }
            }
            return null;
        }

        // ---- conversions -------------------------------------------------------

        /// <summary>
        /// What the lit stations in range convert, once per conversion, in station order: the stations as
        /// surveyed, then each one's own list, which is where a mod puts a chain's steps in order.
        /// </summary>
        private static List<Row> ConversionRows(HopperHub target) {
            List<Row> rows = new List<Row>();
            if (surveyed == null) { return rows; }

            Dictionary<string, Row> byKey = new Dictionary<string, Row>();
            foreach (Station station in surveyed) {
                if (!target.IsTarget(station.Type)) { continue; }
                foreach (Smelter smelter in station.Instances) {
                    // Torn down or unloaded since the popup opened.
                    if (smelter == null) { continue; }
                    foreach (HopperNetwork.Conversion conversion in HopperNetwork.Conversions(smelter)) {
                        if (!byKey.TryGetValue(conversion.Key, out Row row)) {
                            row = new Row { Conversion = conversion };
                            byKey[conversion.Key] = row;
                            rows.Add(row);
                        }
                        if (!row.StationNameKeys.Contains(station.NameKey)) { row.StationNameKeys.Add(station.NameKey); }
                    }
                }
            }
            return Discovered(target, rows);
        }

        /// <summary>
        /// The rows the local player has discovered: the input is known to them, is in this hopper's store
        /// right now, or is made by another row that is shown.
        ///
        /// Known alone is not enough. Valheim only marks an item known once it has been in the player's own
        /// pack, and the hopper collects an intermediate product straight into its store and feeds it back
        /// in - so the player may never have held it, and its row is exactly the one they want to switch
        /// off to keep it.
        /// </summary>
        private static List<Row> Discovered(HopperHub target, List<Row> rows) {
            Player player = Player.m_localPlayer;
            if (player == null || rows.Count == 0) { return rows; }
            Inventory store = target.Store != null ? target.Store.GetInventory() : null;

            bool[] shown = new bool[rows.Count];
            for (int i = 0; i < rows.Count; ++i) {
                string input = rows[i].Conversion.FromItem.m_itemData.m_shared.m_name;
                shown[i] = player.IsKnownMaterial(input) || (store != null && store.ContainsItemByName(input));
            }

            // Whatever a shown row makes counts as discovered too, through a chain of any length.
            HashSet<string> made = new HashSet<string>();
            bool grew = true;
            while (grew) {
                grew = false;
                for (int i = 0; i < rows.Count; ++i) {
                    HopperNetwork.Conversion conversion = rows[i].Conversion;
                    if (!shown[i] && made.Contains(conversion.From)) {
                        shown[i] = true;
                    }
                    if (shown[i] && conversion.To.Length > 0 && made.Add(conversion.To)) {
                        grew = true;
                    }
                }
            }

            List<Row> discovered = new List<Row>();
            for (int i = 0; i < rows.Count; ++i) {
                if (shown[i]) { discovered.Add(rows[i]); }
            }
            return discovered;
        }

        // ---- state -------------------------------------------------------------

        /// <summary>Repaints [C]'s tooltip, every icon and every row from the open hopper's stored choices.</summary>
        private static void Repaint() {
            if (button == null || hub == null || Localization.instance == null) { return; }
            Localization loc = Localization.instance;

            FilterPopupUI.Dress(button, loc.Localize("$DA_hopper_targets_short"),
                loc.Localize("$DA_hopper_targets"), loc.Localize("$DA_hopper_targets_desc"));

            foreach (Cell cell in Cells) {
                if (cell.Root == null || cell.Station == null) { continue; }

                bool on = hub.IsTarget(cell.Station.Type);
                FilterPopupUI.Paint(cell, on ? CategoryState.On : CategoryState.Off);

                if (cell.Tooltip == null) { continue; }
                string text = loc.Localize(on ? "$DA_hopper_target_on" : "$DA_hopper_target_off")
                    + "\n" + loc.Localize("$DA_hopper_target_count", cell.Station.Instances.Count.ToString())
                    + "\n" + loc.Localize("$DA_filter_click");
                cell.Tooltip.Set(loc.Localize(cell.Station.NameKey), text);
            }

            paintedConversions = hub.ConversionsOff;
            foreach (Cell cell in Rows) {
                if (cell.Root == null || cell.Row == null) { continue; }

                HopperNetwork.Conversion conversion = cell.Row.Conversion;
                bool on = hub.ConversionOn(conversion.Key);
                FilterPopupUI.Paint(cell, on ? CategoryState.On : CategoryState.Off);

                if (cell.Tooltip == null) { continue; }
                List<string> stations = new List<string>();
                foreach (string nameKey in cell.Row.StationNameKeys) { stations.Add(loc.Localize(nameKey)); }
                string title = ItemName(loc, conversion.FromItem);
                if (conversion.ToItem != null) { title += " " + Arrow + " " + ItemName(loc, conversion.ToItem); }
                string text = loc.Localize(on ? "$DA_hopper_conversion_on" : "$DA_hopper_conversion_off")
                    + "\n" + loc.Localize("$DA_hopper_conversion_at", string.Join(", ", stations));
                // Its input is the fuel, which the player may not read as an input at all.
                if (conversion.FromFuel) { text += "\n" + loc.Localize("$DA_hopper_conversion_fuel"); }
                text += "\n" + loc.Localize("$DA_filter_click");
                cell.Tooltip.Set(title, text);
            }
        }

        private static string ItemName(Localization loc, ItemDrop item) {
            string name = item.m_itemData?.m_shared?.m_name;
            return string.IsNullOrEmpty(name) ? global::Utils.GetPrefabName(item.gameObject) : loc.Localize(name);
        }
    }
}
