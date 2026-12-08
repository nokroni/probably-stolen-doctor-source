using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using TMPro;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorNightDesk
    {
        internal const string Location = DoctorMod.ModId + ".night-relief-desk";
        internal const string FanAmbience = DoctorMod.ModId + ".night-desk-fan";
        internal const string RecheckHistory = "It’s me again, Doc. The stomach cramps eased up, but they came back after breakfast. The clerk said my slip was here.";
        internal const string Introduction = DoctorMod.ModId + ".night-desk-introduction";
        internal const string Reserve = DoctorMod.ModId + ".night-desk-reserve";
        internal const string Community = DoctorMod.ModId + ".night-desk-community";
        internal const string Correspondence = DoctorMod.ModId + ".night-desk-correspondence";
        internal const string MutualAid = DoctorMod.ModId + ".night-desk-mutual-aid";
        private const string Maintenance = DoctorMod.ModId + ".night-desk-maintenance";
        private const string State = "clinic.night-desk.";

        private static readonly string[] Cards = { Introduction, Reserve, Community, Correspondence, MutualAid };
        private static readonly string[] CardTitles = { "Night Desk introduction", "Dispensary reserve", "Community clinic contacts", "Ward correspondence", "Mutual-aid supply agreement" };
        private static readonly string[] CardIconStems =
            { "doctor_night_desk_card", "doctor_medicine_cabinet", "doctor_specialization", "doctor_ward_correspondence", "doctor_sterile_kit" };
        private static readonly string[] CardDescriptions =
        {
            "Visit the Night Relief Desk from the transit map after closing. Requires a Doctor license. Complex care referrals already includes this introduction.",
            "Hold one rare medical supply for later pickup. Requires the Night Desk introduction.",
            "Book local clinic referrals through the desk. Requires the introduction and Grade II.",
            "Request a signed update on an eligible patient. Requires the introduction and Grade II.",
            "Take a sponsored relief referral. Some cases include a prepaid supply. Requires a fully paid shop, Grade IV and Ward overflow."
        };
        private static readonly string[] CardAccess =
        {
            "After closing the shop, visit the Night Relief Desk from the transit map.",
            "Open Reserve at the Night Relief Desk. Blood Bag pickup starts at Grade III. Specialist orders open at Grade IV.",
            "Open Referrals at the Night Relief Desk to book an appointment at your shop.",
            "Open Ward at the Night Relief Desk to request a signed update when it is available.",
            "Open Mutual aid at the Night Relief Desk to see tonight’s sponsored referrals."
        };
        private static readonly int[] CardCosts = { 180, 280, 425, 550, 450 };

        internal static bool IsUpgrade(string id) => Array.IndexOf(Cards,id) >= 0;
        internal static bool Has(string id) => ModHelper.IsNetworkUpgradeUnlocked(id);

        internal static void IncludeIntroduction()
        {
            if (!Has(Introduction)) NetworkUpgrade.MarkUnlockedSilently(Introduction);
        }

        internal static string MissingRequirement(string id, PlayerStore store)
        {
            if (store == null || DoctorRack.ActiveStore != store || !DoctorJoe.IsDoctor(store)) return "Doctor license";
            if (id == Introduction) return null;
            if (!Has(Introduction)) return CardTitles[0];
            if ((id == Community || id == Correspondence) && DoctorRack.Tier < 2)
                return "Grade II doctor license";
            if (id != MutualAid) return null;
            if (DoctorRack.Tier < 4) return "Grade IV doctor license";
            if (!store.IsPropertyPaid) return "Fully paid shop";
            return DoctorReferralNetwork.NightmareUnlocked(store) ? null : "Ward overflow referrals";
        }

        internal static void RegisterUpgrades()
        {
            for (int i = 0; i < Cards.Length; i++)
            {
                int card = i;
                string id = Cards[card];
                // Saves restore purchase state. Wild builds its menu from separate definitions.
                var active = ModHelper.GetNetworkUpgrade(id);
                if (NetworkUpgrade.GetDefinition(id) == null || active == null)
                    ModHelper.AddNetworkUpgrade(DoctorMod.ModId,id,CardCosts[card],DoctorReferralNetwork.Group,
                        () => Texts.T(CardTitles[card]),
                        () => DoctorReferralNetwork.ServiceDescription(id,CardDescriptions[card],CardAccess[card]), null,
                        iconKey: DoctorMod.ModId + ":" + CardIconStems[card],
                        subtitleLabel: DoctorReferralNetwork.GroupLabel,
                        alreadyBought: () => Texts.T(CardAccess[card]));
                // Native registration keeps the runtime object when loading an old save.
                if (id == MutualAid && active != null) active.cost = CardCosts[card];
            }
        }

        internal static void Enable(Func<bool> clinicBusy, Func<PlayerStore,int,int,bool> sponsor = null)
        {
            CustomUIWindow labeledPanel = null;
            var location = ModHelper.AddAfterhourLocation(DoctorMod.ModId,Location,
                () => Texts.T(clinicBusy() ? "Night Relief Desk · finish care first" : "Night Relief Desk"),
                onArrive: OpenTradeCounters,
                onLeave: () =>
                {
                    CloseTradeCounters();
                    DoctorNightDeskControls.Hide();
                    CustomUIManager.Instance?.CloseWindow(MapUIManager.PANEL_WINDOW_ID);
                    labeledPanel = null;
                },
                buildPanel: panel => BuildPanel(panel,sponsor),
                imageKey: DoctorMod.ModId + ":doctor_night_desk_card",
                backgroundKey: DoctorMod.ModId + ":doctor_night_desk_room",
                ambienceId: FanAmbience,
                isDiscovered: () => DoctorRack.ActiveStore != null && Has(Introduction),
                isAvailable: () => !clinicBusy() && !DeskClosed());
            location.showsStoreCounters = true;
            // Front is the seller's 14-column cabinet. Leave room for its two stiles on narrower screens.
            location.frontCounterPosition = (width,height) => new Vector2(width - 258, -height * .10f);
            location.backCounterPosition = (width,height) => new Vector2(width * .48f - 144, -height * .50f);
            location.onTick = () =>
            {
                var map = MapUIManager.Instance;
                var windows = CustomUIManager.Instance;
                if (map == null || map.IsInTransit || windows == null || DoctorRack.ActiveStore == null) return;
                if (tradeStore != DoctorRack.ActiveStore) OpenTradeCounters();
                DoctorTradeFurniture.Align();
                var position = new Vector2(-Math.Abs(map.panelPosition.x),map.panelPosition.y);
                var panel = windows.GetWindow(MapUIManager.PANEL_WINDOW_ID);
                CustomUIElement rebuiltReturn = null;
                if (panel == null || !panel.IsAlive)
                {
                    // A generic close-all action can still destroy the native frame.
                    var builder = CustomUIManager.Window(MapUIManager.PANEL_WINDOW_ID,Texts.T("Night Relief Desk"),CustomUIManager.LAYER_META);
                    BuildPanel(builder,sponsor);
                    if (!DoctorNightDeskControls.HasReturn)
                    {
                        builder.AddButton(Texts.T("Return to shop"),() => ModHelper.ReturnFromAfterhour(true),"doctor-night-return");
                        rebuiltReturn = builder.Last;
                    }
                    panel = builder.Show();
                }
                if (!panel.IsVisible) panel.Show();
                RefreshDeskBalance(panel);
                if (labeledPanel == panel) return;
                panel.SetPosition(position);
                // Use Jackson's native lower-right inset on the game's reference canvas.
                DoctorNightDeskControls.DockReturn(panel,new Vector2(1,0),new Vector2(-99,58.9f),rebuiltReturn);
                labeledPanel = panel;
            };
            ModHelper.AddAfterhourEvent(DoctorMod.ModId,Maintenance,Location,() => Texts.T("Lift maintenance"),1,
                description: () => Texts.T("The loading lift is closed tonight. The desk opens again after maintenance."),
                canStart: () => DoctorRack.ActiveStore != null && Has(Introduction),
                weekdays: new[]{AfterhourWeekday.Wednesday}, closesLocation:true);
        }

        internal static void Disable()
        {
            CloseTradeCounters();
            DoctorNightDeskControls.Hide();
            ModHelper.RemoveAfterhourEvents(DoctorMod.ModId);
            ModHelper.RemoveAfterhourLocations(DoctorMod.ModId);
        }

        internal static void PlayArrivalCue(string location)
        {
            if (location == Location && !DeskClosed())
                ModHelper.PlaySound(DoctorMod.ModId,"doctor-relay");
        }

        private static int Number(string key) => ModHelper.GetModDataInt(DoctorMod.ModId,State+key,0);
        private static void Number(string key, int value) => ModHelper.SetModDataInt(DoctorMod.ModId,State+key,value);
        private static string Saved(string key) => ModHelper.GetModData(DoctorMod.ModId,State+key,"");
        private static void Saved(string key,string value) => ModHelper.SetModData(DoctorMod.ModId,State+key,value);

        internal static int BookedCommunityReferral(int day)
        {
            int seed = Number("community-seed");
            bool recheck = Number("community-recheck") != 0;
            return seed != 0 && day >= Number("community-due") && Has(recheck ? Introduction : Community) &&
                CommunityReady(seed) ? seed : 0;
        }

        private static bool CommunityReady(int seed) =>
            (seed != Clinic.ClinicSession.RevolutionWoundSeed || !StoreReputation.IsPerkUnlocked("REV_BLACKLISTED")) &&
            DoctorRack.ReadyForReferral(seed,DoctorRack.Tier);

        internal static string CommunityIntroduction(int seed)
        {
            if (seed == Clinic.ClinicSession.RevolutionWoundSeed)
                return "The relief desk said you’d see us without calling his foreman.";
            if (Clinic.ClinicSession.MedicalCaseForSeed(seed) == Clinic.MedicalCase.AbdominalPain)
                return "The canteen nurse gave me your address. She knows they’ll dock my pay if I go off deck.";
            return "Clinic by the dock is full. The night clerk said you’d give us a look.";
        }

        internal static string CommunityRecheckPortrait(int seed) =>
            seed == Number("community-seed") && Number("community-recheck") != 0 ? Saved("recheck-portrait") : "";

        internal static void CommunityReferralQueued(int seed)
        {
            if (seed != Number("community-seed")) return;
            Number("community-recheck",0);
            Number("community-seed",0);
        }

        internal static bool CanFileRecheck(int seed) =>
            Has(Introduction) && Number("recheck-pending") == 0 && Number("community-recheck") == 0 &&
            Clinic.ClinicSession.MedicalCaseForSeed(seed) == Clinic.MedicalCase.AbdominalPain &&
            !Clinic.ClinicSession.IsUrgentComplaintSeed(seed);

        internal static void FileRecheck(int seed,string portrait)
        {
            if (!CanFileRecheck(seed)) return;
            Saved("recheck-portrait",portrait ?? "");
            Number("recheck-pending",seed);
        }

        internal static int SponsoredSeed(int day)
        {
            int seed = Number("sponsored-seed");
            return day <= Number("sponsored-expiry") ? seed : 0;
        }

        internal static bool SponsoredSlotOpen => Has(MutualAid) &&
            DoctorStory.Get("openings") >= Number("sponsored-next");

        internal static string SponsoredDrug(int seed) => CriticalCatalog.IsSponsoredRod(seed) ? "redblood" :
            CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag ? "broadguard" : null;

        internal const int SponsoredChestPainOption = -1;

        internal static bool IsSponsoredChestPain(int seed) => !ClinicSession.IsBuildingSecondOpinion(seed) &&
            ClinicSession.MedicalCaseForSeed(seed) is MedicalCase.ChestDiscomfort or MedicalCase.ChestWall or MedicalCase.Coronary;

        internal static int SponsoredOfferSeed(PlayerStore store,int day,int chart)
        {
            if (chart == SponsoredChestPainOption)
                return SponsoredChestPainSeed(ClinicSession.ReferralSeed(day+1,store.runID+"/mutual-aid-chest"));
            int draw = ClinicSession.ReferralSeed(day+1,store.runID);
            return chart == CriticalCatalog.FallenSupportRod ? CriticalCatalog.SponsoredRodSeed(draw) : CriticalCatalog.Seed(draw,chart);
        }

        private static int SponsoredChestPainSeed(int draw)
        {
            int[] cases = {
                ClinicSession.NewMedicalReferralSeed(draw,4),
                ClinicSession.NewComplaintSeed(draw,MedicalCase.ChestDiscomfort,false),
                ClinicSession.NewComplaintSeed(draw,MedicalCase.ChestDiscomfort,true),
                ClinicSession.NewMedicalReferralSeed(draw,0),
                ClinicSession.CardiovascularSeed(draw,(int)CardiovascularPresentation.AorticDissection),
                ClinicSession.CardiovascularSeed(draw,(int)CardiovascularPresentation.Nstemi),
                ClinicSession.CardiovascularSeed(draw,(int)CardiovascularPresentation.UnstableAngina),
                ClinicSession.NewEsophagealRuptureSeed(draw)
            };
            int first = (int)((uint)draw % (uint)cases.Length);
            for (int offset = 0; offset < cases.Length; offset++)
            {
                int seed = cases[(first+offset)%cases.Length];
                if (DoctorRack.ReadyForReferral(seed,DoctorRack.Tier)) return seed;
            }
            return 0;
        }

        internal static void ReserveSponsoredSlot(int seed,int day)
        {
            Number("sponsored-expiry",day+7);
            Number("sponsored-next",DoctorStory.Get("openings")+7);
            Number("sponsored-seed",seed);
        }

        internal static void ReleaseSponsor(int seed)
        {
            if (seed != 0 && seed == Number("sponsored-seed")) Number("sponsored-seed",0);
        }

        private enum StockPressure { Ordinary, Shortage, Surplus }
        // Values 1–3 are persisted on old slips. The first two can still be collected.
        private enum ReserveFamily { None=0, Dressings=1, Antibiotics=2, Restricted=3, Blood=4, BlueBlood=5, Cassette=6, Coupler=7 }

        private const string Dressing = DoctorKit.Dressing, Hemostatic = DoctorKit.Hemostatic,
            Antibiotic = DoctorKit.Antibiotic, Restricted = "restricted_medical", CommonMedical = "common_medical";

        private static string SupplyLabel(string item) => Texts.T(item switch
        {
            Antibiotic => "Phagimycin Pill",
            Hemostatic => "Hemostatic Bandage",
            Topical => "Topical Medication Bandage",
            DoctorSupplies.Syringe => "Sterile syringe",
            SterileKit => "Sterile procedure kit",
            DoctorKit.Blood => "Blood Bag",
            DoctorKit.BlueBlood => "Blue Blood",
            "doctor_capture_cassette" => "Sealed capture cassette",
            "doctor_finger_coupler" => "Sterile finger coupler",
            Restricted => "Medical Supplies (Restricted)",
            _ => "Basic Bandage"
        });

        private static bool DeskClosed() => StoreStation.Instance?.IsStationOnLockdown() == true ||
            ModHelper.IsAfterhourEventActive(Maintenance) ||
            ModHelper.GetAfterhourLocation(Location)?.IsClosedByEvent() == true;

        internal static bool ClinicSupplyShortage => MarketPressure() == StockPressure.Shortage;

        private static StockPressure MarketPressure()
        {
            var active = StoreStation.Instance?.storeEventManager?.GetActiveEvents();
            if (active == null) return StockPressure.Ordinary;
            long change = 0;
            foreach (var stationEvent in active)
            {
                if (stationEvent?.negociationDatas == null) continue;
                foreach (var adjustment in stationEvent.negociationDatas)
                    if (adjustment?.itemType == "MEDICAL") change += adjustment.value;
            }
            return change > 0 ? StockPressure.Shortage : change < 0 ? StockPressure.Surplus : StockPressure.Ordinary;
        }

        private static ReserveFamily RequestedFamily => (ReserveFamily)Number("order");
        private static string ReserveItem(ReserveFamily family) => family switch
        {
            ReserveFamily.Dressings => Hemostatic,
            ReserveFamily.Antibiotics => Antibiotic,
            ReserveFamily.Restricted => Restricted,
            ReserveFamily.Blood => DoctorKit.Blood,
            ReserveFamily.BlueBlood => DoctorKit.BlueBlood,
            ReserveFamily.Cassette => "doctor_capture_cassette",
            ReserveFamily.Coupler => "doctor_finger_coupler",
            _ => null
        };

        private static bool EligibleForNewOrder(ReserveFamily family) => family switch
        {
            ReserveFamily.Blood => DoctorRack.Tier >= 1,
            ReserveFamily.Restricted or ReserveFamily.BlueBlood or ReserveFamily.Cassette or ReserveFamily.Coupler => DoctorRack.Tier >= 4,
            _ => false
        };

        private static bool AwaitingBloodLicense => RequestedFamily == ReserveFamily.Blood && DoctorRack.Tier < 3;

        private static bool CanRequest(ReserveFamily family) => Has(Reserve) && EligibleForNewOrder(family) &&
            RequestedFamily == ReserveFamily.None && DoctorStory.Get("openings") >= Number("next-filled");

        private static bool PrepareReserve(int day)
        {
            var item = ReserveItem(RequestedFamily);
            if (!Has(Reserve) || DeskClosed() || item == null || AwaitingBloodLicense || day < Number("first-pickup")) return false;
            if (Number("pickup-ready-on") > 0) return Number("pickup-nights-left") > 0;
            // Earlier saves started the window as soon as the order was due. A
            // previously counted open night keeps its remaining opportunity.
            int oldRemaining = Number("pickup-nights-left");
            if (oldRemaining > 0 && Number("last-processed") >= Number("first-pickup"))
            {
                Number("pickup-ready-on",Number("first-pickup"));
                return true;
            }
            if (MarketPressure() == StockPressure.Shortage || Quote(item) < 0) return false;
            Number("pickup-nights-left",2);
            Number("pickup-ready-on",day);
            return true;
        }

        private static void ClearReserve()
        {
            Number("order",0);
            Number("pickup-nights-left",0);
            Number("pickup-ready-on",0);
        }

        internal static void CloseNight(int day)
        {
            if (day == Number("last-processed") || !PrepareReserve(day) || Quote(ReserveItem(RequestedFamily)) < 0) return;
            Number("last-processed",day);
            int left = Number("pickup-nights-left")-1;
            if (left == 0) ClearReserve();
            else Number("pickup-nights-left",left);
        }

        private static string ReservedSupply(int day) =>
            !DeskClosed() && PrepareReserve(day) ? ReserveItem(RequestedFamily) : null;

        private static void BuildPanel(CustomUIBuilder builder, Func<PlayerStore,int,int,bool> sponsor)
        {
            var window = builder.SetCloseOnEscape(false).GetWindow();
            if (window.frame != null && window.frame.closeButton != null)
                window.frame.closeButton.gameObject.SetActive(false);
            var store = DoctorRack.ActiveStore;
            int day = StoreStation.Instance.dayCounter;
            if (store == null) return;
            var shelf = DailyShelf(store,day);
            PrepareReserve(day);
            builder.SetSize(456,510).UseMachineryStyle(true);
            CustomUIElement status = null;
            builder.BeginRow(6);
            builder.AddButton(Texts.T("Open trade tablet"),OpenTradeTablet,"doctor-night-checkout");
            builder.AddButton(Texts.T("Talk to the duty clerk"),() =>
            {
                if (!AtDesk(store,day)) return;
                string line = shelf.Pressure == StockPressure.Shortage ?
                    !DailyShelf(store,day).Lots.Exists(lot=>lot.Left>0) ? "You’ve already picked up tonight’s shelf stock." :
                    shelf.Lots.Count==1 && shelf.Lots[0].Item==Dressing ? "The ward took most of the delivery. I kept one bandage for the clinic." :
                        "The ward took most of the delivery. There are fewer units on the shelf tonight." :
                    shelf.Pressure == StockPressure.Surplus ?
                    "The night freight brought extra stock. Check the shelf before you head back." :
                    RequestedFamily != ReserveFamily.None && Number("pickup-ready-on") > 0 ?
                    "Your order is here. I've set it behind the counter with your name on it." :
                    null;
                if (line == null)
                {
                    status.SetText(ClerkStoryLine(store.startScenarioId != DoctorMod.ScenarioId, WardReceipts().Count));
                    return;
                }
                status.SetText(Texts.T(line));
            },"doctor-night-talk");
            DeskLabel(builder,"","doctor-night-wallet",28);
            RefreshDeskBalance(window);
            builder.End();
            builder.AddSeparator(null,1);
            var refreshers = new List<Action>();
            void Refresh() { foreach (var action in refreshers) action(); }

            builder.BeginTabs(6);
            BeginDeskTab("Reserve");
            if (Has(Reserve))
            {
                ReserveRow();
                builder.BeginRow(6);
                RequestButton(ReserveFamily.Blood,DoctorRack.Tier < 3 ? "Blood Bag · pickup at Grade III" : "Blood Bag","doctor-night-reserve-blood");
                if (DoctorRack.Tier >= 4)
                    RequestButton(ReserveFamily.BlueBlood,"Blue Blood","doctor-night-reserve-blue-blood");
                builder.End();
                if (DoctorRack.Tier >= 4)
                {
                    builder.BeginRow(6);
                    RequestButton(ReserveFamily.Cassette,"Sealed capture cassette","doctor-night-reserve-cassette");
                    RequestButton(ReserveFamily.Coupler,"Sterile finger coupler","doctor-night-reserve-coupler");
                    builder.End();
                    RequestButton(ReserveFamily.Restricted,"Medical Supplies (Restricted)","doctor-night-reserve-restricted");
                }
                builder.AddButton(Texts.T("Cancel supply request"),() =>
                {
                    if (!AtDesk(store,day) || !Has(Reserve) || RequestedFamily == ReserveFamily.None) return;
                    ClearReserve();
                    status.SetText(Texts.T("I'll take your name off the slip. There's nothing to pay."));
                    Refresh();
                },"doctor-night-reserve-cancel");
                var cancel = builder.Last;
                refreshers.Add(() =>
                {
                    bool pending = RequestedFamily != ReserveFamily.None;
                    cancel.SetVisible(pending).SetInteractable(!DeskClosed() && pending);
                });
            }
            else ExplainService(Reserve);
            EndDeskTab();

            var wardReceipts = WardReceipts();
            BeginDeskTab("Ward");
            if (wardReceipts.Count > 0)
                AddWardCorrespondence(builder,store,day,wardReceipts,text => status.SetText(text));
            else DeskLabel(builder,Texts.T("Your clinic has no transfer slips here yet."),"doctor-night-ward-empty",40);
            if (!Has(Correspondence)) ExplainService(Correspondence);
            EndDeskTab();

            int pendingRecheck = Number("recheck-pending");
            bool hasCommunity = Has(Community);
            var communityOffers = new List<int>();
            BeginDeskTab("Referrals");
            if (pendingRecheck != 0)
                CommunityOffer(pendingRecheck,"Confirm tomorrow’s follow-up","doctor-night-recheck",true);
            if (hasCommunity)
            {
                int draw = Clinic.ClinicSession.ReferralSeed(day+1,store.runID);
                // Local clinics keep their factions stable while the case seed varies.
                int local = (int)((uint)draw % 4000) * 12;
                CommunityOffer(Clinic.ClinicSession.NewMedicalReferralSeed(local+8,4),
                    "Dock clinic · a worker hurt lifting freight","doctor-night-community-dock");
                CommunityOffer(Clinic.ClinicSession.NewMedicalReferralSeed(local,5),
                    "Canteen nurse · a worker with stomach pain","doctor-night-community-canteen");
                if (!StoreReputation.IsPerkUnlocked("REV_BLACKLISTED"))
                    CommunityOffer(Clinic.ClinicSession.RevolutionWoundSeed,
                        "Relief desk · a private wound check","doctor-night-community-relief");
            }
            else ExplainService(Community);
            if (communityOffers.Count > 0)
            {
                var referralIssue = DeskLabel(builder,"","doctor-night-community-state",42);
                refreshers.Add(() => SetDeskIssue(referralIssue,Number("community-seed") != 0 ?
                    "The desk is already holding a community referral for your clinic." :
                    communityOffers.Exists(seed => !CommunityReady(seed)) ? "Check gear and stock for disabled referrals." : null));
            }
            EndDeskTab();

            BeginDeskTab("Mutual aid");
            if (!Has(MutualAid)) ExplainService(MutualAid);
            else if (sponsor != null)
            {
                DeskLabel(builder,Texts.T("Night Desk relief fund · up to 550 Credits. Freight and Red Tag include the listed supply."),"doctor-night-sponsor-terms",52);
                SponsoredOffer(CriticalCatalog.FallenSupportRod,"Freight rescue · one Blood Bag",
                    "The crew will bring one sealed Blood Bag with the patient.","doctor-night-sponsor");
                SponsoredOffer(CriticalCatalog.RedTag,"Red Tag referral · one prefilled BroadGuard (99%)",
                    "The crew will bring one prefilled BroadGuard. You’ll need a fitted syringe tray.","doctor-night-sponsor-red-tag");
                SponsoredOffer(SponsoredChestPainOption,"Chest pain referral",
                    "I’ll send the chest pain referral to your clinic tomorrow.","doctor-night-sponsor-chest");
                var aidIssue = DeskLabel(builder,"","doctor-night-sponsor-state",38);
                refreshers.Add(() => SetDeskIssue(aidIssue,SharedSponsoredIssue() ??
                    (CanCareForSponsoredOffer(CriticalCatalog.FallenSupportRod) && CanCareForSponsoredOffer(CriticalCatalog.RedTag) &&
                        CanCareForSponsoredOffer(SponsoredChestPainOption) ?
                        null : "Check gear and stock for disabled referrals.")));
            }
            else DeskLabel(builder,Texts.T("I don’t have a sponsored slot your clinic can take tonight."),"doctor-night-sponsor-unavailable",48);
            EndDeskTab();
            builder.EndTabs();
            builder.AddSeparator(null,1);
            status = DeskLabel(builder,Texts.T("Move supplies from the right shelf to the counter, then open the trade tablet to pay."),"doctor-night-intro",96);
            Refresh();
            MarkDeskTabs(window,status);

            void BeginDeskTab(string title) => builder.BeginTab(Texts.T(title))
                .BeginPanel(height:242,alignment:TextAnchor.UpperLeft,padding:8,spacing:6);
            void EndDeskTab() => builder.End().End();

            void ExplainService(string id)
            {
                int card = Array.IndexOf(Cards,id);
                string format = (id == Community || id == Correspondence) && DoctorRack.Tier < 2 ?
                    "At Grade II, buy {0} in the Doctor section under Basic in Wild’s Network for {1} points." :
                    "Buy {0} in the Doctor section under Basic in Wild’s Network for {1} points.";
                DeskLabel(builder,String.Format(Texts.T(format),Texts.T(CardTitles[card]),DoctorReferralNetwork.QuotedCost(id,CardCosts[card])),
                    "doctor-night-service-"+id,48);
                if (id == MutualAid && MissingRequirement(id,store) is string requirement)
                    DeskLabel(builder,String.Format(Texts.T("Required next · {0}"),Texts.T(requirement)),
                        "doctor-night-service-mutual-requirement",36);
            }

            void SponsoredOffer(int chart,string label,string accepted,string id)
            {
                builder.AddButton(Texts.T(label),() =>
                {
                    if (!AtDesk(store,day)) return;
                    status.SetText(Texts.T(sponsor(store,day,chart) ? accepted :
                        "I don’t have a sponsored slot your clinic can take tonight."));
                    Refresh();
                },id);
                var button=builder.Last.SetPreferredSize(0,36).SetFlexible(1,0);
                refreshers.Add(() => button.SetInteractable(SharedSponsoredIssue() == null && CanCareForSponsoredOffer(chart)));
            }

            string SharedSponsoredIssue()
            {
                if (DoctorHost.OrderedDispatch != 0) return "There’s already a dispatch booking for your clinic.";
                if (!SponsoredSlotOpen || DeskClosed()) return "I don’t have a sponsored slot your clinic can take tonight.";
                return null;
            }

            bool CanCareForSponsoredOffer(int chart) => DoctorHost.CanCareForSponsored(SponsoredOfferSeed(store,day,chart));

            void CommunityOffer(int seed,string label,string id,bool recheck = false)
            {
                communityOffers.Add(seed);
                builder.AddButton(Texts.T(label),() =>
                {
                    if (!AtDesk(store,day) || Number("community-seed") != 0 || !CommunityReady(seed)) return;
                    Number("community-due",day+1);
                    Number("community-seed",seed);
                    if (recheck)
                    {
                        Number("community-recheck",1);
                        Number("recheck-pending",0);
                    }
                    status.SetText(Texts.T("I’ll keep their slip here until your clinic has room."));
                    Refresh();
                },id);
                var button = builder.Last;
                refreshers.Add(() => button.SetInteractable(Number("community-seed") == 0 && CommunityReady(seed)));
            }

            void RequestButton(ReserveFamily family,string label,string id)
            {
                builder.AddButton(Texts.T(label),() =>
                {
                    if (!AtDesk(store,day) || !CanRequest(family)) return;
                    Number("first-pickup",day+1);
                    Number("pickup-ready-on",0);
                    Number("pickup-nights-left",0);
                    Number("order",(int)family);
                    status.SetText(Texts.T(AwaitingBloodLicense ? "Your blood order is filed. Pickup starts at Grade III." :
                        "I'll hold one when the delivery comes in. You can pay when you collect it."));
                    Refresh();
                },id);
                var button = builder.Last;
                refreshers.Add(() => button.SetVisible(RequestedFamily == ReserveFamily.None)
                    .SetInteractable(!DeskClosed() && CanRequest(family)));
            }

            void ReserveRow()
            {
                builder.BeginRow(10);
                builder.AddImage((Sprite)null,44,44,"doctor-night-reserve-icon");
                var icon = builder.Last;
                var details = DeskLabel(builder,"","doctor-night-reserve-status",54);
                builder.End();
                var source = DeskLabel(builder,"","doctor-night-reserve-source",28);
                string quotedItem = null;
                int quotedPrice = -1;
                builder.AddButton(Texts.T("Pick up supplies"), () =>
                {
                    if (quotedItem == null) return;
                    string reply = CollectReserve(store,day,quotedItem,quotedPrice,out bool committed);
                    status.SetText(Texts.T(reply));
                    Refresh();
                    if (committed) ModHelper.PlaySound(DoctorMod.ModId,"doctor-exam-cloth");
                },"doctor-night-reserve-pickup");
                var buy = builder.Last;
                refreshers.Add(() =>
                {
                    quotedItem = ReservedSupply(day);
                    quotedPrice = Quote(quotedItem,icon);
                    string waiting = "The shelf is empty.";
                    if (DeskClosed()) waiting = "The desk is closed tonight. Your hold will keep.";
                    else if (AwaitingBloodLicense) waiting = "Your blood order is filed. Pickup starts at Grade III.";
                    else if (RequestedFamily != ReserveFamily.None)
                        waiting = day >= Number("first-pickup") && Number("pickup-ready-on") == 0 ?
                            "The delivery is late. Your two pickup nights start when it arrives." :
                            Number("pickup-ready-on") > 0 ? "I still have your slip. Come back when the stock is ready to collect." :
                                "Your request is on the list. I'll set it aside when the delivery comes in.";
                    else
                    {
                        int openings = Number("next-filled")-DoctorStory.Get("openings");
                        waiting = openings > 0 ? String.Format(Texts.T(openings == 1 ? "Next request after one more shop opening." :
                            "Next request after {0} more shop openings."),openings) :
                            "Choose one rare supply to hold. Pay when you pick it up.";
                    }
                    int left = Number("pickup-nights-left");
                    string format = left == 1 ?
                        "{0} · {1} Credits · last pickup night" : "{0} · {1} Credits · {2} pickup nights left";
                    details.SetText(quotedPrice < 0 ? Texts.T(waiting) :
                        String.Format(Texts.T(format),SupplyLabel(quotedItem),quotedPrice,left));
                    string origin = quotedItem == Restricted ?
                        "Ward allocation · sealed Grade IV pack" : "Dispensary hold · sealed clinic stock";
                    bool offered = quotedPrice >= 0;
                    string promised = ReserveItem(RequestedFamily);
                    source.SetText(offered ? Texts.T(origin) : promised == null ? "" : SupplyLabel(promised))
                        .SetVisible(offered || promised != null);
                    buy.SetVisible(offered).SetInteractable(offered);
                });
            }
        }

        private static (int cash, string locale, string text) displayedBalance;

        private static void RefreshDeskBalance(CustomUIWindow window)
        {
            var label = window.Get("doctor-night-wallet");
            var store = DoctorRack.ActiveStore;
            if (label == null || store == null) return;
            int cash = store.playerCash;
            string locale = Texts.Locale;
            if (displayedBalance.text == null || displayedBalance.cash != cash || displayedBalance.locale != locale)
            {
                string value = cash.ToString() + GeneralHelper.CreditIcon(false);
                displayedBalance = (cash,locale,String.Format(Texts.T("Funds {0}"),value));
            }
            if (label.GetText() != displayedBalance.text) label.SetText(displayedBalance.text);
        }

        private static void MarkDeskTabs(CustomUIWindow window,CustomUIElement status)
        {
            var sections = new (string title,string help)[] {
                ("Reserve","Hold one rare supply here. Buy routine supplies from the cabinet."),
                ("Ward","The ward keeps signed handoffs here. To receive a patient from a full ward, open Ward transfers at the empty bedside."),
                ("Referrals","Local clinics send these patients to your shop. Choose a referral here and meet the escort at your counter."),
                ("Mutual aid","Freight arrives with blood and Red Tag with prefilled BroadGuard. For chest pain, use your clinic’s equipment and supplies. The relief fund pays within its limit.")
            };
            var tabs = new List<(UnityEngine.UI.Button button, TextMeshProUGUI label, FontStyles normal)>();
            foreach (var button in window.root.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label == null) continue;
                foreach (var section in sections)
                {
                    if (label.text != Texts.T(section.title)) continue;
                    tabs.Add((button,label,label.fontStyle));
                    button.onClick.AddListener(() => {
                        MarkSelection();
                        status.SetText(Texts.T(section.help));
                    });
                    break;
                }
            }
            MarkSelection();

            void MarkSelection()
            {
                foreach (var tab in tabs)
                    tab.label.fontStyle = tab.button.interactable ? tab.normal : tab.normal | FontStyles.Bold | FontStyles.Underline;
            }
        }

        private static CustomUIElement DeskLabel(CustomUIBuilder builder,string text,string id,int height)
        {
            builder.AddLabel(text,id);
            return builder.Last.SetPreferredSize(0,height).SetFlexible(1,0);
        }

        internal static string ClerkStoryLine(bool intern, int slips)
        {
            if (DoctorHost.DeathStated && Number("silva-remembered") == 0)
            {
                Saved("silva-remembered", "1");
                return Texts.T(intern ?
                    "You're the last one Dr. Silva took on, aren't you. He looked in this tray for a second slip for years." :
                    "He used to stand where you're standing and ask what happened upstairs. All I could ever tell him was who signed for her. I've kept that slip's drawer for you.");
            }
            if (slips >= 2)
                return string.Format(Texts.T("That's {0} slips from your clinic in this tray."), slips);
            if (DoctorHost.LinRemembersSilva)
                return Texts.T("Dr. Silva was in last week. Stood right where you are and went through that whole stack of old slips.");
            if (slips == 1)
                return Texts.T("I can tell you who signed for a patient. How they’re doing is for the ward to confirm.");
            return Texts.T(intern ?
                "First time here? The stamp means the crew took the chart. The ward has another stamp for when they arrive." :
                "You know the stamps. Look in this tray first. The ward keeps its own records.");
        }

        private static void SetDeskIssue(CustomUIElement label,string reason)
        {
            label.SetText(Texts.T(reason) ?? "").SetTextColor(new Color(.90f,.77f,.57f,1f)).SetVisible(reason != null);
        }

        private static bool AtDesk(PlayerStore store,int day) => store == DoctorRack.ActiveStore &&
            StoreStation.Instance.dayCounter == day && ModHelper.GetCurrentAfterhourLocationId() == Location &&
            MapUIManager.Instance != null && !MapUIManager.Instance.IsInTransit && !DeskClosed();

        private static int Quote(string itemId,CustomUIElement preview = null)
        {
            preview?.SetVisible(false);
            var item = SpawnSupply(itemId);
            if (item == null) return -1;
            try
            {
                int price = PickupPrice(item);
                if (price >= 0 && preview != null && item is GameItemElement element && !String.IsNullOrEmpty(element.spritePath))
                {
                    Sprite sprite = element.ResolveSpriteByName(element.spritePath);
                    if (sprite != null) preview.SetSprite(sprite).SetVisible(true);
                }
                return price;
            }
            finally { GraphUtils.DestroyIfUnplaced(item,null); }
        }

        private static int PickupPrice(GameItem item)
        {
            int price = DoctorSupplies.UnitMarketPrice(item);
            if (item.identifier != Restricted) return price;
            if (item.unitValue > 0 || price > 0) return price > 0 ? price : -1;

            // This native pack has no trade value or medical price category in current builds.
            // Use the event-adjusted common pack as a base and charge half again for the restricted allocation.
            var common = SpawnSupply(CommonMedical);
            if (common == null) return -1;
            try
            {
                price = DoctorSupplies.UnitMarketPrice(common);
                return price > 0 ? (price*3+1)/2 : -1;
            }
            finally { GraphUtils.DestroyIfUnplaced(common,null); }
        }

        private static GameItem SpawnSupply(string itemId)
        {
            if (itemId == null) return null;
            var item = ModHelper.SpawnItem(itemId);
            if (item == null) return null;
            if (item.identifier != itemId)
            {
                GraphUtils.DestroyIfUnplaced(item,null);
                return null;
            }
            try
            {
                item.SetAmount(1);
                DoctorSupplies.PrepareSaleLot(item,DoctorRack.ActiveStore,Location,StoreStation.Instance.dayCounter);
                item.SyncModifiedState();
                return item;
            }
            catch
            {
                GraphUtils.DestroyIfUnplaced(item,null);
                throw;
            }
        }

        private static string CollectReserve(PlayerStore store,int day,string quotedItem,int quote,out bool committed)
        {
            committed = false;
            if (!AtDesk(store,day) || ReservedSupply(day) != quotedItem) return "That supply is no longer available.";
            var item = SpawnSupply(quotedItem);
            if (item == null) return "That supply is no longer available.";
            int cash = store.playerCash;
            int previousClaim = Number("order");
            int previousNext = Number("next-filled");
            int previousReady = Number("pickup-ready-on");
            int previousNights = Number("pickup-nights-left");
            GameItem mergedInto=null;
            int stackBefore=0;
            try
            {
                int price = PickupPrice(item);
                if (price < 0) return "That supply is no longer available.";
                if (quote != price) return "The price changed. Check the new quote before buying.";
                if (cash < price) return "You don’t have enough Credits for that supply.";
                if (!TryPlaceInTravelBag(item,ref mergedInto,ref stackBefore)) return "There’s no room in your bag or pockets.";
                ModHelper.AddCredit(-price,false);
                if (store.playerCash != cash-price) throw new InvalidOperationException("The native pickup debit did not post.");
                Number("next-filled",DoctorStory.Get("openings")+3);
                ClearReserve();
                committed = true;
                return "That’s in your bag. I’ve marked it paid.";
            }
            catch
            {
                store.playerCash = cash;
                Number("order",previousClaim);
                Number("next-filled",previousNext);
                Number("pickup-ready-on",previousReady);
                Number("pickup-nights-left",previousNights);
                return "The pickup didn’t go through. Try again when you’re ready.";
            }
            finally
            {
                if (!committed)
                {
                    if (mergedInto!=null && mergedInto.unitCount>stackBefore)
                    {
                        mergedInto.SetAmount(stackBefore);
                        mergedInto.SyncModifiedState();
                    }
                    else item.Destroy();
                }
            }
        }

        private static bool TryPlaceInTravelBag(GameItem item,ref GameItem mergedInto,ref int stackBefore)
        {
            var shop = EmporiumEntry.Instance;
            if (shop == null) return false;
            // Native MoveItemToAfterhours targets the ground grid. Place into a worn bag
            // or a pocket so taking one unit cannot leave it behind after a paid pickup.
            var backpack = shop.afterhourPocketSlotInvBackpack?.childItem;
            var slot = backpack?.TryFindOneValidInventorySlot(item);
            if (AcceptTravelSlot(item,slot,ref mergedInto,ref stackBefore)) return true;
            return AcceptTravelSlot(item,shop.afterhourPocketSlotInvLeft?.TryFindOneValidInventorySlot(item),ref mergedInto,ref stackBefore) ||
                AcceptTravelSlot(item,shop.afterhourPocketSlotInvRight?.TryFindOneValidInventorySlot(item),ref mergedInto,ref stackBefore);
        }

        private static bool AcceptTravelSlot(GameItem item,SlotMarker slot,ref GameItem mergedInto,ref int stackBefore)
        {
            if (slot == null || slot.numTransfer < 1) return false;
            var target=slot.targetItem;
            if (target!=null && (target.identifier!=item.identifier || target.parentInventory!=slot.inventory ||
                !GeneralHelper.IsItemOwned(target))) return false;
            ModHelper.SetItemOwnerShip(item,true);
            mergedInto=target;
            stackBefore=target?.unitCount ?? 0;
            int accepted=slot.TryAcceptOnce(1);
            bool placed=target!=null ? target.unitCount==stackBefore+1 :
                GeneralHelper.IsItemOwned(item) && item.parentInventory==slot.inventory;
            if (accepted==1 && placed) return true;
            if (accepted!=0 || item.parentInventory!=null || target!=null && target.unitCount!=stackBefore)
                throw new InvalidOperationException("The native travel slot did not confirm the purchased unit.");
            return false;
        }
    }
}
