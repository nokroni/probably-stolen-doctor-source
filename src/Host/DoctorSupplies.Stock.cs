using System.Collections.Generic;
using System.Linq;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private const string ContainerLockTag = "PS_DOCTOR_RESERVED_CONTAINER";

        private static GameInventory[] TreatmentRoots(EmporiumEntry shop) => new GameInventory[] {
            shop.invElement, shop.backInvinvElement, shop.backInvinvElementCounter,
            shop.frontInvinvElement, shop.showcaseElement, shop.hiddenElement,
            shop.afterhourInventory, shop.afterhourPocketSlotInvBackpack,
            shop.afterhourPocketSlotInvLeft, shop.afterhourPocketSlotInvRight
        };

        private static IEnumerable<GameItem> OwnedShopItems(IEnumerable<GameInventory> roots)
        {
            var seen = new HashSet<GameItem>();
            foreach (var grid in roots)
            {
                if (grid == null) continue;
                foreach (var item in GraphUtils.FindAllChildrenType<GameItem>(grid,GeneralHelper.IsItemOwned,GeneralHelper.IsItemOwned))
                    if (seen.Add(item)) yield return item;
            }
        }

        internal static bool OwnsShopItem(string id)
        {
            var shop = EmporiumEntry.Instance;
            if (shop == null) return false;
            // The assistant and these native slots can hold property unavailable for bedside use.
            var storage = new GameInventory[] {shop.hirelingInv, shop.docInvElement,
                shop.vendingMachineElement, shop.vendingFountainElement};
            return OwnedShopItems(TreatmentRoots(shop).Concat(storage)).Any(item => item.identifier == id);
        }

        private static bool CanDrawFrom(GameItem container, GameInventory grid)
        {
            if (container.identifier == Bench) return false;
            var panels = container.contentWindow?.childElement as MachineryPanelRow;
            if (panels?.GetPanel("storage")?.content is MachineryTabs tabs)
                for (int index = 0; tabs.GetTabInventory(index) is GameInventory storage; index++)
                    if (storage == grid) return true;

            // Native production machines can carry CONTAINER_TAG too. Only the
            // storage tabs above are independent of their recipes and sockets.
            return !container.IsGameItemType("MACHINE") && !container.IsTag("STANDARD_MACHINE_TAG") &&
                panels?.GetPanel("recipe") == null && panels?.GetPanel("input") == null &&
                (container.IsTag("CONTAINER_TAG") || container.IsTag("BACKPACK_TAG") || container.IsTag("POUCH_TAG"));
        }

        private static bool Transferable(GameItem item, string ownLock)
        {
            return GeneralHelper.IsItemOwned(item) && !item.IsTag("ITEM_BEHIND_LOCK_TAG") &&
                !item.IsTag("JUST_SOLD_TAG") && (!GeneralHelper.IsItemLocked(item) ||
                    ownLock != null && item.IsTag(ownLock));
        }

        private static bool EligibleTreatmentItem(GameItem item, GameInventory[] roots, bool includeReserved)
        {
            if (item.unitCount <= 0 || !CompoundStockReady(item)) return false;
            bool reserved = item.IsTag(LockTag);
            if (reserved && !includeReserved) return false;
            if (!Transferable(item,reserved ? LockTag : null) || (!reserved && !item.MayRemove())) return false;
            for (var grid = item.parentInventory; grid != null && !grid.IsRemoveLocked();)
            {
                if (System.Array.IndexOf(roots,grid) >= 0) return true;
                var container = grid.GetParentItem();
                if (container == null || !Transferable(container,ContainerLockTag) || !CanDrawFrom(container,grid)) return false;
                grid = container.parentInventory;
            }
            return false;
        }

        internal static IEnumerable<GameItem> TreatmentStock(bool includeReserved = false, string identifier = null)
        {
            var shop = EmporiumEntry.Instance;
            if (shop == null) yield break;
            var roots = TreatmentRoots(shop);
            foreach (var item in OwnedShopItems(roots))
                if ((identifier == null || item.identifier == identifier) &&
                    EligibleTreatmentItem(item,roots,includeReserved)) yield return item;
        }

        internal static int NightShelfUnits(string id)
        {
            // An open roll with enough cloth for a standard dressing is useful stock.
            var kind=id switch {
                "bandage_item" => Clinic.DressingKind.Basic,
                "hemostatic_bandage_item" => Clinic.DressingKind.Hemostatic,
                "topical_bandage_item" => Clinic.DressingKind.Topical,
                _ => Clinic.DressingKind.Included
            };
            int units=kind!=Clinic.DressingKind.Included && RollLeft(kind)>=3 ? 1 : 0;
            foreach (var item in TreatmentStock(identifier:id))
            {
                if (id!=Syringe && !GenuineMedical(item)) continue;
                if (IsMedicinePack(id) && PackPurity(item)==0) continue;
                units+=System.Math.Min(6,item.unitCount);
                if (units>=6) return 6;
            }
            return units;
        }

        private static void PinStock(GameItem item)
        {
            if (item == null) return;
            Pin(item);
            // Pin each enclosing case while a dose is reserved. Contents remain
            // accessible and several reserved lots may share a cabinet or bag.
            for (var owner = item.parentInventory?.GetParentItem(); owner != null;
                owner = owner.parentInventory?.GetParentItem())
                Pin(owner,ContainerLockTag);
        }
    }
}
