using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private const string PurityTag = "PS_DOCTOR_PACK_PURITY_PERCENT";

        internal static int PackPurity(GameItem item)
        {
            return item != null && item.IsTag(PurityTag) ?
                Math.Max(0, Math.Min(100, item.GetTagReadonly(PurityTag).GetInt())) : 99;
        }

        internal static void StampPackPurity(GameItem item, int purity)
        {
            item.ModifyTag(PurityTag, tag => tag.SetInt(Math.Max(0, Math.Min(100, purity))).SetEnabled(true));
        }

        private static int ExtractPurity(Formula formula, GameItem item)
        {
            int total = ChemicalHelper.GetTotalVolume(item);
            if (total <= 0) return 0;
            long active = Part(item, formula.Active);
            // Dry packs require paired plant salts; excess of either plant adds weight, not potency.
            if (formula.Dry) active = 2L * Math.Min(active, Part(item, SugarSap)) + Part(item, KelpSalt);
            long bound = Part(item, formula.Bound);
            if (!formula.Dry) active += bound;
            // During sealing the fictional bonded carrier captures residual water and finisher grit.
            // A partial dose only traps its own volume; it cannot mask foreign chemicals.
            long trapped = Math.Min(bound, (long)Part(item, "water") + Part(item, "physical_contaminant"));
            return (int)Math.Min(99, active * 100 / Math.Max(1, total - trapped));
        }

        private static List<GameItem> SealBatch(Formula formula, List<GameItem> materials)
        {
            // CraftWithoutMaterials also invokes this callback to build a single choice in the recipe picker.
            // Actual crafts pass the filter's selected extract here, before the host consumes it.
            GameItem packs = ModHelper.SpawnItem(formula.Pack);
            packs.SetAmount(SterileBatchSize);
            if (materials.Count != 0) StampPackPurity(packs, ExtractPurity(formula, materials[0]));
            return new List<GameItem> { packs };
        }

        internal static bool IsMedicinePack(GameItem item)
        {
            return item != null && IsMedicinePack(item.identifier);
        }
    }

    [HarmonyPatch]
    internal static class DoctorMedicineStack
    {
        [HarmonyPostfix, HarmonyPatch(typeof(GameItem), "MayStack")]
        internal static void CheckPurity(GameItem __instance, GameItem __0, ref bool __result)
        {
            if (__result && __0 != null && DoctorManufacturers.RetailLotMaker(__instance.identifier) != null &&
                !DoctorManufacturers.SameOrigin(__instance,__0)) __result = false;
            if (__result && (DoctorSupplies.IsMedicinePack(__instance) || DoctorSupplies.IsMedicinePack(__0)))
                __result = __0 != null && __instance.identifier == __0.identifier &&
                    DoctorSupplies.PackPurity(__instance) == DoctorSupplies.PackPurity(__0) &&
                    DoctorSupplies.SameMedicineBatch(__instance,__0);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameItem), "GetSplitItem")]
        internal static void CopyPurity(GameItem __instance, GameItem __result)
        {
            // GetSplitItem builds the new object from the directory and copies the count only.
            if (__result != null && DoctorManufacturers.RetailLotMaker(__instance.identifier) != null)
                DoctorManufacturers.CopyOrigin(__instance,__result);
            if (__result != null && DoctorSupplies.IsMedicinePack(__instance))
            {
                DoctorSupplies.StampPackPurity(__result, DoctorSupplies.PackPurity(__instance));
                DoctorSupplies.CopyMedicineBatch(__instance,__result);
            }
        }
    }
}
