using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string PharmacyDay = "clinic.last-pharmacy-day", PharmacyAttempt = "clinic.last-pharmacy-attempt";
        private const string Offered = "clinic.pharmacy-offered.";
        private StoreClient observedShopper, fallbackPharmacist;
        private Dialogue stockGreeting;
        private Action afterNativeStock;
        private int fallbackDay;

        private bool PharmacySeller(StoreClient client)
        {
            // The native generation hook attributes newly queued clients to the
            // calling mod, including clients made by the game's own factories.
            if (client == null || (!string.IsNullOrEmpty(client.sourceModId) &&
                (client != fallbackPharmacist || client.sourceModId != DoctorMod.ModId)) || !string.IsNullOrEmpty(client.eventSourceId) ||
                client.isWanted || client.isStealthWanted ||
                (client.clientIntent != StoreClient.ClientIntent.SELL && client.clientIntent != StoreClient.ClientIntent.SELLNBUY))
                return false;
            switch (client.identifier)
            {
                case "shadyPharma": case "lowerLevelChemist": case "rareLowerLevelChemist":
                case "scavGenericMedSeller": case "thiefGenericMedSeller":
                case "retired_farmer": case "retired_chemist": return true;
                default: return false;
            }
        }

        private bool OffersMedicine(StoreClient client)
        {
            return PharmacySeller(client) && client.identifier != "retired_farmer";
        }

        internal void QueuePharmacy(StoreClientManager manager)
        {
            if (doctorStore == null || manager != doctorStore.storeClientManager || visitDay <= InductionDay) return;
            var current = doctorStore.currentClientInstance?.GetClientBlueprint();
            if (OffersMedicine(current) || manager.clientStack.Exists(OffersMedicine) || fallbackDay == visitDay) return;
            int last = ModHelper.GetModDataInt(DoctorMod.ModId, PharmacyDay, 0);
            if ((last > 0 && visitDay < last + 2) || visitDay == ModHelper.GetModDataInt(DoctorMod.ModId, PharmacyAttempt, 0)) return;
            // These factories create ordinary native sellers. Never resurrect an arrested contact,
            // replace a scripted visit, or bypass the native duplicate and cooldown checks.
            foreach (string id in new[] {"shadyPharma", "lowerLevelChemist", "scavGenericMedSeller"})
            {
                if (manager.arrestedClients.Contains(id) || StoreClientManager.IsClientOnCooldown(id) ||
                    current?.identifier == id || manager.clientStack.Exists(c => c != null && c.identifier == id)) continue;
                var seller = id == "shadyPharma" ? StoreClientList.CreateShadyPharmacist() :
                    id == "lowerLevelChemist" ? StoreClientList.CreateLowerLevelChemist() : StoreClientListSupplier.CreateScavMedSeller();
                manager.TryAddClient(seller, true);
                if (!manager.clientStack.Contains(seller)) continue;
                fallbackPharmacist = seller;
                fallbackDay = visitDay;
                return;
            }
        }

        internal void ResumePharmacy()
        {
            if (doctorStore != null && doctorStore.storeState == PlayerStore.StoreState.OPEN)
                QueuePharmacy(doctorStore.storeClientManager);
        }

        private void ClearPharmacy()
        {
            if (stockGreeting != null && afterNativeStock != null) stockGreeting.endAction -= afterNativeStock;
            stockGreeting = null;
            afterNativeStock = null;
            observedShopper = null;
        }

        private void EndPharmacyShift()
        {
            ClearPharmacy();
            if (fallbackPharmacist != null && doctorStore != null)
                doctorStore.storeClientManager.clientStack.Remove(fallbackPharmacist);
            fallbackPharmacist = null;
            fallbackDay = 0;
        }

        private void ObservePharmacy()
        {
            var store = doctorStore;
            var seller = store?.currentClientInstance?.GetClientBlueprint();
            if (seller == observedShopper) return;
            ClearPharmacy();
            observedShopper = seller;
            if (!PharmacySeller(seller) || visitDay < InductionDay || seller.mainDialogue == null) return;
            if (seller == fallbackPharmacist) ModHelper.SetModDataInt(DoctorMod.ModId, PharmacyAttempt, visitDay);
            var greeting = seller.mainDialogue;
            while (greeting.nextDialogue != null && !greeting.HasChoices()) greeting = greeting.nextDialogue;
            if (greeting.HasChoices()) return;
            int day = visitDay;
            bool stocked = false;
            afterNativeStock = () => {
                if (stocked || store != doctorStore || day != visitDay || !PharmacySeller(seller) ||
                    store.currentClientInstance?.GetClientBlueprint() != seller) return;
                stocked = true;
                StockPharmacy(store, seller, day);
            };
            stockGreeting = greeting;
            if (greeting.isEndActionExecuted) afterNativeStock();
            else greeting.endAction += afterNativeStock;
        }

        private static int BloodBagsOnOffer()
        {
            var counter = EmporiumEntry.Instance?.frontInvinvElement;
            int count = 0;
            if (counter != null)
                foreach (var item in counter.childItems)
                    if (item.identifier == DoctorKit.Blood && !GeneralHelper.IsItemOwned(item)) count += item.unitCount;
            return count;
        }

        private static bool NeedsBloodRestock()
        {
            int count = 0;
            foreach (var item in DoctorSupplies.TreatmentStock(includeReserved: true))
            {
                if (item.identifier != DoctorKit.Blood) continue;
                count += item.unitCount;
                if (count >= 2) return false;
            }
            return true;
        }

        private void StockPharmacy(PlayerStore store, StoreClient seller, int day)
        {
            var random = new Random(Clinic.ClinicSession.ReferralSeed(day, store.runID));
            int Last(string id) => ModHelper.GetModDataInt(DoctorMod.ModId, Offered + id, 0);
            string Pick(List<string> pool)
            {
                int oldest = int.MaxValue;
                var tied = new List<string>();
                foreach (string id in pool)
                {
                    int seen = Last(id);
                    if (seen > oldest) continue;
                    if (seen < oldest) { tied.Clear(); oldest = seen; }
                    tied.Add(id);
                }
                string result = tied[random.Next(tied.Count)];
                pool.Remove(result);
                return result;
            }
            bool Place(string id)
            {
                if (!DoctorSupplies.PlaceSaleOffer(store, id, seller.identifier, day)) return false;
                ModHelper.SetModDataInt(DoctorMod.ModId, Offered + id, day);
                return true;
            }
            if (seller.identifier == "retired_farmer")
            {
                if (!DoctorSupplies.HasFarmer(store)) return;
                var seeds = new List<string>(DoctorSupplies.Seeds);
                Place(Pick(seeds)); Place(Pick(seeds));
                return;
            }
            bool transfusionsUnlocked = DoctorRack.Tier >= 3;
            int bloodOnOffer = transfusionsUnlocked ? BloodBagsOnOffer() : 0;
            bool supplied = transfusionsUnlocked && bloodOnOffer == 0 && Place(DoctorKit.Blood);
            if (supplied) bloodOnOffer++;
            if (seller.identifier == "retired_chemist" && DoctorSupplies.CanManufacture(store))
                Place(DoctorSupplies.Bench);
            var packs = new List<string>(DoctorSupplies.Packs);
            if (DoctorRack.Tier >= DoctorSupplies.HeparinSaleGrade) packs.Add(DoctorSupplies.Heparin);
            DoctorSupplies.AddCompoundOffers(packs);
            var selection = new List<string> { DoctorSupplies.Syringe, Pick(packs), Pick(packs) };
            // Leave the ordinary selection intact wherever there is room after the first blood offer.
            while (selection.Count > 0)
                if (Place(Pick(selection))) supplied = true;
            if (transfusionsUnlocked && bloodOnOffer == 1 && NeedsBloodRestock() &&
                Place(DoctorKit.Blood)) supplied = true;
            if (supplied)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId, PharmacyDay, day);
                Place(DoctorSupplies.Syringe);
                Place("doctor_painease");
            }
        }
    }
}
