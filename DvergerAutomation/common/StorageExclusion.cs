using System;

namespace DvergerAutomation {
    /// <summary>
    /// Which of the mod's machines a chest is kept away from, switched per chest from its panel
    /// (<see cref="ChestToggles"/>). Stored on the chest's own ZDO, so it travels with the world and every
    /// player's AutoSorter and Seeking Tables honour the same choice.
    ///
    /// Only the chest's owner may write its ZDO, and a player with the chest open is not always that: a
    /// guest in a shared chest is not. So a switch is asked of the owner like any other change to a chest
    /// (see <see cref="StorageRpc"/>), and carried out on the spot when this client owns it.
    /// </summary>
    internal static class StorageExclusion {
        [Flags]
        internal enum Use : byte {
            None = 0,
            /// <summary>The AutoSorter: crafting and building from it, and auto-store filing into it.</summary>
            Sorter = 1,
            /// <summary>The Seeking Table's listing.</summary>
            Seeker = 2,
        }

        private const Use Known = Use.Sorter | Use.Seeker;
        private static readonly int Key = "DA_StorageExcluded".GetStableHashCode();

        internal static Use Read(ZNetView nview) {
            return nview != null && nview.IsValid() ? (Use)nview.GetZDO().GetInt(Key) & Known : Use.None;
        }

        internal static bool Excludes(Container container, Use use) {
            return container != null && (Read(container.m_nview) & use) != 0;
        }

        internal static void Register() {
            StorageRpc.Register(StorageRpc.Op.SetExclusion, Set);
        }

        /// <summary>Keeps <paramref name="use"/> away from the chest, or lets it back.</summary>
        internal static void Request(Container container, Use use, bool excluded) {
            StorageRpc.Send(container, StorageRpc.Op.SetExclusion, args => {
                args.Write((byte)use);
                args.Write(excluded);
            }, (status, reply, late) => {
                if (late || status == StorageRpc.Status.Ok) { return; }
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, "$DA_exclude_failed");
            });
        }

        // Only the bit asked about changes, so two players switching the two machines at once both land.
        private static StorageRpc.Status Set(Container container, ZPackage args, ZPackage reply) {
            Use use = (Use)args.ReadByte() & Known;
            bool excluded = args.ReadBool();
            ZDO zdo = container.m_nview.GetZDO();
            Use flags = Read(container.m_nview);
            flags = excluded ? flags | use : flags & ~use;
            zdo.Set(Key, (int)flags);
            // The owner's own reload check can miss this write: a save of the items in the same second
            // catches the container up to the ZDO's revision first.
            StorageRegistry.CheckExclusions(container);
            return StorageRpc.Status.Ok;
        }
    }
}
