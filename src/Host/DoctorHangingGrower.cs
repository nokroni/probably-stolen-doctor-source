using System.Collections.Generic;
using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.FindAllItem))]
    internal static class DoctorHangingGrower
    {
        private const string HangingInventory = "billboards.hanging.inventory";

        [HarmonyPostfix]
        internal static void IncludeHangingGrowers(bool __0, List<GameItem> __result)
        {
            if (!__0 || !CurrentConverterHelper.isNightCycle || EmporiumEntry.Instance == null) return;

            // PawnshopBillboards exports its hanging items through GetAllItems.
            // Add only these growers to the night's native inventory pass so
            // the game still controls power, water, growth and harvest.
            foreach (var grower in EmporiumEntry.Instance.GetAllItems())
            {
                if (grower.identifier != "hydroponic" || grower.parentInventory?.identifier != HangingInventory ||
                    !GeneralHelper.IsItemOwned(grower) || __result.Contains(grower)) continue;
                var seed = MachineHydroponic.GetInputSlot(grower)?.childItem;
                if (seed != null && DoctorSupplies.IsClinicSeed(seed.identifier)) __result.Add(grower);
            }
        }
    }
}
