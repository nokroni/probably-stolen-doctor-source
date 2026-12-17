using System.Collections.Generic;
using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorNightDesk
    {
        internal const string TradeStockTag = "DOCTOR_NIGHT_DESK_STOCK";
        private static PlayerStore tradeStore;
        private static StoreClient tradeClerk;
        private static StoreClientInstance previousClient;
        private static bool previousArrival, creditWasVisible;
        private static PlayerStore.PlayerLocation previousLocation;

        internal static void OpenTradeCounters()
        {
            var store = DoctorRack.ActiveStore;
            var shop = EmporiumEntry.Instance;
            var map = MapUIManager.Instance;
            if (store == null || shop == null || map == null || store == tradeStore && tradeClerk != null) return;

            int day = StoreStation.Instance.dayCounter;
            var shelf = DailyShelf(store,day);
            tradeStore = store;
            previousClient = store.currentClientInstance;
            previousArrival = store.isClientArrived;
            previousLocation = store.playerLocation;
            if (previousClient?.GetClientBlueprint()?.identifier == Location)
            {
                previousClient = null;
                previousArrival = false;
                previousLocation = PlayerStore.PlayerLocation.IN_STORE;
            }

            // Only tagged, unpaid merchandise can be rebuilt from the saved daily balance.
            ClearTradeStock(shop);
            map.TransferBackInvToCounter();
            shop.ExpandFrontCounterGrid();
            shop.frontInvWindow.Show();
            shop.backInvWindow.Show();
            DoctorTradeFurniture.Show(shop);
            store.playerLocation = PlayerStore.PlayerLocation.INVENTOR;
            tradeClerk = new StoreClient {
                identifier = Location, displayName = Texts.T("Night clerk Lin"), clientIntent = StoreClient.ClientIntent.SELL,
                spriteName = SpriteDict.GetRandomMerchantSpriteName(), nonShootable = true, dismissable = false, arrestable = false,
                CanReturn = false, CanReturnAsBuyer = false, isBargainAvailable = false
            };
            ModHelper.SetClientSource(tradeClerk,DoctorMod.ModId);
            tradeClerk.AddBasicDialog();
            tradeClerk.CompleteClientCreation(false);
            var clerk = tradeClerk;
            clerk.onItemSold += (item,price) =>
            {
                if (tradeStore != store || tradeClerk != clerk || store.currentClientInstance?.GetClientBlueprint() != clerk ||
                    item == null || !item.IsTag(TradeStockTag) ||
                    GeneralHelper.IsItemOwned(item) || item.GetTagReadonly(TradeStockTag).GetInt() != day) return;
                var balance = DailyShelf(store,day);
                if (balance.TryRemove(new Dictionary<string,int> { [item.identifier] = item.unitCount }))
                {
                    Saved(ShelfKey,balance.Encode());
                    item.ModifyTag(TradeStockTag,tag => tag.SetInt(-day-1).SetEnabled(true));
                }
            };
            store.currentClientInstance = StoreClientInstance.CreateClientInstance(tradeClerk);
            store.isClientArrived = true;
            var credit = StoreUIManager.Instance?.storeCreditDisplay?.creditDisplayText;
            if (credit != null)
            {
                creditWasVisible = credit.gameObject.activeSelf;
                credit.gameObject.SetActive(true);
                map.SetCreditDisplayPositionToDrJackson();
            }

            DisplayNightGoods(shop.frontInvinvElement,shelf,day);
        }

        private static void DisplayNightGoods(GameGridInventory grid, NightShelf shelf, int day)
        {
            var overflow = new List<(GameItem Item, ShelfRow Row)>();
            foreach (var good in ShelfGoods)
            {
                int units = shelf.Lots.Find(lot => lot.Item == good.Item).Left;
                for (int i = 0; i < units; i++)
                {
                    var item = SpawnSupply(good.Item);
                    if (item == null) continue;
                    item.ModifyTag(TradeStockTag,tag => tag.SetInt(day).SetEnabled(true));
                    GeneralHelper.SetItemOwned(item,false);
                    if (!PlaceOnShelf(grid,item,good.Row,good.X,good.Width))
                        overflow.Add((item,good.Row));
                }
            }
            // Foreign goods can occupy a product's preferred cells. Try the rest of its
            // shelf after the other products have had their reserved space. Only a sale
            // changes the ledger, so an obstructed unit is offered again on the next visit.
            foreach (var next in overflow)
                if (!PlaceOnShelf(grid,next.Item,next.Row,0,grid.inventoryShape.width))
                    GraphUtils.DestroyIfUnplaced(next.Item,"night-desk-shelf-full");
        }

        private static bool PlaceOnShelf(GameGridInventory grid, GameItem item, ShelfRow row, int column, int width)
        {
            int top = (int)row * 7 + 1;
            int bottom = System.Math.Min(top+6,grid.inventoryShape.height);
            int right = System.Math.Min(column+width,grid.inventoryShape.width);
            var shape = new GridShapeBuilder(item.modifiedShape);
            int itemWidth = shape.width, itemHeight = shape.height;
            // Fill from the shelf rail upward. Leave its labelled top row clear.
            for (int y = bottom-itemHeight; y >= top; y--)
                for (int x = column; x <= right-itemWidth; x++)
                {
                    shape.SetTransform(x,y,false,0);
                    var slot = grid.TryInventorySlot(item,1,shape,null);
                    if (slot == null || slot.inventory != grid || slot.numTransfer != 1 || slot.TryAcceptOnce(1) != 1) continue;
                    StartingPerkContent.HandleGamblingAddictionItemAdded(item);
                    return true;
                }
            return false;
        }

        internal static void OpenTradeTablet()
        {
            if (IsCurrentNightClerk(DoctorRack.ActiveStore)) NegociationUIManager.Instance?.OpenUI();
        }

        private static bool IsCurrentNightClerk(PlayerStore store) =>
            store != null && store == tradeStore && store == DoctorRack.ActiveStore && tradeClerk != null &&
            store.currentClientInstance?.GetClientBlueprint() == tradeClerk;

        internal static bool IsStagingNightStock(PlayerStore store, GameItem item) =>
            IsCurrentNightClerk(store) && item != null && item.IsTag(TradeStockTag) &&
            !GeneralHelper.IsItemOwned(item) && item.parentInventory != null &&
            item.parentInventory == EmporiumEntry.Instance?.backInvinvElement &&
            item.GetTagReadonly(TradeStockTag).GetInt() == StoreStation.Instance?.dayCounter;

        // Read the same per-stack quote as the native Buy All panel. Never move, split
        // or debit anything in the guide. A foreign unpaid item blocks the whole basket.
        internal static (bool filled,long total,bool blocked) BasketQuote()
        {
            var basket=EmporiumEntry.Instance?.backInvinvElement;
            if (basket==null || !IsCurrentNightClerk(DoctorRack.ActiveStore)) return default;
            long total=0;
            bool filled=false;
            foreach (GameItem item in basket.childItems)
            {
                if (item==null || GeneralHelper.IsItemOwned(item)) continue;
                if (!IsStagingNightStock(tradeStore,item)) return (true,0,true);
                total+=item.GetNegociatedValue();
                filled=true;
            }
            return (filled,total,false);
        }

        internal static bool CanPayForBasket(List<GameItem> items)
        {
            if (!IsCurrentNightClerk(DoctorRack.ActiveStore)) return true;
            int day = StoreStation.Instance.dayCounter;
            var quantities = new Dictionary<string,int>();
            foreach (var item in items)
            {
                if (item == null || item.unitCount <= 0 || GeneralHelper.IsItemOwned(item) ||
                    !item.IsTag(TradeStockTag) || item.GetTagReadonly(TradeStockTag).GetInt() != day) return false;
                quantities.TryGetValue(item.identifier,out int count);
                quantities[item.identifier] = count + item.unitCount;
            }
            // The tablet pays one object at a time. Check the entire basket against a
            // fresh copy before its first debit. The seller callbacks record the actual purchases.
            return DailyShelf(tradeStore,day).TryRemove(quantities);
        }

        internal static void CloseTradeCounters()
        {
            DoctorTradeFurniture.Hide();
            var store = tradeStore;
            var shop = EmporiumEntry.Instance;
            var map = MapUIManager.Instance;
            if (store != null && store == DoctorRack.ActiveStore && shop != null && map != null)
            {
                NegociationUIManager.Instance?.CloseUI();
                ClearTradeStock(shop);
                map.TransferCounterToBackInv();
                shop.ResetFrontCounterGrid();
                var credit = StoreUIManager.Instance?.storeCreditDisplay?.creditDisplayText;
                if (credit != null)
                {
                    map.ResetCreditDisplayPosition();
                    credit.gameObject.SetActive(creditWasVisible);
                }
                if (store.currentClientInstance?.GetClientBlueprint() == tradeClerk)
                {
                    store.currentClientInstance = previousClient;
                    store.isClientArrived = previousArrival;
                }
                store.playerLocation = previousLocation;
            }
            previousClient = null;
            tradeStore = null;
            tradeClerk = null;
        }

        private static void ClearTradeStock(EmporiumEntry shop)
        {
            var seen = new HashSet<GameItem>();
            foreach (var root in new GameInventory[] { shop.frontInvinvElement, shop.backInvinvElement,
                shop.backInvinvElementCounter, shop.invElement, shop.afterhourInventory, shop.afterhourPocketSlotInvLeft, shop.afterhourPocketSlotInvRight,
                shop.afterhourPocketSlotInvBackpack })
            {
                if (root == null) continue;
                foreach (var item in new List<GameItem>(GraphUtils.FindAllChildrenType<GameItem>(root,
                    stock => stock.IsTag(TradeStockTag), child => true)))
                {
                    if (!seen.Add(item)) continue;
                    if (!GeneralHelper.IsItemOwned(item)) item.Destroy();
                    else
                    {
                        item.DisableTag(TradeStockTag);
                        // Keep purchased goods already packed by the player where they put them.
                        if (item.parentInventory == shop.frontInvinvElement || item.parentInventory == shop.backInvinvElement ||
                            item.parentInventory == shop.afterhourInventory)
                            GraphUtils.EmporiumTryAdd(shop.invElement,item);
                    }
                }
            }
        }
    }

    internal sealed class DoctorNightClerkClick : UnityEngine.MonoBehaviour, IClickable
    {
        public void OnClick() => DoctorNightDesk.OpenTradeTablet();
    }

    [HarmonyPatch(typeof(NegociationUIManager), "BuyMultipleItem")]
    internal static class DoctorNightBasket
    {
        [HarmonyPrefix]
        internal static bool Check(List<GameItem> __0)
        {
            if (DoctorNightDesk.CanPayForBasket(__0)) return true;
            var overlay = OverlayHandler.current;
            if (overlay?.logElement != null)
                overlay.AppendLog(Texts.T("Check the basket. Only unpaid stock from this shelf can be bought here."),true);
            NegociationUIManager.Instance?.RefreshUI();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class DoctorNightStockTransfer
    {
        [HarmonyPostfix, HarmonyPatch(typeof(GameItem), "GetSplitItem")]
        internal static void CopyStockOrigin(GameItem __instance, GameItem __result)
        {
            if (__result == null || !__instance.IsTag(DoctorNightDesk.TradeStockTag)) return;
            int day = __instance.GetTagReadonly(DoctorNightDesk.TradeStockTag).GetInt();
            __result.ModifyTag(DoctorNightDesk.TradeStockTag,tag => tag.SetInt(day).SetEnabled(true));
            GeneralHelper.SetItemOwned(__result,GeneralHelper.IsItemOwned(__instance));
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameItem), "MayStack")]
        internal static void KeepUnpaidStockSeparate(GameItem __instance, GameItem __0, ref bool __result)
        {
            if (!__result || __0 == null) return;
            bool unpaid = __instance.IsTag(DoctorNightDesk.TradeStockTag) && !GeneralHelper.IsItemOwned(__instance);
            bool otherUnpaid = __0.IsTag(DoctorNightDesk.TradeStockTag) && !GeneralHelper.IsItemOwned(__0);
            if (unpaid || otherUnpaid)
                __result = unpaid && otherUnpaid && __instance.GetTagReadonly(DoctorNightDesk.TradeStockTag).GetInt() ==
                    __0.GetTagReadonly(DoctorNightDesk.TradeStockTag).GetInt();
        }
    }

    [HarmonyPatch(typeof(PlayerStore), "HandleAutoNegoUIDisplay")]
    internal static class DoctorNightTradeTablet
    {
        // The native deposit has already refreshed the quote. Leave the shelf
        // visible until the player chooses the clerk's trade tablet.
        [HarmonyPrefix]
        internal static bool KeepShelfVisible(PlayerStore __instance, GameItem __0) =>
            !DoctorNightDesk.IsStagingNightStock(__instance, __0);
    }
}
