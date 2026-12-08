using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        // Opening a roll transfers one saleable native unit into the clinic. Its remaining
        // cloth, serial and original replacement price then belong to this save's supply cabinet.
        internal const int RollLayers = ProcedureGesture.LayersPerRoll;
        private const string BandagePending = ".bandage-pending-v1";
        private static string OpenRoll(DressingKind kind) => "clinic.open-bandage-v1."+(int)kind;
        private static string LayerKey(string encounter,BodyPart site) => "clinic.wrap-v1."+encounter+"."+(int)site;
        private static int StoredNumber(string key) => ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
        private static void StoreNumber(string key,int value) => ModHelper.SetModDataInt(DoctorMod.ModId,key,value);
        private static int RollLeft(DressingKind kind) => StoredNumber(OpenRoll(kind));
        internal static int RollRemainder(string encounter,BodyPart site,DressingKind kind)
        {
            int left = RollLeft(kind);
            if (left != 0) return left;
            string key = LayerKey(encounter,site);
            int last = StoredNumber(key+".roll");
            if (last == 0 || last != StoredNumber(OpenRoll(kind)+".serial")) return RollLayers;
            // Show the replacement while it is being wound. LayBandage opens and
            // charges it only when this turn is complete.
            var coverage = DressingCoverage.Decode(StoredNumber(key));
            return !coverage.Full && SelectDose(ClinicSession.DressingKey(site,kind),out _,out _) ? RollLayers : 0;
        }
        private static int AvailableLayers(DressingKind kind)
        {
            int layers = RollLeft(kind);
            foreach (var item in TreatmentStock(identifier:PhysicalId(ClinicSession.DressingKey(BodyPart.LeftHand,kind))))
                if (GenuineMedical(item)) layers += Math.Min(item.unitCount,2)*RollLayers;
            return layers;
        }

        internal static bool CanFinishBandage(string encounter,BodyPart site,bool heavy)
        {
            var saved = DressingCoverage.Decode(String.IsNullOrEmpty(encounter) ? 0 : StoredNumber(LayerKey(encounter,site)));
            foreach (var kind in StockedDressings)
            {
                if (saved.Full && saved.Kind != kind) continue;
                int required = Math.Max(saved.Required,heavy && kind != DressingKind.Hemostatic ? 4 : 3);
                if (saved.Applied+AvailableLayers(kind) >= required) return true;
            }
            return false;
        }
        private static int MaterialCost(int price,int left,int layers) =>
            (price*(RollLayers-left+layers)+RollLayers-1)/RollLayers -
            (price*(RollLayers-left)+RollLayers-1)/RollLayers;

        internal static int SavedLayers(string encounter,BodyPart site)
        {
            if (!MatchesEncounter(encounter)) return 0;
            if (!settlingDose && Read(BandagePending) != "") RecoverBandage();
            return StoredNumber(LayerKey(encounter,site));
        }

        internal static IReadOnlyList<(GameItem Pack,int Purity,int Price)> BandageLots(string encounter,BodyPart site,
            DressingKind kind,int required)
        {
            var lots = new List<(GameItem,int,int)>();
            if (!MatchesEncounter(encounter) || kind == DressingKind.Included || required < 3 || required > 4 ||
                Read(".pending") != "" || Read(BandagePending) != "") return lots;
            var saved = DressingCoverage.Decode(StoredNumber(LayerKey(encounter,site)));
            if (saved.Full && saved.Kind != kind) return lots;
            int needed = required-saved.Applied;
            if (needed < 0) return lots;
            int left = RollLeft(kind);
            if (left < 0 || left >= RollLayers) return lots;
            int fromOpen = Math.Min(needed,left);
            int carried = MaterialCost(StoredNumber(OpenRoll(kind)+".price"),left,fromOpen);
            if (fromOpen == needed)
            {
                lots.Add((null,100,carried));
                return lots;
            }
            foreach (var unit in TreatmentStock(identifier:PhysicalId(ClinicSession.DressingKey(site,kind))))
                if (GenuineMedical(unit))
                    lots.Add((unit,100,carried+MaterialCost(UnitMarketPrice(unit),RollLayers,needed-fromOpen)));
            return lots;
        }

        internal static bool LayBandage(string encounter,BodyPart site,DressingKind kind,int next,int required,GameItem chosen)
        {
            if (!MatchesEncounter(encounter) || settlingDose || Read(".pending") != "" ||
                site <= BodyPart.None || site > BodyPart.LeftFoot || kind < DressingKind.Included || kind > DressingKind.Topical ||
                required < 3 || required > 4 || next < 1 || next > required) return false;
            settlingDose = true;
            try
            {
                if (Read(BandagePending) != "") FinishBandage();
                int old = StoredNumber(LayerKey(encounter,site));
                var prior = DressingCoverage.Decode(old);
                if (old != 0 && !prior.Valid) return false;
                if (prior.Applied == next && prior.Required == required && prior.Kind == kind) return true;
                if (prior.Applied != next-1 || prior.Required > required || prior.Full) return false;
                int target = prior.Append(kind,required).Encode();
                if (kind == DressingKind.Included)
                {
                    if (prior.Kind != DressingKind.Included) return false;
                    StoreNumber(LayerKey(encounter,site),target);
                    return true;
                }
                string key = ClinicSession.DressingKey(site,kind);
                if (WoundProductRecorded(encounter,site)) return false;
                int left = RollLeft(kind), price = StoredNumber(OpenRoll(kind)+".price");
                if (left < 0 || left >= RollLayers) return false;
                GameItem pack = null;
                if (left == 0)
                {
                    if (!SelectDose(key,out pack,out _,chosen)) return false;
                    left = RollLayers;
                    price = UnitMarketPrice(pack);
                }
                string cost = "clinic.expense."+encounter;
                string layerCount = cost+"."+PhysicalId(key)+".layers-v1";
                int serial = pack != null ? pack.GetUniqueID() : StoredNumber(OpenRoll(kind)+".serial");
                if (serial == 0) return false;
                Number(".cloth-pack",pack != null ? serial : 0);
                Number(".cloth-before",pack?.unitCount ?? 0);
                Number(".cloth-left",left-1);
                Number(".cloth-cost",price);
                Number(".cloth-serial",serial);
                Number(".cloth-site",(int)site);
                Number(".cloth-layer",target);
                Number(".cloth-bill",Math.Min(1000000,Expense(encounter)+MaterialCost(price,left,1)));
                Number(".cloth-items",StoredNumber(layerCount)+1);
                if (pack != null)
                {
                    PinStock(pack);
                    if (Held(serial) != pack || pack.unitCount != Number(".cloth-before")) return false;
                }
                Write(BandagePending,key);
                try { FinishBandage(); }
                catch (Exception) when (Read(BandagePending) == key)
                {
                    // A native stack callback may interrupt just after the debit. Replay its
                    // deterministic targets before telling the gesture to lay this layer.
                    FinishBandage();
                }
                return true;
            }
            finally { settlingDose = false; }
        }

        private static void RecoverBandage()
        {
            if (Read(BandagePending) == "" || settlingDose) return;
            settlingDose = true;
            try { FinishBandage(); }
            finally { settlingDose = false; }
        }

        private static void FinishBandage()
        {
            string key = Read(BandagePending), encounter = Read("");
            var site = (BodyPart)Number(".cloth-site");
            var kind = ClinicSession.DressingKindFor(key);
            int layers = Number(".cloth-layer");
            var progress = DressingCoverage.Decode(layers);
            if (kind == DressingKind.Included || key != ClinicSession.DressingKey(site,kind) ||
                progress.Kind != kind || !progress.Valid)
                throw new InvalidOperationException("Invalid bandage transaction.");
            int pack = Number(".cloth-pack"), serial = Number(".cloth-serial");
            SpendOne(pack,Number(".cloth-before"));
            StoreNumber(OpenRoll(kind),Number(".cloth-left"));
            StoreNumber(OpenRoll(kind)+".price",Number(".cloth-cost"));
            StoreNumber(OpenRoll(kind)+".serial",serial);
            StoreNumber("clinic.expense."+encounter,Number(".cloth-bill"));
            StoreNumber("clinic.expense."+encounter+"."+PhysicalId(key)+".layers-v1",Number(".cloth-items"));
            StoreNumber(LayerKey(encounter,site)+".roll",serial);
            StoreNumber(LayerKey(encounter,site),layers);
            Unpin(Held(pack));
            Write(BandagePending,"");
        }

        internal static bool SecureBandage(string encounter,BodyPart site,DressingKind kind,int required)
        {
            if (!MatchesEncounter(encounter) || required < 3 || required > 4) return false;
            var saved = DressingCoverage.Decode(SavedLayers(encounter,site));
            if (!saved.Valid || !saved.Full || saved.Kind!=kind || saved.Required!=required) return false;
            string key = ClinicSession.DressingKey(site,kind);
            if (key != null) StoreNumber(WoundRecord(encounter,key),1);
            StoreNumber(LayerKey(encounter,site)+".secured",1);
            return true;
        }

        internal static bool SuppliedWrapSecured(string encounter,BodyPart site) =>
            StoredNumber(LayerKey(encounter,site)+".secured") == 1 &&
            DressingCoverage.Decode(StoredNumber(LayerKey(encounter,site))).Kind == DressingKind.Included;

        internal static void RemoveBandage(string encounter,BodyPart site)
        {
            if (!MatchesEncounter(encounter)) return;
            RecoverBandage();
            string siteKey = LayerKey(encounter,site);
            StoreNumber(siteKey,0);
            StoreNumber(siteKey+".secured",0);
            StoreNumber(siteKey+".roll",0);
            foreach (var kind in StockedDressings)
            {
                string key = WoundRecord(encounter,ClinicSession.DressingKey(site,kind));
                if (StoredNumber(key) != 0) StoreNumber(key,0);
            }
        }
    }
}
