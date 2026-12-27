using System;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private sealed class Formula
        {
            internal readonly string Name, ExtractName, Pack, Extract, CropId, Sap, Active, Catalyst, Carrier;
            internal string Bound { get { return Dry ? KelpSalt : CropId + "_bound"; } }
            internal readonly int Heat;
            internal readonly bool Dry;

            internal Formula(string name, string plant, string catalyst = null, int heat = 0, bool dry = false, string carrier = null)
            {
                Name = name;
                ExtractName = name + " extract";
                Pack = "doctor_" + name.ToLowerInvariant();
                Extract = Pack + "_extract";
                CropId = "doctor_" + plant;
                Sap = CropId + "_sap";
                Catalyst = catalyst;
                Carrier = carrier;
                Heat = heat;
                Active = heat == 0 ? Sap : CropId + "_active";
                Dry = dry;
            }
        }

        private const int FinisherVolume = 2000;
        private const string SugarSap = "doctor_sugarpod_sap";
        private const string KelpSap = "doctor_frostkelp_sap", KelpSalt = "doctor_stabilized_kelp_salt";
        internal const string ClarifierLiquid = "doctor_clarifier";
        internal const string StabilizerLiquid = "doctor_stabilizer";
        private static readonly Formula[] Formulas = {
            new Formula("BroadGuard", "moonmoss", "acid", 45, carrier: ClarifierLiquid),
            new Formula("GlucoRescue", "sugarpod", heat: 65, carrier: ClarifierLiquid),
            new Formula("ClearFlow", "frostkelp", dry: true),
            new Formula("PulseLift", "pulsevine", "base", 55, carrier: StabilizerLiquid)
        };
        private static string chemistryLocale;
        private static PlayerStore chemistryStore;
        private static bool? unlockedRecipes;
        private static bool harvestRepairPending;
        private const string HarvestMarker = "PS_DOCTOR_CROP_CHEM_1";

        internal static bool Unlocked(PlayerStore store, string id)
        {
            return store != null && store.networkUpgrade != null && store.networkUpgrade.TryGetValue(id, out var upgrade) &&
                upgrade != null && upgrade.IsUnlocked();
        }
        internal static bool HasFarmer(PlayerStore store) { return store != null && (store.startType == NewGameData.StartType.FARMER || Unlocked(store, "RETIRED_FARMER")); }
        internal static bool HasChemist(PlayerStore store) { return store != null && (store.startType == NewGameData.StartType.DRUG_DEALER || Unlocked(store, "RETIRED_CHEMIST")); }
        internal static bool CanManufacture(PlayerStore store) { return HasFarmer(store) && HasChemist(store); }

        internal static void BindChemistry(PlayerStore store)
        {
            chemistryStore = store;
            unlockedRecipes = null;
            harvestRepairPending = store != null;
            if (StockAvailable(store)) RefreshFormulas();
        }

        private static void RegisterChemistry(ModItemDirectory directory)
        {
            RegisterClinicIngredients();
            foreach (var formula in Formulas)
            {
                directory.Add(formula.Extract, () =>
                {
                    var item = Item(formula.Extract, formula.ExtractName,
                        "Check the extract before sealing it at the sterile bench.", "MATERIAL", 6);
                    item.mayStackItemFunc = null;
                    ChemicalHelper.InitChemItem(item, false, false);
                    ChemicalProductHelper.InitChemicalProduct(item, formula.Active);
                    return item;
                });
            }
        }

        private static void RegisterClinicIngredients()
        {
            RegisterIngredient(ClarifierLiquid, Texts.T("Sterile Clarifier"), "80b5ad");
            RegisterIngredient(StabilizerLiquid, Texts.T("Pulse Stabilizer"), "b59a65");
            RegisterIngredient(KelpSalt, Texts.T("Stabilized kelp salts"));
            foreach (var formula in Formulas)
            {
                Crop crop = Array.Find(Crops, c => c.Harvest == formula.CropId);
                var sapName = string.Format(Texts.T("{0} sap"), Texts.T(crop.Species));
                RegisterIngredient(formula.Sap, sapName);
                if (!formula.Dry) RegisterIngredient(formula.Bound, string.Format(Texts.T("Refined {0}"), Texts.T(crop.Species)));
                if (formula.Active != formula.Sap)
                    RegisterIngredient(formula.Active, formula.Catalyst == null ? Texts.T("Clarified Sugarpod") :
                        string.Format(Texts.T("Activated {0}"), Texts.T(crop.Species)));
            }
        }

        private static void RefreshFormulas()
        {
            RegisterClinicIngredients();
            foreach (var formula in Formulas)
            {
                var recipe = ChemFinisherRecipe.GetRecipeById(formula.Extract);
                if (recipe == null)
                {
                    recipe = new ChemFinisherRecipe { identifier = formula.Extract, activeIngredientId = formula.Active,
                        requiredVolume = FinisherVolume, isRequireDry = formula.Dry };
                    ChemFinisherRecipe.chemFinisherRecipes.Add(recipe);
                }
                recipe.displayName = Texts.T(formula.ExtractName);
                recipe.requiredVolume = FinisherVolume;
            }
            chemistryLocale = Texts.Locale;
            if (chemistryStore != null && !StockAvailable(chemistryStore)) { unlockedRecipes = null; return; }
            if (harvestRepairPending)
            {
                RepairLoadedHarvest(chemistryStore);
                harvestRepairPending = false;
            }
            unlockedRecipes = CanManufacture(chemistryStore);
            if (chemistryStore != null && unlockedRecipes == false)
            {
                // Native finisher UI dereferences its selected target without a null check. Reset only
                // a saved clinic selection before hiding its entry.
                foreach (GameItem machine in chemistryStore.FindAllItem(false))
                    if (machine.identifier == "chem_finisher" && machine.IsTag(MachineChemFinisher.SELECTED_CHEM_ID_TAG))
                    {
                        string id = machine.GetTagReadonly(MachineChemFinisher.SELECTED_CHEM_ID_TAG).GetString();
                        if (Array.Exists(Formulas, f => f.Extract == id)) machine.DisableTag(MachineChemFinisher.SELECTED_CHEM_ID_TAG);
                    }
                ChemFinisherRecipe.chemFinisherRecipes.RemoveAll(r => Array.Exists(Formulas, f => f.Extract == r.identifier));
            }
        }

        private static void RegisterIngredient(string id, string displayName, string color = "698681")
        {
            if (!Liquid.LiquidDict.TryGetValue(id, out var liquid))
            {
                // Match the tag keys generated by Liquid.SetIdentifier for native scanner, liquids and saves.
                var suffix = id.ToUpperInvariant();
                liquid = new Liquid { identifier = id, part = "PART_" + suffix, currentPart = "CURRENT_PART_" + suffix,
                    canBeRemovedByPurifier = false, color = color };
                Liquid.Liquids.Add(liquid);
                Liquid.LiquidDict.Add(id, liquid);
            }
            liquid.displayName = displayName;
        }

        private static GameItem BuildHarvest(Crop crop)
        {
            var formula = Array.Find(Formulas, f => f.CropId == crop.Harvest);
            var item = Item(crop.Harvest, crop.HarvestName, "Put it in the blender with an empty measuring cylinder.",
                "MATERIAL", 4, crop.Harvest + "_harvest");
            // The native blender processes one object per input slot and destroys it after transfer.
            item.mayStackItemFunc = null;
            ChemicalHelper.InitChemItem(item, true, false);
            WriteHarvestParts(item, formula);
            item.onChangeAmountItemFunc += changed => WriteHarvestParts(changed, formula);
            return item;
        }

        private static void WriteHarvestParts(GameItem item, Formula formula)
        {
            // The blender consumes the entire object, including a legacy stack. Native split calls the
            // quantity-change callback on both pieces, recreating their respective per-unit yields.
            int units = Math.Max(0, item.unitCount);
            ChemicalHelper.SetChemContentUL(item, formula.Sap, (int)Math.Min(int.MaxValue, (long)units * 4000));
            ChemicalHelper.SetChemContentUL(item, "water", (int)Math.Min(int.MaxValue, (long)units * (formula.Dry ? 5000 : 1000)));
            item.EnableTag(HarvestMarker, true);
        }

        private static void RepairLoadedHarvest(PlayerStore store)
        {
            foreach (var item in store.FindAllItem(true))
            {
                var formula = Array.Find(Formulas, f => item.identifier == f.CropId);
                if (formula == null || item.IsTag(HarvestMarker)) continue;
                // DecodeNodesInternal restores old serialized state over the current factory's state.
                // Keep ownership, condition, sprite, genetics, and unrelated contents on that very item.
                item.EnableTag(ChemicalHelper.CHEM_ITEM_TAG, true);
                item.EnableTag(ChemicalHelper.BLENDABLE_TAG, true);
                if (Part(item, formula.Sap) == 0) WriteHarvestParts(item, formula);
                else item.EnableTag(HarvestMarker, true);
            }
        }

        internal static void TickChemistry()
        {
            if (!StockAvailable(chemistryStore)) return;
            bool unlocked = CanManufacture(chemistryStore);
            if (chemistryLocale != Texts.Locale || unlockedRecipes != unlocked) RefreshFormulas();
            if (!unlocked) return;
            foreach (var machine in DoctorKit.StockItems())
            {
                if (machine.identifier != "heating_plate" || machine.GetTagReadonly(MachineHeatingPlate.HEATING_PLATE_STATE).GetInt() == 0)
                    continue;
                var slot = MachineHelper.GetBodyStorage(machine, 1) as GameSlotInventory;
                var vessel = slot?.childItem;
                if (vessel == null) continue;
                ReactAtTemperature(vessel);
            }
        }

        // Native heating supplies the actual slot, including plates in a machine bay.
        internal static void OnPlateHeated(GameSlotInventory slot, int setting, GameItem plate)
        {
            if (setting <= 0 || slot?.childItem == null || plate == null ||
                !StockAvailable(chemistryStore) || !CanManufacture(chemistryStore) ||
                !GeneralHelper.IsItemOwned(plate) || plate.IsTag("ITEM_BEHIND_LOCK_TAG")) return;
            ReactAtTemperature(slot.childItem);
        }

        private static void ReactAtTemperature(GameItem vessel)
        {
            double temperature = vessel.GetTagReadonly(ChemicalHelper.CONTAINER_TEMP_TAG).GetDouble();
            if (temperature >= 40 && temperature < 65) StabilizeKelp(vessel);
            foreach (var formula in Formulas)
            {
                if (formula.Heat == 0 || temperature < formula.Heat) continue;
                int sap = Part(vessel, formula.Sap);
                if (sap <= 0) continue;
                int needed = formula.Catalyst == null ? 0 : 1 + (sap - 1) / 5;
                int additive = needed == 0 ? 0 : Part(vessel, formula.Catalyst);
                if (additive < needed) continue;
                // The matching carrier binds only during heating. Excess or unrelated liquids
                // stay in the vessel and are measured by the finisher and bench.
                int carrier = formula.Carrier == null ? 0 : Part(vessel, formula.Carrier);
                int bound = (int)Math.Min(carrier, (long)sap * 4 / 5);
                ChemicalHelper.SetChemContentUL(vessel, formula.Sap, 0);
                // A measured carrier can bind the small surplus left by a full native dropper.
                int buffered = Math.Min(additive - needed, bound / 4);
                if (needed > 0) ChemicalHelper.SetChemContentUL(vessel, formula.Catalyst, additive - needed - buffered);
                if (bound > 0) ChemicalHelper.SetChemContentUL(vessel, formula.Carrier, carrier - bound);
                int debris = formula.Catalyst == null ? sap / 5 : 0;
                if (debris > 0) ChemicalHelper.AddChemContentUL(vessel, "debris", debris);
                ChemicalHelper.AddChemContentUL(vessel, formula.Active, sap + needed + buffered - debris);
                if (bound > 0) ChemicalHelper.AddChemContentUL(vessel, formula.Bound, bound);
                WaterFeatureHelper.OnLiquidChanged(vessel, true);
                var overlay = OverlayHandler.current;
                if (overlay != null && overlay.logElement != null)
                    overlay.AppendLog(debris > 0 ? Texts.T("The Sugarpod has clarified. Pour it through clean Kotton Fabric.") :
                        string.Format(Texts.T("{0} is ready for the finisher."), Texts.T(formula.ExtractName)), true);
            }
        }

        private static void StabilizeKelp(GameItem vessel)
        {
            // Two parts of carrier bind one part each of the two raw saps. Other mixtures stay in the vessel.
            int pairs = Math.Min(Part(vessel, StabilizerLiquid) / 2, Math.Min(Part(vessel, KelpSap), Part(vessel, SugarSap)));
            if (pairs <= 0) return;
            ChemicalHelper.AddChemContentUL(vessel, StabilizerLiquid, -pairs * 2);
            ChemicalHelper.AddChemContentUL(vessel, KelpSap, -pairs);
            ChemicalHelper.AddChemContentUL(vessel, SugarSap, -pairs);
            ChemicalHelper.AddChemContentUL(vessel, KelpSalt, pairs * 4);
            WaterFeatureHelper.OnLiquidChanged(vessel, true);
            var overlay = OverlayHandler.current;
            if (overlay != null && overlay.logElement != null)
                overlay.AppendLog(Texts.T("Kelp salts formed. Move the cylinder to the evaporator."), true);
        }

        // Native water grades describe water, not the contents of a sealed reagent.
        // A refilled or mixed bottle must go back through the ordinary assay.
        internal static string PureReagentLabel(GameItem item)
        {
            string liquid = item?.identifier == DoctorMedicalCrate.ClarifierBottle ? ClarifierLiquid :
                item?.identifier == DoctorMedicalCrate.StabilizerBottle ? StabilizerLiquid : null;
            if (liquid == null || !item.IsTag("LIQUID_CONTAINER_TAG")) return null;
            int amount = Part(item,liquid);
            return amount > 0 && amount == WaterHelper.GetTotalVolume(item) ?
                Texts.T(liquid == ClarifierLiquid ? "Sterile Clarifier" : "Pulse Stabilizer") : null;
        }

        private static int Part(GameItem item, string liquidId)
        {
            return item.GetTagReadonly(Liquid.GetCurrentPartFromId(liquidId)).GetInt();
        }

        private static bool CanSeal(Formula formula, GameItem item)
        {
            if (!CanManufacture(chemistryStore) || item == null || item.identifier != formula.Extract) return false;
            int total = ChemicalHelper.GetTotalVolume(item);
            if (total != FinisherVolume) return false;
            long active = Part(item, formula.Active);
            long sugar = formula.Dry ? Part(item, SugarSap) : 0;
            if (formula.Dry)
            {
                long salt = Part(item, KelpSalt);
                active += salt / 2;
                sugar += salt - salt / 2;
                if (WaterHelper.IsWet(item) || active * 4 < total || sugar * 4 < total ||
                    (active + sugar) * 4 < (long)total * 3) return false;
            }
            else
            {
                active += Part(item, formula.Bound);
                if (active * 100 < (long)total * 55) return false;
            }
            long additive = formula.Catalyst == null ? 0 : Part(item, formula.Catalyst);
            if (additive * 100 > (long)total * 15) return false;
            // Shabby native finishers introduce particles. Unrelated chemical mixtures still fail the assay.
            long expected = active + sugar + additive + Part(item, "physical_contaminant") + Part(item, "water");
            return expected * 100 >= (long)total * 98;
        }

        internal static string ExtractFeedback(GameItem item)
        {
            if (item == null) return null;
            if (item.identifier == DoctorMedicalCrate.ClarifierBottle)
                return Texts.T("Before heating Moonmoss or Sugarpod, add two 1 mL draws. Filter heated Sugarpod as usual.");
            if (item.identifier == DoctorMedicalCrate.StabilizerBottle)
                return Texts.T("Use 2 mL before heating Pulsevine, or warm blended Frostkelp and Sugarpod with 2 mL at 40–64 °C before evaporation.");
            if (IsMedicinePack(item)) return item.IsTag("CHOICE_PREVIEW_TAG") ? null :
                string.Format(Texts.T("Sealed pack purity: {0}%"), PackPurity(item));
            foreach (var formula in Formulas)
                if (item.identifier == formula.Extract)
                {
                    if (!CanManufacture(chemistryStore)) return Texts.T("Learn farming and chemistry through Wild's network to seal this batch.");
                    if (CanSeal(formula, item))
                        return string.Format(Texts.T("Ready to seal two packs at {0}% purity."), ExtractPurity(formula, item));
                    if (Part(item, ClarifierLiquid) > 0 || Part(item, StabilizerLiquid) > 0)
                        return Texts.T("Unbound reagent. Check the bottle and measure 2 mL before heating.");
                    if (formula.Sap == SugarSap)
                        return Texts.T("Heat the Sugarpod first, then pour it through Kotton Fabric before finishing.");
                    return Texts.T(formula.Dry ? "Batch failed. Finish the dry residue from Frostkelp and Sugarpod." :
                        "Batch failed. Check the plant, its processing steps and the contents of the cylinder.");
                }
            return null;
        }
    }
}
