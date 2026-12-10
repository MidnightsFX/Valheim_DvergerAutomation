using System.Collections.Generic;
using UnityEngine;

namespace DvergerAutomation {
    /// <summary>
    /// Registry of live hoppers and of every loaded station on the Smelter component, plus the core-driven
    /// speed-up applied to the smelters the hoppers link, and the request that brings a linked station over
    /// to the client running its hopper.
    ///
    /// The speed-up is a straight write to <c>Smelter.m_secPerProduct</c>. That field is a plain
    /// instance field on the MonoBehaviour, copied fresh from the prefab on every instantiation, so
    /// the change never persists into a save - but it does have to be handed back when a hopper stops
    /// covering a smelter, or that smelter stays fast for the rest of the session.
    /// </summary>
    internal static class HopperNetwork {
        internal static readonly List<HopperHub> Hubs = new List<HopperHub>();

        // The untouched m_secPerProduct for every smelter we have ever boosted.
        private static readonly Dictionary<Smelter, float> BaseSpeed = new Dictionary<Smelter, float>();
        // The multiplier currently in force per smelter, so an unchanged one is not rewritten.
        private static readonly Dictionary<Smelter, float> Applied = new Dictionary<Smelter, float>();
        // What the speed map is rebuilt into; kept so a rebuild does not allocate.
        private static readonly Dictionary<Smelter, float> Wanted = new Dictionary<Smelter, float>();

        private static readonly List<Smelter> Scratch = new List<Smelter>();

        // Every station on the Smelter component that has loaded or been built, found by walking this
        // rather than overlapping every collider within a hopper's reach.
        private static readonly List<Smelter> AllStations = new List<Smelter>();

        // What each station converts, read from its live conversion list (see StationConversions).
        private static readonly Dictionary<Smelter, StationConversions> ConversionsByStation = new Dictionary<Smelter, StationConversions>();

        // Every station's conversions are read afresh after this long, to catch a mod that edits an entry
        // in place instead of handing the station a new list.
        private const float ConversionRescanSeconds = 600f;
        private static float conversionsReadAt;

        // A handoff takes a round trip, and a station whose owner keeps it for its own hopper is asked again
        // less and less often, up to this.
        private const float StationRequestMaxInterval = 30f;

        private static readonly OwnerHandover StationHandover = new OwnerHandover("DA_HopperStationRequest", "Hopper", KeepStation, StationRequestMaxInterval);

        /// <summary>
        /// Moves on every time a station on the Smelter component is loaded or built, anywhere. A hopper
        /// compares it against the value at its last scan to tell whether a station may have appeared in
        /// its range since (see <see cref="HopperHub"/>'s ScanDue).
        /// </summary>
        internal static int StationsLoaded { get; private set; }

        internal static void RegisterRpc(ZRoutedRpc rpc) {
            StationHandover.Register(rpc);
        }

        /// <summary>A station has woken. A placement ghost has no ZDO and is left out.</summary>
        internal static void StationLoaded(Smelter smelter) {
            if (smelter.m_nview == null || smelter.m_nview.GetZDO() == null) { return; }
            AllStations.Add(smelter);
            ++StationsLoaded;
        }

        /// <summary>Every loaded station, the unloaded ones swept out on the way.</summary>
        internal static List<Smelter> Stations() {
            AllStations.RemoveAll(smelter => smelter == null);
            return AllStations;
        }

        /// <summary>One thing a station turns into another, as the hopper's [C] popup lists and switches it.</summary>
        internal sealed class Conversion {
            /// <summary>Prefab name of what goes in - the fuel, for one made <see cref="FromFuel"/>.</summary>
            internal string From;
            /// <summary>Prefab name of what comes out; empty for a conversion that makes nothing.</summary>
            internal string To;
            /// <summary>The name a hopper stores its choice under (<see cref="HopperHub.ConversionKey"/>).</summary>
            internal string Key;
            internal ItemDrop FromItem;
            internal ItemDrop ToItem;
            /// <summary>
            /// Made from the station's fuel alone, with no input queued: the Frigid Kiln's Liquid Frost from
            /// Ice. The hopper runs it by fuelling the station, so switching it off stops the fuel.
            /// </summary>
            internal bool FromFuel;
        }

        /// <summary>
        /// A station's conversions as read from its live <c>m_conversion</c>. Never changed once built, so a
        /// caller can keep hold of one across a rescan.
        /// </summary>
        private sealed class StationConversions {
            // The list this was read from, and its length then. Another mod reshaping the station almost
            // always hands it a new list (RecipeManager does on every reapply), so this is the cheap check
            // that it has. Whether it takes input and what it burns decide which entries run, so a change to
            // either is one too.
            internal List<Smelter.ItemConversion> Source;
            internal int SourceCount;
            internal int MaxOre;
            internal ItemDrop FuelItem;
            internal readonly List<Conversion> All = new List<Conversion>();
            internal readonly Dictionary<string, List<Conversion>> Feedable = new Dictionary<string, List<Conversion>>();
            internal Conversion FromFuel;
        }

        /// <summary>
        /// What a station melts, by the shared name an item carries, mapped to the conversions queued under
        /// it. Mostly one a name; a mod's item can share a vanilla one's name.
        /// </summary>
        internal static Dictionary<string, List<Conversion>> Feedable(Smelter smelter) => ConversionsOf(smelter).Feedable;

        /// <summary>Every conversion a station runs, once per input, in the station's own order.</summary>
        internal static List<Conversion> Conversions(Smelter smelter) => ConversionsOf(smelter).All;

        /// <summary>What a station with no input makes from its fuel alone; null for every other station.</summary>
        internal static Conversion FromFuel(Smelter smelter) => ConversionsOf(smelter).FromFuel;

        /// <summary>
        /// The station's conversions, read once rather than for every item on every pass. Read again when
        /// the station has been given a different conversion list - another mod reshaping it at runtime -
        /// and every <see cref="ConversionRescanSeconds"/> regardless.
        /// </summary>
        private static StationConversions ConversionsOf(Smelter smelter) {
            if (Time.time - conversionsReadAt >= ConversionRescanSeconds) {
                ConversionsByStation.Clear();
                conversionsReadAt = Time.time;
            }

            List<Smelter.ItemConversion> source = smelter.m_conversion;
            int count = source != null ? source.Count : 0;
            bool known = ConversionsByStation.TryGetValue(smelter, out StationConversions cached);
            if (known && ReferenceEquals(cached.Source, source) && cached.SourceCount == count
                && cached.MaxOre == smelter.m_maxOre && ReferenceEquals(cached.FuelItem, smelter.m_fuelItem)) {
                return cached;
            }
            if (known && ValConfig.EnableDebugMode.Value) {
                Logger.LogInfo($"[Hopper] {StationName(smelter)} has new conversions; reading them again.");
            }

            if (!known && ConversionsByStation.Count > AllStations.Count + 64) {
                Scratch.Clear();
                foreach (Smelter station in ConversionsByStation.Keys) {
                    if (station == null) { Scratch.Add(station); }
                }
                foreach (Smelter gone in Scratch) { ConversionsByStation.Remove(gone); }
                Scratch.Clear();
            }

            StationConversions read = Read(smelter, source, count);
            ConversionsByStation[smelter] = read;
            return read;
        }

        private static StationConversions Read(Smelter smelter, List<Smelter.ItemConversion> source, int count) {
            StationConversions read = new StationConversions {
                Source = source, SourceCount = count, MaxOre = smelter.m_maxOre, FuelItem = smelter.m_fuelItem,
            };
            if (source == null) { return read; }

            // A station that takes no input runs on its fuel alone, and nothing it lists with an input is
            // ever queued: there is nowhere to queue it.
            if (smelter.m_maxOre <= 0) {
                read.FromFuel = ReadFromFuel(smelter);
                if (read.FromFuel != null) { read.All.Add(read.FromFuel); }
                return read;
            }

            HashSet<string> seen = new HashSet<string>();
            foreach (Smelter.ItemConversion conversion in source) {
                if (conversion == null || conversion.m_from == null || conversion.m_from.m_itemData == null) { continue; }
                string from = global::Utils.GetPrefabName(conversion.m_from.gameObject);
                // The station only ever runs the first conversion it finds for an input.
                if (!seen.Add(from)) { continue; }

                // Asked of the station rather than taken from this entry, so the product is the one it
                // really makes: an earlier conversion with no input at all is used for everything.
                Smelter.ItemConversion used = smelter.GetItemConversion(from);
                ItemDrop product = used != null ? used.m_to : null;
                string to = product != null ? global::Utils.GetPrefabName(product.gameObject) : "";

                Conversion entry = new Conversion {
                    From = from,
                    To = to,
                    Key = HopperHub.ConversionKey(from, to),
                    FromItem = conversion.m_from,
                    ToItem = product,
                };
                read.All.Add(entry);

                string name = conversion.m_from.m_itemData.m_shared.m_name;
                if (!read.Feedable.TryGetValue(name, out List<Conversion> entries)) {
                    entries = new List<Conversion>();
                    read.Feedable[name] = entries;
                }
                entries.Add(entry);
            }
            return read;
        }

        /// <summary>
        /// What a station with no input makes as its fuel burns, listed under that fuel. Vanilla asks for the
        /// conversion of an empty queue, which is the first one with no input; the hot tub and battering ram
        /// have none, or one that makes nothing, and are left out - fuelling them is the station switch's
        /// business alone. A station that needs no fuel either gives the hopper nothing to switch.
        /// </summary>
        private static Conversion ReadFromFuel(Smelter smelter) {
            ItemDrop fuel = smelter.m_fuelItem;
            if (fuel == null || fuel.m_itemData == null || fuel.m_itemData.m_shared == null || smelter.m_maxFuel <= 0) { return null; }
            Smelter.ItemConversion used = smelter.GetItemConversion("");
            if (used == null || used.m_to == null) { return null; }

            string from = global::Utils.GetPrefabName(fuel.gameObject);
            string to = global::Utils.GetPrefabName(used.m_to.gameObject);
            return new Conversion {
                From = from,
                To = to,
                Key = HopperHub.ConversionKey(from, to),
                FromItem = fuel,
                ToItem = used.m_to,
                FromFuel = true,
            };
        }

        internal static void Register(HopperHub hub) {
            if (hub != null && !Hubs.Contains(hub)) { Hubs.Add(hub); }
            RebuildSpeedMap();
        }

        internal static void Unregister(HopperHub hub) {
            Hubs.Remove(hub);
            RebuildSpeedMap();
        }

        /// <summary>
        /// Recomputes which smelters should be running fast and by how much, then applies the difference.
        ///
        /// Two hoppers covering the same smelter do not stack - the best multiplier wins - otherwise
        /// ringing a smelter with hoppers would multiply without limit.
        ///
        /// A time another mod writes over the sped-up one is taken as the station's new base on the next
        /// scan, and is left alone when the station is handed back.
        /// </summary>
        internal static void RebuildSpeedMap() {
            Wanted.Clear();
            foreach (HopperHub hub in Hubs) {
                if (hub == null || !hub.IsActive) { continue; }
                float multiplier = hub.SpeedMultiplier;
                if (multiplier <= 1f) { continue; }
                foreach (Smelter smelter in hub.LinkedSmelters) {
                    if (smelter == null) { continue; }
                    if (!Wanted.TryGetValue(smelter, out float best) || multiplier > best) {
                        Wanted[smelter] = multiplier;
                    }
                }
            }

            // Hand back anything no longer covered - and anything that has since been destroyed, whose
            // entry would otherwise sit in these dictionaries for the rest of the session.
            Scratch.Clear();
            foreach (KeyValuePair<Smelter, float> entry in Applied) {
                if (entry.Key == null || !Wanted.ContainsKey(entry.Key)) { Scratch.Add(entry.Key); }
            }
            foreach (Smelter smelter in Scratch) {
                // Only a time this still set is handed back: one another mod has written since is its own.
                if (smelter != null && StillSpedUp(smelter) && BaseSpeed.TryGetValue(smelter, out float original)) {
                    smelter.m_secPerProduct = original;
                    if (ValConfig.EnableDebugMode.Value) {
                        Logger.LogInfo($"[Hopper] {StationName(smelter)} back to base speed: {original:0.#}s per item.");
                    }
                }
                Applied.Remove(smelter);
                BaseSpeed.Remove(smelter);
            }
            Scratch.Clear();

            foreach (KeyValuePair<Smelter, float> entry in Wanted) {
                Smelter smelter = entry.Key;
                if (smelter == null) { continue; }
                float original;
                if (Applied.ContainsKey(smelter) && StillSpedUp(smelter)) {
                    original = BaseSpeed[smelter];
                } else {
                    // Another mod has rewritten the time since it was sped up - RecipeManager puts every
                    // station it touches back to its snapshot on each reapply. What it wrote is the new base,
                    // and the speed-up goes back on top of it. A station not sped up yet holds its own base.
                    if (Applied.Remove(smelter) && ValConfig.EnableDebugMode.Value) {
                        Logger.LogInfo($"[Hopper] {StationName(smelter)} had its speed changed by something else; {smelter.m_secPerProduct:0.#}s per item is its new base.");
                    }
                    original = smelter.m_secPerProduct;
                    BaseSpeed[smelter] = original;
                }
                if (original <= 0f) { continue; }
                if (Applied.TryGetValue(smelter, out float current) && Mathf.Approximately(current, entry.Value)) {
                    continue;
                }
                smelter.m_secPerProduct = original / entry.Value;
                Applied[smelter] = entry.Value;
                // Only logged when the multiplier changes (unchanged ones are skipped above), so this does
                // not repeat every scan tick.
                if (ValConfig.EnableDebugMode.Value) {
                    Logger.LogInfo($"[Hopper] {StationName(smelter)} running at {entry.Value:0.##}x: {original:0.#}s -> {smelter.m_secPerProduct:0.#}s per item.");
                }
            }
            Wanted.Clear();
        }

        // Whether the station still runs at the time a speed-up last wrote, so nothing else has changed it.
        private static bool StillSpedUp(Smelter smelter) {
            return Applied.TryGetValue(smelter, out float multiplier)
                && BaseSpeed.TryGetValue(smelter, out float original)
                && Mathf.Approximately(smelter.m_secPerProduct, original / multiplier);
        }

        // Charcoal kiln, smelter and blast furnace all share the Smelter component, so name the station.
        private static string StationName(Smelter smelter) {
            string display = Localization.instance != null ? Localization.instance.Localize(smelter.m_name) : smelter.m_name;
            return $"{display} ({smelter.gameObject.name.Replace("(Clone)", "")})";
        }

        /// <summary>
        /// Diverts a smelter's finished product into a linked hopper's inventory instead of dropping it
        /// on the ground. Returns true when the product was taken, in which case the caller must not run
        /// vanilla's spawn.
        ///
        /// Deliberately all-or-nothing: a prefix cannot spawn "the remainder", so a stack that does not
        /// fit is left entirely to vanilla and lands on the ground, which is also the clearest possible
        /// signal that the hopper is full.
        ///
        /// Only a hopper this client owns will take it. Spawn runs on the smelter's owner, and when that
        /// is someone else, collecting would mean claiming the hopper from its owner mid-service. ZDO
        /// data syncs as one revision per object, so under lag the two saves race and one rolls the other
        /// back: the bars vanish, or ore that was already fed reappears. The product drops at the smelter
        /// instead, and the hopper's owner asks for the station on its next pass (<see cref="AskForStation"/>).
        /// </summary>
        internal static bool TryCollect(Smelter smelter, string ore, int stack) {
            Inventory inv = StoreWithRoom(smelter, ore, stack, out GameObject product);
            if (inv == null || !inv.AddItem(product, stack)) { return false; }

            // Vanilla plays this inside Spawn; skipping the original would otherwise swallow it.
            smelter.m_produceEffects.Create(smelter.transform.position, smelter.transform.rotation);

            if (ValConfig.EnableDebugMode.Value) {
                Logger.LogInfo($"[Hopper] collected {stack}x {product.name} from {smelter.m_name}.");
            }
            return true;
        }

        /// <summary>
        /// Stations that stack their output - the smelter, kiln and blast furnace among them - do not spawn
        /// an item when it finishes. They add it to a batch kept on their ZDO and spawn the batch only once
        /// it makes a full stack, the ore changes, or the queue or fuel runs out, so a hopper feeding one
        /// steadily only ever got the product when its own pass flushed the station. Run as each item joins
        /// the batch: when a hopper here can take the whole batch it is spawned on the spot, and the
        /// <c>Smelter.Spawn</c> prefix carries it into that hopper. Otherwise it is left to grow as vanilla
        /// would.
        /// </summary>
        internal static void CollectBatch(Smelter smelter) {
            if (smelter == null || smelter.m_nview == null || !smelter.m_nview.IsValid()) { return; }
            ZDO zdo = smelter.m_nview.GetZDO();
            int batch = zdo.GetInt(ZDOVars.s_spawnAmount);
            if (batch <= 0) { return; }
            if (StoreWithRoom(smelter, zdo.GetString(ZDOVars.s_spawnOre), batch, out _) == null) { return; }
            smelter.SpawnProcessed();
        }

        /// <summary>
        /// The inventory of a hopper this client runs that links the station and has room right now for
        /// <paramref name="stack"/> of what <paramref name="ore"/> becomes; null when there is none.
        /// </summary>
        private static Inventory StoreWithRoom(Smelter smelter, string ore, int stack, out GameObject product) {
            product = null;
            if (smelter == null || stack <= 0) { return null; }
            if (!ValConfig.HopperEnabled.Value || !ValConfig.HopperCollectOutput.Value) { return null; }

            Smelter.ItemConversion conversion = smelter.GetItemConversion(ore);
            if (conversion == null || conversion.m_to == null) { return null; }
            product = conversion.m_to.gameObject;

            foreach (HopperHub hub in Hubs) {
                if (hub == null || !hub.IsActive || !hub.IsOwner) { continue; }
                if (!hub.LinkedSmelters.Contains(smelter)) { continue; }

                Container store = hub.Store;
                if (store == null) { continue; }
                // Someone else has the hatch open; leave their panel alone. This game's own player having it
                // open is no reason to drop the product: opening a container makes the opener its owner, so
                // that is the only way the owner ever finds its store busy, and adding to the grid on its own
                // screen is what putting an item in by hand does. Stations that batch their output would wait
                // for the hatch to close, but one that spawns each item as it is made - the Frigid Kiln, the
                // windmill, the spinning wheel - dropped everything it finished while the player looked in,
                // the [C] popup included. Feeding, which takes items out, still waits (ServiceSmelters).
                if (StorageOwnership.IsBusy(store) && !store.IsInUse()) { continue; }
                StorageOwnership.Sync(store);
                Inventory inv = store.GetInventory();
                if (inv != null && inv.CanAddItem(product, stack)) { return inv; }
            }
            return null;
        }

        // ---- bringing stations to the hopper ------------------------------------

        /// <summary>
        /// Asks the owner of a station this client's hopper links to hand it over, so the hopper can feed
        /// it. Feeding only ever touches stations this client owns (see <see cref="HopperHub"/>), and a
        /// hopper whose stations ran on several players' games used to feed only its own owner's share:
        /// the rest sat idle, and which ones ran shifted as players came and went. Bringing the stations
        /// to the hopper keeps every one of them fed by one client. Rate-limited per station, so it is
        /// cheap to call every pass.
        /// </summary>
        internal static void AskForStation(Smelter smelter) {
            if (smelter == null) { return; }
            StationHandover.Ask(smelter.m_nview);
        }

        // The owner keeps a station when a hopper it runs feeds it as well: two hoppers covering one
        // station would otherwise pass it back and forth.
        private static bool KeepStation(GameObject root) {
            Smelter smelter = root.GetComponentInChildren<Smelter>();
            return smelter == null || FedHere(smelter);
        }

        /// <summary>Whether a hopper this client runs feeds the station.</summary>
        internal static bool FedHere(Smelter smelter) {
            foreach (HopperHub hub in Hubs) {
                if (hub == null || !hub.IsOwner || !hub.IsActive) { continue; }
                if (hub.LinkedSmelters.Contains(smelter)) { return true; }
            }
            return false;
        }
    }
}
