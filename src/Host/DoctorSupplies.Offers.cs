using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        internal static readonly string[] Packs = {"doctor_broadguard", "doctor_glucorescue", "doctor_clearflow", "doctor_pulselift"};
        internal const string Heparin = "doctor_heparin";
        internal const string PressorBridge = "doctor_pressor_bridge", RhythmBuffer = "doctor_rhythm_buffer";
        internal const string Epinephrine = "doctor_epinephrine";
        internal const int HeparinSaleGrade = 3;
        internal static readonly string[] Seeds = {"doctor_pulsevine_seed", "doctor_moonmoss_seed", "doctor_frostkelp_seed", "doctor_sugarpod_seed"};

        private static bool IsCompoundPack(string id) => id == PressorBridge || id == RhythmBuffer || id == Epinephrine;
        private static bool IsMedicinePack(string id) => id == Heparin || IsCompoundPack(id) || Array.IndexOf(Packs,id) >= 0;

        internal static void AddCompoundOffers(List<string> items)
        {
            if (DoctorRack.Tier >= 3) items.Add(PressorBridge);
            if (DoctorRack.Tier >= 4) { items.Add(RhythmBuffer); items.Add(Epinephrine); }
        }

        internal static bool PlaceSaleOffer(PlayerStore store, string id, string seller, int day)
        {
            if (!IsMedicinePack(id) && id != Syringe) return store.TryAddDirectSellingItemToTable(id,false,false,false,0);

            GameItem pack = ModHelper.SpawnItem(id);
            if (pack == null) return false;
            PrepareSaleLot(pack,store,seller,day);
            return store.TryAddDirectSellingItemToTable(pack,false,false,false,0);
        }

        internal static void PrepareSaleLot(GameItem item,PlayerStore store,string seller,int day)
        {
            DoctorManufacturers.StampRetailLot(item);
            if (!IsMedicinePack(item.identifier)) return;
            // Dream Dust draws 1200–1599 active parts out of 2000. Match its retail range
            // at whole-percent precision. Offset the day to avoid the referral seed's Day 1 special case.
            var random = new Random(Clinic.ClinicSession.ReferralSeed(day+1, store.runID + "|" + seller + "|" + item.identifier));
            int active = random.Next(1200,1600);
            StampPackPurity(item,(active+10)/20);
            StampCompoundBatch(item);
        }

        internal static List<string> SaleStock(PlayerStore store)
        {
            var stock = new List<string>(Packs) { Meter, Tray, Syringe };
            if (DoctorRack.Tier >= 3) { stock.Add("doctor_sterile_kit"); stock.Add("blood_bag"); }
            if (DoctorRack.Tier >= HeparinSaleGrade) stock.Add(Heparin);
            AddCompoundOffers(stock);
            if (DoctorRack.Tier >= 4)
            {
                stock.Add("blue_blood_bag");
                stock.Add("doctor_capture_cassette");
                stock.Add("doctor_finger_coupler");
            }
            if (HasFarmer(store)) stock.AddRange(Seeds);
            if (CanManufacture(store)) stock.Add(Bench);
            return stock;
        }
        internal static int MissingToolFee(PlayerStore store)
        {
            return (DoctorKit.Owns(store, Tray) ? 0 : 10) + (DoctorKit.Owns(store, Meter) ? 0 : 10);
        }
        internal static string MissingToolNames(PlayerStore store)
        {
            var names = new List<string>();
            if (!DoctorKit.Owns(store, Tray)) names.Add(Texts.T("Syringe tray") + " (+10)");
            if (!DoctorKit.Owns(store, Meter)) names.Add(Texts.T("Glucose sampler") + " (+10)");
            return string.Join(", ", names.ToArray());
        }
    }
}
