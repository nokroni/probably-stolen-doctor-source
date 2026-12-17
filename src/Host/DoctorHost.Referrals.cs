using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private PlayerStore doctorStore;
        private bool visitPending;
        private int visitGeneration;
        private int visitDay;
        private int referralTier;
        private int caseSeed;
        private double receiptStandingChange;
        private const string ComplicationRiskSuffix = ".double-disease-complications";

        private void SaveComplicationRisk()
        {
            if (ModHelper.IsStartingPerkActive(DoctorMod.ComplicationPerkId))
                ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+ComplicationRiskSuffix,true);
        }

        internal static bool DoubleDiseaseComplications(string visit) =>
            ModHelper.GetModDataBool(DoctorMod.ModId,visit+ComplicationRiskSuffix,false);

        private string ReceiptStandingText(string faction) => receiptStandingChange < 0
            ? string.Format(Texts.T("{0} standing −{1:0.##}"),Texts.T(faction),-receiptStandingChange)
            : null;
        private bool courierVisit;
        private bool lateVisit;
        private StoreClient visitor;
        private StoreClient arrangedRoutineVisitor;
        private StoreClientManager routineQueue;
        private int routineQueueDay;
        private readonly HashSet<StoreClient> beforeRoutineCustomers = new HashSet<StoreClient>();
        private readonly List<StoreClient> routineCustomers = new List<StoreClient>();
        private GameInventory watchedDisplay;
        private bool customersGenerated;
        private bool returnToVisitor;
        private bool releaseVisitor;
        private CounterChoice selection;
        private const string DrillKey = "day1.counter-patient";
        private const string CourierKey = "day1.courier";
        private static bool DrillResolved
        {
            get
            {
                string status = ModHelper.GetModData(DoctorMod.ModId,DrillKey,"");
                return status == "trained" || status == "referred";
            }
        }
        private bool InternStart { get { return doctorStore != null && doctorStore.startScenarioId != DoctorMod.ScenarioId; } }
        private int InductionDay { get { return InternStart ?
            ModHelper.GetModDataInt(DoctorMod.ModId, DoctorJoe.FirstDay, 1) : 1; } }
        private bool FirstClinicShift { get { return visitDay == InductionDay; } }
        private bool Teaching { get { return FirstClinicShift && !courierVisit; } }
        private string VisitKey => storyVisit == Clinic.StoryVisit.None ? ScheduledVisitKey : StoryVisitKey(storyVisit);
        private string StoryVisitKey(Clinic.StoryVisit visit) => DoctorStory.Prefix + "case." + visit + "." +
            (DoctorStory.Get("pending-day") > 0 && DoctorStory.Get("pending") == (int)visit ? DoctorStory.Get("pending-day") : visitDay) +
            (visit == Clinic.StoryVisit.InjuredSpacer ? "." + spacerVisitNumber : "");
        private string ScheduledVisitKey => dispatchVisit ? DispatchVisitKey(visitDay,areaDispatchVisit) : lateVisit ? "day"+visitDay+".late-patient" :
            courierVisit ? CourierKey : Teaching ? DrillKey : "day" + visitDay + ".counter-patient";
        private bool IntakeOpen => FirstClinicShift || PlateOpen ||
            ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".admitted",false);
        private bool IntakeReady => IntakeOpen && CalendarAdmissionIssue() == null && (Teaching ||
            SponsoredVisit && SponsoredReady(caseSeed) || DoctorRack.ReadyForReferral(caseSeed,referralTier) ||
            CanResumeDosedReferral() || CanAdmitWithoutGlucoseSampler(Clinic.CriticalCatalog.IndexForSeed(caseSeed)));
        private string CounterPreparationIssue()
        {
            if (CalendarAdmissionIssue() is string calendarIssue) return calendarIssue;
            int index = Clinic.CriticalCatalog.IndexForSeed(caseSeed);
            if (index < 0) return DoctorRack.ReferralIssue(caseSeed,referralTier);
            if (SponsoredVisit) return SponsoredChartIssue(caseSeed);
            return DoctorCriticalEquipment.DispatchIssue(index) ??
                DoctorSupplies.CriticalStockIssue(index,allowMissingGlucoseSampler:MayDelegateGlucoseCheck(index));
        }

        internal string VacantBedIntakeHint()
        {
            if (InternStart && StoreStation.Instance.dayCounter < InductionDay)
                return "Silva is coming tomorrow for my first shift.";
            if (FirstClinicShift && visitPending)
                return Teaching ? "Time to meet Silva at the counter." : "A courier is bringing an injured coworker to the counter.";
            // R3: the farewell day is held; the plate is not what keeps the bed empty.
            if (ClinicHeldToday && !FirstClinicShift) return "No clinic today.";
            bool canTakePatient = storyVisit == Clinic.StoryVisit.None ? IntakeOpen : StoryIntakeOpen;
            bool courierFinished = FirstClinicShift && courierVisit && storyVisit == Clinic.StoryVisit.None && !visitPending;
            if (!canTakePatient || (courierFinished && !DoctorKit.LicenseOnDisplay))
                return "To take patients, I need my Doctor plate in the display case left of the shutter.";
            if (visitPending && storyVisit == Clinic.StoryVisit.None && AtCounter())
            {
                if (!IntakeReady) return CounterPreparationIssue();
                return CanAdmitWithoutGlucoseSampler(Clinic.CriticalCatalog.IndexForSeed(caseSeed))
                    ? "A glucose sampler is optional. Medbay can check it instead."
                    : "The bedside is ready for this referral.";
            }
            if (!FirstClinicShift && storyVisit == Clinic.StoryVisit.None && DoctorRack.Tier >= 2 &&
                DoctorCriticalEquipment.BasicRackIssue() is string rackIssue)
            {
                if (rackIssue == "Fit a bag and mask.")
                    return "Critical referrals need a bag and mask on the rack. The supplier sells spares.";
                return string.Format(Texts.T("For critical referrals · {0}"),Texts.T(rackIssue));
            }
            if (!visitPending && storyVisit == Clinic.StoryVisit.None)
                return "The bed is free. Back to the counter.";
            return null;
        }
        private const string Waiting = "waiting";

        public void EnterShop(bool newDoctor)
        {
            // Both events fire inside an initialized Emporium. NewGameStarted
            // precedes InitialSave(), which allocates the native slot and run ID.
            if (EmporiumEntry.Instance == null) return;
            var store = PlayerStore.Instance;
            DoctorSupplies.BindChemistry(store);
            DoctorJoe.RegisterForShop(store);
            if (!newDoctor && shopLoaded && JoeAtCounter() && joeStore == store) return;
            if (!newDoctor && shopLoaded && store == doctorStore && visitDay == StoreStation.Instance.dayCounter &&
                (MaraAtCounter() || StoryAtCounter() || AtCounter() || MerchantAtCounter() || OfficerAtCounter() || SilvaAtCounter() ||
                 (doctorStore != null && PharmacySeller(doctorStore.currentClientInstance?.GetClientBlueprint())) ||
                 NamedMedicineAtCounter(doctorStore?.currentClientInstance?.GetClientBlueprint()) ||
                 (bedside != null && bedside.HasDayOneVisit))) return;
            ClearJoe();
            ClearVisit();
            shopLoaded = true;
            RefreshLauncher();
            doctorStore = DoctorJoe.IsDoctor(store) ? store : null;
            DoctorNamedMedicineDialogue.Active = doctorStore != null ? this : null;
            DoctorRack.Bind(doctorStore);
            DoctorReferralNetwork.RegisterForShop(store);
            if (bedside != null) bedside.SetShopContext(doctorStore != null);
            if (doctorStore == null)
            {
                if (!newDoctor && store.storeState == PlayerStore.StoreState.OPEN) QueueJoe(store.storeClientManager);
                return;
            }
            NetworkUpgrade.MarkUnlockedSilently(DoctorJoe.Booking);
            MigrateSecondReading();
            MigrateCounterVisits();
            MigrateSecondReadingEnding();
            DoctorKit.GrantStarter(store);
            DoctorKit.UpgradeSavedEquipment();
            IssueGuide();
            PrepareDay();
            // Native checkpoints normally resume before opening. A loaded open
            // shop has no serialized clientStack or currentClientInstance.
            if (!newDoctor && store.storeState == PlayerStore.StoreState.OPEN)
                QueueReferral(store.storeClientManager);
        }

        private void ClearVisit(bool leavingShop = false,bool sceneEnded = false)
        {
            bedside?.ClearSentinel(recordAbort: !sceneEnded);
            ClearMara();
            ClearDispatchFollowup();
            encounteredAreaCharts = null;
            EndPharmacyShift();
            CloseNativeMedicineCounter();
            ClearNamedMedicineCounter();
            ReturnReservedSupplies();
            ClearStory();
            if (watchedDisplay != null)
            {
                watchedDisplay.onSlotAddItemEndFunc -= DisplayChanged;
                watchedDisplay.onSlotRemoveItemEndFunc -= DisplayChanged;
                watchedDisplay = null;
            }
            customersGenerated = false;
            offeredSpacer = null;
            ClearSilva();
            RemoveQueuedOfficer();
            RemoveQueuedMerchant();
            if (visitor != null && doctorStore != null)
                doctorStore.storeClientManager.clientStack.Remove(visitor);
            visitGeneration++;
            visitPending = false;
            courierVisit = dispatchVisit = areaDispatchVisit = lateVisit = false;
            visitor = null;
            arrangedRoutineVisitor = null;
            returnToVisitor = false;
            releaseVisitor = false;
            selection = CounterChoice.None;
            visitDay = 0;
            if (!leavingShop && bedside != null)
            {
                bedside.EndSilvaVisit();
                bedside.EndDayOneVisit();
            }
        }

        private void LeaveShop(bool sceneEnded = false)
        {
            DoctorSupplies.BindChemistry(null);
            ClearJoe();
            // The departing scene may already have destroyed the native shop.
            // Reset the bedside chart only after its shop equipment is unbound.
            ClearVisit(leavingShop: true,sceneEnded: sceneEnded);
            routineQueue = null;
            beforeRoutineCustomers.Clear();
            routineCustomers.Clear();
            if (DoctorNamedMedicineDialogue.Active == this) DoctorNamedMedicineDialogue.Active = null;
            doctorStore = null;
            DoctorRack.Bind(null);
            if (bedside != null) bedside.SetShopContext(false);
        }

        public void Detach()
        {
            if (shopLoaded && EmporiumEntry.Instance != null && MaraAtCounter() && StoreUIManager.Instance != null)
                doctorStore.DismissCurrentClient(false,true,true);
            if (shopLoaded && EmporiumEntry.Instance != null && StoryAtCounter() && !IsTradeVisit && StoreUIManager.Instance != null)
                FinishStoryCounter();
            if (shopLoaded && EmporiumEntry.Instance != null && JoeAtCounter() && StoreUIManager.Instance != null)
                joeStore.DismissCurrentClient(false, true, true);
            if (shopLoaded && EmporiumEntry.Instance != null && SilvaAtCounter() && StoreUIManager.Instance != null)
            {
                silva.OnDismiss = null;
                doctorStore.DismissCurrentClient(false, true, true);
            }
            if (shopLoaded && EmporiumEntry.Instance != null && OfficerAtCounter() && StoreUIManager.Instance != null)
            {
                licensingOfficer.OnDismiss = null;
                doctorStore.DismissCurrentClient(false, true, true);
            }
            if (shopLoaded && EmporiumEntry.Instance != null && MerchantAtCounter() && StoreUIManager.Instance != null)
                doctorStore.DismissCurrentClient(false, true, true);
            if (shopLoaded && EmporiumEntry.Instance != null && doctorStore != null && visitor != null)
            {
                visitor.OnArrival = null;
                visitor.OnDismiss = null;
                if (AtCounter() && StoreUIManager.Instance != null) doctorStore.DismissCurrentClient(false, true, true);
                else doctorStore.storeClientManager.clientStack.Remove(visitor);
            }
            LeaveShop(sceneEnded: EmporiumEntry.Instance == null);
        }

        public void FinishDay()
        {
            if (doctorStore != null)
            {
                int day = StoreStation.Instance.dayCounter;
                DoctorSentinel.CloseDay(day);
                DoctorNightDesk.CloseNight(day);
            }
            ClearJoe();
            if (doctorStore != null && visitPending)
                ModHelper.SetModData(DoctorMod.ModId, ScheduledVisitKey, "missed");
            if (doctorStore != null) RetireFirstCaseThought();
            ClearVisit();
        }

        private void IssueGuide()
        {
            if (ModHelper.GetModDataBool(DoctorMod.ModId, "guideIssued", false)) return;
            if (DoctorGuide.TryIssue(doctorStore))
                ModHelper.SetModDataBool(DoctorMod.ModId, "guideIssued", true);
        }

        private void PrepareDay()
        {
            int day = StoreStation.Instance.dayCounter;
            if (visitDay == day) return;
            ClearVisit();
            visitDay = day;
            if (day < InductionDay) return;
            courierVisit = FirstClinicShift && DrillResolved;
            dispatchVisit = !FirstClinicShift && RestoreDispatch(day);
            lateVisit = !FirstClinicShift && ModHelper.GetModDataBool(DoctorMod.ModId,"day"+day+".late-accepted",false);
            ReadVisitStatus();
        }
        private void QueueAutomaticLateAppointment()
        {
            if (!customersGenerated || FirstClinicShift || lateVisit || dispatchVisit || paidReplyPending ||
                storyClient!=null || visitor!=null ||
                doctorStore.storeState!=PlayerStore.StoreState.OPEN || bedside != null &&
                (bedside.HasDayOneVisit || bedside.HasSilvaVisit || bedside.HasCriticalDrill || bedside.HasSentinelProcedure)) return;

            bool storyCompleted = DoctorStory.Get("slot-day") == visitDay &&
                DoctorStory.Get("pending") == 0 && DoctorStory.Get("reply-visit") == 0;
            if (!storyCompleted)
            {
                if (visitPending) return;
                string ordinary = ModHelper.GetModData(DoctorMod.ModId,"day"+visitDay+".counter-patient","");
                if (ordinary != "referred" && !ordinary.StartsWith("settled/",StringComparison.Ordinal)) return;
            }
            if (!DoctorReferralNetwork.WalkInSignOnDisplay(doctorStore) || !PlateOpen) return;
            ModHelper.SetModDataBool(DoctorMod.ModId,"day"+visitDay+".late-accepted",true);
            lateVisit=true;
            ReadVisitStatus();
            QueuePatient(doctorStore.storeClientManager);
        }

        private void ReadVisitStatus()
        {
            string status = ModHelper.GetModData(DoctorMod.ModId, VisitKey, "");
            if (status == "") ModHelper.SetModData(DoctorMod.ModId, VisitKey, Waiting);
            visitPending = status == "" || status == Waiting;
            paidReplyPending = !Teaching && !visitPending && ModHelper.GetModDataBool(DoctorMod.ModId, VisitKey + ".reply-pending", false);
        }

        public void QueueReferral(StoreClientManager manager)
        {
            if (!shopLoaded || manager == null) return;
            if (doctorStore == null) { QueueJoe(manager); return; }
            if (manager != doctorStore.storeClientManager) return;
            PrepareDay();
            DoctorKit.GrantStarter(doctorStore);
            IssueGuide();
            DoctorReferralNetwork.DeliverWalkInSign(doctorStore);
            if (visitDay < InductionDay) return;
            customersGenerated = true;
            if (DoctorNightDesk.Has(DoctorNightDesk.Introduction)) DoctorStory.Opening(visitDay);
            DoctorStory.ChengMemorial(doctorStore, visitDay);
            DoctorNightDesk.PostWardIntakes(visitDay);
            IssueSilvaJournal();
            CountResearchOpening();
            QueueSilvaEnding();
            QueueCounterConsequences();
            if (!FirstClinicShift && watchedDisplay == null)
            {
                watchedDisplay = EmporiumEntry.Instance.showcaseElement;
                if (watchedDisplay != null)
                {
                    watchedDisplay.onSlotAddItemEndFunc += DisplayChanged;
                    watchedDisplay.onSlotRemoveItemEndFunc += DisplayChanged;
                }
            }
            QueueSilva(manager);
            SyncPatientQueue(manager);
            ArrangeRoutinePatient(manager);
            QueueOfficer(manager);
            QueueMerchant(manager);
            QueueMara(manager);
            QueueDispatchFollowup(manager);
            KeepWardReportAheadOfExaminer(manager);
            QueueLunConsultation(manager);
        }

        internal void RememberBeforeRoutineCustomers(StoreClientManager manager)
        {
            if (manager == null || doctorStore == null || manager != doctorStore.storeClientManager) return;
            routineQueue = manager;
            routineQueueDay = StoreStation.Instance.dayCounter;
            routineCustomers.Clear();
            beforeRoutineCustomers.Clear();
            beforeRoutineCustomers.UnionWith(manager.clientStack);
        }

        internal void RememberRoutineCustomers(StoreClientManager manager)
        {
            if (manager == null || manager != routineQueue || routineQueueDay != StoreStation.Instance.dayCounter) return;
            // These host hooks bracket the ordinary pool and the adjacent wanted
            // and Aug passes. Keep references so native deduplication still wins.
            routineCustomers.Clear();
            foreach (var client in manager.clientStack)
                if (client != null && !beforeRoutineCustomers.Contains(client) &&
                    string.IsNullOrEmpty(client.sourceModId) && string.IsNullOrEmpty(client.eventSourceId) &&
                    (client.clientIntent == StoreClient.ClientIntent.BUY || client.clientIntent == StoreClient.ClientIntent.SELL ||
                     client.clientIntent == StoreClient.ClientIntent.SELLNBUY) && !PriorityCustomer(client))
                    routineCustomers.Add(client);
        }

        private bool PriorityCustomer(StoreClient client)
        {
            return client != null && (client == silva || client.isAug || client.isWanted || client.isStealthWanted ||
                client.isSecurity || client.clientIntent == StoreClient.ClientIntent.INSPECTION ||
                client.clientIntent == StoreClient.ClientIntent.RENT || client.clientIntent == StoreClient.ClientIntent.LOAN_SHARK);
        }

        private void ArrangeRoutinePatient(StoreClientManager manager)
        {
            if (visitor == null || arrangedRoutineVisitor == visitor || !visitPending || paidReplyPending || FirstClinicShift ||
                lateVisit || dispatchVisit || manager != routineQueue || routineQueueDay != visitDay || routineCustomers.Count == 0) return;
            var queue = manager.clientStack;
            int current = queue.IndexOf(visitor);
            if (current < 0) return;
            arrangedRoutineVisitor = visitor;
            int priority = queue.FindLastIndex(PriorityCustomer);
            var gaps = new List<int>(routineCustomers.Count + 1);
            foreach (var trade in routineCustomers)
            {
                int index = queue.IndexOf(trade);
                if (index > priority) gaps.Add(index);
            }
            if (gaps.Count == 0) return;
            gaps.Add(gaps[gaps.Count - 1] + 1);
            // Reopen the same shop on the same day without rerolling the queue gap
            // or consuming the base game's random stream.
            int draw = Clinic.ClinicSession.ReferralSeed(visitDay, doctorStore.runID + "/walk-in");
            int target = gaps[draw % gaps.Count];
            if (current < target) target--;
            if (current == target) return;
            var patient = queue[current];
            queue.RemoveAt(current);
            queue.Insert(target, patient);
        }

        private void DisplayChanged(GameItem item, GameInventory inventory, SlotMarker slot)
        {
            if (item.identifier == DoctorKit.LicensePlate && customersGenerated && doctorStore != null)
                SyncPatientQueue(doctorStore.storeClientManager);
        }

        private void SyncPatientQueue(StoreClientManager manager)
        {
            if (SpacerFollowupPending && (bedside == null || !bedside.HasDayOneVisit) && TryQueueStory(manager)) return;
            if (paidReplyPending)
            {
                if (bedside == null || !bedside.HasDayOneVisit || !bedside.Visible) QueuePatient(manager, true);
                return;
            }
            if (bedside != null && bedside.HasDayOneVisit) return;
            if (!lateVisit && !dispatchVisit && !FirstClinicShift && visitor == null &&
                OrderedDispatch == OverflowOrder && TryQueueStory(manager)) return;
            if (!lateVisit && !dispatchVisit && !FirstClinicShift && visitor==null && storyVisit==Clinic.StoryVisit.None &&
                PlateOpen && !StoryPrecedesDispatch(manager))
                TryActivateDispatch();
            if (!lateVisit && !dispatchVisit && TryQueueStory(manager)) return;
            if (IntakeOpen) { QueuePatient(manager); return; }
            if (visitor != null && !AtCounter() && manager.clientStack.Remove(visitor))
            {
                visitor.OnArrival = null;
                visitor.OnDismiss = null;
                visitor = null;
            }
        }

        private void RecallConversation(StoreClient client)
        {
            int priorVisit=ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",0);
            if (priorVisit==2 && client.mainDialogue!=null &&
                ModHelper.GetModDataInt(DoctorMod.ModId,ModHelper.GetModData(DoctorMod.ModId,VisitKey+".return-source","")+".aid-paid",0)>0)
            {
                client.mainDialogue.SetText(client.displayName,Texts.T("The fund helped pay for that shot. How much should I set aside this time?"));
                return;
            }
            if (priorVisit>0 && client.mainDialogue!=null)
                client.mainDialogue.SetText(client.displayName,Texts.T(priorVisit==2 ?
                    "My hands settled after that shot. Can I try getting through a shift without it?" :
                    priorVisit==3 ? "I brought the empty injector. I want to stop reaching for it." :
                    "I rested for two days. I can hold a cup now. What about the night shift?"));
        }

        private const string RecoveryDueKey="clinic.recovery-due", RecoverySourceKey="clinic.recovery-source";
        private int PendingRecovery(int draw)
        {
            int due=ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryDueKey,0);
            if (due==0 || due>visitDay || referralTier<3) return 0;
            int seed=Clinic.CriticalCatalog.Seed(draw,Clinic.CriticalCatalog.HalfShift);
            return DoctorRack.ReadyForReferral(seed,referralTier) ? seed : 0;
        }
        private void FileRecoveryReturn(int credits)
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",0)>0)
            {
                if (ModHelper.GetModData(DoctorMod.ModId,VisitKey+".return-source","")==
                    ModHelper.GetModData(DoctorMod.ModId,RecoverySourceKey,""))
                    ModHelper.SetModDataInt(DoctorMod.ModId,RecoveryDueKey,0);
                return;
            }
            if (credits<=0 || ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryDueKey,0)>0 ||
                !ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".return-agreed",false)) return;
            int kind=Clinic.CriticalCatalog.IndexForSeed(caseSeed)==24 ? 3 :
                ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.expense."+EncounterId+".shot",0)>0 ? 2 : 1;
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.recovery-delays",0);
            ModHelper.SetModData(DoctorMod.ModId,RecoverySourceKey,VisitKey);
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.recovery-kind",kind);
            ModHelper.SetModDataInt(DoctorMod.ModId,RecoveryDueKey,visitDay+2);
        }

        private void QueuePatient(StoreClientManager manager, bool replyOnly = false)
        {
            string visitorId = courierVisit ? DoctorVisitor.CourierId : DoctorVisitor.Id;
            if ((!visitPending && !replyOnly) || visitor != null || manager.clientStack.Exists(c => c != null && c.identifier == visitorId)) return;
            int generation = visitGeneration;
            referralTier = ModHelper.GetModDataInt(DoctorMod.ModId, VisitKey + ".tier", 0);
            caseSeed = FirstClinicShift ? Clinic.ClinicSession.CourierWoundSeed : Clinic.ClinicSession.ReferralSeed(visitDay, doctorStore.runID);
            if (referralTier == 0)
            {
                referralTier = DoctorRack.Tier;
                int desk = !FirstClinicShift && !lateVisit && !dispatchVisit ? DoctorNightDesk.BookedCommunityReferral(visitDay) : 0;
                bool normal=!FirstClinicShift && !lateVisit && !dispatchVisit;
                int returning=0;
                int followup=normal ? SelectReturn(caseSeed,ref desk,out returning) : 0;
                DoctorCalendar.Event? calendarOffer = null;
                int drawnSeed = desk != 0 ? desk : areaDispatchVisit ? AreaDispatchSeed : dispatchVisit ? BookedDispatchSeed(visitDay) :
                    lateVisit ? DrawLatePatient(caseSeed) : followup != 0 ? followup : DrawPatient(caseSeed,out calendarOffer);
                caseSeed = desk!=0 || followup!=0 || dispatchVisit ? drawnSeed : RevolutionCandidate(drawnSeed);
                if (desk==0 && returning!=0 && caseSeed==returning)
                {
                    string source=ModHelper.GetModData(DoctorMod.ModId,RecoverySourceKey,"");
                    ModHelper.SetModData(DoctorMod.ModId,VisitKey+".return-source",source);
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.recovery-kind",1));
                    string portrait=ModHelper.GetModData(DoctorMod.ModId,source+".portrait","");
                    if (portrait.Length>0) ModHelper.SetModData(DoctorMod.ModId,VisitKey+".portrait",portrait);
                }
                if (desk != 0 && caseSeed == desk)
                {
                    ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".night-referral",true);
                    string recheck = DoctorNightDesk.CommunityRecheckPortrait(desk);
                    if (recheck.Length > 0)
                    {
                        ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".night-recheck",true);
                        ModHelper.SetModData(DoctorMod.ModId,VisitKey+".portrait",recheck);
                    }
                }
                ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".seed", caseSeed);
                if (caseSeed == drawnSeed && calendarOffer is DoctorCalendar.Event active) SaveCalendarOffer(active);
                SaveComplicationRisk();
                if (normal && desk==0 && followup==0 && !ModHelper.GetModDataBool(DoctorMod.ModId,"clinic.disable-rebleed",false))
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".rebleed",-2);
                if (SponsoredVisit && DoctorNightDesk.PairPatient(caseSeed) &&
                    Clinic.CriticalCatalog.IndexForSeed(caseSeed)==Clinic.CriticalCatalog.GateCrossfire)
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".rebleed",1+(int)(((uint)caseSeed/7)%3));
                int chart120=Clinic.CriticalCatalog.IndexForSeed(caseSeed);
                if (normal && desk==0 && followup==0 && referralTier==4 && VisitPayer=="Clinic patient" &&
                    chart120>=0 && !Clinic.CriticalCatalog.IsAppointment(chart120) &&
                    !ModHelper.GetModDataBool(DoctorMod.ModId,"clinic.disable-urgent-cover",false))
                {
                    var care=Clinic.CriticalCatalog.Get(chart120);
                    string approved=care.Has(Clinic.Care.Blood) ? "blood_bag" :
                        care.Has(Clinic.Care.Infect) ? "doctor_broadguard" :
                        care.Has(Clinic.Care.Flow|Clinic.Care.Salts) ? "doctor_clearflow" : null;
                    if (approved!=null && Clinic.CriticalCatalog.Acuity(chart120,care,4,0)>=Clinic.CaseAcuity.Hard)
                    {
                        ModHelper.SetModData(DoctorMod.ModId,"clinic.expense."+EncounterId+".approved",approved);
                        ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".urgent-cover",1);
                    }
                }
                ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".budget", ClinicInvoice.Budget(caseSeed,referralTier,OverflowVisit));
                if (FirstClinicShift) ClinicInvoice.RecordCourierTariff(VisitKey);
                else ClinicInvoice.RecordServiceBase(VisitKey,referralTier,ClinicInvoice.CaseAllowance(caseSeed));
                ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".tier", referralTier);
            }
            else
            {
                // A 0.9.1 checkpoint recorded the tier only. Preserve that day's original patient.
                caseSeed = ModHelper.GetModDataInt(DoctorMod.ModId, VisitKey + ".seed", Clinic.ClinicSession.LegacyReferralSeed(caseSeed));
                if (ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".budget",0) == 0)
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".budget",ClinicInvoice.Budget(caseSeed,referralTier,OverflowVisit,legacy:true));
                if (reservedEncounter == null)
                    DoctorSupplies.Release(EncounterId, RecordDose);
            }
            // R5 step 7: who pushes a Night-ward lift cot is decided once, when the call is first queued.
            if (!Teaching && Clinic.CriticalCatalog.IsWardLift(Clinic.CriticalCatalog.IndexForSeed(caseSeed)))
                DecideWardPorter(caseSeed, ModHelper.GetModData(DoctorMod.ModId, VisitKey + ".portrait", "").Length > 0);
            var client = DoctorVisitor.Build(caseSeed, Teaching, referralTier);
            if (!Teaching)
            {
                string fallbackPortrait = Clinic.CriticalCatalog.IsQuietRecovery(caseSeed) ?
                    ModHelper.GetModData(DoctorMod.ModId,QuietRecoveryPortrait,"") :
                    Clinic.CriticalCatalog.IsBoughtOxymore(caseSeed) ?
                    ModHelper.GetModData(DoctorMod.ModId,OxymoreFollowupPortrait,"") : "";
                client.spriteName = ModHelper.GetModData(DoctorMod.ModId,VisitKey+".portrait",
                    string.IsNullOrEmpty(fallbackPortrait) ? client.spriteName : fallbackPortrait);
                ModHelper.SetModData(DoctorMod.ModId,VisitKey+".portrait",client.spriteName);
            }
            bool Current() => generation == visitGeneration && visitor == client && AtCounter();
            client.OnArrival = () =>
            {
                if (generation != visitGeneration || visitor != client) return;
                if (replyOnly)
                {
                    EnsureDispatchFollowup();
                    client.mainDialogue = ThankAfterCare(false);
                    return;
                }
                MarkRevolutionOpportunity();
                if (QuietRetailChosen)
                {
                    ConfigureQuietRetail(client);
                    return;
                }
                bool ready = IntakeReady;
                DoctorVisitor.RefreshInterview(client, caseSeed, Teaching, ready,
                    choice => { if (Current()) selection = choice; }, referralTier, InternStart, () => Current() && IntakeOpen,
                    OverflowVisit, VisitBudget, ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-referral",false),SponsoredVisit,
                    ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-recheck",false),BuildingFinance,
                    DoctorNightDesk.RideWardChoice(VisitKey),DoctorNightDesk.OneNameHouseholdScope(VisitKey),CalendarWitness() ?? CounterRecordLine(),
                    preparation: IntakeOpen && !ready ? CounterPreparationIssue() : null);
                RecallConversation(client);
                if (log != null) log.Log("Doctor: clinic visitor arrived at the counter, day " + visitDay + ".");
            };
            client.OnDismiss = () =>
            {
                if (generation != visitGeneration || visitor != client) return;
                // An external dismissal can remove the escort after admission;
                // ongoing care still belongs to this clinic and remains payable.
                if (visitPending && (bedside == null || !bedside.HasDayOneVisit))
                {
                    visitPending = false;
                    ModHelper.SetModData(DoctorMod.ModId, VisitKey, "referred");
                }
                if (bedside != null && bedside.HasSilvaVisit) bedside.EndSilvaVisit();
                if (!visitPending && bedside != null && bedside.HasDayOneVisit && !bedside.Visible) bedside.EndDayOneVisit();
                visitor = null;
                selection = CounterChoice.None;
                returnToVisitor = false;
                thankDialogueOpen = releaseVisitor = false;
                if (dispatchVisit && (bedside==null || !bedside.HasDayOneVisit))
                {
                    bool deferred=ModHelper.GetModData(DoctorMod.ModId,VisitKey,"")=="referred";
                    if (SponsoredVisit && deferred)
                    {
                        DoctorNightDesk.ReleaseSponsor(caseSeed);
                        ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,0);
                    }
                    else if (deferred) ModHelper.SetModDataInt(DoctorMod.ModId,areaDispatchVisit ? AreaDueKey : DispatchDue,visitDay+7);
                    ModHelper.SetModDataInt(DoctorMod.ModId,DispatchActiveDay,0);
                    ModHelper.SetModDataBool(DoctorMod.ModId,DispatchActiveArea,false);
                    dispatchVisit=areaDispatchVisit=false;
                    ReadVisitStatus();
                    SyncPatientQueue(manager);
                    return;
                }
                if (Teaching && DrillResolved)
                {
                    courierVisit = true;
                    ReadVisitStatus();
                    SyncPatientQueue(manager);
                }
            };
            manager.AddClient(client);
            int index = manager.clientStack.IndexOf(client);
            if (index < 0) return;
            // A Doctor start opens with Silva. An existing shop keeps its native queue order.
            int firstDayPosition = Teaching ? 0 : Math.Min(1, manager.clientStack.Count - 1);
            if (FirstClinicShift && !InternStart && index != firstDayPosition)
            {
                manager.clientStack.RemoveAt(index);
                manager.clientStack.Insert(firstDayPosition, client);
            }
            visitor = client;
            if (ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-referral",false))
                DoctorNightDesk.CommunityReferralQueued(caseSeed);
            ArrangeRoutinePatient(manager);
            if (log != null) log.Log("Doctor: queued clinic visitor for day " + visitDay + ".");
        }

        private bool HoldCounterDialogue
        {
            get
            {
                bool mentorSpeaking = SilvaAtCounter() || (Teaching && AtCounter());
                return thankDialogueOpen || (mentorSpeaking && (bedside == null || !bedside.HasSilvaVisit));
            }
        }

        internal bool OpenBedsideFromSign()
        {
            if (HoldCounterDialogue) return false;
            if (OfferSpacerAtCounter(true)) return false;
            if (doctorStore == null || bedside.HasDayOneVisit || bedside.HasSilvaVisit)
            {
                bedside.Visible = true;
                return true;
            }
            DoctorKit.GrantStarter(doctorStore);
            if (AtCounter())
            {
                returnToVisitor = true;
                DialogUIManager.Instance.InterruptDialog();
            }
            bedside.OpenRack();
            return true;
        }

        private bool AtCounter()
        {
            return visitor != null && doctorStore != null && doctorStore.currentClientInstance != null &&
                doctorStore.currentClientInstance.GetClientBlueprint() == visitor;
        }

        private bool ShowCureMorningThought()
        {
            if (doctorStore.currentClientInstance != null || bedside?.Visible == true) return false;
            var dialogue = DialogUIManager.Instance;
            if (dialogue == null || dialogue.currentDialog != null || dialogue.HasPausedConversation ||
                !DoctorSentinel.CureMorningThoughtDue || RackWindowOpen) return false;
            var thought = new Dialogue().SetText("PLAYER", Texts.T(DoctorSentinel.CureMorningThought));
            if (!dialogue.StartDialogue(thought, false)) return false;
            DoctorSentinel.MarkCureMorningThought();
            return true;
        }

        private void HandleCounter()
        {
            if (leaveDispatchFollowup!=null) { var leave=leaveDispatchFollowup; leaveDispatchFollowup=null;leave();return; }
            if (sentinelReply != null) { var reply = sentinelReply; sentinelReply = null; reply(); return; }
            if (ShowMerchantReply()) return;
            WithdrawFiledMaraLog();
            ObservePharmacy();
            ObserveNamedMedicineDeparture();
            ObserveNativeMedicineCounter();
            if (HandleStoryCounter()) return;
            OfferSpacerAtCounter();
            // The shop can dismiss an escort during care, or reload after payment
            // but before the signed reply. Restore only their dialogue in that case.
            if (paidReplyPending && visitor == null && customersGenerated &&
                (bedside == null || !bedside.HasDayOneVisit || !bedside.Visible))
            {
                if (bedside != null && bedside.HasDayOneVisit) bedside.EndDayOneVisit();
                QueuePatient(doctorStore.storeClientManager, true);
            }
            if (nextSilvaAction != null)
            {
                var action = nextSilvaAction;
                nextSilvaAction = null;
                action();
                return;
            }
            if (officerReply != null)
            {
                var reply = officerReply;
                officerReply = null;
                if (OfficerAtCounter()) reply();
                return;
            }
            if (officerReadyToLeave && OfficerAtCounter())
            {
                officerReadyToLeave = false;
                doctorStore.DismissCurrentClient(false, true, true);
                return;
            }
            if (!AtCounter())
            {
                if (ShowCureMorningThought()) return;
                QueueAutomaticLateAppointment();
                return;
            }
            if (thankDialogueOpen) return;
            // The next native customer can be auto-called on dismissal. Wait
            // until the receipt closes so their introduction stays visible.
            if (releaseVisitor && bedside != null && bedside.Visible && bedside.HasDayOneVisit) return;
            if (releaseVisitor && paidReplyPending)
            {
                DialogUIManager.Instance.StartDialogue(ThankAfterCare(false), true);
                return;
            }
            if (selection == CounterChoice.Refer && Teaching)
            {
                selection = CounterChoice.None;
                thankDialogueOpen = true;
                var teacher = visitor;
                int skipGeneration = visitGeneration;
                var farewell = new Dialogue().SetText(DoctorVisitor.MentorName,
                    Texts.T("All right. I'll take the manikin back up."));
                farewell.SetEndAction(() =>
                {
                    if (skipGeneration != visitGeneration || visitor != teacher || !AtCounter()) return;
                    thankDialogueOpen = false;
                    releaseVisitor = true;
                });
                DialogUIManager.Instance.StartDialogue(farewell, true);
                return;
            }
            if (releaseVisitor || selection == CounterChoice.Refer)
            {
                if (selection == CounterChoice.Refer && ReplyToRefusal()) return;
                if (selection == CounterChoice.Refer && Clinic.CriticalCatalog.IsBoughtOxymore(caseSeed)) CloseNativeMedicineFollowup();
                if (selection == CounterChoice.Refer && Clinic.CriticalCatalog.IsQuietRecovery(caseSeed)) CompleteQuietRecovery();
                if (selection==CounterChoice.Refer && ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",0)>0)
                    FileRecoveryReturn(0);
                releaseVisitor = false;
                selection = CounterChoice.None;
                doctorStore.DismissCurrentClient(false, true, true);
                return;
            }
            if (selection == CounterChoice.None)
            {
                if (returnToVisitor && bedside != null && !bedside.Visible && !RackWindowOpen)
                {
                    returnToVisitor = false;
                    if (QuietRetailChosen) return;
                    int current = visitGeneration;
                    var speaker = visitor;
                    bool ready = IntakeReady;
                    Dialogue prompt = DoctorVisitor.RefreshInterview(visitor, caseSeed, Teaching, ready,
                        choice => { if (current == visitGeneration && visitor == speaker && AtCounter()) selection = choice; },
                        referralTier, InternStart, () => current == visitGeneration && visitor == speaker && AtCounter() && IntakeOpen,
                        OverflowVisit, VisitBudget, ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-referral",false),SponsoredVisit,
                        ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-recheck",false),BuildingFinance,
                        DoctorNightDesk.RideWardChoice(VisitKey),DoctorNightDesk.OneNameHouseholdScope(VisitKey),CalendarWitness() ?? CounterRecordLine(),
                        preparation: IntakeOpen && !ready ? CounterPreparationIssue() : null);
                    RecallConversation(visitor);
                    DialogUIManager.Instance.StartDialogue(prompt, true);
                }
                return;
            }
            var choiceMade = selection;
            selection = CounterChoice.None;
            if (choiceMade == CounterChoice.QuietRetail)
            {
                BeginQuietRetail();
                return;
            }
            if (!IntakeOpen || QuietRetailChosen) return;
            // SelectChoice reads its current dialogue again after invoking a
            // choice action. Interrupt only after that callback has returned.
            DialogUIManager.Instance.InterruptDialog();
            EnsureView();
            if (choiceMade == CounterChoice.Setup || !IntakeReady)
            {
                returnToVisitor = true;
                bedside.OpenRack();
                return;
            }
            if (!visitPending || bedside.HasDayOneVisit) return;
            int generation = visitGeneration;
            if (Teaching)
            {
                var teacher = visitor;
                bedside.StartSilvaLesson(1, () =>
                {
                    if (generation != visitGeneration || visitor != teacher || !AtCounter() || !visitPending) return;
                    visitPending = false;
                    ModHelper.SetModData(DoctorMod.ModId, VisitKey, "trained");
                    if (bedside.HasSilvaVisit) bedside.EndSilvaVisit();
                    DialogUIManager.Instance.StartDialogue(ThankAfterCare(true), true);
                });
                return;
            }
            string runId = doctorStore.runID;
            int slot = doctorStore.saveSlotId;
            if (!PrepareMedicalSupplies(generation))
            {
                returnToVisitor = true;
                bedside.OpenRack();
                return;
            }
            RecordRevolutionPaperwork();
            if (Clinic.ClinicSession.IsBuildingSecondOpinion(caseSeed) && BuildingFinance == 0)
            {
                bool voucher = choiceMade == CounterChoice.AcceptNamed;
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".building-finance",voucher ? 1 : 2);
            }
            int chart = Clinic.CriticalCatalog.IndexForSeed(caseSeed);
            if (chart == Clinic.CriticalCatalog.PatrolBlackout)
                ClinicInvoice.KeepNewPatrolSlipPrivate(VisitKey);
            if (chart == Clinic.CriticalCatalog.OneNameMissing && DoctorNightDesk.OneNameHouseholdScope(VisitKey)==0)
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".household-notice",1);
            receiptStandingChange = 0;
            ConfigureInvoice();
            string factionName = DoctorVisitor.FactionName(caseSeed, referralTier);
            bedside.ConfigureReceiptStanding(() => ReceiptStandingText(factionName));
            if (chart == Clinic.CriticalCatalog.OneRideApproved)
                DoctorNightDesk.RecordRideWardChoice(VisitKey,choiceMade == CounterChoice.AcceptNamed);
            else if (!Clinic.CriticalCatalog.IsChase(chart)) DoctorNightDesk.AuthorizeWardIntakeCopy(VisitKey,chart);
            if (chart == Clinic.CriticalCatalog.RedTag) DoctorNightDesk.RecordRedTagIntake(VisitKey,SponsoredVisit);
            string patient = chart == Clinic.CriticalCatalog.PatrolBlackout ? DoctorVisitor.AccompaniedPatient(VisitKey,visitor.spriteName,security:true) :
                chart is Clinic.CriticalCatalog.RedTag or Clinic.CriticalCatalog.SecondWorkOrder ?
                    DoctorVisitor.AccompaniedPatient(VisitKey,visitor.spriteName,female:true) :
                courierVisit || Clinic.CriticalCatalog.IsWardLift(chart) || Clinic.CriticalCatalog.IsEastFreight(chart) ||
                Clinic.CriticalCatalog.IsChase(chart) || chart == Clinic.CriticalCatalog.OneNameMissing ||
                chart == Clinic.CriticalCatalog.ServiceStepsBoot || Clinic.CriticalCatalog.IsSponsoredRod(caseSeed) ||
                Clinic.CriticalCatalog.IsRevolutionSeed(caseSeed) || Clinic.CriticalCatalog.AllowsStaffedTakeover(chart)
                ? DoctorVisitor.AccompaniedPatient(VisitKey, visitor.spriteName) : DoctorVisitor.PatientSprite(visitor);
            string history = ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-recheck",false) ?
                DoctorNightDesk.RecheckHistory : Clinic.ClinicSession.ReferralHistory(caseSeed, referralTier);
            RetireFirstCaseThought();
            bedside.StartDayOneVisit((credits, satisfaction) => SettleVisit(generation, runId, slot, credits, satisfaction),
                caseSeed, patient, history, referralTier, DoubleDiseaseComplications(VisitKey),CalendarWitness());
            bedside.BindBodyExam(VisitKey);
            bedside.BindEquipmentCharges(VisitKey);
            bedside.BindUnsafeCare(EncounterId);
            bedside.BindBandageStock(EncounterId);
            if (chart == Clinic.CriticalCatalog.OneRideApproved) ConfigureOneRideFinance(generation,runId,slot);
            ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".admitted",true);
            RecordAreaEncounter(chart);
            if (Clinic.CriticalCatalog.IndexForSeed(caseSeed)>=0) bedside.RestoreCriticalDoses(SavedDose);
            bedside.RestoreMedicalDoses(SavedTreatment,DoctorSupplies.DoseCount(EncounterId,Clinic.ClinicSession.EpinephrineKey),
                DoctorSupplies.RestoreSalveSite(EncounterId));
            bedside.Visible = true;
            ConfirmDeviceExamples(chart);
            if (log != null) log.Log("Doctor: accepted native referral, day " + visitDay + ", slot " + slot + ".");
        }

        private bool SettleVisit(int generation, string runId, int slot, int credits, int satisfaction)
        {
            if (!shopLoaded || EmporiumEntry.Instance == null || generation != visitGeneration ||
                doctorStore == null || doctorStore.runID != runId || doctorStore.saveSlotId != slot ||
                !DoctorJoe.IsDoctor(doctorStore) || StoreStation.Instance.dayCounter != visitDay) return false;
            if (satisfaction < 0 || satisfaction > 100 ||
                (credits != 0 && credits != 100 && credits != 150 && credits != 200)) return false;
            string receipt = "settled/" + credits + "/" + satisfaction;
            int supplies = DoctorSupplies.Expense(EncounterId), equipment = bedside.EquipmentCharge;
            int budget = VisitBudget;
            var (fee,bonus,payment) = ClinicInvoice.ScoredPayment(credits,satisfaction,VisitPayer,
                ClinicInvoice.SavedServiceBase(VisitKey),supplies+equipment,budget,bedside.AssessmentOnlyHandover);
            int aid=VisitPayer=="Clinic patient" && !dispatchVisit ?
                ClinicInvoice.PostedGrant(VisitKey,EncounterId,fee,budget,supplies) : 0;
            payment+=aid;
            string prior = ModHelper.GetModData(DoctorMod.ModId, VisitKey, "");
            if (prior != Waiting)
            {
                return prior == receipt && EnsureDispatchFollowup();
            }

            // The named faction survives an escort's departure and checkpoint reload.
            // Grade I practice and the farewell have no settlement callback.
            string factionId = ModHelper.GetModData(DoctorMod.ModId,VisitKey+".revolution-faction",
                DoctorVisitor.FactionFor(caseSeed, referralTier));
            int points = ClinicInvoice.UnsafeCareStandingChange(EncounterId);
            var faction = points == 0 ? null : StoreReputation.GetStoreReputation(factionId);
            if (points != 0 && faction == null) return false;
            int balance = doctorStore.playerCash;
            int favor = doctorStore.wildFavor;
            int dispatchOrder = dispatchVisit && !areaDispatchVisit ? OrderedDispatch : 0;
            int areaOrder = areaDispatchVisit ? AreaDispatchSeed : 0;
            bool oxymoreFollowup = Clinic.CriticalCatalog.IsBoughtOxymore(caseSeed);
            bool quietRecovery = Clinic.CriticalCatalog.IsQuietRecovery(caseSeed);
            int quietDue = quietRecovery ? ModHelper.GetModDataInt(DoctorMod.ModId,QuietRecoveryDue,0) : 0;
            double standing = faction == null ? 0 : faction.GetReputationExact();
            try
            {
                ModHelper.SetModData(DoctorMod.ModId, VisitKey, receipt);
                var result = bedside.Disposition;
                string role = result == Clinic.VisitDisposition.ElectiveDeferred ? "Clinic patient" :
                    DoctorVisitor.WitnessRole(visitor == null ? factionId : visitor.clientFaction,caseSeed);
                if (Clinic.CriticalCatalog.IsChase(Clinic.CriticalCatalog.IndexForSeed(caseSeed)))
                {
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".chase-filed-strips",bedside.RecordedChaseStrips);
                    ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".chase-observed-recovery",bedside.RecordedChaseRecovery);
                    if (result == Clinic.VisitDisposition.Death && !AtCounter()) role="Medbay attendant";
                }
                ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".disposition", (int)result);
                ClinicInvoice.RecordOutcome(VisitKey,result);
                RecordRevolutionWardOutcome(result);
                ModHelper.SetModData(DoctorMod.ModId, VisitKey + ".speaker", role);
                ModHelper.SetModData(DoctorMod.ModId,VisitKey+".payer",VisitPayer);
                if (Clinic.CriticalCatalog.IndexForSeed(caseSeed) == Clinic.CriticalCatalog.OneRideApproved)
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".ride-route",bedside.RecordedRideRoute);
                if (Clinic.CriticalCatalog.IndexForSeed(caseSeed) == Clinic.CriticalCatalog.SecondWorkOrder)
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".work-order-report",bedside.SecondWorkOrderReport);
                if (Clinic.CriticalCatalog.IndexForSeed(caseSeed) == Clinic.CriticalCatalog.OneNameMissing)
                    ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".exposure-badge-handoff",(int)bedside.RecordedExposureBadge);
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".aid-paid",aid);
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".paid",payment);
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".equipment-charge",equipment);
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".uncovered",fee+supplies+equipment+bonus.GetValueOrDefault()-payment);
                bedside.FileObservations(VisitKey);
                if (BuildingFinance == 1 || RideFinance == 1)
                    ClinicInvoice.RecordBuildingCharge(VisitKey,payment > 0 ? visitDay : 0,payment);
                ModHelper.SetModDataBool(DoctorMod.ModId, VisitKey + ".reply-pending", true);
                if (dispatchOrder != 0) ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,0);
                if (areaOrder != 0) ModHelper.SetModDataInt(DoctorMod.ModId,AreaSeedKey,0);
                if (oxymoreFollowup) CloseNativeMedicineFollowup();
                if (quietRecovery) CompleteQuietRecovery();
                if (payment > 0) ModHelper.AddCredit(payment, false);
                if (points != 0)
                {
                    StoreReputation.ModReputation(factionId, points, false);
                    receiptStandingChange = faction.GetReputationExact() - standing;
                }
                ClinicInvoice.RecordScoredBill(VisitKey,fee,bonus,supplies,budget,bedside.AssessmentOnlyHandover);
                if (credits > 0) DoctorRack.RecordHandover();
            }
            catch (Exception error)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".aid-paid",0);
                doctorStore.playerCash = balance;
                doctorStore.wildFavor = favor;
                if (dispatchOrder != 0) ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,dispatchOrder);
                if (areaOrder != 0) ModHelper.SetModDataInt(DoctorMod.ModId,AreaSeedKey,areaOrder);
                if (oxymoreFollowup) ModHelper.SetModDataBool(DoctorMod.ModId,OxymoreFollowupDone,false);
                if (BuildingFinance == 1 || RideFinance == 1) ClinicInvoice.RecordBuildingCharge(VisitKey,0,0);
                if (quietRecovery) ModHelper.SetModDataInt(DoctorMod.ModId,QuietRecoveryDue,quietDue);
                ModHelper.SetModDataBool(DoctorMod.ModId, VisitKey + ".reply-pending", false);
                ClinicInvoice.RecordOutcome(VisitKey,Clinic.VisitDisposition.Unknown);
                ModHelper.SetModData(DoctorMod.ModId,VisitKey+ClinicInvoice.ScoredBillKey,"");
                ModHelper.SetModData(DoctorMod.ModId, VisitKey, Waiting);
                if (faction != null && faction.GetReputationExact() != standing) faction.SetReputation(standing);
                receiptStandingChange = 0;
                if (log != null) log.Warning("Counter receipt will be checked again: " + error.Message);
                return false;
            }
            visitPending = false;
            paidReplyPending = true;
            releaseVisitor = true;
            FileRecoveryReturn(credits);
            if (credits>0 && !dispatchVisit && !lateVisit && storyVisit==Clinic.StoryVisit.None)
            {
                int last=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-work",0);
                ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.last-work",((last<<4)|(bedside.RecentWork==0 ? 4 : bedside.RecentWork))&0xffffff);
            }
            if (credits > 0) NoteFirstPaidCaseAfterFarewell();
            NoteVisitOutcome(VisitKey, ClinicInvoice.ReadRecordedOutcome(VisitKey));
            ReturnReservedSupplies();
            if (SponsoredVisit)
            {
                DoctorNightDesk.PairReply(caseSeed,visitDay);
                DoctorNightDesk.ReleaseSponsor(caseSeed);
            }
            if (points != 0)
            {
                try
                {
                    var ui = ReputationUIManager.Instance;
                    if (ui != null) ui.NotifyReputation(factionId, points);
                }
                catch (Exception error)
                {
                    if (log != null) log.Warning("Reputation notification unavailable: " + error.Message);
                }
            }
            if (log != null) log.Log("Doctor: Day " + visitDay + " settled, satisfaction " + satisfaction + ", credits +" + payment +
                                     ", shop cash " + balance + " -> " + doctorStore.playerCash + ".");
            return EnsureDispatchFollowup();
        }
    }
}
