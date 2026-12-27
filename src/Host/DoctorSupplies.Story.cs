using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorSupplies
    {
        private static bool GenuineMedical(GameItem item)
        {
            if (item == null || item.unitCount <= 0 || !item.IsGameItemType("MEDICAL")) return false;
            if (item.identifier == Clinic.NativeMedicine.FishRoe && item.IsTag(Clinic.NativeMedicine.FertilizedRoeTag)) return false;
            var injector = item.FindItemFeatureByID("CATEGORY_GENUINE_INJECTOR");
            return injector == null || injector.realCondition != null && injector.realCondition.identifier == "genuineInjector";
        }
        private static GameItem LooseMedical(string primary,string other=null)
        {
            if (!HasShop) return null;
            foreach (string id in new[]{primary,other})
                if (id != null)
                    foreach (var item in TreatmentStock(identifier: id))
                        if (GenuineMedical(item)) return item;
            return null;
        }
        private static GameItem StoryUnit(string key)
        {
            if (key=="dressing" || key=="wounded-man-dressing") return LooseMedical("bandage_item","hemostatic_bandage_item") ??
                LooseMedical("topical_bandage_item");
            if (key=="gel") return LooseMedical("doctor_clinic_biogel");
            if (key=="painease") return LooseMedical("doctor_painease");
            if (key=="water-strip" && HasShop)
                foreach (var item in TreatmentStock(identifier: "water_test_strip"))
                    if (!item.IsTag("IS_SPENT") &&
                        item.IsGameItemType("HOUSEHOLD_GOOD") && item.IsGameItemType("WATER_PURIFICATION_SUPPLY")) return item;
            return null;
        }
        private static bool WaterReaderReady()
        {
            if (!HasShop) return false;
            foreach (var reader in TreatmentStock())
                if (reader.identifier is "aquascan" or "chem_scanner") return true;
            return false;
        }

        internal static int StoryPrice(string key)
        {
            if (key == "water-strip" && WaterReaderReady()) return 0;
            var item = StoryUnit(key);
            return item==null ? -1 : UnitMarketPrice(item);
        }
        internal static int ReliefQuote(string id)
        {
            var item = ModHelper.SpawnItem(id);
            if (item == null) return 0;
            item.SyncModifiedState();
            int price = item.identifier == id ? UnitMarketPrice(item) : 0;
            GraphUtils.DestroyIfUnplaced(item,null);
            return price;
        }
        internal static bool StoryDressingReady
        { get { return CanFinishBandage(null,BodyPart.RightForearm,false); } }

        internal static bool SpendStoryUnit(string encounter,string key)
        {
            bool dressing=key=="dressing";
            bool woundedMan = key == "wounded-man-dressing";
            if (!dressing && !woundedMan && key!="painease" && key!="gel" && key!="water-strip") return false;
            string done=dressing ? "lun-dressed" : woundedMan ? "wounded-man-dressed" : key+"-used";
            string prefix=dressing ? "lun-bandage-" : key+"-";
            if (DoctorStory.Get(done) > 0) return true;
            int serial = DoctorStory.Get(prefix+"id"), before = DoctorStory.Get(prefix+"count");
            GameItem item = null;
            if (serial == 0)
            {
                // Never replace a pending strip debit while recovering an interrupted save.
                if (key == "water-strip" && WaterReaderReady())
                {
                    DoctorStory.Set(done,1);
                    return true;
                }
                item = StoryUnit(key);
                if (item == null) return false;
                before = item.unitCount;
                DoctorStory.Set(prefix+"count",before);
                DoctorStory.Set(prefix+"bill",(int)System.Math.Min(1000000,
                    Expense(encounter)+UnitMarketPrice(item)));
                DoctorStory.Set(prefix+"id",item.GetUniqueID());
            }
            else foreach (var owned in TreatmentStock()) if (owned.uniqueId == serial) { item=owned; break; }
            if (item != null && item.unitCount >= before)
            {
                try { if (item.unitCount == 1) item.Destroy(); else item.SetAmount(item.unitCount - 1); }
                catch { if (item.parentInventory != null && item.unitCount >= before) return false; }
            }
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.expense."+encounter,DoctorStory.Get(prefix+"bill"));
            DoctorStory.Set(done,1);
            return true;
        }

        // The sealed bag stays with the escort on the stretcher, outside saleable shop stock.
        internal static GameItem StoryBag()
        {
            var bag = ModHelper.SpawnItem("blue_blood_bag");
            if (bag != null && bag.identifier == "blue_blood_bag" && GenuineMedical(bag)) return bag;
            if (bag != null) GraphUtils.DestroyIfUnplaced(bag,null);
            return null;
        }
        internal static void ReturnStoryBag(GameItem bag)
        { if (bag != null) GraphUtils.DestroyIfUnplaced(bag,null); }

        internal static bool DeliverRelief(PlayerStore store, string id, int price)
        {
            if (store == null || store != DoctorRack.ActiveStore || store.playerCash < price) return false;
            var item = ModHelper.SpawnItem(id);
            if (item == null) return false;
            if (item.identifier != id) { GraphUtils.DestroyIfUnplaced(item,null); return false; }
            ModHelper.SetItemOwnerShip(item,true);
            var balance = store.playerCash;
            try
            {
                if (!DoctorKit.PlaceInStock(item)) { GraphUtils.DestroyIfUnplaced(item,null); return false; }
                ModHelper.AddCredit(-price,false);
                return true;
            }
            catch
            {
                store.playerCash = balance;
                item.Destroy();
                return false;
            }
        }
    }
}
