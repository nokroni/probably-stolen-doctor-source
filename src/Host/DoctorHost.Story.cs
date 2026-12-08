using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private StoreClient storyClient;
        private StoryVisit storyVisit;
        private Dialogue nativeStoryTail, nativeStoryPrompt;
        private Action storyAction, storyDismiss;
        private GameItem sponsoredBag;
        private bool storyInBed, storySettled, storyAdvanced;
        private bool storyCoveringRelief;
        private const int WoundedManBudget = 100;
        private int offeredStorySeed, offeredStoryTier;
        private const string SpacerId = "spacerMedical";
        private const string SpacerAdmissions = "spacer-admissions";
        private StoreClient offeredSpacer;
        private int? seedBeforeSpacer;
        private int tierBeforeSpacer, spacerVisitNumber;
        private bool StoryAtCounter()
        { return storyClient != null && doctorStore?.currentClientInstance?.GetClientBlueprint() == storyClient; }

        private bool IsTradeVisit { get { return nativeStoryTail != null; } }
        private bool StoryVisitStaysLocal =>
            storyVisit == StoryVisit.WoundedMan || storyVisit == StoryVisit.SickLowerCitizen || storyVisit == StoryVisit.InjuredSpacer;
        private static bool SpacerFollowupPending => DoctorStory.Get("pending") == (int)StoryVisit.InjuredSpacer ||
            DoctorStory.Get("reply-visit") == (int)StoryVisit.InjuredSpacer;
        private bool SpacerDeferredToday => DoctorStory.Get("spacer-deferred-day") == visitDay;
        private static string StoryReceiptKey(StoryVisit visit,int day) =>
            "receipt." + day + (visit == StoryVisit.InjuredSpacer ? ".spacer." + DoctorStory.Get(SpacerAdmissions) : "");
        private bool StoryCurrent(StoreClient client, int generation)
        { return client != null && client == storyClient && visitGeneration == generation && StoryAtCounter() &&
            doctorStore == PlayerStore.Instance && StoreStation.Instance.dayCounter == visitDay; }

        private void ClearStory()
        {
            var old = storyClient;
            if (old != null)
            {
                old.OnDismiss -= storyDismiss;
                if (!IsTradeVisit)
                {
                    old.OnArrival = null;
                    doctorStore?.storeClientManager?.clientStack.Remove(old);
                }
            }
            if (nativeStoryTail != null && nativeStoryTail.nextDialogue == nativeStoryPrompt)
                nativeStoryTail.nextDialogue = null;
            DoctorSupplies.ReturnStoryBag(sponsoredBag);
            sponsoredBag = null;
            storyClient = null;
            nativeStoryTail = nativeStoryPrompt = null;
            storyAction = storyDismiss = null;
            storyVisit = StoryVisit.None;
            storyInBed = storySettled = storyAdvanced = storyCoveringRelief = false;
            if (seedBeforeSpacer.HasValue)
            {
                caseSeed = seedBeforeSpacer.Value;
                referralTier = tierBeforeSpacer;
                seedBeforeSpacer = null;
            }
        }
        private int StorySeed(StoryVisit visit)
        {
            if (visit == StoryVisit.SickScavenger) return ClinicSession.SickScavengerSeed;
            if (visit == StoryVisit.SickLowerCitizen) return ClinicSession.SickLowerCitizenSeed;
            int seed = ClinicSession.ReferralSeed(visitDay,doctorStore.runID);
            if (visit == StoryVisit.InjuredSpacer) return ClinicSession.NewMedicalReferralSeed(seed,4);
            int trauma = CriticalCatalog.Seed(seed,21);
            int infection = ClinicSession.NewMedicalReferralSeed(seed,3);
            if (visit==StoryVisit.Ranch && DoctorRack.Tier>=3)
            {
                int ranch=CriticalCatalog.Seed(seed,(seed&1)==0 ? CriticalCatalog.RanchLocal : CriticalCatalog.RanchRelapse);
                if (DoctorRack.ReadyForReferral(ranch,DoctorRack.Tier)) return ranch;
            }
            if ((visit == StoryVisit.LunWorker || visit == StoryVisit.ReliefTwo) && DoctorRack.Tier >= 3 &&
                DoctorRack.ReadyForReferral(trauma,DoctorRack.Tier)) return trauma;
            if ((visit == StoryVisit.Eleanor || visit == StoryVisit.Serpico || visit == StoryVisit.Ranch) && DoctorRack.Tier >= 2 &&
                DoctorRack.ReadyForReferral(infection,DoctorRack.Tier)) return infection;
            if (visit == StoryVisit.Fish) return ClinicSession.GrateSeed(seed);
            return 93;
        }
        private string StoryHistory { get {
            if (storyVisit == StoryVisit.CharityFollowup) return ReliefRecheckHistory;
            if (storyVisit == StoryVisit.Fish && ClinicSession.IsGrateSeed(offeredStorySeed)) return ClinicSession.GrateHistory;
            if (storyVisit == StoryVisit.Ranch && CriticalCatalog.IndexForSeed(offeredStorySeed)>=CriticalCatalog.RanchLocal)
                return ClinicSession.ReferralHistory(offeredStorySeed);
            if (storyVisit == StoryVisit.Contract && DoctorStory.Get("sponsored") == 2)
                return "A neighbor gave us your address. This isn’t a faction job. The cut is on the right forearm.";
            return DoctorStory.History(storyVisit,storyAdvanced);
        } }
        private int OfferedSeed(StoryVisit visit)
        {
            if (DoctorStory.Get("pending")== (int)visit) return DoctorStory.Get("pending-seed");
            string key="offer."+visit+"."+visitDay;
            int seed=DoctorStory.Get(key);
            if (seed==0) { seed=StorySeed(visit); DoctorStory.Set(key,seed); }
            return seed;
        }
        private bool StoryIntakeOpen => FirstClinicShift || PlateOpen ||
            (storyVisit != StoryVisit.None && DoctorStory.Get("pending") == (int)storyVisit);

        private bool StoryBedReady()
        {
            return StoryIntakeOpen && (bedside == null || !bedside.HasDayOneVisit && !bedside.HasSilvaVisit) &&
                DoctorRack.InStock(DoctorKit.Rack) && (!NeedsStoryDressing(storyVisit) ||
                    StoryDressed(storyVisit) || DoctorSupplies.WoundProductRecorded(EncounterId,BodyPart.RightForearm) ||
                    DoctorSupplies.CanFinishBandage(EncounterId,BodyPart.RightForearm,storyVisit==StoryVisit.WoundedLun)) &&
                (DoctorStory.NativeBuyerNameKey(storyVisit) == null || DoctorRack.ReadyForReferral(offeredStorySeed,offeredStoryTier));
        }
        private static bool NeedsStoryDressing(StoryVisit visit) => visit == StoryVisit.WoundedLun || visit == StoryVisit.WoundedMan;
        private static bool StoryDressed(StoryVisit visit) => NeedsStoryDressing(visit) &&
            DoctorStory.Get(visit == StoryVisit.WoundedMan ? "wounded-man-dressed" : "lun-dressed") > 0;
        private static void StoryChoice(Dialogue dialogue,string label,Action action,Func<bool> enabled=null)
        {
            string caption = Texts.T(label);
            dialogue.AddChoice(DirectoryMaster.Item("yes",true),caption,"",
                new Dialogue().SetText("PLAYER",caption),action,enabled);
        }

        private static StoreClient NativeStoryClient(StoreClientManager manager,StoreClient current,string id)
        {
            bool Native(StoreClient client) => client != null && client.identifier == id && string.IsNullOrEmpty(client.sourceModId);
            return Native(current) ? current : manager.clientStack.Find(Native);
        }
        private static StoryVisit NativeBuyerVisit(StoreClient client)
        {
            if (client == null || !string.IsNullOrEmpty(client.sourceModId) || client.clientIntent != StoreClient.ClientIntent.BUY)
                return StoryVisit.None;
            switch (client.identifier)
            {
                case "scavWaterMinor": return StoryVisit.SickScavenger;
                case "sickLowers": return StoryVisit.SickLowerCitizen;
                case "woundedMan": return StoryVisit.WoundedMan;
                default: return StoryVisit.None;
            }
        }
        private StoreClient NativeBuyerAtWindow(StoreClientManager manager, StoreClient current, StoryVisit pending)
        {
            if (FirstClinicShift || !PlateOpen ||
                pending == StoryVisit.None && DoctorStory.Get("served-day") == visitDay) return null;
            bool Eligible(StoreClient client)
            {
                var visit = NativeBuyerVisit(client);
                if (visit == StoryVisit.None || DoctorStory.Get(DoctorStory.Outcome(visit)) != 0) return false;
                if (pending != StoryVisit.None)
                    return pending == visit && client.spriteName == ModHelper.GetModData(DoctorMod.ModId,DoctorStory.Prefix+"portrait."+visit,"");
                if (visit == StoryVisit.WoundedMan)
                    return DoctorRack.InStock(DoctorKit.Rack) && DoctorSupplies.StoryDressingReady;
                return visit != StoryVisit.SickLowerCitizen || DoctorRack.ReadyForReferral(ClinicSession.SickLowerCitizenSeed,DoctorRack.Tier);
            }
            return Eligible(current) ? current : manager.clientStack.Find(Eligible);
        }
        private bool StoryPrecedesDispatch(StoreClientManager manager)
        {
            var current = doctorStore.currentClientInstance?.GetClientBlueprint();
            var pending = (StoryVisit)DoctorStory.Get("pending");
            return DoctorStory.Get("reply-visit") > 0 || pending != StoryVisit.None &&
                (pending != StoryVisit.InjuredSpacer || !SpacerDeferredToday) || DoctorStory.Get("slot-day") == visitDay ||
                (DoctorStory.Get("served-day") != visitDay &&
                    (DoctorStory.Get(DoctorStory.Outcome(StoryVisit.WoundedLun)) == 0 && NativeStoryClient(manager,current,"officerLunShot") != null ||
                     NativeBuyerAtWindow(manager,current,StoryVisit.None) != null));
        }
        private bool AttachNativeStory(StoreClientManager manager,StoreClient client,StoryVisit visit,string invitation)
        {
            Dialogue tail = client.mainDialogue;
            if (tail == null) return false;
            while (tail.nextDialogue != null) tail = tail.nextDialogue;
            if (tail.HasChoices()) return false;
            if (visit != StoryVisit.InjuredSpacer && visitor != null && !AtCounter() && manager.clientStack.Remove(visitor))
            {
                visitor.OnArrival = visitor.OnDismiss = null;
                visitor = null;
            }
            storyClient = client;
            storyVisit = visit;
            nativeStoryTail = tail;
            nativeStoryPrompt = tail.NextDialogue().SetText(client.displayName,Texts.T(invitation));
            StoryOffer(nativeStoryPrompt);
            WatchStoryDismiss();
            // A plate can be set out after the native introduction has already ended.
            var dialog = DialogUIManager.Instance;
            if (StoryAtCounter() && tail.isEndActionExecuted && dialog != null && dialog.currentDialog == null)
                dialog.StartDialogue(nativeStoryPrompt,true);
            return true;
        }

        private bool OfferSpacerAtCounter(bool requested = false)
        {
            var client = doctorStore?.currentClientInstance?.GetClientBlueprint();
            if (client?.identifier != SpacerId || !string.IsNullOrEmpty(client.sourceModId) ||
                client.clientIntent != StoreClient.ClientIntent.BUY || doctorStore.storeState != PlayerStore.StoreState.OPEN ||
                FirstClinicShift || !PlateOpen || RackWindowOpen ||
                bedside != null && (bedside.Visible || bedside.HasDayOneVisit || bedside.HasSilvaVisit ||
                    bedside.HasCriticalDrill || bedside.HasSentinelProcedure)) return false;
            if (storyVisit == StoryVisit.InjuredSpacer && StoryAtCounter())
            {
                if (!requested || nativeStoryPrompt == null || storyAction != null) return false;
                nativeStoryPrompt.nextDialogue = null;
                StoryOffer(nativeStoryPrompt);
                DialogUIManager.Instance.StartDialogue(nativeStoryPrompt,true);
                return true;
            }
            if (storyClient != null || DoctorStory.Get("pending") != 0 || DoctorStory.Get("reply-visit") != 0 ||
                !requested && offeredSpacer == client) return false;
            if (!AttachNativeStory(doctorStore.storeClientManager,client,StoryVisit.InjuredSpacer,
                DoctorStory.History(StoryVisit.InjuredSpacer,false))) return false;
            offeredSpacer = client;
            if (requested && DialogUIManager.Instance.currentDialog != nativeStoryPrompt)
                DialogUIManager.Instance.StartDialogue(nativeStoryPrompt,true);
            return true;
        }
        private bool TryQueueStory(StoreClientManager manager)
        {
            var replyVisit = (StoryVisit)DoctorStory.Get("reply-visit");
            if (storyClient != null)
            {
                // An already announced customer may finish the conversation. Keep the
                // original native visitor in the queue if their clinic offer is withdrawn.
                if (StoryAtCounter() || storyInBed || StoryIntakeOpen || replyVisit == storyVisit) return true;
                ClearStory();
            }
            if (replyVisit != StoryVisit.None) return QueueStoryReply(manager,replyVisit);
            var pending = (StoryVisit)DoctorStory.Get("pending");
            if (pending == StoryVisit.InjuredSpacer && SpacerDeferredToday) return false;
            bool resume = pending != StoryVisit.None && CanContinueStory(pending);
            if (!resume && !FirstClinicShift && !PlateOpen) return false;
            if (!resume && DoctorStory.Get("slot-day") == visitDay) return true;
            var current = doctorStore.currentClientInstance?.GetClientBlueprint();
            var wounded = NativeStoryClient(manager,current,"officerLunShot");
            if (wounded != null && (pending == StoryVisit.None || pending == StoryVisit.WoundedLun) && DoctorStory.Get(DoctorStory.Outcome(StoryVisit.WoundedLun)) == 0 &&
                DoctorStory.Available(doctorStore,StoryVisit.WoundedLun) && (DoctorStory.Get("served-day") != visitDay || pending == StoryVisit.WoundedLun))
            {
                return AttachNativeStory(manager,wounded,StoryVisit.WoundedLun,"Can you look at this before I go?");
            }
            var buyer = NativeBuyerAtWindow(manager,current,pending);
            if (buyer != null && (visitor == null || !AtCounter()))
            {
                var visitAtWindow = NativeBuyerVisit(buyer);
                string invitation = visitAtWindow == StoryVisit.SickScavenger ? "They only asked about the water. Nobody listened to my chest." :
                    DoctorStory.History(visitAtWindow,false);
                if (AttachNativeStory(manager,buyer,visitAtWindow,invitation)) return true;
            }
            if (FirstClinicShift || visitor != null && pending != StoryVisit.InjuredSpacer ||
                (!visitPending && !resume) || !PlateOpen && !resume) return false;
            int sample = CriticalCatalog.Seed(visitDay,21);
            StoryVisit visit = resume ? pending : DoctorStory.Appointment(doctorStore,visitDay,DoctorRack.Tier,
                DoctorRack.Tier >= 3 && DoctorRack.ReadyForReferral(sample,DoctorRack.Tier));
            if (visit == StoryVisit.None) return false;
            bool lun = visit == StoryVisit.WoundedLun || visit == StoryVisit.Aftercare || visit == StoryVisit.LunWorker;
            bool serpico = visit == StoryVisit.Serpico || visit == StoryVisit.Contract;
            string nativeBuyerName = DoctorStory.NativeBuyerNameKey(visit);
            bool trade = nativeBuyerName != null || visit == StoryVisit.Charity || visit == StoryVisit.Water || visit == StoryVisit.Fish || visit == StoryVisit.Ranch;
            bool reliefReturn = visit == StoryVisit.CharityFollowup;
            bool coveringEscort = resume && ReliefLedgerVisit(visit) && !DoctorStory.Available(doctorStore,visit);
            string sprite = reliefReturn ? ModHelper.GetModData(DoctorMod.ModId,DoctorStory.Prefix+"charity-patient","") :
                trade || coveringEscort ? ModHelper.GetModData(DoctorMod.ModId,DoctorStory.Prefix+"portrait."+visit,SpriteDict.GetRandomMinerSpriteName()) :
                lun ? "officer_lun" : serpico ? "serpico_rev" : "eleanor_scav";
            if (coveringEscort && sprite == ModHelper.GetModData(DoctorMod.ModId,StoryVisitKey(visit)+".patient-portrait",""))
                sprite = SpriteDict.GetRandomMedMaleSpriteName();
            if (trade && !coveringEscort) ModHelper.SetModData(DoctorMod.ModId,DoctorStory.Prefix+"portrait."+visit,sprite);
            if (!trade && (manager.clientStack.Exists(c=>c?.spriteName == sprite) || current?.spriteName == sprite)) return false;
            storyVisit = visit;
            storyCoveringRelief = coveringEscort;
            var client = new StoreClient {
                identifier = DoctorMod.ModId + ".story." + visit,
                displayName = nativeBuyerName != null ? LocHelper.GetLocalizedClientName(nativeBuyerName) :
                    coveringEscort ? Texts.T("Relief runner") : trade || reliefReturn ? Texts.T("Shift worker") :
                    LocHelper.GetLocalizedClientName(lun ? "name_lun" : serpico ? "name_serpico" : "name_eleanor"),
                spriteName = sprite, bubbleColor = lun ? "sec" : "pink", clientIntent = StoreClient.ClientIntent.DIALOGUE,
                nonShootable = true, dismissable = true, arrestable = false, CanReturn = false, CanReturnAsBuyer = false
            };
            int generation = visitGeneration;
            client.OnArrival = () =>
            {
                if (generation != visitGeneration || client != storyClient) return;
                DoctorStory.Set("served-day",visitDay);
                if (!CanContinueStory(visit))
                {
                    client.mainDialogue = new Dialogue().SetText(client.displayName,Texts.T("The appointment has been called off."));
                    return;
                }
                if (DoctorStory.AwaitingWardReply(visit))
                { client.mainDialogue = NamedWardReturn(visit,client,generation); return; }
                if (DoctorStory.HasPersonalFollowup(visit) && DoctorStory.Recovered(visit))
                { client.mainDialogue = StoryFollowup(); return; }
                if (visit == StoryVisit.Supplies) { client.mainDialogue = ReliefOrder(); return; }
                if (reliefReturn)
                {
                    client.mainDialogue = ReliefReturn(client,generation);
                    return;
                }
                int seed = OfferedSeed(visit);
                offeredStorySeed = seed;
                storyAdvanced = ClinicSession.MedicalCaseForSeed(seed) != MedicalCase.None || CriticalCatalog.IndexForSeed(seed) >= 0;
                client.mainDialogue = new Dialogue().SetText(client.displayName,Texts.T(coveringEscort ?
                    "I'm covering for the relief desk. The clinic has this patient's paperwork from the last visit." : StoryHistory));
                StoryOffer(client.mainDialogue);
            };
            ModHelper.SetClientSource(client,DoctorMod.ModId);
            client.CompleteClientCreation(false);
            manager.AddClient(client);
            if (!manager.clientStack.Contains(client)) { ClearStory(); return false; }
            storyClient = client;
            WatchStoryDismiss();
            return true;
        }

        private void WatchStoryDismiss()
        {
            var client = storyClient;
            int generation = visitGeneration;
            storyDismiss = () =>
            {
                if (generation != visitGeneration || storyClient != client) return;
                // Keep an active patient's callbacks until disposition if the escort is dismissed externally.
                if (storyInBed && !storySettled) return;
                if (IsTradeVisit && !storySettled && storyVisit != StoryVisit.InjuredSpacer)
                    DoctorStory.Set("served-day",visitDay);
                if (!IsTradeVisit && storyVisit == StoryVisit.InjuredSpacer && DoctorStory.Get("pending") == (int)storyVisit)
                    DoctorStory.Set("spacer-deferred-day",visitDay);
                if (storyInBed && bedside != null && bedside.HasDayOneVisit) bedside.EndDayOneVisit();
                ClearStory();
                if (customersGenerated && doctorStore != null && DoctorStory.Get("slot-day") != visitDay)
                    SyncPatientQueue(doctorStore.storeClientManager);
            };
            storyClient.OnDismiss += storyDismiss;
        }

        private void StoryOffer(Dialogue prompt)
        {
            var client = storyClient;
            int generation = visitGeneration;
            bool resume = DoctorStory.Get("pending") == (int)storyVisit;
            offeredStorySeed = OfferedSeed(storyVisit);
            offeredStoryTier = resume ? Math.Max(1,DoctorStory.Get("pending-tier")) : DoctorRack.Tier;
            int budget = storyVisit == StoryVisit.WoundedMan ? WoundedManBudget :
                storyVisit == StoryVisit.Charity && DoctorStory.Get("public-care") == 2 ? 40 :
                ClinicInvoice.Budget(offeredStorySeed,offeredStoryTier);
            if (storyVisit == StoryVisit.InjuredSpacer)
            {
                spacerVisitNumber = DoctorStory.Get(SpacerAdmissions) + (resume ? 0 : 1);
                budget = resume ? VisitBudget : Math.Max(0,client.GetBudget());
            }
            if (OfferReliefFunding(prompt,client,generation,budget,resume)) return;
            string quote=storyVisit==StoryVisit.Serpico ? "I've got {0} on me. That's for the medicine too. Can we do it here?" :
                storyVisit==StoryVisit.CharityFollowup ? "We can check the arm. There's no charge for the follow-up." :
                storyVisit==StoryVisit.SickScavenger ? "I've got {0} credits for a check. Could you take a look?" :
                storyVisit==StoryVisit.SickLowerCitizen ? "I've set aside {0} credits for today, supplies included." :
                storyVisit==StoryVisit.InjuredSpacer ? "I've got {0} credits left. Could you check me over before I go?" :
                storyVisit==StoryVisit.WoundedMan ? "Can you patch me up here? I've got {0} credits, bandage and all." :
                storyVisit==StoryVisit.WoundedLun ? "Keep it between us. I've got {0} credits, bandages included." :
                storyVisit==StoryVisit.Eleanor ? "I've set aside {0} for this, counting what you use on my arm." :
                "We have {0} credits for the visit, supplies included. Can you help?";
            prompt = prompt.NextDialogue().SetText(storyVisit == StoryVisit.CharityFollowup ? "PLAYER" : client.displayName,
                string.Format(Texts.T(quote),budget));
            bool Current() => StoryCurrent(client,generation);
            string admit = storyVisit == StoryVisit.SickScavenger ? "Let me check that cough." :
                storyVisit == StoryVisit.SickLowerCitizen ? "Let me check your breathing." :
                storyVisit == StoryVisit.CharityFollowup ? "Let’s look at your arm." : IsTradeVisit ? "Examine your injury." : "Admit to the clinic.";
            StoryChoice(prompt,admit,
                () => { if (Current()) storyAction = StartStory; },
                () => Current() && StoryBedReady() && CanContinueStory(storyVisit));
            if (IsTradeVisit)
            {
                if (!StoryVisitStaysLocal)
                    StoryChoice(prompt,"Arrange a Medbay pickup.",()=> { if (Current()) storyAction = () => {
                        DoctorStory.Set(DoctorStory.Outcome(storyVisit),2);
                        DoctorStory.Set("served-day",visitDay);
                        StoryReply("They’re on the way. I can finish my business here.",false);
                    }; });
                string trade = storyVisit == StoryVisit.SickScavenger ? "Let's talk about the water." :
                    StoryVisitStaysLocal ? "Let's talk about the medicine." : "Let’s keep trading.";
                StoryChoice(prompt,trade,()=> { if (Current()) storyAction = () => {
                    if (storyVisit != StoryVisit.InjuredSpacer) DoctorStory.Set("served-day",visitDay);
                    ClearStory();
                    SyncPatientQueue(doctorStore.storeClientManager);
                }; });
            }
            else StoryChoice(prompt,storyVisit == StoryVisit.CharityFollowup ? "We'll check it next time." : "Another shift.",
                ()=> { if (Current()) storyAction = FinishStoryCounter; });
        }

        private void StartStory() => StartStoryWithFunding(false,null);

        private void StartStoryWithFunding(bool independent,string funding)
        {
            string unavailable = storyVisit == StoryVisit.CharityFollowup ? "I'll come back when the bed's free." :
                StoryVisitStaysLocal ? "All right. Can I still buy the medicine?" :
                "The bed is unavailable. Medbay can take the referral.";
            if (!StoryBedReady() || !CanContinueStory(storyVisit) ||
                funding != null && ProposedReliefPayer(storyVisit) != funding)
            { StoryReply(unavailable,!IsTradeVisit); return; }
            EnsureView();
            if (storyVisit == StoryVisit.InjuredSpacer)
            {
                seedBeforeSpacer = caseSeed;
                tierBeforeSpacer = referralTier;
            }
            referralTier = offeredStoryTier;
            caseSeed = offeredStorySeed;
            storyAdvanced = ClinicSession.MedicalCaseForSeed(caseSeed) != MedicalCase.None || CriticalCatalog.IndexForSeed(caseSeed) >= 0;
            if (storyVisit == StoryVisit.LunWorker && CriticalCatalog.IndexForSeed(caseSeed) < 0 ||
                (!DoctorRack.ReadyForReferral(caseSeed,referralTier) && !CanResumeDosedReferral()) || !PrepareMedicalSupplies(visitGeneration))
            { StoryReply(unavailable,!IsTradeVisit); return; }
            if (storyVisit == StoryVisit.Vascular && DoctorStory.Get("blue-used") == 0)
                sponsoredBag = DoctorSupplies.StoryBag();
            bool fresh = DoctorStory.Get("pending") == 0;
            if (fresh) DoctorStory.Set("pending-day",visitDay);
            if (DoctorStory.NativeBuyerNameKey(storyVisit) != null)
                ModHelper.SetModData(DoctorMod.ModId,DoctorStory.Prefix+"portrait."+storyVisit,storyClient.spriteName);
            DoctorStory.Set("pending-tier",referralTier);
            DoctorStory.Set("pending-seed",caseSeed);
            DoctorStory.Set("pending",(int)storyVisit);
            if (fresh)
            {
                SaveComplicationRisk();
                bool special = storyVisit is StoryVisit.WoundedMan or StoryVisit.WoundedLun or StoryVisit.LunWorker or StoryVisit.Serpico or
                    StoryVisit.Eleanor or StoryVisit.ReliefOne or StoryVisit.ReliefTwo or StoryVisit.Vascular;
                int allowance = special ? ClinicInvoice.SpecialistCaseAllowance : ClinicInvoice.CaseAllowance(caseSeed);
                ClinicInvoice.RecordServiceBase(VisitKey,referralTier,allowance);
            }
            int generation = visitGeneration;
            var store = doctorStore;
            var visit = storyVisit;
            if (visit != StoryVisit.InjuredSpacer)
            {
                DoctorStory.Set("slot-day",visitDay);
                DoctorStory.Set("served-day",visitDay);
            }
            if (visit == StoryVisit.WoundedMan)
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".budget",WoundedManBudget);
            else if (visit == StoryVisit.Charity && fresh)
            {
                if (DoctorStory.Get("public-care") == 2)
                    ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".budget", 40);
                else
                    ModHelper.SetModData(DoctorMod.ModId, VisitKey + ".charity-payer",
                        funding ?? (DoctorStory.ChengMemorial(store, visitDay) ? ChengReliefPayer : "Civilian relief fund"));
            }
            else if (visit == StoryVisit.CharityFollowup)
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".budget",0);
            else if (visit == StoryVisit.InjuredSpacer && fresh)
            {
                DoctorStory.Set(SpacerAdmissions,spacerVisitNumber);
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".budget",Math.Max(0,storyClient.GetBudget()));
                ModHelper.SetModData(DoctorMod.ModId,VisitKey+".faction",storyClient.clientFaction ?? StoreReputation.FACTION_LOWER_LEVEL);
            }
            FreezeReliefTerms(visit,independent,funding,fresh);
            storyInBed = true;
            DialogUIManager.Instance.InterruptDialog();
            receiptStandingChange = 0;
            string bill=EncounterId;
            if (visit==StoryVisit.Water && DoctorStory.Get("water-strip-id")>0 && DoctorStory.Get("water-strip-used")==0)
                DoctorSupplies.SpendStoryUnit(bill,"water-strip");
            bedside.ConfigureInvoice(VisitBudget,()=>DoctorSupplies.Expense(bill),key=>
                key=="blue" ? (sponsoredBag==null ? -1 : 0) :
                key=="gel" || key=="painease" || key=="dressing" || key=="water-strip" ? DoctorSupplies.StoryPrice(key) : DoctorSupplies.PreviewPrice(bill,key),
                StoryPayer(),()=>visit==StoryVisit.Vascular && DoctorStory.Get("blue-used")>0 ? Texts.T("Ward Blue Blood · supplied") : SupplyReceipt(bill),
                ClinicInvoice.SavedServiceBase(VisitKey));
            string factionName = StoryFactionName();
            bedside.ConfigureReceiptStanding(()=>ReceiptStandingText(factionName));
            bool accompanied = StoryHasCompanion(visit);
            string patient = accompanied ? DoctorVisitor.AccompaniedPatient(VisitKey, storyClient.spriteName) : storyClient.spriteName;
            if (visit == StoryVisit.Charity)
                ModHelper.SetModData(DoctorMod.ModId,DoctorStory.Prefix+"charity-patient",patient);
            int spacerAdmission = spacerVisitNumber;
            RetireFirstCaseThought();
            bedside.StartDayOneVisit((credits,score)=>
                (visit != StoryVisit.InjuredSpacer || spacerVisitNumber == spacerAdmission) &&
                SettleStory(store,generation,visit,credits,score),
                caseSeed,patient,StoryHistory,referralTier,DoubleDiseaseComplications(VisitKey));
            bedside.BindBodyExam(VisitKey);
            bedside.BindEquipmentCharges(VisitKey);
            bedside.BindUnsafeCare(EncounterId);
            bedside.BeginStoryCare(visit,key => {
                if (generation != visitGeneration || !storyInBed || storySettled || store != PlayerStore.Instance) return false;
                if (key == "gel") return visit==StoryVisit.Vascular && DoctorStory.Get("blue-used")==0 && DoctorSupplies.SpendStoryUnit(EncounterId,"gel");
                if (key == "painease") return visit == StoryVisit.WoundedLun && DoctorSupplies.SpendStoryUnit(EncounterId,"painease");
                if (key == "water-strip") return visit == StoryVisit.Water && DoctorSupplies.SpendStoryUnit(bill,key);
                if (key == "dressing") return NeedsStoryDressing(visit) &&
                    DoctorSupplies.SpendStoryUnit(bill,visit == StoryVisit.WoundedMan ? "wounded-man-dressing" : key);
                if (key != "blue" || sponsoredBag == null || DoctorStory.Get("blue-used") != 0) return false;
                DoctorStory.Set("blue-used",1);
                DoctorSupplies.ReturnStoryBag(sponsoredBag);
                sponsoredBag = null;
                return true;
            },StoryDressed(visit),
                visit == StoryVisit.Vascular && (DoctorStory.Get("blue-used") > 0 || DoctorStory.Get("gel-used") > 0),
                visit == StoryVisit.WoundedLun && DoctorStory.Get("painease-used") > 0,
                visit == StoryVisit.Water && DoctorStory.Get("water-strip-used") > 0);
            bedside.BindBandageStock(EncounterId);
            bedside.RestoreMedicalDoses(SavedTreatment,DoctorSupplies.DoseCount(EncounterId,ClinicSession.EpinephrineKey),
                DoctorSupplies.RestoreSalveSite(EncounterId));
            if (CriticalCatalog.IndexForSeed(caseSeed) >= 0) bedside.RestoreCriticalDoses(SavedDose);
            ConfirmDeviceExamples(CriticalCatalog.IndexForSeed(caseSeed));
        }

        private static bool StoryHasCompanion(StoryVisit visit)
        {
            return visit == StoryVisit.LunWorker || visit == StoryVisit.ReliefOne || visit == StoryVisit.ReliefTwo ||
                visit == StoryVisit.Vascular || visit == StoryVisit.Contract || visit == StoryVisit.Fish ||
                visit == StoryVisit.Ranch || visit == StoryVisit.Charity;
        }

        private string StoryFactionName()
        {
            if (storyVisit == StoryVisit.Aftercare || storyVisit == StoryVisit.WoundedLun) return "Station Security";
            if (storyVisit == StoryVisit.WoundedMan) return "Black Market";
            if (storyVisit == StoryVisit.InjuredSpacer)
                switch (SpacerFaction())
                {
                    case StoreReputation.FACTION_SECURITY: return "Station Security";
                    case StoreReputation.FACTION_UPPER_LEVEL: return "Upper Level";
                    case StoreReputation.FACTION_BLACK_MARKET: return "Black Market";
                    case StoreReputation.FACTION_REVOLUTION: return "Revolution";
                    default: return "Lower Level";
                }
            // The relief crews bring local workers. The name on a voucher identifies the payer.
            return "Lower Level";
        }
        private string SpacerFaction() => ModHelper.GetModData(DoctorMod.ModId,VisitKey+".faction",StoreReputation.FACTION_LOWER_LEVEL);
        private string StoryPayer()
        {
            if (ReliefLedgerVisit(storyVisit))
            {
                string recorded = ModHelper.GetModData(DoctorMod.ModId,VisitKey+".relief-payer-v1","");
                if (recorded.Length > 0) return recorded;
            }
            if (storyVisit==StoryVisit.Charity)
            {
                if (DoctorStory.Get("public-care") == 2) return "Patient and escort";
                string savedPayer = ModHelper.GetModData(DoctorMod.ModId, VisitKey + ".charity-payer", "");
                if (savedPayer.Length > 0) return savedPayer;
                if (DoctorStory.Get("pending") == (int)StoryVisit.Charity)
                    return "Civilian relief fund";
                return DoctorStory.ChengMemorial(doctorStore, visitDay) ? ChengReliefPayer : "Civilian relief fund";
            }
            if (storyVisit==StoryVisit.CharityFollowup) return "No charge";
            if (DoctorStory.NativeBuyerNameKey(storyVisit) != null || storyVisit==StoryVisit.WoundedLun ||
                storyVisit==StoryVisit.Aftercare || DoctorStory.HasPersonalFollowup(storyVisit)) return "Clinic patient";
            if (storyVisit==StoryVisit.Contract) return DoctorStory.Get("sponsored")==1 ? "Revolution" : "Patient and escort";
            if (storyVisit==StoryVisit.ReliefOne || storyVisit==StoryVisit.ReliefTwo)
                return DoctorStory.Get("public-care")==1 ? "Civilian relief fund" : DoctorStory.Get("sponsored")==1 ? "Revolution" : "Patient and escort";
            return storyVisit==StoryVisit.Vascular ? "Night ward" : StoryFactionName();
        }
        private bool SettleStory(PlayerStore store,int generation,StoryVisit visit,int credits,int score)
        {
            if (!shopLoaded || doctorStore != store || store != PlayerStore.Instance || generation != visitGeneration ||
                !storyInBed || storyVisit != visit || visitDay != StoreStation.Instance.dayCounter || score < 0 || score > 100 ||
                credits != 0 && credits != 100 && credits != 150 && credits != 200) return false;
            if (storySettled) return true;
            string key = DoctorStory.Outcome(visit);
            string receipt = StoryReceiptKey(visit,visitDay);
            string record = DoctorStory.Prefix+receipt;
            if (DoctorStory.Get(receipt) == 0)
            {
                int points = ClinicInvoice.UnsafeCareStandingChange(EncounterId);
                string faction = visit == StoryVisit.InjuredSpacer ? SpacerFaction() :
                    StoryFactionName() == "Station Security" ? StoreReputation.FACTION_SECURITY :
                    visit == StoryVisit.WoundedMan ? StoreReputation.FACTION_BLACK_MARKET :
                    StoryFactionName() == "Revolution" ? StoreReputation.FACTION_REVOLUTION : StoreReputation.FACTION_LOWER_LEVEL;
                var reputation = points == 0 ? null : StoreReputation.GetStoreReputation(faction);
                if (points != 0 && reputation == null) return false;
                double standing = reputation?.GetReputationExact() ?? 0;
                int balance = store.playerCash, favor = store.wildFavor, old = DoctorStory.Get(key);
                try
                {
                    DoctorStory.Set(receipt,1);
                    var result = bedside.Disposition;
                    DoctorStory.Set(key,DoctorStory.CareOutcome(visit,result));
                    DoctorStory.Set(receipt+".disposition",(int)result);
                    ClinicInvoice.RecordOutcome(record,result);
                    ModHelper.SetModData(DoctorMod.ModId,record+".payer",StoryPayer());
                    int supplies=DoctorSupplies.Expense(EncounterId), equipment=bedside.EquipmentCharge;
                    int budget = VisitBudget;
                    var (fee,bonus,paid) = ClinicInvoice.ScoredPayment(credits,score,StoryPayer(),
                        ClinicInvoice.SavedServiceBase(VisitKey),supplies+equipment,budget,bedside.AssessmentOnlyHandover);
                    DoctorStory.Set(receipt+".paid",paid);
                    DoctorStory.Set(receipt+".equipment-charge",equipment);
                    DoctorStory.Set(receipt+".uncovered",fee+supplies+equipment+bonus.GetValueOrDefault()-paid);
                    bedside.FileObservations(record);
                    bool present = StoryAtCounter();
                    bool companion = present && StoryHasCompanion(visit);
                    bool coworker = visit == StoryVisit.Fish || visit == StoryVisit.Ranch || visit == StoryVisit.Charity;
                    string speaker = !present || result == VisitDisposition.CrewTakeover ||
                        !companion && (result == VisitDisposition.Transfer || result == VisitDisposition.Death) ? "Medbay attendant" :
                        storyCoveringRelief ? "Relief runner" : coworker ? "Coworker" : "visitor";
                    ModHelper.SetModDataBool(DoctorMod.ModId,record+".companion-present",companion);
                    ModHelper.SetModData(DoctorMod.ModId,record+".speaker",speaker);
                    ModHelper.SetModData(DoctorMod.ModId,record+".portrait",speaker == "Medbay attendant" ? SpriteDict.GetRandomMedMaleSpriteName() : storyClient.spriteName);
                    DoctorStory.Set("reply-day",visitDay);
                    DoctorStory.Set("reply-visit",(int)visit);
                    if (paid > 0) ModHelper.AddCredit(paid,false);
                    if (points != 0)
                    {
                        StoreReputation.ModReputation(faction,points,false);
                        receiptStandingChange = reputation.GetReputationExact()-standing;
                    }
                    ClinicInvoice.RecordScoredBill(record,fee,bonus,supplies,budget,bedside.AssessmentOnlyHandover);
                    if (paid > 0) { DoctorRack.RecordHandover(); NoteFirstPaidCaseAfterFarewell(); }
                }
                catch
                {
                    store.playerCash = balance; store.wildFavor = favor;
                    if (reputation != null && reputation.GetReputationExact() != standing) reputation.SetReputation(standing);
                    ClinicInvoice.RecordOutcome(record,VisitDisposition.Unknown);
                    ModHelper.SetModData(DoctorMod.ModId,record+ClinicInvoice.ScoredBillKey,"");
                    DoctorStory.Set(key,old); DoctorStory.Set(receipt,0);
                    DoctorStory.Set("reply-visit",0);
                    receiptStandingChange = 0;
                    return false;
                }
                NoteVisitOutcome(record,ClinicInvoice.ReadRecordedOutcome(record));
            }
            storySettled = true;
            ReturnReservedSupplies();
            DoctorStory.Set("pending",0);
            if (DoctorStory.AwaitingWardReply(visit) && DoctorStory.Get(visit+".ward-due") == 0)
                DoctorStory.Set(visit+".ward-due",DoctorStory.Get("openings")+2);
            if (visit == StoryVisit.Contract) DoctorStory.Set("contract-next",DoctorStory.Get("openings")+7);
            if (visit == StoryVisit.Charity && DoctorStory.Get("public-care") == 1 && bedside.Disposition == VisitDisposition.Discharged)
            {
                DoctorStory.Set("charity-recheck",referralTier >= 3 ? 1 : 0);
                ModHelper.SetModData(DoctorMod.ModId,DoctorStory.Prefix+"charity-return-payer",
                    ModHelper.GetModData(DoctorMod.ModId,record+".payer",""));
                DoctorStory.Set("charity-return-due",DoctorStory.Get("openings")+2);
            }
            if (visit == StoryVisit.Vascular) DoctorStory.Set("blue-returned",DoctorStory.Get("blue-used") == 0 && sponsoredBag != null ? 1 : 0);
            DoctorSupplies.ReturnStoryBag(sponsoredBag); sponsoredBag = null;
            return true;
        }

        private bool HandleStoryCounter()
        {
            if (storyClient == null) return false;
            if (!StoryAtCounter() && !storyInBed) return false;
            if (storyAction != null)
            {
                var action = storyAction; storyAction = null;
                action();
                return true;
            }
            if (storyInBed && storySettled && !bedside.Visible)
            {
                bedside.EndDayOneVisit();
                storyInBed = false;
                if (!StoryAtCounter()) { ClearStory(); return true; }
                string record=DoctorStory.Prefix+StoryReceiptKey(storyVisit,DoctorStory.Get("reply-day"));
                if (ModHelper.GetModData(DoctorMod.ModId,record+".speaker","") == "Medbay attendant")
                {
                    var visit = storyVisit;
                    var manager = doctorStore.storeClientManager;
                    doctorStore.DismissCurrentClient(false,true,true);
                    if (storyClient == null) QueueStoryReply(manager,visit);
                    return true;
                }
                DialogUIManager.Instance.StartDialogue(StoryDispositionReply(),true);
            }
            return true;
        }

        private bool QueueStoryReply(StoreClientManager manager,StoryVisit visit)
        {
            if (visitor != null && visit != StoryVisit.InjuredSpacer) return false;
            string receipt = DoctorStory.Prefix+StoryReceiptKey(visit,DoctorStory.Get("reply-day"));
            bool knownOutcome = ClinicInvoice.ReadRecordedOutcome(receipt) != VisitDisposition.Unknown;
            string portrait = knownOutcome ? ModHelper.GetModData(DoctorMod.ModId,receipt+".portrait","") : "";
            string role = knownOutcome ? ModHelper.GetModData(DoctorMod.ModId,receipt+".speaker","Medbay attendant") : "Medbay attendant";
            bool available = StoryReplySpeakerAvailable(visit,role);
            string name = role == "visitor" && available ? (visit == StoryVisit.WoundedLun || visit == StoryVisit.Aftercare || visit == StoryVisit.LunWorker ?
                LocHelper.GetLocalizedClientName("name_lun") : visit == StoryVisit.Serpico || visit == StoryVisit.Contract ? LocHelper.GetLocalizedClientName("name_serpico") :
                visit is StoryVisit.Water or StoryVisit.CharityFollowup ? Texts.T("Shift worker") : LocHelper.GetLocalizedClientName(DoctorStory.NativeBuyerNameKey(visit) ?? "name_eleanor")) :
                Texts.T(available ? role : "Medbay attendant");
            var client = new StoreClient { identifier=DoctorMod.ModId+".receipt."+visit, displayName=name,
                spriteName=available && portrait!="" ? portrait : SpriteDict.GetRandomMedMaleSpriteName(), clientIntent=StoreClient.ClientIntent.DIALOGUE,
                nonShootable=true, dismissable=true, arrestable=false, CanReturn=false, CanReturnAsBuyer=false };
            storyClient=client; storyVisit=visit;
            client.OnArrival=()=> { if (storyClient==client) client.mainDialogue=StoryDispositionReply(); };
            ModHelper.SetClientSource(client,DoctorMod.ModId);
            client.CompleteClientCreation(false);
            manager.AddClient(client);
            if (!manager.clientStack.Contains(client)) { ClearStory(); return false; }
            WatchStoryDismiss();
            return true;
        }

        private Dialogue StoryDispositionReply()
        {
            var visit=storyVisit;
            var client=storyClient;
            int generation=visitGeneration, day=DoctorStory.Get("reply-day");
            string receipt=StoryReceiptKey(visit,day);
            var result=ClinicInvoice.ReadRecordedOutcome(DoctorStory.Prefix+receipt);
            string role=ModHelper.GetModData(DoctorMod.ModId,DoctorStory.Prefix+receipt+".speaker","visitor");
            bool available=StoryReplySpeakerAvailable(visit,role);
            string speaker=result==VisitDisposition.Unknown ? "PLAYER" :
                role=="visitor" && available ? client.displayName : Texts.T(available ? role : "Medbay attendant");
            bool staff = role == "Medbay attendant" || !available;
            bool companion = ModHelper.GetModDataBool(DoctorMod.ModId,DoctorStory.Prefix+receipt+".companion-present",false);
            string line = result switch
            {
                VisitDisposition.Death when !staff && companion => "Can you give me a minute? I need to tell the people who sent us.",
                VisitDisposition.Death => "I’ll take the chart. Give yourself a minute before the next patient.",
                VisitDisposition.CrewTakeover => "We've got the patient now. I'll take the chart up with them.",
                VisitDisposition.Transfer when staff => "The crew has the chart. Thank you, doctor.",
                VisitDisposition.Transfer when visit == StoryVisit.Fish =>
                    "Thanks, Doc. I’ll ring the tank office and let them know Medbay has our worker.",
                VisitDisposition.Transfer when visit == StoryVisit.LunWorker =>
                    "They’re on the stretcher. I’ll let the dock crew know which ward to call.",
                VisitDisposition.Transfer => "The crew’s taken them. I’ll wait for word from the ward.",
                VisitDisposition.Discharged when staff => "The discharge note is on file. The patient took their copy.",
                VisitDisposition.Discharged => LocalStoryReply(visit),
                _ => "I filed the record for this visit."
            };
            var reply=new Dialogue().SetText(speaker,Texts.T(line));
            reply.SetEndAction(()=> {
                if (!StoryCurrent(client,generation) || DoctorStory.Get("reply-visit")!=(int)visit || DoctorStory.Get("reply-day")!=day) return;
                DoctorStory.Set("reply-visit",0);
                storyAction = available && StoryAtCounter() && DoctorStory.HasPersonalFollowup(visit) &&
                    DoctorStory.Recovered(visit) && result == VisitDisposition.Discharged ?
                    (Action)(()=>DialogUIManager.Instance.StartDialogue(StoryFollowup(),true)) : FinishStoryCounter;
            });
            return WithCrewRecognition(reply,result);
        }

        private bool StoryReplySpeakerAvailable(StoryVisit visit,string role) =>
            visit == StoryVisit.CharityFollowup || role == "Relief runner" || DoctorStory.Available(doctorStore,visit);

        private static string LocalStoryReply(StoryVisit visit) => visit switch
        {
            StoryVisit.SickScavenger => "I can breathe easier now. Thanks for taking the cough seriously, Doc.",
            StoryVisit.SickLowerCitizen => "I can get a full breath now. Thanks for seeing me, Doc.",
            StoryVisit.WoundedMan => "The bleeding's stopped. Thanks for patching me up, Doc. I can get home from here.",
            StoryVisit.InjuredSpacer => "I can move without wincing now. Thanks for checking, Doc.",
            StoryVisit.Serpico => "Hands have stopped shaking. Thanks for giving me somewhere quiet to sit, Doc.",
            StoryVisit.Eleanor => "I can close my hand again. I’m putting the tools down for the rest of today.",
            StoryVisit.ReliefOne or StoryVisit.ReliefTwo =>
                "The crew can cover the next round. I'll tell them what the patient needs while they get some rest.",
            StoryVisit.CharityFollowup => "Good. I'll start with the light crates. Thanks, Doc.",
            StoryVisit.Ranch => "I’ll get them home. The other keepers can handle the pens tonight.",
            StoryVisit.Aftercare => "Good. I’ll tell the duty nurse I had it checked. Thanks, Doc.",
            _ => "Thanks, Doc. We’ve got the instructions."
        };

        private Dialogue NamedWardReturn(StoryVisit visit,StoreClient client,int generation)
        {
            var line=new Dialogue().SetText(client.displayName,Texts.T(visit == StoryVisit.Eleanor ?
                "Medbay signed me out this morning. I can hold a crate again, though I’m keeping it light. Here’s the slip they asked me to bring." :
                "They signed me out. I took the low stairs back. Stopped halfway to see if the room still spun. It didn’t."));
            line.SetEndAction(() =>
            {
                if (!StoryCurrent(client,generation) || !DoctorStory.AwaitingWardReply(visit) ||
                    !DoctorStory.Available(doctorStore,visit)) return;
                DoctorStory.Set(DoctorStory.Outcome(visit),1);
                storyAction=()=>DialogUIManager.Instance.StartDialogue(StoryFollowup(),true);
            });
            return line;
        }

        private void FinishStoryCounter()
        {
            if (!StoryAtCounter()) { ClearStory(); return; }
            if (!IsTradeVisit || storyVisit == StoryVisit.WoundedMan || storyVisit == StoryVisit.InjuredSpacer)
                doctorStore.DismissCurrentClient(false,true,true);
            else ResumeTrade();
        }
        private void StoryReply(string text,bool dismiss)
        {
            var line = new Dialogue().SetText(storyClient.displayName,Texts.T(text));
            var client=storyClient;
            int generation=visitGeneration;
            line.SetEndAction(()=> { if (StoryCurrent(client,generation)) storyAction = dismiss ? (Action)FinishStoryCounter : ResumeTrade; });
            DialogUIManager.Instance.StartDialogue(line,true);
        }

        private void ResumeTrade()
        {
            ClearStory();
            if (customersGenerated && doctorStore != null && DoctorStory.Get("slot-day") != visitDay)
                SyncPatientQueue(doctorStore.storeClientManager);
        }

        private Dialogue StoryFollowup()
        {
            var visit = storyVisit;
            var client = storyClient;
            int generation = visitGeneration;
            var line = new Dialogue().SetText(client.displayName,Texts.T(visit == StoryVisit.Serpico ?
                "Thanks for seeing me. I know others who need a doctor. Shall I put the Revolution's name on their slips?" :
                "Thanks, Doc. I can bring supplies on my rounds. When someone comes up short, can I still send them here?"));
            void Answer(string label,int choice)
            {
                StoryChoice(line,label,()=> {
                    if (!StoryCurrent(client,generation)) return;
                    if (visit == StoryVisit.Serpico) { DoctorStory.Set("sponsored",choice); DoctorStory.Set("contract-next",DoctorStory.Get("openings")+3); }
                    else { DoctorStory.Set("public-care",choice); DoctorStory.Set("order-next",DoctorStory.Get("openings")+1); }
                    string reply = visit == StoryVisit.Serpico ? choice == 1 ?
                        "I'll put the name on the slips." : "All right. Just your address." : choice == 1 ?
                        "I'll tell them they can come." : "Understood. I'll tell them to come when they have it.";
                    storyAction = () => StoryReply(reply, true);
                });
            }
            // The captions carry the terms, so the spoken question can stay a question.
            if (visit == StoryVisit.Serpico)
            {
                Answer("Put them down as sponsor. (Fund helps pay · 2 Credits off each order from Eleanor)",1);
                Answer("Give people my address. Leave the sponsor blank.",2);
            }
            else
            {
                Answer("Send them. (Civilian fund helps pay · relief stock 25% off)",1);
                Answer("Only the ones who can pay, for now. (Stock at the regular rate)",2);
            }
            return line;
        }

        private Dialogue ReliefOrder()
        {
            var client=storyClient;
            int generation=visitGeneration;
            var line = new Dialogue().SetText(client.displayName,Texts.T(DoctorStory.Get("public-care") == 1 ?
                "The civilian fund covers part of this delivery. Pick one thing and I’ll bring it in." :
                "The civilian fund supports open appointments. I can still bring stock at the regular rate."));
            void Offer(string id,string name)
            {
                int list=DoctorSupplies.ReliefQuote(id);
                if (list<=0) return;
                int price = DoctorStory.Get("public-care") == 1 ? list*3/4 : list;
                if (DoctorStory.Get("sponsored") == 1) price = Math.Max(1,price-2);
                string caption=string.Format(Texts.T("{0} · {1} Credits"),Texts.T(name),price);
                StoryChoice(line,caption,()=> {
                    if (!StoryCurrent(client,generation) || DoctorStory.Get("order-day") == visitDay) return;
                    if (DoctorSupplies.DeliverRelief(doctorStore,id,price))
                    {
                        DoctorStory.Set("order-day",visitDay);
                        DoctorStory.Set("order-next",DoctorStory.Get("openings")+7);
                        storyAction=()=>StoryReply("Your order is on the shelf. I’ll check back in seven openings.",true);
                    }
                    else storyAction=()=>StoryReply("I need clear shelf space and the quoted payment. I’ll try another opening.",true);
                },()=>doctorStore != null && doctorStore.playerCash >= price);
            }
            Offer("bandage_item","Basic Bandage");
            Offer("doctor_moonmoss_seed","Moonmoss spores");
            if (DoctorRack.Tier >= 3) Offer("blood_bag","Blood Bag");
            if (DoctorRack.Tier >= 4) Offer("doctor_clinic_biogel","Clinic Biogel");
            StoryChoice(line,"Another shift.",()=> { if (StoryCurrent(client,generation)) {
                DoctorStory.Set("order-next",DoctorStory.Get("openings")+1); storyAction=FinishStoryCounter; } });
            return line;
        }
    }
}
