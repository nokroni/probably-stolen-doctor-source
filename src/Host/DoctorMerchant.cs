using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorMerchant
    {
        internal const string Id = DoctorMod.ModId + ".medical-supplier";
        internal const string LastVisit = "clinic.last-supplier-day";
        internal const string ResearchPickup = "silva.archive-pickup-day";
        internal const string ResearchFiled = "silva.archive-filed";
        internal const string ArchiveBook = "silva_archive_card";
        internal const string PromotionDay = "clinic.supplier-promotion-day";
        private const string StockDay = "clinic.supplier-stock-day", StockList = "clinic.supplier-stock";
        private const string LastOffered = "clinic.supplier-offered.";
        private const string ExamplePrefix = "clinic.device-example.";

        // Starter replacements have already been taught. Ward and implant equipment
        // have their own bookings and should not generate an automatic appointment.
        internal static readonly (string Id, CriticalGear Gear)[] ExampleDevices = {
            (DoctorKit.Monitor3, CriticalGear.Monitor3), (DoctorKit.Monitor4, CriticalGear.Monitor4),
            (DoctorKit.ManualDefib, CriticalGear.Manual), ("doctor_ecg_cart", CriticalGear.TwelveLead),
            ("doctor_art_line", CriticalGear.Arterial), ("doctor_infusion_pump", CriticalGear.Pump),
            ("doctor_ventilator", CriticalGear.Ventilator), ("doctor_blood_station", CriticalGear.BloodStation),
            ("doctor_ultrasound", CriticalGear.Ultrasound), ("doctor_bedside_lab", CriticalGear.Laboratory),
            (DoctorSupplies.Meter, CriticalGear.None), (DoctorSupplies.Tray, CriticalGear.None)
        };

        internal static int ExampleDay(string id)
        { return ModHelper.GetModDataInt(DoctorMod.ModId,ExamplePrefix+id,0); }

        internal static void CompleteExample(string id)
        { ModHelper.SetModDataInt(DoctorMod.ModId,ExamplePrefix+id,-1); }

        internal static bool Due(int day)
        {
            if (!DoctorRack.InShop || day <= 1) return false;
            int last = ModHelper.GetModDataInt(DoctorMod.ModId, LastVisit, 0);
            return last != day && (last == 0 || day >= last + (last < 13 ? 2 : 3) ||
                day == ModHelper.GetModDataInt(DoctorMod.ModId, PromotionDay, 0));
        }

        private static string PickLeastRecent(List<string> pool, Random random)
        {
            var tied = new List<string>();
            int oldest = int.MaxValue;
            foreach (string id in pool)
            {
                int seen = ModHelper.GetModDataInt(DoctorMod.ModId, LastOffered + id, 0);
                if (seen > oldest) continue;
                if (seen < oldest) { tied.Clear(); oldest = seen; }
                tied.Add(id);
            }
            return tied[random.Next(tied.Count)];
        }

        // The same appointment retains its counter stock. Rotate successful offers,
        // including declined purchases, so a busy or full counter cannot burn a turn.
        internal static List<string> Delivery(int day, string runId)
        {
            int grade = DoctorRack.Tier;
            var offer = new List<string>();
            if (!DoctorRack.InShop) return offer;
            var supplies = DoctorSupplies.SaleStock(DoctorRack.ActiveStore);
            if (ModHelper.GetModDataInt(DoctorMod.ModId, StockDay, 0) == day)
            {
                string saved = ModHelper.GetModData(DoctorMod.ModId, StockList, "");
                if (saved.Length > 0)
                {
                    var restored = new List<string>(saved.Split('|'));
                    restored.RemoveAll(id => !supplies.Contains(id) && id != DoctorKit.LicensePlate && id != DoctorKit.Rack &&
                        !Array.Exists(DoctorRack.Instruments, device => device.Id == id && device.License <= grade));
                    return restored;
                }
            }
            if (grade >= 2 && DoctorKit.NeedsLicenseReplacement) offer.Add(DoctorKit.LicensePlate);
            if (!DoctorRack.InStock(DoctorKit.Rack)) offer.Add(DoctorKit.Rack);
            int deviceLimit = offer.Count + grade;
            if (!OwnsEquipment(DoctorKit.BagMask)) offer.Add(DoctorKit.BagMask);

            var owned = new List<string>();
            var unowned = new List<string>();
            var currentGrade = new List<string>();
            void AddEquipment(string id)
            {
                if (!offer.Contains(id)) (OwnsEquipment(id) ? owned : unowned).Add(id);
            }

            foreach (var device in DoctorRack.Instruments)
            {
                if (device.License > grade) continue;
                AddEquipment(device.Id);
                if (device.License == grade) currentGrade.Add(device.Id);
            }
            var shopTools = supplies.FindAll(IsEquipmentOffer);
            foreach (string id in shopTools) AddEquipment(id);
            if (grade == 1) currentGrade.AddRange(shopTools);
            supplies.RemoveAll(IsEquipmentOffer);

            var random = new Random(ClinicSession.ReferralSeed(day, runId) ^ (grade << 20));
            bool promoted = day == ModHelper.GetModDataInt(DoctorMod.ModId, PromotionDay, 0);
            string promotionDevice = !promoted ? null : grade switch {
                2 => DoctorKit.Monitor3, 3 => DoctorKit.Monitor4, 4 => DoctorKit.Station, _ => null
            };
            string featured = JacksonHold() ?? promotionDevice;
            if (offer.Count < deviceLimit)
            {
                if (!unowned.Remove(featured))
                {
                    // A grade feature may jump the rotation within an ownership group.
                    var featuredPool = currentGrade.FindAll(id => unowned.Contains(id));
                    if (featuredPool.Count == 0 && unowned.Count == 0)
                        featuredPool = currentGrade.FindAll(id => owned.Contains(id));
                    featured = featuredPool.Count > 0 ? PickLeastRecent(featuredPool, random) : null;
                    unowned.Remove(featured);
                    owned.Remove(featured);
                }
                if (featured != null) offer.Add(featured);
            }
            while (offer.Count < deviceLimit)
            {
                var pool = unowned.Count > 0 ? unowned : owned;
                if (pool.Count == 0) break;
                string id = PickLeastRecent(pool, random);
                pool.Remove(id);
                offer.Add(id);
            }
            string rare=DoctorNightDesk.AvailableRareLot(runId,day);
            supplies.RemoveAll(id=>DoctorNightDesk.RareSupply(id) && id!=rare);
            var gaps=supplies.FindAll(id=>DoctorSupplies.NightShelfUnits(id)==0);
            string first = PickLeastRecent(gaps.Count>0 ? gaps : supplies, random);
            offer.Add(first);
            supplies.Remove(first);
            if (random.Next(2) == 0) offer.Add(PickLeastRecent(supplies, random));
            return offer;
        }

        internal static bool IsEquipmentOffer(string id) =>
            id == DoctorSupplies.Meter || id == DoctorSupplies.Tray || id == DoctorSupplies.Bench ||
            Array.Exists(DoctorRack.Instruments, device => device.Id == id);

        private static bool OwnsEquipment(string id) => DoctorRack.InStock(id) || DoctorSupplies.OwnsShopItem(id);

        // R5 step 5 (D-017): once Jackson's practice is signed, each cart features the first of the surgery core and the
        // bedside lab that the clinic does not own, at its normal price. This takes the climax off merchant chance.
        internal static string JacksonHold()
        {
            if (DoctorRack.Tier < 4 || DoctorSentinel.Get("practice") == 0) return null;
            foreach (string id in new[] { DoctorSentinel.Core, DoctorSentinel.Lab })
                if (!OwnsEquipment(id)) return id;
            return null;
        }
        private const string JacksonLine = "clinic.supplier-jackson-line.";

        // R3: from his first visit after the farewell he is one man, as the note calls him "the man with the parts cart".
        internal const string Portrait = "clinic.supplier-portrait";

        internal static StoreClient Build()
        {
            string portrait = ModHelper.GetModData(DoctorMod.ModId, Portrait, "");
            var client = new StoreClient
            {
                identifier = Id, displayName = Texts.T("Medical supplier"),
                spriteName = string.IsNullOrEmpty(portrait) ? SpriteDict.GetRandomMerchantSpriteName() : portrait,
                clientIntent = StoreClient.ClientIntent.SELL, dismissable = true,
                arrestable = false, nonShootable = true, CanReturn = false, CanReturnAsBuyer = false
            };
            ModHelper.SetClientSource(client, DoctorMod.ModId);
            client.AddBasicDialog();
            client.CompleteClientCreation(false);
            client.onItemSold += (item, price) =>
            {
                DoctorKit.RegisterLicense(item);
                if (item != null && DoctorRack.InShop && ExampleDay(item.identifier) == 0 &&
                    Array.Exists(ExampleDevices, example => example.Id == item.identifier))
                    ModHelper.SetModDataInt(DoctorMod.ModId,ExamplePrefix+item.identifier,StoreStation.Instance.dayCounter);
            };
            return client;
        }

        internal static void Prepare(StoreClient client, PlayerStore store, Func<bool> atCounter, Action<Dialogue> queueReply = null)
        {
            if (!atCounter() || !DoctorRack.InShop) return;
            int day = StoreStation.Instance.dayCounter;
            int placed = 0;
            var delivery = Delivery(day, store.runID);
            ModHelper.SetModData(DoctorMod.ModId, StockList, string.Join("|", delivery.ToArray()));
            ModHelper.SetModDataInt(DoctorMod.ModId, StockDay, day);
            string held = JacksonHold();
            bool heldPlaced = false;
            foreach (string id in delivery)
                if (DoctorSupplies.PlaceSaleOffer(store, id, client.identifier, day))
                {
                    placed++;
                    if (DoctorNightDesk.RareSupply(id)) DoctorNightDesk.MarkDayLot(day);
                    heldPlaced |= id == held;
                    ModHelper.SetModDataInt(DoctorMod.ModId, LastOffered + id, day);
                }
            // R5 step 5: he says one line for each device Jackson had him hold, the first time it is on the counter.
            string jackson = null;
            if (heldPlaced && !ModHelper.GetModDataBool(DoctorMod.ModId, JacksonLine + held, false))
            {
                ModHelper.SetModDataBool(DoctorMod.ModId, JacksonLine + held, true);
                jackson = held == DoctorSentinel.Core ?
                    "Jackson had me hold a surgery core for you. It's on the cart. Price is the price. Not my call." :
                    "Jackson again. This time it's a bedside lab. Same price as always.";
            }

            string speaker = client.displayName = Texts.T("Medical supplier");
            string unpacked = placed > 0 ? "Brought a few things from Medbay. Have a look." : "No room on the counter. I'll keep these packed.";
            // R3: his first visit once the player knows of the death opens on Silva in place of his usual line.
            bool farewell = DoctorHost.DeathStated && !ModHelper.GetModDataBool(DoctorMod.ModId, DoctorHost.SupplierFarewellLine, false);
            if (farewell) ModHelper.SetModDataBool(DoctorMod.ModId, DoctorHost.SupplierFarewellLine, true);
            if (DoctorHost.DeathStated && !string.IsNullOrEmpty(client.spriteName) &&
                string.IsNullOrEmpty(ModHelper.GetModData(DoctorMod.ModId, Portrait, "")))
                ModHelper.SetModData(DoctorMod.ModId, Portrait, client.spriteName);
            var greeting = new Dialogue().SetText(speaker, Texts.T(farewell ?
                "I heard. Last time he asked me whether you had enough rolls of paper by the bed." : unpacked));
            var prompt = farewell && placed == 0 ? greeting.NextDialogue().SetText(speaker, Texts.T(unpacked)) : greeting;
            if (jackson != null) prompt = prompt.NextDialogue().SetText(speaker, Texts.T(jackson));
            client.mainDialogue = greeting;
            string browse = Texts.T("Let's see the goods.");
            // The native SELL visit skips dialogue without a choice. Identify the supplier on every cart,
            // including repeat visits and when the counter has no room.
            void KeepGreeting() => prompt.AddChoice(DirectoryMaster.Item("yes", true), browse, "", new Dialogue().SetText("PLAYER", browse), null);
            // R1: the question needs Grade IV and Silva's delivered note.
            if (DoctorRack.Tier != 4 || !DoctorHost.SilvaNoteDelivered || !ModHelper.GetModDataBool(DoctorMod.ModId, DoctorKit.ResearchKey, false) ||
                ModHelper.GetModDataBool(DoctorMod.ModId, ResearchFiled, false)) { KeepGreeting(); return; }
            int pickup = ModHelper.GetModDataInt(DoctorMod.ModId, ResearchPickup, 0);
            if (pickup > day) { KeepGreeting(); return; }
            // R1: from the third shop opening after research opens, until the question is asked, he raises it himself.
            if (pickup == 0 && DoctorHost.ResearchOpeningCount >= 3)
                prompt = prompt.NextDialogue().SetText(speaker, Texts.T("Silva used to have me dig for one old slip. He didn't leave you word?"));
            bool handled = false;
            string question = Texts.T(pickup == 0 ? "I found S-17 in Silva's notes. Do you still have the carbon copy?" : "Did you find file S-17?");
            var answer = new Dialogue().SetText("PLAYER", question);
            prompt.AddChoice(DirectoryMaster.Item("toolbox", true), question, "", answer, () =>
            {
                if (!atCounter() || handled || StoreStation.Instance.dayCounter != day ||
                    ModHelper.GetModDataBool(DoctorMod.ModId, ResearchFiled, false)) return;
                handled = true;
                string reply;
                if (pickup == 0)
                {
                    ModHelper.SetModDataInt(DoctorMod.ModId, ResearchPickup, day + 1);
                    reply = "S-17? I know the storeroom. Ask me next time I bring the cart.";
                }
                else if (DoctorGuide.TryIssuePaper(store, ArchiveBook))
                {
                    ModHelper.SetModDataBool(DoctorMod.ModId, ResearchFiled, true);
                    reply = "Found it. Both times are in his pen. Those last few visits, I opened his crates for him. Here, keep it with his note.";
                }
                else reply = "That's it under the strap. Make room in the File Box or at the desk. I'll bring it back.";
                queueReply?.Invoke(new Dialogue().SetText(speaker, Texts.T(reply)));
            });
            prompt.AddChoice(DirectoryMaster.Item("yes", true), browse, "", new Dialogue().SetText("PLAYER", browse), () => { handled = true; });
        }
    }

    public sealed partial class DoctorHost
    {
        private StoreClient medicalSupplier;
        private Dialogue merchantReply;
        private bool MerchantAtCounter()
        {
            return medicalSupplier != null && doctorStore != null && doctorStore.currentClientInstance != null &&
                   doctorStore.currentClientInstance.GetClientBlueprint() == medicalSupplier;
        }

        private void RemoveQueuedMerchant()
        {
            merchantReply = null;
            if (medicalSupplier == null) return;
            medicalSupplier.OnArrival = null;
            medicalSupplier.OnDismiss = null;
            if (doctorStore != null) doctorStore.storeClientManager.clientStack.Remove(medicalSupplier);
            medicalSupplier = null;
        }

        // The native choice callback finishes its dialogue. Start the cart's reply on the next counter update.
        private bool ShowMerchantReply()
        {
            var reply = merchantReply;
            if (reply == null) return false;
            merchantReply = null;
            if (MerchantAtCounter())
            {
                // Native terminal lines close on a timer even with manual dialogue advance.
                StoryChoice(reply, "Continue.", null, MerchantAtCounter);
                DialogUIManager.Instance.StartDialogue(reply, true);
            }
            return true;
        }

        private void QueueMerchant(StoreClientManager manager)
        {
            if (FirstClinicShift || medicalSupplier != null || !DoctorMerchant.Due(visitDay) ||
                manager.clientStack.Exists(c => c != null && c.identifier == DoctorMerchant.Id)) return;
            int generation = visitGeneration;
            var client = DoctorMerchant.Build();
            bool unpacked = false;
            client.OnArrival = () =>
            {
                if (unpacked || generation != visitGeneration || medicalSupplier != client || !MerchantAtCounter()) return;
                unpacked = true;
                ModHelper.SetModDataInt(DoctorMod.ModId, DoctorMerchant.LastVisit, visitDay);
                DoctorMerchant.Prepare(client, doctorStore,
                    () => generation == visitGeneration && medicalSupplier == client && MerchantAtCounter(),
                    reply => merchantReply = reply);
                if (log != null) log.Log("Doctor: medical supplier arrived, day " + visitDay + ".");
            };
            client.OnDismiss = () =>
            {
                if (medicalSupplier != client) return;
                medicalSupplier = null;
                merchantReply = null;
            };
            manager.AddClient(client);
            if (manager.clientStack.Contains(client)) medicalSupplier = client;
        }
    }
}
