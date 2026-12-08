using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private const string Hold = "clinic.supply.active";
        private const string LockTag = "PS_DOCTOR_RESERVED";
        private static readonly string[] Medications = { "broadguard", "glucorescue", "clearflow", "pulselift", "heparin",
            ClinicSession.PressorBridgeKey, ClinicSession.RhythmBufferKey, ClinicSession.EpinephrineKey };
        private static string Read(string field) { return ModHelper.GetModData(DoctorMod.ModId, Hold + field, ""); }
        private static void Write(string field, string value) { ModHelper.SetModData(DoctorMod.ModId, Hold + field, value); }
        private static int Number(string field) { return ModHelper.GetModDataInt(DoctorMod.ModId, Hold + field, 0); }
        private static void Number(string field, int value) { ModHelper.SetModDataInt(DoctorMod.ModId, Hold + field, value); }
        internal static int DoseCount(string encounter,string drug) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+"."+PhysicalId(drug),0);
        private static bool DoseAlreadyResponded(string drug) => drug != ClinicSession.EpinephrineKey && Number(".used."+drug) != 0;

        private static GameItem Instrument(string key) { return DoctorKit.MountedItem(DoctorRack.ActiveStore, key); }
        private static bool HasShop { get { return StockAvailable(DoctorRack.ActiveStore); } }

        private static GameItem LooseUnit(string key, GameItem keep = null, int unitsToKeep = 0, bool preferPurity = false)
        {
            GameItem first = null;
            foreach (var item in TreatmentStock(includeReserved: keep != null, identifier: key))
            {
                bool reserved = keep != null && item == keep;
                if (reserved && item.unitCount <= unitsToKeep) continue;
                if (item.IsTag(LockTag) && !reserved) continue;
                // GetUniqueID allocates a serial on unnumbered stock. Inspect the saved field
                // during previews; native stock order breaks ties for unnumbered loose items.
                int quality = preferPurity && first != null ? PackPurity(item).CompareTo(PackPurity(first)) : 0;
                if (first == null || quality > 0 || (quality == 0 && item.uniqueId != 0 &&
                    (first.uniqueId == 0 || item.uniqueId < first.uniqueId))) first = item;
            }
            return first;
        }
        private static GameItem Held(int serial)
        {
            if (serial == 0 || EmporiumEntry.Instance == null) return null;
            var roots = TreatmentRoots(EmporiumEntry.Instance);
            foreach (var item in OwnedShopItems(roots))
                if (item.uniqueId == serial && item.IsTag(LockTag) && EligibleTreatmentItem(item,roots,true)) return item;
            return null;
        }
        private static void Pin(GameItem item, string tag = LockTag)
        {
            // Native item locks prevent a selected syringe stack or its containing rack from being traded.
            // A player-set lock is never claimed or removed by the clinic.
            if (item == null || GeneralHelper.IsItemLocked(item)) return;
            item.EnableTag(tag, true);
            GeneralHelper.LockItem(item);
        }
        internal static bool Ready(string drug, bool needsMeter) => ReadinessIssue(drug,needsMeter) == null;

        internal static string ReadinessIssue(string drug, bool needsMeter)
        {
            if (!HasShop) return "Set up the bedside first.";
            if (needsMeter && Instrument(Meter) == null) return "Fit the glucose sampler.";
            if (string.IsNullOrEmpty(drug)) return null;
            if (Array.IndexOf(Medications, drug) < 0) return "A sealed pack and a syringe are needed.";
            if (Instrument(Tray) == null) return "Fit the syringe tray.";
            if (LooseUnit("doctor_" + drug) == null)
                return string.Format(Texts.T(StockItem),Texts.T(CareDecisions.MedicineName(CareDecisions.MedicineFor(drug))));
            return LooseUnit(Syringe) == null ? StockNeedle : null;
        }
        internal static bool TryReserve(string encounter, string drug, bool needsMeter, bool retry = false)
        {
            if (!HasShop || string.IsNullOrEmpty(encounter)) return false;
            string current = Read("");
            if (current != "") return current == encounter && Read(".drug") == (drug ?? "") &&
                Number(".meter") == (needsMeter ? 1 : 0);
            if (!Ready(drug, needsMeter)) return false;
            GameItem pack = string.IsNullOrEmpty(drug) ? null : LooseUnit("doctor_" + drug, preferPurity: retry);
            GameItem syringe = pack == null ? null : LooseUnit(Syringe);
            Write("", encounter);
            Write(".drug", drug ?? "");
            Number(".meter", needsMeter ? 1 : 0);
            Number(".pack", pack == null ? 0 : pack.GetUniqueID());
            Number(".syringe", syringe == null ? 0 : syringe.GetUniqueID());
            Number(".extra-on-primary",0);
            if (needsMeter) PinStock(Instrument(Meter));
            if (pack != null) { PinStock(Instrument(Tray)); PinStock(pack); PinStock(syringe); }
            return true;
        }
        private static GameItem PackFor(string drug, bool required)
        {
            var held = required ? Held(Number(".pack")) : null;
            bool retry = Number(".retry." + drug) != 0;
            if (required && !retry && (held != null || Number(".extra-on-primary") == 0)) return held;
            // Only a deliberate repeat after no response may replace the originally reserved batch.
            var loose = LooseUnit("doctor_" + drug, preferPurity: retry);
            return held != null && (loose == null || PackPurity(held) >= PackPurity(loose)) ? held : loose;
        }
        private static GameItem SyringeFor(bool required)
        {
            var reserved = Held(Number(".syringe"));
            string primary = Read(".drug");
            bool stillNeeded = primary != "" && Number(".used." + primary) == 0;
            if (required) return reserved ?? (Number(".retry." + primary) != 0 || Number(".extra-on-primary") != 0 ?
                LooseUnit(Syringe) : null);
            // If the first dose exhausted its stack, protect a unit from the new stock as well.
            if (stillNeeded && reserved == null) reserved = LooseUnit(Syringe);
            return LooseUnit(Syringe, reserved, stillNeeded ? 1 : 0);
        }
        private static bool MatchesEncounter(string encounter)
        {
            return HasShop && !string.IsNullOrEmpty(encounter) && Read("") == encounter;
        }
        private static bool SelectDose(string drug, out GameItem pack, out GameItem syringe, GameItem chosenPack = null)
        {
            pack = syringe = null;
            if (NativeMedicine.CareItem(drug) is string native)
            {
                if (Number(".used."+drug) != 0 || Read(".pending") != "") return false;
                if (drug == NativeMedicine.SalveCareKey && SavedSalveSite(Read("")) != BodyPart.None) return false;
                if (chosenPack == null) pack = LooseMedical(native);
                else if (GenuineMedical(chosenPack) && UsableLot(drug,chosenPack)) pack = chosenPack;
                return pack != null;
            }
            if (ClinicSession.IsCompoundKey(drug) && DoseCount(Read(""),drug) >= ClinicSession.CompoundDoseLimit) return false;
            if (ClinicSession.IsPrescriptionKey(drug))
            {
                if (chosenPack != null || Read(".pending") != "" || PrescriptionIssued(Read(""),drug)) return false;
                pack = LooseMedical(PhysicalId(drug));
                return pack != null;
            }
            if (IsWoundProduct(drug))
            {
                if (Read(".pending") != "" ||
                    WoundProductRecorded(Read(""),(BodyPart)int.Parse(drug.Substring(drug.LastIndexOf('.')+1)))) return false;
                if (chosenPack != null)
                {
                    if (chosenPack.identifier != PhysicalId(drug) || !GenuineMedical(chosenPack) ||
                        !EligibleTreatmentItem(chosenPack,TreatmentRoots(EmporiumEntry.Instance),includeReserved:false)) return false;
                    pack = chosenPack;
                }
                else pack = LooseMedical(PhysicalId(drug));
                return pack != null;
            }
            if (CriticalHold)
            {
                if (!SelectCriticalDose(drug,out pack,out syringe)) return false;
            }
            else if (drug is "blueblood" or "sterile")
            {
                if (Number(".used."+drug) != 0 || Read(".pending") != "") return false;
                pack = drug == "sterile" ? LooseUnit(PhysicalId(drug)) : LooseMedical(PhysicalId(drug));
                if (pack == null) return false;
            }
            else
            {
                if (!IsPack(drug) || Instrument(Tray) == null || DoseAlreadyResponded(drug) || Read(".pending") != "") return false;
                bool required = Read(".drug") == drug;
                pack = PackFor(drug, required);
                syringe = SyringeFor(required);
                if (pack == null || syringe == null) return false;
            }
            if (chosenPack == null || chosenPack == pack) return true;
            if (!(IsPack(drug) || IsSurgicalStock(drug)) || !UsableLot(drug,chosenPack)) return false;
            pack = chosenPack;
            return true;
        }
        private static bool UsableLot(string drug, GameItem item)
        {
            int reserved = CriticalHold ? Number(StockSlot(drug,false)) : Read(".drug") == drug ? Number(".pack") : 0;
            bool matchesReserve = reserved != 0 && item.uniqueId == reserved && item.IsTag(LockTag);
            var shop = EmporiumEntry.Instance;
            return shop != null && item.identifier == PhysicalId(drug) &&
                EligibleTreatmentItem(item,TreatmentRoots(shop),matchesReserve);
        }
        internal static IReadOnlyList<(GameItem Pack,int Purity,int Price)> DoseLots(string encounter,string drug)
        {
            bool native = NativeMedicine.CareItem(drug) != null;
            bool selectable = native || IsPack(drug) || IsWoundProduct(drug) || IsSurgicalStock(drug);
            if (!MatchesEncounter(encounter) || !(selectable || Array.IndexOf(ProcedureStock,drug) >= 0) ||
                !SelectDose(drug,out var pack,out var needle))
                return Array.Empty<(GameItem,int,int)>();
            if (IsWoundProduct(drug))
            {
                var choices = new List<(GameItem,int,int)> { (pack,100,UnitMarketPrice(pack)) };
                foreach (var item in TreatmentStock(identifier:PhysicalId(drug)))
                    if (item != pack && GenuineMedical(item)) choices.Add((item,100,UnitMarketPrice(item)));
                return choices;
            }
            int syringePrice = UnitMarketPrice(needle);
            int purity = DosePurity(drug,pack);
            int price = UnitMarketPrice(pack) + syringePrice;
            var lots = new List<(GameItem,int,int)> { (pack,purity,price) };
            if (!selectable) return lots;
            foreach (var item in TreatmentStock(includeReserved: true, identifier: PhysicalId(drug)))
            {
                if (item == pack || !UsableLot(drug,item) || native && !GenuineMedical(item)) continue;
                purity = DosePurity(drug,item);
                price = UnitMarketPrice(item) + syringePrice;
                lots.Add((item,purity,price));
            }
            return lots;
        }

        private static GameItem ExtraDoseNeedle(string key)
        {
            if (Instrument(Tray) == null) return null;
            return CriticalHold ? SelectCriticalUnit(key,true) ?? SpareCriticalSyringe() : SyringeFor(Read(".drug") == key);
        }
        private static bool AllowsExtraStock(string key) => ClinicSession.AllowsExtraDose(key) || key == "pleuraldrain";

        internal static IReadOnlyList<(GameItem Pack,int Purity,int Price)> ExtraDoseLots(string encounter,string drug)
        {
            var lots = new List<(GameItem,int,int)>();
            if (!MatchesEncounter(encounter) || !AllowsExtraStock(drug) || Read(".pending") != "" ||
                IsPack(drug) && ExtraDoseNeedle(drug) == null) return lots;
            foreach (var item in TreatmentStock(includeReserved:true,identifier:PhysicalId(drug)))
                if (GenuineMedical(item) && UsableLot(drug,item)) lots.Add((item,DosePurity(drug,item),0));
            return lots;
        }
        internal static int PreviewPurity(string encounter, string drug)
        {
            if (!MatchesEncounter(encounter) || string.IsNullOrEmpty(drug)) return -1;
            if (Read(".pending") == drug) return Number(".outcome") == 0 ? 99 : Number(".purity");
            return SelectDose(drug, out var pack, out _) ? DosePurity(drug,pack) : -1;
        }
        internal static bool Available(string encounter, string drug)
        {
            if (drug == NativeMedicine.SurgeryToolset)
            {
                if (!MatchesEncounter(encounter)) return false;
                foreach (var item in TreatmentStock(identifier:NativeMedicine.SurgeryToolset))
                    if (item.IsGameItemType("MEDICAL_TOOL")) return true;
                return false;
            }
            if (drug == "glucose" || drug == "tray")
                return MatchesEncounter(encounter) && Instrument(drug == "glucose" ? Meter : Tray) != null;
            return PreviewPurity(encounter, drug) >= 0;
        }
        internal static bool TryUse(string encounter, string drug)
        {
            return drug == "glucose" ? Available(encounter, drug) : TryAdminister(encounter, drug) == DoseResult.Responded;
        }

        private static bool IsWoundProduct(string key) => ClinicSession.IsGraftKey(key) || ClinicSession.IsDressingKey(key);
        private static string WoundRecord(string encounter,string key) => "clinic.care."+encounter+"."+key;
        private static bool WoundProductApplied(string encounter,string key) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,WoundRecord(encounter,key),0) != 0;
        internal static bool WoundProductRecorded(string encounter,BodyPart site)
        {
            string pending = MatchesEncounter(encounter) ? Read(".pending") : null;
            bool Recorded(string key) => pending == key || WoundProductApplied(encounter,key);
            return Recorded(ClinicSession.GraftKey(site)) || Recorded(ClinicSession.DressingKey(site,DressingKind.Basic)) ||
                Recorded(ClinicSession.DressingKey(site,DressingKind.Hemostatic)) || Recorded(ClinicSession.DressingKey(site,DressingKind.Topical));
        }
        internal static bool RestoreWoundProduct(string encounter,string key)
        {
            if (MatchesEncounter(encounter) && Read(".pending") == key) TryAdminister(encounter,key);
            return WoundProductApplied(encounter,key);
        }

        private static int DoseRoll(string encounter, int serial, int unit)
        {
            // The first dose keeps its existing deterministic roll. A failed dose
            // records that roll so changing lots or reloading cannot reroll it.
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in encounter) hash = (hash ^ c) * 16777619;
                hash = (hash ^ (uint)serial) * 16777619;
                hash = (hash ^ (uint)unit) * 16777619;
                hash ^= hash >> 16;
                hash *= 0x85ebca6b;
                hash ^= hash >> 13;
                return (int)(hash % 100);
            }
        }

        private static bool TracksDoseProgress(string drug) => IsPack(drug) || drug == "naloxgone" || NativeMedicine.CareItem(drug) != null;
        private static string DoseProgressKey(string encounter,string drug) => "clinic.dose-progress."+encounter+"."+drug;
        private static int DoseProgress(string encounter,string drug) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,DoseProgressKey(encounter,drug),0);
        internal static int FailedDoseChance(string encounter,string drug) =>
            TracksDoseProgress(drug) ? DoseProgress(encounter,drug) % 100 : 0;

        private static bool settlingDose;
        private static bool PrescriptionIssued(string encounter,string key) =>
            ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter+"."+PhysicalId(key),0) > 0;

        internal static DoseResult RestorePrescription(string encounter,string key)
        {
            if (MatchesEncounter(encounter) && Read(".pending") == key) TryAdminister(encounter,key);
            return PrescriptionIssued(encounter,key) ? DoseResult.Responded : DoseResult.Unavailable;
        }

        private const string PendingSalveSite = ".using-salve-site";
        private static string SalveSiteRecord(string encounter) => "clinic.care." + encounter + ".salve-site";
        private static BodyPart SavedSalveSite(string encounter) =>
            (BodyPart)ModHelper.GetModDataInt(DoctorMod.ModId,SalveSiteRecord(encounter),0);

        internal static BodyPart RestoreSalveSite(string encounter)
        {
            if (MatchesEncounter(encounter) && Read(".pending") == NativeMedicine.SalveCareKey)
                TryAdminister(encounter,NativeMedicine.SalveCareKey);
            return SavedSalveSite(encounter);
        }

        internal static DoseResult TryAdminister(string encounter,string drug,GameItem chosenPack = null,BodyPart site = BodyPart.None)
        {
            if (settlingDose || !MatchesEncounter(encounter) ||
                (!IsPack(drug) && !IsWoundProduct(drug) && !ClinicSession.IsPrescriptionKey(drug) && drug is not ("blueblood" or "sterile") &&
                    NativeMedicine.CareItem(drug) == null &&
                    (!CriticalHold || Array.IndexOf(ProcedureStock,drug)<0)))
                return DoseResult.Unavailable;
            settlingDose = true;
            bool prepared = false;
            try
            {
                if (Read(".pending") != drug)
                {
                    if (drug == NativeMedicine.SalveCareKey && (site <= BodyPart.None || site > BodyPart.LeftFoot))
                        return DoseResult.Unavailable;
                    if (!SelectDose(drug, out var pack, out var syringe, chosenPack)) return DoseResult.Unavailable;
                    int purity = DosePurity(drug,pack);
                    int roll = DoseRoll(encounter, pack.GetUniqueID(), pack.unitCount);
                    int previous = TracksDoseProgress(drug) ? DoseProgress(encounter,drug) : 0;
                    if (previous != 0) roll = previous / 100 - 1;
                    int chance = MedicinePotency.Chance(purity) + previous % 100;
                    bool responds = roll < chance;
                    PinStock(pack); PinStock(syringe);
                    if (CriticalHold && IsPack(drug) && Number(StockSlot(drug,false)) != 0)
                    {
                        string slot = StockSlot(drug,false);
                        var prior = Held(Number(slot));
                        if (prior != pack) Unpin(prior);
                        Number(slot, pack.GetUniqueID());
                    }
                    else if (Read(".drug") == drug)
                    {
                        var prior = Held(Number(".pack"));
                        if (prior != pack) Unpin(prior);
                        Number(".pack", pack.GetUniqueID());
                        Number(".syringe", syringe.GetUniqueID());
                    }
                    Number(".using-pack", pack.GetUniqueID()); Number(".using-syringe", syringe == null ? 0 : syringe.GetUniqueID());
                    Number(".pack-before", pack.unitCount); Number(".syringe-before", syringe == null ? 0 : syringe.unitCount);
                    Number(".extra-dose",0);
                    PrepareExpense(encounter,pack,syringe);
                    Number(".purity", purity);
                    Number(".outcome", responds ? 1 : -1);
                    // Pack the roll and spent percentage into one value for
                    // an idempotent write when the pending dose settles.
                    Number(".dose-progress", !responds && TracksDoseProgress(drug) ? (roll+1)*100 + chance : 0);
                    if (drug == NativeMedicine.SalveCareKey) Number(PendingSalveSite,(int)site);
                    prepared = true;
                    Write(".pending", drug);
                }
                else
                {
                    if (Number(".extra-dose") != 0) return DoseResult.Unavailable;
                    if (drug == NativeMedicine.SalveCareKey && site != BodyPart.None && Number(PendingSalveSite) != (int)site)
                        return DoseResult.Unavailable;
                    prepared = true;
                }
                return FinishDose(drug);
            }
            catch (Exception) when (prepared && IsSurgicalStock(drug) && MatchesEncounter(encounter))
            {
                // A native item callback may interrupt after removing the unit. Finish the
                // same journal before the surgery caller decides whether to refund power.
                if (Read(".pending") == drug) return FinishDose(drug);
                if (Number(".used."+drug) != 0) return DoseResult.Responded;
                throw;
            }
            finally { settlingDose = false; }
        }

        internal static DoseResult TryAdministerExtra(string encounter,string drug,GameItem pack)
        {
            if (settlingDose || !MatchesEncounter(encounter) || !AllowsExtraStock(drug))
                return DoseResult.Unavailable;
            settlingDose = true;
            try
            {
                string pending = Read(".pending");
                if (pending != "")
                    return pending == drug && Number(".extra-dose") != 0 ? FinishDose(drug) : DoseResult.Unavailable;
                if (!GenuineMedical(pack) || !UsableLot(drug,pack))
                    return DoseResult.Unavailable;
                var syringe = IsPack(drug) ? ExtraDoseNeedle(drug) : null;
                if (IsPack(drug) && syringe == null) return DoseResult.Unavailable;
                bool responds = DoseRoll(encounter,pack.GetUniqueID(),pack.unitCount) < MedicinePotency.Chance(DosePurity(drug,pack));
                PinStock(pack); PinStock(syringe);
                Number(".using-pack",pack.GetUniqueID());
                Number(".using-syringe",syringe?.GetUniqueID() ?? 0);
                Number(".pack-before",pack.unitCount);
                Number(".syringe-before",syringe?.unitCount ?? 0);
                Number(".outcome",responds ? 1 : -1);
                Number(".extra-dose",1);
                Write(".pending",drug);
                return FinishDose(drug);
            }
            finally { settlingDose = false; }
        }

        private static DoseResult FinishDose(string drug)
        {
            int pack = Number(".using-pack"), syringe = Number(".using-syringe");
            SpendOne(pack, Number(".pack-before"));
            SpendOne(syringe, Number(".syringe-before"));
            // Pending records saved by the older guaranteed-response model have no outcome field.
            bool responded = Number(".outcome") >= 0;
            if (Number(".extra-dose") != 0)
            {
                if (!CriticalHold && Read(".drug") == drug) Number(".extra-on-primary",1);
                if (CriticalHold ? pack != Number(StockSlot(drug,false)) : pack != Number(".pack"))
                    Unpin(Held(pack));
                if (CriticalHold ? !RequiredCriticalSyringe(syringe) : syringe != Number(".syringe"))
                    Unpin(Held(syringe));
                Write(".pending","");
                Number(".extra-dose",0);
                Number(".outcome",0);
                return responded ? DoseResult.Responded : DoseResult.NoResponse;
            }
            bool woundProduct = IsWoundProduct(drug);
            if (TracksDoseProgress(drug))
            {
                int progress = Number(".dose-progress");
                string encounter = Read("");
                if (progress != DoseProgress(encounter,drug))
                    ModHelper.SetModDataInt(DoctorMod.ModId,DoseProgressKey(encounter,drug),progress);
            }
            if (responded && !woundProduct && !ClinicSession.IsPrescriptionKey(drug)) Number(".used." + drug, 1);
            else if (!responded) Number(".retry." + drug, 1);
            if (woundProduct || (CriticalHold ? pack != Number(StockSlot(drug,false)) : pack != Number(".pack")))
                Unpin(Held(pack));
            if (CriticalHold ? !RequiredCriticalSyringe(syringe) : syringe != Number(".syringe"))
                Unpin(Held(syringe));
            PostExpense();
            if (woundProduct && responded) ModHelper.SetModDataInt(DoctorMod.ModId,WoundRecord(Read(""),drug),1);
            if (drug == NativeMedicine.SalveCareKey && responded && Number(PendingSalveSite) > 0)
                ModHelper.SetModDataInt(DoctorMod.ModId,SalveSiteRecord(Read("")),Number(PendingSalveSite));
            Write(".pending", "");
            if (drug == NativeMedicine.SalveCareKey) Number(PendingSalveSite,0);
            Number(".outcome", 0);
            Number(".dose-progress", 0);
            return responded ? DoseResult.Responded : DoseResult.NoResponse;
        }
        private static void Unpin(GameItem item)
        {
            if (item == null || !item.IsTag(LockTag) && !item.IsTag(ContainerLockTag)) return;
            GeneralHelper.UnlockItem(item);
            item.DisableTag(LockTag);
            item.DisableTag(ContainerLockTag);
        }
        private static void SpendOne(int serial, int before)
        {
            var item = Held(serial);
            // A replay after a native item callback only completes the debit that is still outstanding.
            if (item == null || item.unitCount < before) return;
            if (item.unitCount == 1) item.Destroy();
            else item.SetAmount(item.unitCount - 1);
        }
        internal static void Release(string encounter, Action<string, DoseResult> recordDose = null)
        {
            if (settlingDose || !MatchesEncounter(encounter)) return;
            RecoverBandage();
            // Complete an interrupted pair before letting either physical item back on sale.
            string pending = Read(".pending");
            if (pending != "")
            {
                settlingDose = true;
                try { FinishDose(pending); }
                finally { settlingDose = false; }
            }
            // A checkpoint can be taken after the native debit but before the bedside callback returns.
            // Copy every recorded result into this appointment before discarding its reservation.
            if (recordDose != null)
            {
                foreach (string drug in Medications)
                {
                    if (Number(".used." + drug) != 0) recordDose(drug, DoseResult.Responded);
                    else if (Number(".retry." + drug) != 0) recordDose(drug, DoseResult.NoResponse);
                }
                foreach (string key in ProcedureStock) if (Number(".used."+key)!=0) recordDose(key,DoseResult.Responded);
                foreach (string id in NativeMedicine.BedsideItems)
                {
                    string key = NativeMedicine.CareKey(id);
                    if (Number(".used."+key)!=0) recordDose(key,DoseResult.Responded);
                    else if (Number(".retry."+key)!=0) recordDose(key,DoseResult.NoResponse);
                }
            }
            foreach (var item in OwnedShopItems(TreatmentRoots(EmporiumEntry.Instance))) Unpin(item);
            foreach (var drug in Medications) { Number(".used." + drug, 0); Number(".retry." + drug, 0); }
            foreach (var id in NativeMedicine.BedsideItems)
            {
                string key = NativeMedicine.CareKey(id);
                Number(".used."+key,0); Number(".retry."+key,0);
            }
            Write(".pending", ""); Write(".drug", "");
            Number(".meter", 0); Number(".pack", 0); Number(".syringe", 0); Number(".extra-on-primary",0);
            ClearCritical();
            Write("", "");
        }
    }
}
