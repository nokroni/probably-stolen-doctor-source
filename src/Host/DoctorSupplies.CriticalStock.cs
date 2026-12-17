using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private static readonly string[] ProcedureStock = { "redblood", "blueblood", "sterile", "naloxgone", "pleuraldrain",
            ClinicSession.CaptureKey, ClinicSession.CouplerKey };
        private static bool IsSurgicalStock(string key) => key == ClinicSession.CaptureKey ||
            key == ClinicSession.CouplerKey || key == "sterile";
        internal static string PhysicalId(string key)
        {
            if (NativeMedicine.CareItem(key) is string native) return native;
            if (ClinicSession.IsGraftKey(key)) return "tilapia_skin_graft";
            switch (ClinicSession.DressingKindFor(key))
            {
                case DressingKind.Basic: return "bandage_item";
                case DressingKind.Hemostatic: return "hemostatic_bandage_item";
                case DressingKind.Topical: return "topical_bandage_item";
            }
            switch (key)
            {
                case "redblood": return "blood_bag";
                case "blueblood": return "blue_blood_bag";
                case "sterile": case "pleuraldrain": return "doctor_sterile_kit";
                case "naloxgone": return "pure_white_injector";
                case ClinicSession.CaptureKey: return "doctor_capture_cassette";
                case ClinicSession.CouplerKey: return "doctor_finger_coupler";
                case ClinicSession.TakeHomePainEase: return "doctor_painease";
                case ClinicSession.TakeHomePhagimycin: return "phagimycin_pill";
                default: return "doctor_" + key;
            }
        }
        private static bool IsPack(string key) { return Array.IndexOf(Medications,key) >= 0; }
        private static string StockSlot(string key, bool needle) { return (needle ? ".needle." : ".unit.") + key; }
        private static bool CriticalHold { get { return Number(".critical") != 0; } }

        // Counts are per physical stack, including syringes shared by several reserved doses.
        private static GameItem Choose(string id, Dictionary<GameItem,int> plan, bool best)
        {
            GameItem found = null;
            foreach (var item in TreatmentStock(identifier: id))
            {
                plan.TryGetValue(item, out int held);
                if (item.unitCount <= held) continue;
                if (found == null || (best && PackPurity(item) > PackPurity(found))) found = item;
            }
            if (found != null)
            {
                plan.TryGetValue(found,out int held);
                plan[found] = held + 1;
            }
            return found;
        }
        private const string FitStockDevice = "Fit {0} to the bedside rack.";
        private const string StockItem = "Restock {0}.";
        private const string StockNeedle = "Stock a sterile syringe for each dose.";
        private const string StockCourse = "Stock more {0} packs or a higher-purity lot.";

        // A null issue means the same plan can be reserved. Inspecting it never locks a stack.
        private static string PlanCritical(int index, Func<string,DoseResult> previous, Action<string,GameItem> reserve,
            string sponsoredDrug, bool allowMissingGlucoseSampler, out string itemName,string encounter=null)
        {
            itemName = null;
            if (!HasShop) return "Check the stock at your shop.";
            if (!allowMissingGlucoseSampler && CriticalCatalog.NeedsGlucose(index) && Instrument(Meter) == null)
            {
                itemName = "Glucose sampler";
                return FitStockDevice;
            }
            if (CriticalCatalog.NeedsDrugs(index) && Instrument(Tray) == null)
            {
                itemName = "Syringe tray";
                return FitStockDevice;
            }
            if (CriticalCatalog.IsLimbLoss(index) || index == CriticalCatalog.GloveLeftBehind || index == CriticalCatalog.RevolutionCompanion)
            {
                int missing = MissingLimbDressings(index,previous,encounter);
                if (missing > 0) return missing == 1 ? "Stock one more bandage." : "Stock two more bandages.";
            }
            var used = new Dictionary<GameItem,int>();
            var plan = new Dictionary<string,GameItem>();
            foreach (var key in CriticalCatalog.RequiredStock(index))
            {
                if (key == sponsoredDrug) continue;
                var result = previous == null ? DoseResult.Unavailable : previous(key);
                if (result == DoseResult.Responded) continue;
                bool essentialLocalDose = CriticalCatalog.IsChase(index) && key == "heparin" ||
                    index == CriticalCatalog.NightDialysis && key == "clearflow";
                if (essentialLocalDose && result == DoseResult.Unavailable)
                {
                    string issue = LocalDoseStockIssue(key);
                    if (issue != null)
                    {
                        if (issue != StockNeedle) itemName = CareDecisions.MedicineName(CareDecisions.MedicineFor(key));
                        return issue;
                    }
                }
                var item = Choose(PhysicalId(key), used, essentialLocalDose || result == DoseResult.NoResponse);
                if (item == null && result == DoseResult.NoResponse && !essentialLocalDose) continue;
                if (item == null)
                {
                    itemName = key == "sterile" ? "Sterile procedure kit" : CareDecisions.MedicineName(CareDecisions.MedicineFor(key));
                    return StockItem;
                }
                plan[StockSlot(key,false)] = item;
                if (!IsPack(key)) continue;
                var syringe = Choose(Syringe,used,false);
                if (syringe == null && (result != DoseResult.NoResponse || essentialLocalDose)) return StockNeedle;
                if (syringe != null) plan[StockSlot(key,true)] = syringe;
            }
            if (reserve != null) foreach (var entry in plan) reserve(entry.Key,entry.Value);
            return null;
        }

        private static string LocalDoseStockIssue(string key)
        {
            // A case without a ward fallback needs either a guaranteed pack or enough
            // real packs and syringes for their cumulative response chance to reach 100.
            int syringes = 0;
            foreach (var syringe in TreatmentStock(identifier:Syringe))
                syringes += Math.Min(100,syringe.unitCount);
            if (syringes <= 0) return StockNeedle;
            var lots = new List<GameItem>(TreatmentStock(identifier:PhysicalId(key)));
            lots.Sort((first,second)=>PackPurity(second).CompareTo(PackPurity(first)));
            int coverage = 0, packCoverage = 0;
            foreach (var lot in lots)
            {
                int units = Math.Min(100,lot.unitCount);
                int count = Math.Min(syringes,units);
                int chance = MedicinePotency.Chance(PackPurity(lot));
                packCoverage += units * chance;
                coverage += count * chance;
                if (coverage >= 100) return null;
                syringes -= count;
                if (syringes == 0 && packCoverage >= 100) return StockNeedle;
            }
            return lots.Count == 0 ? StockItem : StockCourse;
        }
        internal static bool CriticalReady(int index, Func<string,DoseResult> previous = null, string sponsoredDrug = null,
            bool allowMissingGlucoseSampler = false,string encounter=null)
        { return PlanCritical(index,previous,null,sponsoredDrug,allowMissingGlucoseSampler,out _,encounter) == null; }

        internal static string CriticalStockIssue(int index, string sponsoredDrug = null, bool allowMissingGlucoseSampler = false)
        {
            string issue = PlanCritical(index,null,null,sponsoredDrug,allowMissingGlucoseSampler,out string item);
            if (issue == null) return null;
            return item == null ? Texts.T(issue) : String.Format(Texts.T(issue),Texts.T(item));
        }

        internal static bool RevolutionDressingReady() => CanFinishBandage(null,BodyPart.LeftThigh,false) ||
            LooseMedical(PhysicalId(ClinicSession.GraftKey(BodyPart.LeftThigh))) != null;

        private static readonly DressingKind[] StockedDressings = { DressingKind.Basic,DressingKind.Hemostatic,DressingKind.Topical };

        private static int MissingLimbDressings(int index, Func<string,DoseResult> previous,string encounter)
        {
            var sites = index == CriticalCatalog.SpareStamp ? new[]{BodyPart.RightForearm} :
                index == CriticalCatalog.GloveLeftBehind ? new[]{BodyPart.LeftHand} :
                index == CriticalCatalog.RevolutionCompanion ? new[]{BodyPart.LeftThigh} : new[]{BodyPart.LeftLowerLeg,BodyPart.LeftThigh};
            var layers = new int[4];
            foreach (var kind in StockedDressings) layers[(int)kind] = AvailableLayers(kind);
            // At most two injured sites share three materials. Try both allocations so choosing
            // cloth for one limb cannot hide a valid mix for the other.
            return Missing(0);
            int Missing(int i)
            {
                if (i==sites.Length) return 0;
                var site=sites[i];
                if (DressingRecorded(site,previous)) return Missing(i+1);
                var saved=DressingCoverage.Decode(encounter==null ? 0 : StoredNumber(LayerKey(encounter,site)));
                int best=1+Missing(i+1);
                foreach (var kind in StockedDressings)
                {
                    if (saved.Full && saved.Kind!=kind) continue;
                    int required=kind==DressingKind.Hemostatic || index==CriticalCatalog.GloveLeftBehind ? 3 : 4;
                    int needed=Math.Max(required,saved.Required)-saved.Applied;
                    if (needed<0 || layers[(int)kind]<needed) continue;
                    layers[(int)kind]-=needed;
                    best=Math.Min(best,Missing(i+1));
                    layers[(int)kind]+=needed;
                    if (best==0) break;
                }
                return best;
            }
        }

        private static bool DressingRecorded(BodyPart part, Func<string,DoseResult> previous)
        {
            if (previous == null) return false;
            foreach (var type in StockedDressings)
                if (previous(ClinicSession.DressingKey(part,type)) == DoseResult.Responded) return true;
            return false;
        }

        internal static bool ReserveCritical(string encounter, int index, Func<string,DoseResult> previous,
            string sponsoredDrug = null, bool allowMissingGlucoseSampler = false)
        {
            if (!HasShop || string.IsNullOrEmpty(encounter)) return false;
            if (Read("") != "") return MatchesEncounter(encounter) && CriticalHold && Number(".template") == index;
            if (PlanCritical(index,previous,(slot,item) => { Number(slot,item.GetUniqueID()); PinStock(item); },
                sponsoredDrug,allowMissingGlucoseSampler,out _,encounter) != null) return false;
            Write("",encounter); Number(".critical",1); Number(".template",index);
            if (previous != null)
            {
                foreach (string key in Medications)
                {
                    var result = previous(key);
                    if (result == DoseResult.NoResponse) Number(".retry."+key,1);
                    if (result == DoseResult.Responded) Number(".used."+key,1);
                }
            }
            if (CriticalCatalog.NeedsGlucose(index)) PinStock(Instrument(Meter));
            if (CriticalCatalog.NeedsDrugs(index)) PinStock(Instrument(Tray));
            return true;
        }

        private static GameItem SelectCriticalUnit(string key, bool needle)
        {
            int serial=Number(StockSlot(key,needle));
            var reserved=Held(serial);
            if (needle && reserved!=null)
            {
                int protectedUnits=0;
                foreach (var other in Medications)
                    if (key!=other && Number(".used."+other)==0 && Number(StockSlot(other,true))==serial)
                        protectedUnits++;
                if (reserved.unitCount<=protectedUnits) reserved=null;
            }
            bool retry=Number(".retry."+key)!=0;
            if (reserved!=null && (!retry || needle || !IsPack(key))) return reserved;
            var loose=LooseUnit(needle ? Syringe : PhysicalId(key),preferPurity:!needle && retry && IsPack(key));
            return reserved!=null && (loose==null || PackPurity(reserved)>=PackPurity(loose)) ? reserved : loose;
        }

        private static bool SelectCriticalDose(string key, out GameItem item, out GameItem needle)
        {
            item = needle = null;
            if ((!IsPack(key) && Array.IndexOf(ProcedureStock,key) < 0) || DoseAlreadyResponded(key) ||
                Read(".pending") != "") return false;
            if (IsPack(key) && (Instrument(Tray) == null ||
                (needle=SelectCriticalUnit(key,true) ?? SpareCriticalSyringe()) == null))
                return false;
            item = key=="naloxgone" ? LooseMedical(PhysicalId(key)) : SelectCriticalUnit(key,false);
            return item != null;
        }
        private static GameItem SpareCriticalSyringe()
        {
            foreach (string key in Medications)
            {
                int serial = Number(StockSlot(key,true)), needed = 0;
                var held = Held(serial);
                if (held == null) continue;
                foreach (string other in Medications)
                    if (Number(".used."+other)==0 && Number(StockSlot(other,true))==serial) needed++;
                if (held.unitCount > needed) return held;
            }
            return null;
        }
        private static bool RequiredCriticalSyringe(int serial)
        {
            foreach (string key in Medications)
                if (Number(StockSlot(key,true))==serial) return true;
            return false;
        }
        internal static int DosePurity(string key,GameItem item)
        {
            if (IsPack(key)) return PackPurity(item);
            const string purityTag = ChemicalProductHelper.CHEMICAL_PRODUCT_PURITY_TAG;
            // The factory Naloxgone injector is a ready-to-use dose with no chemistry purity tag.
            if ((key == "naloxgone" || NativeMedicine.CareItem(key) is NativeMedicine.Oxymore or NativeMedicine.Nomore or NativeMedicine.Synaprest) &&
                item.IsTag(purityTag))
                return (int)Math.Max(0,Math.Min(100,Math.Round(item.GetTagReadonly(purityTag).GetDouble())));
            return 100;
        }
        internal static int PreviewPrice(string encounter,string key)
        {
            if (!MatchesEncounter(encounter) || string.IsNullOrEmpty(key)) return -1;
            if ((IsWoundProduct(key) || ClinicSession.IsPrescriptionKey(key)) && Read(".pending") == key)
                return Math.Max(0,Number(".bill-target")-Expense(encounter));
            return SelectDose(key,out var item,out var needle) ? UnitMarketPrice(item)+UnitMarketPrice(needle) : -1;
        }
        internal static bool CriticalHeld(string encounter,int index)
        { return MatchesEncounter(encounter) && CriticalHold && Number(".template")==index; }
        internal static int Expense(string encounter)
        { return string.IsNullOrEmpty(encounter) ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter,0); }
        internal static int UnitMarketPrice(GameItem item)
        {
            // Native per-unit replacement quote including current events and item condition.
            // The shop's retail markup and the contents of unrelated containers are excluded.
            return item == null ? 0 : (int)Math.Min(1000000L,Math.Max(0L,item.GetCurrentValue(false,false,true,false,0)));
        }
        // The shelf caps recent demand at three. One integer per product stores the
        // last issue day and five 2-bit counts, newest day in the low pair.
        internal static int NextDemand(int packed,int day)
        {
            if (day<1 || day>(int.MaxValue>>10)) return 0;
            int age=day-(packed>>10);
            int counts=age is >=0 and <5 ? (packed<<(age*2))&1023 : 0;
            return (day<<10) | (counts&1020) | Math.Min(3,(counts&3)+1);
        }
        private static void PrepareExpense(string encounter, GameItem item, GameItem needle)
        {
            long price = UnitMarketPrice(item) + UnitMarketPrice(needle);
            // Freeze targets before debit. A retry posts the same ledger values.
            int day=StoreStation.Instance?.dayCounter ?? 0;
            void Usage(string id,string field)
            {
                int old=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.night-desk.use5."+id,0);
                Number(field,NextDemand(old,day));
            }
            Usage(item.identifier,".usage");
            if (needle!=null) Usage(Syringe,".needle-usage"); else Number(".needle-usage",0);
            Number(".unit-price",UnitMarketPrice(item));
            Number(".bill-target",(int)Math.Min(1000000,Expense(encounter)+price));
            Write(".bill-item",item.identifier);
            Number(".shot-price",item.identifier==NativeMedicine.Synaprest ? UnitMarketPrice(item) : 0);
            Number(".bill-item-count",ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+"."+item.identifier,0)+1);
            Number(".bill-needle-count",needle == null ? 0 :
                ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+"."+Syringe,0)+1);
        }
        private static void PostExpense()
        {
            int target=Number(".bill-target");
            if (target>0) ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.expense."+Read(""),target);
            string item=Read(".bill-item");
            if (!string.IsNullOrEmpty(item) && StoreStation.Instance!=null)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.night-desk.used."+item,StoreStation.Instance.dayCounter);
                void PostUsage(string id,int target)
                {
                    if (target>=1024) ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.night-desk.use5."+id,target);
                }
                PostUsage(item,Number(".usage"));
                PostUsage(Syringe,Number(".needle-usage"));
                string bill="clinic.expense."+Read("");
                if (ModHelper.GetModData(DoctorMod.ModId,bill+".approved","")==item &&
                    Number(".bill-item-count")==1 && Number(".outcome")==1)
                    ModHelper.SetModDataInt(DoctorMod.ModId,bill+".first-unit",Number(".unit-price"));
                if (item==NativeMedicine.Synaprest)
                    ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.expense."+Read("")+".shot",Number(".shot-price"));
            }
            if (item!="") ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.expense."+Read("")+"."+item,Number(".bill-item-count"));
            int needles = Number(".bill-needle-count");
            if (needles > 0) ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.expense."+Read("")+"."+Syringe,needles);
        }
        private static void ClearCritical()
        {
            foreach (var key in Medications) { Number(StockSlot(key,false),0); Number(StockSlot(key,true),0); }
            foreach (var key in ProcedureStock) { Number(StockSlot(key,false),0); Number(".used."+key,0); }
            Number(".critical",0); Number(".bill-target",0);
        }
    }
}
