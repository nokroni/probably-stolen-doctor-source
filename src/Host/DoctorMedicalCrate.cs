using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorMedicalCrate
    {
        internal const string ClarifierBottle = "doctor_clarifier_bottle", StabilizerBottle = "doctor_stabilizer_bottle";
        private const string Owed = "clinic.medical-box-pairs-due";
        private static readonly HashSet<GameItem> attached = new HashSet<GameItem>();
        private static readonly HashSet<GameItem> suppliedPredicates = new HashSet<GameItem>();
        private static PlayerStore shop;
        private static GameItem watching;
        private static int before;

        internal static void Register(ModItemDirectory directory)
        {
            directory.Add(ClarifierBottle, () => Bottle(ClarifierBottle, DoctorSupplies.ClarifierLiquid, "Bottle of Sterile Clarifier", "med_bottle_red"));
            directory.Add(StabilizerBottle, () => Bottle(StabilizerBottle, DoctorSupplies.StabilizerLiquid, "Bottle of Pulse Stabilizer", "med_bottle_blue"));
        }

        private static GameItem Bottle(string id, string liquid, string label, string sprite)
        {
            var item = ItemDirectory.CreateEmptyItem(id);
            DoctorManufacturers.StampFactoryItem(item, DoctorManufacturers.Carmicheal);
            item.SetSpriteAndShape("Items/items_medical", sprite);
            item.name = Texts.T(label);
            item.shortDescription = Texts.T("Use a dropper to measure this reagent into a clinic batch.");
            WaterHelper.InitLiquidContainerItem(item, 10, 3);
            WaterHelper.AddLiquid(item, liquid, 10000);
            AudioHelper.InitPlasticBottle(item);
            item.mayStackItemFunc = null;
            return item;
        }

        internal static void Bind(PlayerStore store)
        {
            if (shop == store) return;
            foreach (var item in attached)
            {
                item.onActivateSlotItemFunc -= Open;
                if (!suppliedPredicates.Contains(item)) continue;
                item.mayActivateSlotItemFunc -= CanOpen;
                item.canActivateSlotItemFunc -= CanOpen;
            }
            attached.Clear();
            suppliedPredicates.Clear();
            watching = null;
            shop = store;
        }

        private static bool IsSupply(GameItem item)
        {
            return item != null && (item.identifier == "common_medical" || item.identifier == "restricted_medical" ||
                item.identifier == "common_chemical" || item.identifier == "restricted_chemical");
        }

        private static bool CanOpen(GameItem item, GameInventory grid, SlotMarker slot)
        {
            return shop != null && grid != null && item.parentInventory == grid && item.unitCount > 0 &&
                GeneralHelper.IsItemOwned(item) && !item.IsTag("ITEM_BEHIND_LOCK_TAG") && !GeneralHelper.IsItemLocked(item);
        }

        private static void Attach(GameItem item)
        {
            if (shop == null || !IsSupply(item) || !GeneralHelper.IsItemOwned(item) ||
                item.IsTag("ITEM_BEHIND_LOCK_TAG") || !attached.Add(item)) return;
            var existing = item.onActivateSlotItemFunc;
            // Preserve a third-party opener's availability rules and confirmation. Observe its actual debit.
            if (existing == null && item.mayActivateSlotItemFunc == null && item.canActivateSlotItemFunc == null)
            {
                item.mayActivateSlotItemFunc += CanOpen;
                item.canActivateSlotItemFunc += CanOpen;
                suppliedPredicates.Add(item);
            }
            item.onActivateSlotItemFunc = Open;
            item.onActivateSlotItemFunc += existing;
        }

        internal static void Tooltip(RichTextBuilder tooltip, GameItem item)
        {
            if (shop == null || !IsSupply(item) || !GeneralHelper.IsItemOwned(item) || item.IsTag("ITEM_BEHIND_LOCK_TAG")) return;
            Attach(item);
            tooltip.AddLine(Texts.T("Double-click to unpack two 10 mL clinic reagent bottles."));
        }

        private static bool ConfirmationOpen()
        {
            var ui = GenericConfirmationUIManager.Instance;
            return ui != null && ui.panel != null && ui.panel.activeSelf;
        }

        private static bool Consumed(GameItem box, int amount)
        {
            return box.unitCount < amount || (box is GameItemElement element && element.IsDestroyed());
        }

        private static void Open(GameItem item, GameInventory grid, SlotMarker slot)
        {
            if (!CanOpen(item, grid, slot)) return;
            if (item.onActivateSlotItemFunc != (Action<GameItem, GameInventory, SlotMarker>)Open)
            {
                // The original handler follows on this same native activation. Its modal can resolve later.
                SettleExternal();
                watching = item;
                before = item.unitCount;
                return;
            }
            var ui = GenericConfirmationUIManager.Instance;
            if (ui == null || ConfirmationOpen()) return;
            var origin = shop;
            bool decided = false;
            ui.OpenPanel(Texts.T("Open one box for two 10 mL reagent bottles?"),
                LocHelper.GetLocalizedMainMenu("yes"), LocHelper.GetLocalizedMainMenu("no"), () =>
                {
                    if (decided) return;
                    decided = true;
                    if (shop != origin || !CanOpen(item, grid, slot)) return;
                    int amount = item.unitCount;
                    if (!DeliverPair(() =>
                    {
                        try
                        {
                            if (amount > 1) item.SetAmount(amount - 1);
                            else item.Destroy();
                        }
                        catch
                        {
                            // Native callbacks may fail after they have already debited the box.
                            if (!Consumed(item, amount)) throw;
                        }
                    }))
                    {
                        var overlay = OverlayHandler.current;
                        if (overlay != null && overlay.logElement != null)
                            overlay.AppendLog(Texts.T("Make room in the shop for both bottles, then open the box again."), true);
                        return;
                    }
                }, () => { decided = true; });
        }

        private static bool DeliverPair(Action commit = null)
        {
            var a = ModHelper.SpawnItem(ClarifierBottle);
            var b = ModHelper.SpawnItem(StabilizerBottle);
            bool delivered = false;
            try
            {
                if (a == null || b == null || a.identifier != ClarifierBottle || b.identifier != StabilizerBottle) return false;
                ModHelper.SetItemOwnerShip(a, true);
                ModHelper.SetItemOwnerShip(b, true);
                if (!DoctorKit.PlaceInStock(a) || !DoctorKit.PlaceInStock(b)) return false;
                commit?.Invoke();
                delivered = true;
                return true;
            }
            finally
            {
                if (!delivered)
                {
                    if (a != null) a.Destroy();
                    if (b != null) b.Destroy();
                }
            }
        }

        private static bool SettleExternal()
        {
            if (watching == null) return false;
            if (!Consumed(watching, before))
            {
                if (!ConfirmationOpen()) watching = null;
                return false;
            }
            int count = watching is GameItemElement element && element.IsDestroyed() ? before : before - watching.unitCount;
            watching = null;
            ModHelper.SetModDataInt(DoctorMod.ModId, Owed, ModHelper.GetModDataInt(DoctorMod.ModId, Owed, 0) + count);
            return true;
        }

        internal static void Update(bool checkStock)
        {
            if (shop == null) return;
            if (SettleExternal()) checkStock = true;
            if (!checkStock) return;
            foreach (var item in DoctorKit.StockItems()) Attach(item);
            // An existing opener may fill the shop with its own rewards. Its reagent entitlement survives a reload.
            int owed = ModHelper.GetModDataInt(DoctorMod.ModId, Owed, 0);
            if (owed > 0 && DeliverPair()) ModHelper.SetModDataInt(DoctorMod.ModId, Owed, owed - 1);
            attached.RemoveWhere(item => item is GameItemElement element && element.IsDestroyed());
            suppliedPredicates.IntersectWith(attached);
        }
    }
}
