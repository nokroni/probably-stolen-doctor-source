using System;
using System.Collections.Generic;
using HarmonyLib;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private StoreClient nativeMedicineBuyer;
        private Dialogue nativeMedicineAnchor, nativeMedicineLine, nativeMedicineContinuation, nativeSaleLine, nativeSaleTail;
        private Action<GameItem,int> nativeMedicineSale;
        private string nativeMedicineReply;
        private bool nativeMedicineSpoke, nativeMedicineOpeningSpoke, nativeMedicineQuoteSpoke, privateMedicineOffered;
        private int nativeCaregiverReturnDue;
        private (NegociationUIManager tablet,GameItem item,Dialogue[] nodes,bool hidden) nativeQuotePanel;
        private readonly HashSet<GameItem> discussedBackroomLots = new HashSet<GameItem>();
        private string pendingOxymorePortrait;
        private const string OxymoreFollowupDue = "clinic.oxymore-followup.due",
            OxymoreFollowupPortrait = "clinic.oxymore-followup.portrait",
            OxymoreFollowupDone = "clinic.oxymore-followup.done";
        private const string MarkedBackroomLot = "This foil says Spacer. It's the unlicensed stock. Have a look before you decide.",
            UnmarkedBackroomLot = "There's no maker's stamp on this unlicensed lot. Do you want to look at the other stock?";
        private const string CaregiverCounterReturn = "caregiver-counter",
            CaregiverReturnKey = "clinic.recall." + CaregiverCounterReturn,
            CaregiverPurchaseCompleted = ".purchase-completed",
            CaregiverPurchasedReturnLine = "I took what I bought home, Doc. I came on my own today to ask how to get an appointment at the station clinic.";
        internal const string OxymoreBloodBarter = "addictBarterBlood";

        private static string NativeMedicineOpening(string identity,bool alternate) => identity switch
        {
            "sickChildCaretaker" => alternate ? "My kid's still at home. Could you show me what you have?" :
                "My kid's at home. How much can I get with this?",
            "nurseMinor2" => alternate ? "The next shift's about to clock in. What can you let go of?" :
                "Doc, we've still got another shift to cover. How much can you spare?",
            "clinicNurse" => alternate ? "I'm restocking the ward. What have you got that you can spare?" :
                "I need to fill the ward cupboard. Keep whatever your own bed needs tonight.",
            "lowLevelDoctor" => alternate ? "I've got the collection money here. Show me what I can take back to the clinic." :
                "I can stretch the donation money if I know which lots are sound. What are you willing to put on the table?",
            "hospitalAdmin" => alternate ? "I've got the ward order right here. Put out whatever your clinic can spare." :
                "Set aside what you use here. I'll check the rest against our order.",
            "medical_shortage_client" => alternate ? "Everything upstairs costs a fortune today. What can I get for this much?" :
                "If you've got a few things, can we start with what I can afford?",
            OxymoreBloodBarter => alternate ? "I brought two blood bags. Are you still willing to trade them for a shot?" :
                "Just the injector, Doc. If the blood bags won't cover it, tell me now.",
            "desperateAddict" => alternate ? "How much for one shot, Doc? I've got to get back to work." :
                "Can we do this at the window, Doc? I've still got half a shift to cover.",
            "wornOutSpacer" => alternate ? "I've got one more shift to get through. What do you have?" :
                "I've got another shift before I can get any sleep. What's in stock?",
            "nurseProcurementCollect" => alternate ? "I'm picking up the ward's order. Did all the bags come in?" :
                "I've got room for the order on the ward cart. Did the bags come in?",
            _ => null
        };

        private static string MedicineQuoteQuestion(NativeMedicineProduct product,bool alternate) => product switch
        {
            NativeMedicineProduct.Wound => alternate ? "Can you give me a price for the wound supplies first?" :
                "I'll start with that for the first-aid kit. How much?",
            NativeMedicineProduct.Procurement => alternate ? "Let me see what that medical stock comes to on its own." :
                "How much for the medical stock on its own? I've got to keep track.",
            NativeMedicineProduct.Diagnostic => alternate ? "What's your price on the clinic kit?" :
                "Can you quote me for the clinic kit first?",
            NativeMedicineProduct.Exposure => alternate ? "What's the price on that one on its own?" :
                "How much for just that pack?",
            _ => alternate ? "How much am I looking at for just the medicine?" :
                "I'll start with the medicine. What's the price on that one?"
        };

        private static (string prompt,string question,string reply) FactionBuyerQuote(StoreClient buyer)
        {
            if (buyer.clientIntent != StoreClient.ClientIntent.BUY || !buyer.clientBuyingTagList.Contains("MEDICAL")) return default;
            return buyer.identifier switch
            {
                "cartelWoundedSoldier" when buyer.clientFaction == StoreReputation.FACTION_CARTEL =>
                    ("Keep it quiet that I got shot, Doc. This is all I've got. Let me see this lot.",
                    "Do you need this now, or are you stocking up?",
                    "Now. Don't call anyone over. Give me a price and I'll be out of here."),
                "aug_med" when buyer.isAug =>
                    ("Can I take a look at this lot first?",
                    "Is there a particular kind you need?",
                    "Medical supplies. I'll check the label. If it's what I need, we can talk price."),
                _ => default
            };
        }

        private static string ProcurementQuote(StoreClient buyer)
        {
            if (!buyer.clientBuyingTagList.Contains("MEDICAL")) return null;
            return buyer.identifier switch
            {
                "secRequisitionOfficer" when buyer.clientFaction == StoreReputation.FACTION_SECURITY =>
                    "I have to log the medical supplies. What's your price on this one, Doc?",
                "revolutionaryBuyer" when buyer.clientFaction == StoreReputation.FACTION_REVOLUTION =>
                    "This one's for the aid station. How much, Doc?",
                _ => null
            };
        }

        private static (string quote,string reply) MedicalStockBuyerLines(StoreClient buyer) => buyer.identifier switch
        {
            "criminalBuyerThief" when buyer.clientFaction == StoreReputation.FACTION_BLACK_MARKET =>
                ("Price this one separately, Doc. We can talk numbers right here.",
                    "I'll take this. No need to bring up the Upper Levels again."),
            "criminalBuyerMerc" when buyer.clientFaction == StoreReputation.FACTION_BLACK_MARKET =>
                ("I need this for the job too. How much, Doc?",
                    "I'll take it. One more thing sorted before I head out."),
            "lover" when buyer.clientFaction == StoreReputation.FACTION_LOWER_LEVEL =>
                ("I've got to find her. How much for this, Doc?",
                    "I'll bring it with me. It'll be there if I need it."),
            "lower_level_flexi_buyer" when buyer.clientFaction == StoreReputation.FACTION_LOWER_LEVEL =>
                ("Let me start with this one, Doc. How much on its own?",
                    "All right, I'll start with these. Thanks, Doc."),
            "pharmacist" when buyer.clientFaction == StoreReputation.FACTION_LOWER_LEVEL =>
                ("I'm stocking my pharmacy. What's your price on this lot, Doc?",
                    "This lot's going straight back to the pharmacy. Thanks, Doc."),
            _ => default
        };

        private static bool IsMedicalStockPurchase(StoreClient buyer,GameItem item) =>
            buyer.clientIntent == StoreClient.ClientIntent.BUY && buyer.clientBuyingTagList.Contains("MEDICAL") &&
            item.IsGameItemType("MEDICAL");

        private static bool MedicineOnlyOpening(StoreClient client)
        {
            if (client.clientIntent == StoreClient.ClientIntent.DIALOGUE)
                return client.identifier == "nurseProcurementCollect";
            return client.clientIntent == StoreClient.ClientIntent.BUY && NativeMedicineOpening(client.identifier,false) != null &&
                client.clientBuyingTagList.TrueForAll(tag=>tag == "MEDICAL") &&
                client.clientBuyingIdList.TrueForAll(id=>NativeMedicine.Categorize(id) != NativeMedicineProduct.Unknown);
        }

        private static string NativeVoiceKey(StoreClient client) => "clinic.native-medicine-voice." + client.identifier;

        private bool AlternateNativeMedicineVoice(StoreClient client)
        {
            int last = ModHelper.GetModDataInt(DoctorMod.ModId,NativeVoiceKey(client),0);
            if (last <= 0) return false;
            // This flag varies neutral wording. Factory IDs name roles, and only the
            // separate committed-sale follow-ups establish a returning person.
            bool alternate = (last & 1) != 0;
            return last / 2 == visitDay ? alternate : !alternate;
        }

        private void SaveNativeMedicineVoice(StoreClient client,bool alternate)
        {
            if (client == nativeMedicineBuyer && CanSpeakAtNativeCounter(client) && visitDay > 0)
                ModHelper.SetModDataInt(DoctorMod.ModId,NativeVoiceKey(client),visitDay * 2 + (alternate ? 1 : 0));
        }

        private static string NativeMedicineSaleReply(string buyer,NativeMedicineProduct product)
        {
            if (product == NativeMedicineProduct.Private) return "Thanks, Doc. I'll put it in my bag.";
            return buyer switch
            {
                "sickChildCaretaker" => "I'll take this home. If they get worse, I'll bring them down.",
                "nurseMinor2" or "clinicNurse" or "lowLevelDoctor" => "Thanks. I'll get these back before the next shift.",
                "hospitalAdmin" => "I'll log that lot with the order. Thanks, Doctor.",
                "cartelWoundedSoldier" or "woundedMan" => "That'll do. I'll carry it myself, thanks.",
                "secRequisitionOfficer" => "I'll sign these out when I get back to the station.",
                "revolutionaryBuyer" or "revSupplyBuyerTrailer" => "I'll put these on the clinic cart. Someone there could use them tonight.",
                "addictBarter" or "addictGeneralBarter" or "addictBarterBlood" => "Thanks for making the trade, Doc.",
                "desperateAddict" => "Thanks. I'll take it and get out of your way.",
                "spacerMedical" or "sickLowers" or "scavWaterMinor" => "Right. I'll take this with me. Thanks, Doc.",
                _ => product == NativeMedicineProduct.Procurement ? "Thanks. This should help fill the cupboard." :
                    product == NativeMedicineProduct.Wound ? "That's one less stop. Thanks for the supplies, Doc." :
                    product == NativeMedicineProduct.Diagnostic ? "I'll check the kit when I get back. Thanks." :
                    "Thanks for finding that, Doc."
            };
        }

        private void CloseNativeMedicineCounter()
        {
            var dialog = DialogUIManager.Instance;
            var line = dialog?.currentDialog;
            if (IsNativeQuoteLine(line))
            {
                dialog.HideChoiceBubble();
                dialog.InterruptDialog();
            }
            RestoreNativeQuotePanel();
            SaveNativeMedicineFollowup();
            if (nativeMedicineBuyer != null) nativeMedicineBuyer.onItemBought -= nativeMedicineSale;
            if (nativeMedicineAnchor != null && nativeMedicineAnchor.nextDialogue == nativeMedicineLine)
                nativeMedicineAnchor.nextDialogue = nativeMedicineContinuation;
            if (nativeMedicineBuyer != null && nativeSaleLine != null && nativeMedicineBuyer.allDoneDialogue == nativeSaleLine)
                nativeMedicineBuyer.allDoneDialogue = nativeSaleTail;
            if (DoctorNativeBarter.Active == this) DoctorNativeBarter.Active = null;
            nativeMedicineBuyer = null;
            nativeMedicineAnchor = nativeMedicineLine = nativeMedicineContinuation = nativeSaleLine = nativeSaleTail = null;
            nativeMedicineSale = null;
            nativeMedicineReply = null;
            nativeCaregiverReturnDue = 0;
            discussedBackroomLots.Clear();
            nativeMedicineSpoke = nativeMedicineOpeningSpoke = nativeMedicineQuoteSpoke = privateMedicineOffered = false;
        }

        private static bool OxymoreFollowupBuyer(string id) =>
            id is "desperateAddict" or "addictBarterBlood" or "addictBarter" or "addictGeneralBarter";

        private void RecordNativeMedicineSale(StoreClient client,GameItem item)
        {
            if (item == null || client == null || client != nativeMedicineBuyer ||
                client != doctorStore?.currentClientInstance?.GetClientBlueprint()) return;
            if (item.identifier == NativeMedicine.Oxymore && OxymoreFollowupBuyer(client.identifier))
                pendingOxymorePortrait = client.spriteName ?? "";
            var product = NativeMedicine.Categorize(item.identifier);
            if (nativeCaregiverReturnDue > 0 && product is not (NativeMedicineProduct.Unknown or NativeMedicineProduct.Private) &&
                CanSpeakAtNativeCounter(client) && ModHelper.GetModDataInt(DoctorMod.ModId,CaregiverReturnKey,0) == nativeCaregiverReturnDue)
            {
                string record = CaregiverReturnKey + "." + nativeCaregiverReturnDue;
                if (ModHelper.GetModData(DoctorMod.ModId,record+".source","") == NativeVoiceKey(client) + "." + visitDay)
                    ModHelper.SetModDataBool(DoctorMod.ModId,record+CaregiverPurchaseCompleted,true);
            }
            if (product == NativeMedicineProduct.Unknown || nativeMedicineSpoke) return;
            var stockBuyer = MedicalStockBuyerLines(client);
            if (stockBuyer.reply != null && !IsMedicalStockPurchase(client,item)) return;
            // Only scripted buyers and explicit consultations get an extra closing line.
            // Record committed follow-ups even when the native farewell stays intact.
            if (stockBuyer.reply == null && !MedicineOnlyOpening(client) && !nativeMedicineQuoteSpoke &&
                !privateMedicineOffered && !OxymoreFollowupBuyer(client.identifier) &&
                client.identifier != "nurseMinor2" && item.identifier != NativeMedicine.UnlicensedPhagimycin) return;
            nativeMedicineReply = item.identifier switch
            {
                NativeMedicine.UnlicensedPhagimycin => "It's the unlicensed pack, right? I'll keep the foil.",
                NativeMedicine.SmellingSalts => "Thanks, Doc. I'll keep these with the first-aid kit.",
                _ when product != NativeMedicineProduct.Private && stockBuyer.reply != null => stockBuyer.reply,
                _ => NativeMedicineSaleReply(client.identifier,product)
            };
            // The native all-done graph may dismiss the customer before a later idle frame.
            // Preserve that graph and its end action behind the exact-item acknowledgement.
            if (nativeSaleLine == null)
            {
                nativeSaleLine = new Dialogue();
                nativeSaleTail = client.allDoneDialogue;
                nativeSaleLine.nextDialogue = nativeSaleTail ?? StoreClientDialogList.CreateDefaultAllDoneDialog(client.displayName);
                nativeSaleLine.priority = nativeSaleLine.nextDialogue.priority;
                if (client.identifier == "nurseMinor2") AddNurseWardReply(client, nativeSaleLine);
                nativeSaleLine.SetEndAction(() =>
                {
                    if (nativeMedicineBuyer != client) return;
                    nativeMedicineSpoke = true;
                    nativeMedicineReply = null;
                });
                client.allDoneDialogue = nativeSaleLine;
            }
            nativeSaleLine.SetText(client.displayName,Texts.T(nativeMedicineReply));
        }

        internal void ObserveAcceptedNativeBarter(PlayerStore store,List<GameItem> items)
        {
            var buyer = nativeMedicineBuyer;
            if (doctorStore != store || buyer?.barterOffer == null || items == null) return;
            foreach (var item in items) RecordNativeMedicineSale(buyer,item);
        }

        private void SaveNativeMedicineFollowup()
        {
            if (pendingOxymorePortrait == null) return;
            if (doctorStore == PlayerStore.Instance && visitDay > 0 &&
                ModHelper.GetModDataInt(DoctorMod.ModId,OxymoreFollowupDue,0) == 0)
            {
                ModHelper.SetModData(DoctorMod.ModId,OxymoreFollowupPortrait,pendingOxymorePortrait);
                ModHelper.SetModDataInt(DoctorMod.ModId,OxymoreFollowupDue,visitDay+2);
            }
            pendingOxymorePortrait = null;
        }

        private int DueNativeMedicineFollowup(int draw)
        {
            int due = ModHelper.GetModDataInt(DoctorMod.ModId,OxymoreFollowupDue,0);
            if (due == 0 || visitDay < due || ModHelper.GetModDataBool(DoctorMod.ModId,OxymoreFollowupDone,false)) return 0;
            int seed = CriticalCatalog.BoughtOxymoreSeed(draw);
            return DoctorRack.ReadyForReferral(seed,referralTier) ? seed : 0;
        }

        private static void CloseNativeMedicineFollowup()
        {
            ModHelper.SetModDataBool(DoctorMod.ModId,OxymoreFollowupDone,true);
        }

        private bool IsActiveNativeMedicineLot(GameItem item) => item != null &&
            doctorStore.currentNegociatedItem == item &&
            item.unitCount > 0 && GeneralHelper.IsItemOwned(item) &&
            EmporiumEntry.Instance?.backInvinvElement?.childItems.Contains(item) == true && doctorStore.CanSellThisItem(item,false);

        private bool CanContinueNativeQuote(GameItem item) =>
            nativeMedicineBuyer != null && !nativeMedicineBuyer.isBusinessComplete && nativeMedicineReply == null && !nativeMedicineSpoke &&
            CanSpeakAtNativeCounter(nativeMedicineBuyer) && IsActiveNativeMedicineLot(item);

        private static bool NativeTradePanelBusy(NegociationUIManager tablet) => NegociationUIManager.IsTradeLocked() ||
            BargainUIManager.Instance?.IsOpen == true ||
            tablet.uiObject?.GetComponent<NegotiationTabletFrame>()?.confirmRoot?.activeSelf == true;

        private bool IsNativeQuoteLine(Dialogue line) => line != null && nativeQuotePanel.nodes != null &&
            Array.IndexOf(nativeQuotePanel.nodes,line) >= 0;

        private void UpdateNativeQuotePanel(DialogUIManager dialog)
        {
            var tablet = NegociationUIManager.Instance;
            if (tablet == null || dialog == null || dialog.HasPausedConversation) return;
            if (nativeQuotePanel.tablet != tablet) return;
            var line = dialog.currentDialog;
            if (IsNativeQuoteLine(line))
            {
                if (tablet.IsOpen && !NativeTradePanelBusy(tablet) && BargainUIManager.Instance != null &&
                    CanContinueNativeQuote(nativeQuotePanel.item))
                {
                    // Only hide the window. The game's weighted lot and selected price stay in the negotiation manager.
                    tablet.CloseUI();
                    nativeQuotePanel.hidden = true;
                }
            }
            else if (line == null)
                RestoreNativeQuotePanel();
        }

        private void RestoreNativeQuotePanel()
        {
            var closing = nativeQuotePanel;
            nativeQuotePanel = default;
            if (closing.hidden && closing.tablet != null && closing.tablet == NegociationUIManager.Instance &&
                !closing.tablet.IsOpen && !NativeTradePanelBusy(closing.tablet) &&
                CanContinueNativeQuote(closing.item))
                closing.tablet.OpenUI();
        }

        private bool DiscussMedicalQuote(DialogUIManager dialog)
        {
            var buyer = nativeMedicineBuyer;
            var item = doctorStore.currentNegociatedItem;
            // Both sides of a mixed trade share the negotiation UI. The exact owned lot
            // and the native acceptance rules establish the outgoing leg. Wait for
            // native arrival to release the bell before adding optional chatter.
            if (nativeMedicineReply != null || nativeMedicineSpoke || !buyer.isMainDialogueStarted || buyer.isBusinessComplete ||
                doctorStore.lockNextBellFlag > 0 ||
                buyer.clientIntent is not (StoreClient.ClientIntent.BUY or StoreClient.ClientIntent.SELLNBUY) ||
                item == null || !CanSpeakAtNativeCounter(buyer)) return false;

            var product = NativeMedicine.Categorize(item.identifier);
            if (product == NativeMedicineProduct.Unknown) return false;
            var stockBuyer = MedicalStockBuyerLines(buyer);
            if (stockBuyer.quote != null && !IsMedicalStockPurchase(buyer,item)) return false;

            string speaker = buyer.displayName, line;
            (string prompt,string question,string reply) factionQuote = default;
            string procurement = null;
            bool provenance = item.identifier == NativeMedicine.UnlicensedPhagimycin && DoctorRack.Tier >= 2;
            bool privateSale = product == NativeMedicineProduct.Private;
            bool alternate = AlternateNativeMedicineVoice(buyer);
            bool caregiver = !provenance && !privateSale && buyer.identifier == "sickChildCaretaker" &&
                !nativeMedicineQuoteSpoke && ModHelper.GetModDataInt(DoctorMod.ModId,CaregiverReturnKey,0) == 0;
            if (provenance)
            {
                if (discussedBackroomLots.Contains(item)) return false;
                bool spacer = item.IsTag("manufacturer") && item.GetTagReadonly("manufacturer").GetString() == "spacer";
                speaker = "PLAYER";
                line = spacer ? MarkedBackroomLot : UnmarkedBackroomLot;
            }
            else if (privateSale)
            {
                if (privateMedicineOffered) return false;
                line = alternate ? "Can you hide the label?" : "Plain bag, no label?";
            }
            else if (caregiver)
                line = "If I need to talk this through again, can I come back on my own?";
            else
            {
                // Ordinary trade chatter plays once. The exact-item lines above track their own eligibility.
                if (nativeMedicineQuoteSpoke || nativeMedicineOpeningSpoke) return false;
                factionQuote = FactionBuyerQuote(buyer);
                procurement = ProcurementQuote(buyer);
                line = factionQuote.prompt ?? procurement ?? stockBuyer.quote ?? MedicineQuoteQuestion(product,alternate);
            }

            if (!IsActiveNativeMedicineLot(item)) return false;
            bool clearTablet = caregiver || factionQuote.prompt != null || procurement != null;
            var tablet = NegociationUIManager.Instance;
            if ((clearTablet || !privateSale && !provenance && stockBuyer.quote != null) &&
                (dialog.HasPausedConversation || tablet != null && NativeTradePanelBusy(tablet))) return false;
            var prompt = new Dialogue().SetText(speaker,Texts.T(line));
            var nodes = caregiver ? OfferCaregiverCounterReturn(prompt,buyer,item) :
                factionQuote.prompt != null ? OfferFactionBuyerQuote(prompt,buyer,item,factionQuote.question,factionQuote.reply) : null;
            if (!dialog.StartDialogue(prompt,false)) return false;
            if (clearTablet && tablet != null)
            {
                nativeQuotePanel = (tablet,item,nodes ?? new[]{prompt},false);
                UpdateNativeQuotePanel(dialog);
            }
            nativeMedicineQuoteSpoke = true;
            if (provenance) discussedBackroomLots.Add(item);
            if (privateSale) privateMedicineOffered = true;
            SaveNativeMedicineVoice(buyer,alternate);
            return true;
        }

        private Dialogue[] OfferFactionBuyerQuote(Dialogue prompt,StoreClient buyer,GameItem item,string question,string reply)
        {
            int generation = visitGeneration;
            string label = Texts.T(question);
            var branch = new Dialogue().SetText("PLAYER",label);
            var answer = branch.NextDialogue().SetText(buyer.displayName,Texts.T(reply));
            prompt.AddChoice(DirectoryMaster.Item("yes",true),label,"",branch,null,() =>
                generation == visitGeneration && nativeMedicineBuyer == buyer && CanContinueNativeQuote(item));
            string tradeLabel = Texts.T("Let's talk price on this lot.");
            var trade = new Dialogue().SetText("PLAYER",tradeLabel);
            prompt.AddChoice(DirectoryMaster.Item("yes",true),tradeLabel,"",trade,null);
            return new[]{prompt,branch,answer,trade};
        }

        private Dialogue[] OfferCaregiverCounterReturn(Dialogue prompt,StoreClient buyer,GameItem item)
        {
            int generation = visitGeneration;
            bool Current() => generation == visitGeneration && buyer == nativeMedicineBuyer &&
                CanContinueNativeQuote(item) &&
                (NegociationUIManager.Instance is not NegociationUIManager tablet || !NativeTradePanelBusy(tablet)) &&
                ModHelper.GetModDataInt(DoctorMod.ModId,CaregiverReturnKey,0) == 0;
            string book = Texts.T("Come by next shift and we can talk.");
            var bookReply = new Dialogue().SetText("PLAYER",book);
            prompt.AddChoice(DirectoryMaster.Item("yes",true),book,"",bookReply,() =>
            {
                if (!Current()) return;
                ScheduleDispatchReply(CaregiverCounterReturn,1,
                    "I dropped by like we agreed. My kid's still at home. I'll ask the station clinic when they can see them.",
                    buyer.spriteName ?? "","",NativeVoiceKey(buyer) + "." + visitDay);
                nativeCaregiverReturnDue = ModHelper.GetModDataInt(DoctorMod.ModId,CaregiverReturnKey,0);
            },Current);
            string shop = Texts.T("Let's stick to the purchase today.");
            var shopReply = new Dialogue().SetText("PLAYER",shop);
            prompt.AddChoice(DirectoryMaster.Item("yes",true),shop,"",shopReply,null);
            return new[]{prompt,bookReply,shopReply};
        }

        private void AttachNativeMedicineOpening(StoreClient client)
        {
            if (!MedicineOnlyOpening(client) || client.mainDialogue == null) return;
            var tail = client.mainDialogue;
            var visited = new HashSet<Dialogue>();
            while (tail.nextDialogue != null && !tail.HasChoices() && visited.Add(tail)) tail = tail.nextDialogue;
            if (tail.HasChoices() || tail.nextDialogue != null || tail.isEndActionExecuted) return;
            InsertNativeMedicineOpening(client,tail);
        }

        private void InsertNativeMedicineOpening(StoreClient client,Dialogue anchor)
        {
            bool alternate = AlternateNativeMedicineVoice(client);
            nativeMedicineAnchor = anchor;
            nativeMedicineContinuation = anchor.nextDialogue;
            nativeMedicineLine = new Dialogue().SetText(client.displayName,Texts.T(NativeMedicineOpening(client.identifier,alternate)))
                .SetStartAction(() =>
                {
                    if (client != nativeMedicineBuyer) return;
                    nativeMedicineOpeningSpoke = true;
                    SaveNativeMedicineVoice(client,alternate);
                });
            nativeMedicineLine.priority = anchor.priority;
            nativeMedicineLine.nextDialogue = nativeMedicineContinuation;
            anchor.nextDialogue = nativeMedicineLine;
        }

        internal void IntroduceOxymoreBloodBarter(StoreClient client)
        {
            if (client.identifier != OxymoreBloodBarter || client.clientIntent != StoreClient.ClientIntent.BARTER ||
                client.barterOffer == null || !String.IsNullOrEmpty(client.sourceModId) || client.isMainDialogueStarted ||
                !CanSpeakAtNativeCounter(client) || (client == nativeMedicineBuyer && nativeMedicineLine != null)) return;
            // The third native line opens the exchange on completion. Put the extra line before it.
            var anchor = FindMedicineSeam(client.mainDialogue,"dialog_barter_addict_blood_2","dialog_barter_addict_blood_3");
            if (anchor == null || anchor.nextDialogue.isEndActionExecuted) return;
            TrackNativeMedicineBuyer(client);
            InsertNativeMedicineOpening(client,anchor);
        }

        private void TrackNativeMedicineBuyer(StoreClient client)
        {
            if (client == nativeMedicineBuyer) return;
            CloseNativeMedicineCounter();
            if (client == null || !String.IsNullOrEmpty(client.sourceModId) || NamedMedicineVisit(client.identifier) ||
                client.clientIntent != StoreClient.ClientIntent.BUY && client.clientIntent != StoreClient.ClientIntent.SELLNBUY &&
                client.identifier != "nurseProcurementCollect" && client.identifier != OxymoreBloodBarter &&
                client.identifier != "addictBarter" && client.identifier != "addictGeneralBarter") return;
            nativeMedicineBuyer = client;
            DoctorNativeBarter.Active = this;
            // Native PlayerStore.SellItem calls onItemBought on the visitor. Their selling callback
            // is the opposite leg of a mixed trade, and cannot acknowledge a medicine purchase.
            nativeMedicineSale = (item,price) => RecordNativeMedicineSale(client,item);
            client.onItemBought += nativeMedicineSale;
            AttachNativeMedicineOpening(client);
        }

        private void ObserveNativeMedicineCounter()
        {
            SaveNativeMedicineFollowup();
            TrackNativeMedicineBuyer(doctorStore?.currentClientInstance?.GetClientBlueprint());
            if (nativeMedicineBuyer == null || StoryAtCounter() || bedside != null && bedside.Visible) return;
            var dialog = DialogUIManager.Instance;
            UpdateNativeQuotePanel(dialog);
            if (dialog == null || dialog.currentDialog != null) return;
            if (DiscussMedicalQuote(dialog) || nativeMedicineReply == null || nativeMedicineSpoke) return;
            var reply = nativeMedicineReply;
            nativeMedicineReply = null;
            nativeMedicineSpoke = true;
            if (nativeSaleLine != null && nativeMedicineBuyer.allDoneDialogue == nativeSaleLine)
                nativeMedicineBuyer.allDoneDialogue = nativeSaleTail;
            dialog.StartDialogue(new Dialogue().SetText(nativeMedicineBuyer.displayName,Texts.T(reply)),true);
        }
    }

    [HarmonyPatch(typeof(StoreClient),nameof(StoreClient.IsClientBuyingThisItem),new[]{typeof(GameItem),typeof(bool)})]
    internal static class DoctorMedicalEquipmentPurchase
    {
        [HarmonyPostfix]
        internal static void KeepPersonalMedicineRequests(StoreClient __instance,GameItem __0,ref bool __result)
        {
            if (__result && string.IsNullOrEmpty(__instance.sourceModId) &&
                __instance.identifier is ("sickChildCaretaker" or "cartelWoundedSoldier") &&
                DoctorEquipmentTags.IsDoctorEquipment(__0) && !__instance.clientBuyingIdList.Contains(__0.identifier))
                __result = false;
        }
    }

    [HarmonyPatch(typeof(StoreClient),"StartMainDialogue")]
    internal static class DoctorOxymoreBarterOpening
    {
        [HarmonyPrefix]
        internal static void BeforeNativeOpening(StoreClient __instance) =>
            DoctorNamedMedicineDialogue.Active?.IntroduceOxymoreBloodBarter(__instance);
    }

    [HarmonyPatch(typeof(StoreClientListBarter),nameof(StoreClientListBarter.CreateAddictBlood))]
    internal static class DoctorOxymoreBarterTitle
    {
        [HarmonyPostfix]
        internal static void Localize(StoreClient __result)
        {
            const string nativeTitle = "Barter for a OxyMore Injector";
            if (__result?.identifier == DoctorHost.OxymoreBloodBarter && __result.barterOffer?.barterTextBody == nativeTitle)
                __result.barterOffer.barterTextBody = Texts.T(nativeTitle);
        }
    }

    [HarmonyPatch(typeof(PlayerStore),"OnItemsSold")]
    internal static class DoctorNativeBarter
    {
        internal static DoctorHost Active;

        // Native barter commits a list of the items that passed its own conditions.
        // It does not call StoreClient.OnItemBought for those items.
        [HarmonyPostfix]
        internal static void RecordBarter(PlayerStore __instance,List<GameItem> __0) =>
            Active?.ObserveAcceptedNativeBarter(__instance,__0);
    }
}
