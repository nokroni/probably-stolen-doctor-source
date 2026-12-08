using System.Collections.Generic;
using HarmonyLib;
using TMPro;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(NegociationUIManager), "BuildSelling")]
    internal static class DoctorSupplierCheckout
    {
        internal static bool IsClinicSupplier(string id) => id == DoctorMerchant.Id || id == DoctorNightDesk.Location;

        [HarmonyPostfix]
        internal static void Show(StoreClient storeClient, NegotiationTabletFrame ___frame,
            List<GameItem> ___listedItems, TabletButton ___primaryButton)
        {
            if (!IsClinicSupplier(storeClient?.identifier) || ___frame == null) return;
            if (___listedItems.Count == 0)
            {
                if (!storeClient.isBusinessComplete && EmporiumEntry.Instance.GetAllNonOwendItemCount() > 0)
                {
                    var row = TabletUI.RowRoot(___frame.content, "DoctorSupplierCounterHint", 80);
                    var label = TabletUI.NewText(___frame, row, "Instructions", 12, 4, 476, 68,
                        FontLoader.FontRole.Noto_Sans, 20, TabletStyle.INK, TextAlignmentOptions.MidlineLeft, true);
                    label.raycastTarget = false;
                    label.text = storeClient.identifier == DoctorNightDesk.Location ?
                        Texts.T("Move supplies from the right shelf to the counter, then open the trade tablet to pay.") :
                        Texts.T("Move an item from my shelf onto your counter, then buy it on this tablet.");
                }
                return;
            }

            if (___listedItems.Count == 1)
                ___primaryButton.SetLabel(Texts.T("Buy 1 item"));
            foreach (var row in ___frame.content.GetComponentsInChildren<ItemFeatureUI>())
            {
                string reason = MarketReason(row.itemFeature);
                if (reason != null && row.TMP != null) row.TMP.text = reason;
            }
        }

        internal static string MarketReason(ItemFeature feature)
        {
            if (string.IsNullOrEmpty(feature?.identifier)) return null;
            var events = StoreStation.Instance?.storeEventManager?.GetActiveEvents();
            if (events == null) return null;
            foreach (var market in events)
            {
                if (market?.identifier != "medicalSuppliesShortage" || market.negociationDatas == null) continue;
                // The adjustment ID survives a save made in another language.
                var price = market.negociationDatas.Find(change => change != null && change.itemType == "MEDICAL" &&
                    change.identifier == feature.identifier && change.value == feature.GetActualValueModifier());
                if (price != null)
                    return string.Format(Texts.T("Medical supply shortage ({0}%)"), price.value.ToString("+0;-0;0"));
            }
            return null;
        }
    }

    // The native shelf tooltip asks the labeler for this text separately from the tablet.
    [HarmonyPatch(typeof(ItemFeature), nameof(ItemFeature.GetBaseCurrentDisplay))]
    internal static class DoctorSupplierShelfLabel
    {
        [HarmonyPostfix]
        internal static void Localize(ItemFeature __instance, ref string __result)
        {
            if (!DoctorSupplierCheckout.IsClinicSupplier(PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()?.identifier)) return;
            string reason = DoctorSupplierCheckout.MarketReason(__instance);
            if (reason == null) return;
            var item = __instance.GetParentItem();
            if (item != null && !GeneralHelper.IsItemOwned(item)) __result = reason;
        }
    }
}
