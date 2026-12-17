using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        internal const string Bench = "doctor_sterile_bench", Tray = "doctor_syringe_tray", Meter = "doctor_glucose_sampler";
        internal const string Syringe = "doctor_syringe";
        private const string Issued = "clinic.supply-starter-v1";
        private const int SterileBatchSize = 2;

        private sealed class Crop
        {
            internal readonly string Seed, Harvest, Species, SeedName, HarvestName, GrowingSprite;
            internal readonly string Strength, Tradeoff;
            internal Crop(string id, string species, string seedName, string harvestName, string strength, string tradeoff)
            {
                Seed = "doctor_" + id + "_seed"; Harvest = "doctor_" + id;
                Species = species; SeedName = seedName; HarvestName = harvestName;
                GrowingSprite = Harvest + "_p";
                Strength = strength; Tradeoff = tradeoff;
            }
        }
        private static readonly Crop[] Crops = {
            new Crop("pulsevine", "Pulsevine", "Pulsevine seeds", "Pulsevine tips", PlantTraitList.FAST_GROWER, PlantTraitList.THIRSTY),
            new Crop("moonmoss", "Moonmoss", "Moonmoss spores", "Moonmoss fronds", PlantTraitList.HARDY, PlantTraitList.SPARSE),
            new Crop("frostkelp", "Frostkelp", "Frostkelp spores", "Frostkelp strips", PlantTraitList.DROUGHT_RESISTANT, PlantTraitList.FRAIL),
            new Crop("sugarpod", "Sugarpod", "Sugarpod seeds", "Sugarpod kernels", PlantTraitList.BOUNTIFUL, PlantTraitList.SLOW_GROWER)
        };
        private static readonly string[] Parcel = {Tray, Meter, Syringe, Syringe, "doctor_broadguard", "doctor_glucorescue"};

        internal static bool IsGrowingCropSprite(string name)
        {
            foreach (Crop crop in Crops)
                if (name == crop.GrowingSprite) return true;
            return false;
        }

        internal static bool IsClinicSeed(string id)
        {
            foreach (Crop crop in Crops)
                if (crop.Seed == id) return true;
            return false;
        }

        internal static void Register(ModItemDirectory directory)
        {
            RegisterChemistry(directory);
            foreach (Crop crop in Crops)
            {
                PlantRegistry.Add(new PlantDefinition(crop.Seed, Texts.T(crop.Species), crop.Harvest, 16, 6)
                    .Nutriment(50, 70, 15).Water(35).ReturnsSeeds()
                    .Innate(crop.Strength, 1).Innate(crop.Tradeoff, 1).OnHarvest(context =>
                    {
                        PlantHarvest.DefaultHarvest(context);
                        context.OutputById(crop.Seed, 1);
                    }));
                directory.Add(crop.Seed, () =>
                {
                    var packet = Item(crop.Seed, crop.SeedName, "Grows overnight in a powered hydroponic unit with enough water.", "SEED", 18);
                    HydroponicHelper.InitSeedItem(packet, crop.Seed);
                    return packet;
                });
                directory.Add(crop.Harvest, () => BuildHarvest(crop));
            }
            directory.Add(Tray, () => Item(Tray, "Syringe tray", "Fit to the bedside rack to prepare a sealed pack.", "TOOL", 24));
            directory.Add(Meter, () => Item(Meter, "Glucose sampler", "Fit to the bedside rack to check a patient's glucose.", "TOOL", 32));
            directory.Add(Syringe, () => {
                var needle=Item(Syringe, "Sterile syringe", "One sterile syringe for a treatment pack.", "TOOL", 5);
                needle.SetGameItemType("MEDICAL");
                return WithSterileBatchCapacity(needle);
            });
            DefinePack(directory, "doctor_broadguard", "BroadGuard", "A sealed antimicrobial pack for susceptible infections.");
            DefinePack(directory, "doctor_glucorescue", "GlucoRescue", "A sealed glucose pack for a confirmed low reading.");
            DefinePack(directory, "doctor_clearflow", "ClearFlow", "A sealed fluid pack for circulatory support.");
            DefinePack(directory, "doctor_pulselift", "PulseLift", "A sealed circulation-support pack.");
            directory.Add(Heparin, () => Item(Heparin,"Heparin","A sealed anticoagulant pack for eligible cardiac procedures.","MEDICAL",38));
            directory.Add("doctor_painease", () => Item("doctor_painease","PainEase","Sealed comfort tablet for eligible wound care.","MEDICAL",14));
            directory.Add("doctor_clinic_biogel", () => Item("doctor_clinic_biogel","Clinic Biogel","Clinic-made adjunct for scheduled vascular recovery.","MEDICAL",70));
            directory.Add("doctor_capture_cassette", () => Item("doctor_capture_cassette","Sealed capture cassette",
                "One use in the surgery core for a confirmed retained object.","MEDICAL",36));
            directory.Add("doctor_finger_coupler", () => Item("doctor_finger_coupler","Sterile finger coupler",
                "One set of disposable fittings for the microscope cradle.","MEDICAL",48));
            RegisterCompounds(directory);
            directory.Add(Bench, BuildBench);
        }

        private static GameItem Item(string id, string name, string description, string type, int price, string sprite = null)
        {
            DoctorItemDefinitions.Register(id,name,description);
            var item = ItemDirectory.CreateEmptyItem(id);
            if (id == "doctor_capture_cassette" || id == "doctor_finger_coupler")
                DoctorManufacturers.StampFactoryItem(item, DoctorManufacturers.Carmicheal);
            if (id == Tray || id == Meter || id == Bench)
            {
                DoctorKit.FitEquipmentHousing(item, id);
                DoctorEquipmentTags.Apply(item, "MEDICAL_TOOL");
            }
            else item.SetSpriteAndShapeFromMod(DoctorMod.ModId, sprite ?? id);
            item.name = Texts.T(name);
            item.shortDescription = Texts.T(description);
            item.SetGameItemType(type);
            item.SetValue(price);
            return item;
        }
        private static GameItem WithSterileBatchCapacity(GameItem item)
        {
            // Keep the two units from one recipe together as one output stack.
            item.maxSlotAmountItemFunc = (_, _, _) => SterileBatchSize;
            return item;
        }

        private static void DefinePack(ModItemDirectory directory, string id, string name, string description) =>
            directory.Add(id, () => WithSterileBatchCapacity(Item(id, name, description, "MEDICAL", 18)));

        private static GameItem BuildBench()
        {
            GameItem bench = Item(Bench, "Sterile finishing bench",
                "Place a finished extract inside, choose a recipe and seal two packs.", "TOOL", 68);
            CraftingRecipeManager recipes = CraftingHelper.InitCraftingTable(bench);
            var window = bench.contentWindow;
            var panels = window?.childElement as MachineryPanelRow;
            SetupBenchOutput(bench, panels, window);
            var recipePanel = panels?.GetPanel("recipe")?.content as GridPixelElement;
            if (recipePanel != null && recipePanel.gridWidth > 0 && recipePanel.gridHeight > 1 &&
                recipePanel.GetElement(0, 1) is GridPixelElement actions && actions.gridWidth >= 2 && actions.gridHeight > 0 &&
                actions.GetElement(0, 0) is MachineryButton choose && actions.GetElement(1, 0) is MachineryButton craft)
            {
                string lastLocale = Texts.Locale;
                void LocalizeButtons()
                {
                    choose.SetText(Texts.T("Choose recipe"));
                    craft.SetText(Texts.T("Craft"));
                    if (lastLocale != Texts.Locale)
                    {
                        lastLocale = Texts.Locale;
                        window.stateChangeActionFunc?.Invoke();
                    }
                }
                LocalizeButtons();
                window.openCallback += LocalizeButtons;
                DoctorBenchPickerLanguage.Bind(choose);
            }
            foreach (Formula formula in Formulas)
            {
                var recipe = new CraftingRecipe(Texts.T(formula.Name))
                    .AddMaterial(Texts.T(formula.ExtractName), 1, item => CanSeal(formula, item));
                DoctorBenchMaterialsLanguage.Estimate(recipe,SterileBatchSize,item=>CanSeal(formula,item));
                recipes.AddRecipe(recipe.SetCraftingFunc((tools, materials) => SealBatch(formula, materials)));
            }
            var syringes = new CraftingRecipe(Texts.T("Sterile syringe")).AddMaterialIdentifier(Crops[2].Harvest, 2);
            DoctorBenchMaterialsLanguage.EstimatePairs(syringes,SterileBatchSize,item=>item.identifier==Crops[2].Harvest);
            recipes.AddRecipe(syringes.SetCraftingFunc((_, materials) =>
            {
                var needles = ModHelper.SpawnItem(Syringe);
                needles.SetAmount(SterileBatchSize);
                if (materials.Count > 0) DoctorManufacturers.StampClinicLot(needles);
                return new List<GameItem> { needles };
            }));
            // Both adjuncts use an already processed, sealed Pulsevine batch. The native
            // picker checks the lot itself so loose fronds cannot bypass the chemistry route.
            bool CleanPulsevine(GameItem item)
            {
                return CanManufacture(DoctorRack.ActiveStore) && item != null &&
                    item.identifier == "doctor_pulselift" && PackPurity(item)>=90;
            }
            var pain = new CraftingRecipe(Texts.T("PainEase")).AddMaterial(Texts.T("PulseLift · purity 90%+"),1,CleanPulsevine);
            DoctorBenchMaterialsLanguage.Estimate(pain,1,CleanPulsevine);
            recipes.AddRecipe(pain.SetCraftingConstantFunc("doctor_painease",1));
            var gel = new CraftingRecipe(Texts.T("Clinic Biogel")).AddMaterialIdentifier("tilapia_skin_graft",1)
                .AddMaterial(Texts.T("Grade IV · PulseLift 90%+"),1,item => DoctorRack.Tier>=4 && CleanPulsevine(item));
            DoctorBenchMaterialsLanguage.Estimate(gel,1,item=>item.identifier=="tilapia_skin_graft",item=>DoctorRack.Tier>=4 && CleanPulsevine(item));
            recipes.AddRecipe(gel.SetCraftingConstantFunc("doctor_clinic_biogel",1));
            var heparin = new CraftingRecipe(Texts.T("Heparin")).AddMaterialIdentifier("doctor_clearflow",1)
                .AddMaterial(Texts.T("Grade IV · PulseLift purity 95%+"),1,item => DoctorRack.Tier>=4 && CleanPulsevine(item) && PackPurity(item)>=95);
            DoctorBenchMaterialsLanguage.Estimate(heparin,1,item=>item.identifier=="doctor_clearflow",
                item=>DoctorRack.Tier>=4 && CleanPulsevine(item) && PackPurity(item)>=95);
            recipes.AddRecipe(heparin.SetCraftingFunc((tools,materials) =>
            {
                var pack = ModHelper.SpawnItem(Heparin);
                if (materials.Count > 0) StampPackPurity(pack,Math.Min(99,PackPurity(materials[0])));
                return new List<GameItem>{pack};
            }));
            AddCompoundRecipes(recipes);
            DoctorBenchMaterialsLanguage.Bind(recipes.availableRecipes);
            return bench;
        }

        private static bool StockAvailable(PlayerStore store)
        {
            return store != null && EmporiumEntry.Instance != null && EmporiumEntry.Instance.invElement != null;
        }

        internal static bool GrantStarter(PlayerStore store)
        {
            if (!StockAvailable(store)) return false;
            int next = ModHelper.GetModDataInt(DoctorMod.ModId, Issued, 0);
            // These six lines occupied offsets 3 through 8 in the first B parcel.
            // A save partway through that parcel keeps every previously issued unit.
            if (next < 0) return false;
            if (next >= 9) return true;
            for (int i = Math.Max(0, next - 3); i < Parcel.Length; i++)
            {
                string key = Parcel[i];
                bool durable = key == Meter || key == Tray;
                GameItem existing = durable ? store.FindAllItem(true).Find(item => item.identifier == key) : null;
                if (existing == null)
                {
                    GameItem item = ModHelper.SpawnItem(key);
                    if (item == null || item.identifier != key)
                    {
                        if (item != null) GraphUtils.DestroyIfUnplaced(item, null);
                        return false;
                    }
                    ModHelper.SetItemOwnerShip(item, true);
                    DoctorManufacturers.StampRetailLot(item);
                    if (durable) ItemFeatureHelper.SetShabby(item);
                    if (key == "doctor_broadguard" || key == "doctor_glucorescue")
                        StampPackPurity(item,70);
                    if (durable && ModHelper.GetModDataInt(DoctorMod.ModId, "clinic.intern-first-day", 0) > 0)
                    {
                        item.EnableTag("NOT_FOR_RESALE", true);
                        item.EnableTag("DOCTOR_CLINIC_LOAN", true);
                    }
                    if (!(durable ? DoctorKit.PlaceInStock(item) : DoctorKit.PlaceStarterSupply(item)))
                    {
                        GraphUtils.DestroyIfUnplaced(item, null);
                        return false;
                    }
                }
                if (key == Meter || key == Tray)
                {
                    // In a cramped/pre-upgrade rack, keep the issued instrument loose for manual fitting.
                    DoctorKit.Mount(store, key);
                }
                ModHelper.SetModDataInt(DoctorMod.ModId, Issued, i + 4);
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(RenderHandler), nameof(RenderHandler.LoadFromAtlas))]
    internal static class DoctorGrowingCropArt
    {
        [HarmonyPrefix]
        internal static bool LoadCrop(string __0, string __1, ref Sprite __result)
        {
            // A running native grower requests the harvest item's ID plus "_p",
            // including when a planted seed is restored from a save.
            if (__0 != "Items/items_hydroponic_plant" || !DoctorSupplies.IsGrowingCropSprite(__1)) return true;
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                if (mod.Manifest?.ID != DoctorMod.ModId || mod.Sprites == null ||
                    !mod.Sprites.TryGetValue(__1, out Sprite sprite) || sprite == null) continue;
                __result = sprite;
                return false;
            }
            return true;
        }
    }
}
