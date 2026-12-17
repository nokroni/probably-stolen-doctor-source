using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private const string SterileCartridge = "doctor_sterile_cartridge";
        private const string CompoundBatchTag = "PS_DOCTOR_COMPOUND_BATCH";
        private const string CompoundInputsTag = "PS_DOCTOR_COMPOUND_INPUTS";
        private const string NextCompoundBatch = "clinic.compound-batch";

        private static int CompoundBatch(GameItem item) => item == null || !item.IsTag(CompoundBatchTag) ? 0 :
            item.GetTagReadonly(CompoundBatchTag).GetInt();

        private static void SetCompoundBatch(GameItem item,int batch) =>
            item.ModifyTag(CompoundBatchTag,tag => tag.SetInt(batch).SetEnabled(true));

        internal static string CompoundInputs(GameItem item) => item.IsTag(CompoundInputsTag) ?
            item.GetTagReadonly(CompoundInputsTag).GetString() : null;

        private static void SetCompoundInputs(GameItem item, string inputs) =>
            item.ModifyTag(CompoundInputsTag,tag => tag.SetString(inputs).SetEnabled(true));

        private static void StampCompoundBatch(GameItem item)
        {
            if (!IsCompoundPack(item.identifier)) return;
            int previous = ModHelper.GetModDataInt(DoctorMod.ModId,NextCompoundBatch,0);
            int batch = previous == int.MaxValue ? 1 : Math.Max(1,previous+1);
            ModHelper.SetModDataInt(DoctorMod.ModId,NextCompoundBatch,batch);
            SetCompoundBatch(item,batch);
        }

        internal static bool SameMedicineBatch(GameItem a,GameItem b) => !IsCompoundPack(a.identifier) ||
            CompoundBatch(a) > 0 && CompoundBatch(a) == CompoundBatch(b) && CompoundInputs(a) == CompoundInputs(b);

        internal static void CopyMedicineBatch(GameItem source,GameItem split)
        {
            int batch = CompoundBatch(source);
            if (batch > 0) SetCompoundBatch(split,batch);
            string inputs = CompoundInputs(source);
            if (inputs != null) SetCompoundInputs(split,inputs);
        }

        private static bool TryAssayCompoundExtract(Formula formula, GameItem item, out int purity)
        {
            purity = 0;
            if (!CanSeal(formula,item) || Part(item,formula.Bound) <= 0 ||
                !item.IsTag(ChemicalProductHelper.CHEMICAL_PRODUCT_PURITY_TAG)) return false;

            // The native finisher grades the marker ingredient. The clinic
            // assay also counts bound fractions and the stabilized kelp salts.
            double nativePurity = ChemicalProductHelper.GetPurity(item);
            double expected = 100.0 * Part(item,formula.Active) / FinisherVolume;
            if (double.IsNaN(nativePurity) || Math.Abs(nativePurity - expected) > .0001) return false;
            purity = ExtractPurity(formula,item);
            return true;
        }

        internal static string CompoundInputFeedback(GameItem item)
        {
            string inputs = CompoundInputs(item);
            if (inputs == null) return null;
            string[] fields = inputs.Split(',');
            if (fields.Length != 7 || fields[0] != "1") return null;
            return fields[6] == "0" ?
                string.Format(Texts.T("Inputs #{0} ({1}%) and #{2} ({3}%) · Carrier #{4}"),fields[1],fields[2],fields[3],fields[4],fields[5]) :
                string.Format(Texts.T("Inputs #{0} ({1}%) and #{2} ({3}%) · Carrier #{4} · Seal #{5}"),fields[1],fields[2],fields[3],fields[4],fields[5],fields[6]);
        }

        private static void RegisterCompounds(ModItemDirectory directory)
        {
            directory.Add(PressorBridge,() => Item(PressorBridge,"Pressor Bridge",
                "A clinic compound that briefly supports low pressure. Recheck pressure and rhythm.","MEDICAL",42));
            directory.Add(RhythmBuffer,() => Item(RhythmBuffer,"Rhythm Buffer",
                "A clinic compound for documented rhythm relapses. It can lower pressure.","MEDICAL",58));
            directory.Add(Epinephrine,() => Item(Epinephrine,"Epinephrine",
                "A Grade IV rescue pack for short-term support during severe circulatory failure.","MEDICAL",54));
            directory.Add(SterileCartridge,() => WithSterileBatchCapacity(Item(SterileCartridge,"Sterile cartridge",
                "A sealed carrier taken from a box of medical supplies.","MATERIAL",7)));
        }

        private static bool CompoundStockReady(GameItem item) => !IsCompoundPack(item.identifier) ||
            item.IsTag(PurityTag) && CompoundBatch(item) > 0;

        private static void AddCompoundRecipes(CraftingRecipeManager recipes)
        {
            Formula pulsevine = Array.Find(Formulas,f => f.Pack == "doctor_pulselift");
            Formula kelp = Array.Find(Formulas,f => f.Pack == "doctor_clearflow");
            Formula moss = Array.Find(Formulas,f => f.Pack == "doctor_broadguard");
            Formula sugarpod = Array.Find(Formulas,f => f.Pack == "doctor_glucorescue");
            bool CanCompound(int grade) => DoctorRack.Tier >= grade && CanManufacture(DoctorRack.ActiveStore);
            bool Carrier(GameItem bottle,string id,string liquid) => bottle != null && bottle.identifier == id &&
                Part(bottle,liquid) == 10000 && WaterHelper.GetTotalVolume(bottle) == 10000;

            var cartridges = new CraftingRecipe(Texts.T("Sterile cartridge"))
                .AddMaterial(Texts.T("Sealed Medical Supplies · Grade IV"),1,item => CanCompound(4) && item != null &&
                    (item.identifier == "common_medical" || item.identifier == "restricted_medical"));
            DoctorBenchMaterialsLanguage.Estimate(cartridges,SterileBatchSize,item=>CanCompound(4) &&
                (item.identifier=="common_medical" || item.identifier=="restricted_medical"));
            recipes.AddRecipe(cartridges.SetCraftingConstantFunc(SterileCartridge,SterileBatchSize));

            void Compound(string id,string name,int grade,Formula second,string secondName,string carrierId,string carrierName,
                string liquid,bool cartridge)
            {
                var recipe = new CraftingRecipe(Texts.T(name))
                    .AddMaterial(Texts.T("Refined Pulsevine fraction"),1,item => CanCompound(grade) && TryAssayCompoundExtract(pulsevine,item,out _))
                    .AddMaterial(Texts.T(secondName),1,item => CanCompound(grade) && TryAssayCompoundExtract(second,item,out _))
                    .AddMaterial(Texts.T(carrierName),1,item => CanCompound(grade) && Carrier(item,carrierId,liquid));
                if (cartridge) recipe.AddMaterialIdentifier(SterileCartridge,1);
                var inputs=new List<Func<GameItem,bool>> {
                    item=>CanCompound(grade) && TryAssayCompoundExtract(pulsevine,item,out _),
                    item=>CanCompound(grade) && TryAssayCompoundExtract(second,item,out _),
                    item=>Carrier(item,carrierId,liquid) };
                if (cartridge) inputs.Add(item=>item.identifier==SterileCartridge);
                DoctorBenchMaterialsLanguage.Estimate(recipe,1,inputs.ToArray());
                recipes.AddRecipe(recipe.SetCraftingFunc((tools,materials) =>
                {
                    // The native recipe picker asks for a visual preview with an empty material list.
                    // Only a complete craft receives a usable purity tag and a persistent batch ID.
                    if (materials.Count == 0) return new List<GameItem> { ModHelper.SpawnItem(id) };
                    GameItem pulse = materials.Find(item => item?.identifier == pulsevine.Extract);
                    GameItem other = materials.Find(item => item?.identifier == second.Extract);
                    GameItem carrier = materials.Find(item => Carrier(item,carrierId,liquid));
                    GameItem seal = cartridge ? materials.Find(item => item?.identifier == SterileCartridge) : null;
                    if (!CanCompound(grade) || !TryAssayCompoundExtract(pulsevine,pulse,out int pulsePurity) ||
                        !TryAssayCompoundExtract(second,other,out int otherPurity) || carrier == null ||
                        cartridge && seal == null) return new List<GameItem>();
                    var pack = ModHelper.SpawnItem(id);
                    StampPackPurity(pack,Math.Min(pulsePurity,otherPurity));
                    SetCompoundInputs(pack,string.Format(CultureInfo.InvariantCulture,"1,{0},{1},{2},{3},{4},{5}",
                        pulse.GetUniqueID(),pulsePurity,other.GetUniqueID(),otherPurity,carrier.GetUniqueID(),seal?.GetUniqueID() ?? 0));
                    StampCompoundBatch(pack);
                    return new List<GameItem> { pack };
                }));
            }

            Compound(PressorBridge,"Pressor Bridge",3,kelp,"Stabilized Frostkelp fraction",DoctorMedicalCrate.ClarifierBottle,
                "Full Sterile Clarifier bottle",ClarifierLiquid,false);
            Compound(RhythmBuffer,"Rhythm Buffer",4,moss,"Refined Moonmoss fraction",DoctorMedicalCrate.StabilizerBottle,
                "Full Pulse Stabilizer bottle",StabilizerLiquid,true);
            Compound(Epinephrine,"Epinephrine",4,sugarpod,"Refined Sugarpod fraction",DoctorMedicalCrate.ClarifierBottle,
                "Full Sterile Clarifier bottle",ClarifierLiquid,true);
        }
    }
}
