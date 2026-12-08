using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorJoe
    {
        internal const string Booking = DoctorMod.ModId + ".intern-referral";
        internal const string FirstDay = "clinic.intern-first-day";
        internal const string VisitDue = "clinic.joe.next-visit";
        internal const string VisitorId = DoctorMod.ModId + ".joe-registration";
        // Older releases booked Joe for free and charged registration at the window.
        private const string LegacyBooked = "clinic.joe.booked";
        private const int RegistrationPrice = 100;
        private static bool registered;
        internal static bool BookingChanged;

        // RegisterModUpgrade gets PlayerStore.Instance, which constructs a shop if none exists.
        // Both shop-ready hooks have an initialized Emporium and its actual player store.
        internal static void RegisterForShop(PlayerStore store)
        {
            if (store == null || EmporiumEntry.Instance == null) return;
            if (!registered || ModHelper.GetNetworkUpgrade(Booking) == null)
            {
                ModHelper.AddNetworkUpgrade(DoctorMod.ModId, Booking, RegistrationPrice, DoctorReferralNetwork.Group,
                    () => Texts.T("Intern Doctor referral"),
                    () => Texts.T("Pay Wild to register as an intern doctor. Joe will bring a quote for missing tools, up to 210 Credits."),
                    () => { BookingChanged = true; },
                    iconKey: DoctorMod.ModId + ":doctor_license_plate",
                    subtitleLabel: DoctorReferralNetwork.GroupLabel,
                    alreadyBought: () => Texts.T("Your name is on Joe's list."));
                registered = true;
            }
            var booking = ModHelper.GetNetworkUpgrade(Booking);
            if (booking != null && booking.cost == 0) booking.cost = RegistrationPrice;
            if (IsDoctor(store) || ModHelper.GetModDataBool(DoctorMod.ModId, LegacyBooked, false))
                NetworkUpgrade.MarkUnlockedSilently(Booking);
        }

        internal static void Disable()
        {
            // Native removal only clears definitions and their callbacks.
            if (registered) ModHelper.RemoveNetworkUpgrades(DoctorMod.ModId);
            registered = false;
            BookingChanged = false;
            DoctorReferralNetwork.Reset();
        }

        internal static bool IsDoctor(PlayerStore store)
        {
            return store != null && (store.startScenarioId == DoctorMod.ScenarioId ||
                ModHelper.GetModDataInt(DoctorMod.ModId, FirstDay, 0) > 0);
        }

        private static readonly string[] StarterIds = {DoctorKit.Rack, DoctorKit.Monitor, DoctorKit.Probe, DoctorKit.Cuff, DoctorKit.BagMask, DoctorKit.Aed};
        private static readonly string[] StarterNames = {"Bedside equipment rack", "M2 bedside monitor", "Finger pulse probe", "Pressure cuff", "Bag and mask", "Portable AED"};
        private static readonly int[] StarterFees = {20, 60, 15, 15, 20, 60};

        internal static bool RegistrationPrepaid
        { get { return ModHelper.IsNetworkUpgradeUnlocked(Booking) && !ModHelper.GetModDataBool(DoctorMod.ModId, LegacyBooked, false); } }

        internal static int Quote(PlayerStore store, out string bedsideList, out int supplyFee)
        {
            int fee = RegistrationPrepaid ? 0 : RegistrationPrice;
            var missing = new List<string>();
            for (int i = 0; i < StarterIds.Length; i++)
            {
                if (DoctorKit.Owns(store, StarterIds[i])) continue;
                missing.Add(Texts.T(StarterNames[i]) + " (+" + StarterFees[i] + ")");
                fee += StarterFees[i];
            }
            bedsideList = string.Join(", ", missing.ToArray());
            supplyFee = DoctorSupplies.MissingToolFee(store);
            return fee + supplyFee;
        }

        internal static bool TryRegister(PlayerStore store, int day, int offered)
        {
            if (store == null || PlayerStore.Instance != store || StoreStation.Instance.dayCounter != day ||
                IsDoctor(store) || store.playerCash < offered || offered != Quote(store, out _, out _)) return false;
            int cash = store.playerCash;
            try
            {
                if (offered > 0) ModHelper.AddCredit(-offered, false);
                ModHelper.SetModDataInt(DoctorMod.ModId, FirstDay, day + 1);
                return true;
            }
            catch
            {
                store.playerCash = cash;
                ModHelper.SetModDataInt(DoctorMod.ModId, FirstDay, 0);
                return false;
            }
        }
    }

    public sealed partial class DoctorHost
    {
        private StoreClient joe;
        private PlayerStore joeStore;
        private bool joeReadyToLeave;

        private bool JoeAtCounter()
        {
            return joe != null && joeStore != null && joeStore.currentClientInstance != null &&
                joeStore.currentClientInstance.GetClientBlueprint() == joe;
        }

        private void ClearJoe()
        {
            if (joe != null)
            {
                joe.OnArrival = joe.OnDismiss = null;
                if (joeStore != null) joeStore.storeClientManager.clientStack.Remove(joe);
            }
            joe = null;
            joeStore = null;
            joeReadyToLeave = false;
        }

        internal void ReconcileJoe()
        {
            if (!shopLoaded || EmporiumEntry.Instance == null) return;
            if (joeReadyToLeave && JoeAtCounter())
            {
                joeReadyToLeave = false;
                joeStore.DismissCurrentClient(false, true, true);
            }
            if (DoctorJoe.BookingChanged)
            {
                DoctorJoe.BookingChanged = false;
                var store = PlayerStore.Instance;
                if (store != null && store.storeState == PlayerStore.StoreState.OPEN)
                    QueueJoe(store.storeClientManager);
            }
        }

        private void QueueJoe(StoreClientManager manager)
        {
            var store = PlayerStore.Instance;
            if (store == null || manager == null || manager != store.storeClientManager || DoctorJoe.IsDoctor(store) ||
                joe != null || !ModHelper.IsNetworkUpgradeUnlocked(DoctorJoe.Booking)) return;
            int day = StoreStation.Instance.dayCounter;
            if (day < ModHelper.GetModDataInt(DoctorMod.ModId, DoctorJoe.VisitDue, 0)) return;
            // Native story visits take precedence. His booking remains available next opening.
            if (manager.clientStack.Exists(c => c != null && (c.spriteName == "joe" || c.identifier == DoctorJoe.VisitorId)) ||
                (store.currentClientInstance != null && store.currentClientInstance.GetClientBlueprint().spriteName == "joe")) return;
            var client = new StoreClient {
                identifier = DoctorJoe.VisitorId, displayName = LocHelper.GetLocalizedClientName("name_joe_wild"),
                spriteName = "joe", bubbleColor = "pink", clientIntent = StoreClient.ClientIntent.DIALOGUE,
                dismissable = false, arrestable = false, nonShootable = true, CanReturn = false, CanReturnAsBuyer = false
            };
            bool Current() => joe == client && joeStore == store && PlayerStore.Instance == store &&
                StoreStation.Instance.dayCounter == day && JoeAtCounter();
            client.OnArrival = () =>
            {
                if (!Current()) return;
                int price = DoctorJoe.Quote(store, out string tools, out int supplyFee);
                string name = client.displayName;
                var intro = new Dialogue().SetText(name, Texts.T("Silva has room for another intern. I'll register the clinic in your shop's name. Your old trade stays yours."));
                Dialogue terms = intro;
                if (tools.Length > 0)
                    terms = terms.NextDialogue().SetText(name, string.Format(Texts.T("Here's the bedside gear you're missing: {0}."), tools));
                if (supplyFee > 0)
                    terms = terms.NextDialogue().SetText(name, string.Format(Texts.T("These supplies add {0} Credits: {1}."), supplyFee, DoctorSupplies.MissingToolNames(store)));
                var offer = terms.NextDialogue().SetText(name, DoctorJoe.RegistrationPrepaid
                    ? price == 0 ? Texts.T("You're paid up, and you've already got the equipment. Shall we open the clinic?")
                        : string.Format(Texts.T("Wild has your registration. The missing tools come to {0} Credits. Shall we go ahead?"), price)
                    : string.Format(Texts.T("Registration is 100 Credits. With your missing tools, that's {0} altogether. Shall I put your name down?"), price));
                string pay = price == 0 ? Texts.T("Open the clinic.") : string.Format(Texts.T("Register for {0} Credits."), price);
                string later = Texts.T("Come back next week.");
                bool handled = false;
                void Add(string label, bool paying)
                {
                    var answer = new Dialogue().SetText("PLAYER", label);
                    var reply = answer.NextDialogue();
                    offer.AddChoice(DirectoryMaster.Item(paying ? "toolbox" : "yes", true), label, "", answer, () =>
                    {
                        if (handled || !Current()) return;
                        handled = true;
                        bool registered = paying && DoctorJoe.TryRegister(store, day, price);
                        if (!registered) ModHelper.SetModDataInt(DoctorMod.ModId, DoctorJoe.VisitDue, day + (paying ? 1 : 7));
                        else
                        {
                            doctorStore = store;
                            DoctorRack.Bind(store);
                            if (bedside != null) bedside.SetShopContext(true);
                            DoctorKit.GrantStarter(store);
                            IssueGuide();
                            RefreshLauncher();
                        }
                        reply.SetText(name, Texts.T(registered ? "You're on the books. Silva will come by tomorrow. Your kit will be at the shop." :
                            paying ? "That quote won't go through. Keep your money. I'll check back tomorrow." :
                            "Fair enough. I'll bring the paperwork back next week."));
                        reply.SetEndAction(() => { if (Current()) joeReadyToLeave = true; });
                    }, paying ? (Func<bool>)(() => store.playerCash >= price) : null);
                }
                Add(pay, true);
                Add(later, false);
                client.mainDialogue = intro;
            };
            client.OnDismiss = () => { if (joe == client) ClearJoe(); };
            ModHelper.SetClientSource(client, DoctorMod.ModId);
            client.CompleteClientCreation(false);
            manager.AddClient(client);
            if (manager.clientStack.Contains(client)) { joeStore = store; joe = client; }
        }
    }
}
