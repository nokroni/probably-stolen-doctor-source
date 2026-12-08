using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        internal const string SilvaId = DoctorMod.ModId + ".silva";
        internal const string ResearchKey = DoctorKit.ResearchKey;
        internal const string FarewellChartSigned = "silva.farewell-chart-signed";
        private const string FarewellKey = "silva.farewell";
        internal const string FarewellCareRecord = "silva.farewell-chart";
        private const string SilvaWardReport = "clinic.recall.silva";
        private const string SilvaWardConfirmed = "silva.farewell-ward-confirmed";
        private const string WorkshopReferralKey = "clinic.workshop-referral";
        private StoreClient silva;
        private string silvaSupportEncounter;
        private const string SilvaSupportResult = "silva.farewell-support";
        private Action nextSilvaAction;
        private bool paidReplyPending, thankDialogueOpen;
        private bool SilvaFarewellComplete { get { return ModHelper.GetModData(DoctorMod.ModId, FarewellKey, "") == "complete"; } }

        private bool SilvaAtCounter()
        {
            return silva != null && doctorStore != null && doctorStore.currentClientInstance != null &&
                   doctorStore.currentClientInstance.GetClientBlueprint() == silva;
        }

        private void ClearSilva()
        {
            ReleaseSilvaSupport();
            nextSilvaAction = null;
            paidReplyPending = thankDialogueOpen = false;
            if (silva != null)
            {
                silva.OnDismiss = silva.OnArrival = null;
                if (doctorStore != null) doctorStore.storeClientManager.clientStack.Remove(silva);
                silva = null;
            }
            silvaStage = 0;
        }

        private int DueSilvaVisit()
        {
            if (SilvaFarewellComplete) return 0;
            if (DoctorRack.Cases >= 40 && visitDay >= ModHelper.GetModDataInt(DoctorMod.ModId, "silva.farewell-due", visitDay)) return 4;
            if (visitDay <= 1) return 0;
            // R2: one Silva visit fits in a morning. The farewell, then C, then a workshop or its debrief, then A or B.
            // A workshop, A or B that loses the morning comes the next day unless its drop rule applies.
            int came = SilvaVisitToday, due = 0;
            if (CounterVisitDue(VisitC)) due = VisitC;
            for (int tier = 2; due == 0 && tier <= 3 && tier <= DoctorRack.Tier; tier++)
                if (WorkshopDebriefDue(tier) || (!ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(tier), false) &&
                    visitDay >= ModHelper.GetModDataInt(DoctorMod.ModId, "silva.workshop-due." + tier, visitDay))) due = tier;
            if (due == 0 && CounterVisitDue(VisitA)) due = VisitA;
            if (due == 0 && CounterVisitDue(VisitB)) due = VisitB;
            return came == 0 || due == came ? due : 0;
        }

        private static string WorkshopCompleteKey(int tier) => "silva.workshop-complete." + tier;
        private static string WorkshopDebriefKey(int tier) => "silva.workshop-debrief." + tier;

        private static bool WorkshopDebriefDue(int tier)
        {
            string state = ModHelper.GetModData(DoctorMod.ModId, WorkshopDebriefKey(tier), "");
            // An older workshop may already have closed. Its outstanding example
            // referral identifies a recent completion that still needs the debrief.
            return state == "pending" || (state == "" &&
                ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(tier), false) &&
                ModHelper.GetModDataInt(DoctorMod.ModId, WorkshopReferralKey, 0) == tier);
        }

        // A missed workshop replays on his manikin after the farewell, once the manikin is back in the clinic (R6, D-018).
        internal static bool SilvaArchiveLessonAvailable(int tier) => (tier == 2 || tier == 3) &&
            DoctorRack.Tier >= tier && ModHelper.GetModData(DoctorMod.ModId,FarewellKey,"") == "complete" && SilvaArchiveOpen &&
            (!ModHelper.GetModDataBool(DoctorMod.ModId,WorkshopCompleteKey(tier),false) || WorkshopDebriefDue(tier));

        internal static void FileSilvaArchiveLesson(PlayerStore store,int tier)
        {
            if (store == null || DoctorRack.ActiveStore != store || !SilvaArchiveLessonAvailable(tier)) return;
            ModHelper.SetModDataBool(DoctorMod.ModId,WorkshopCompleteKey(tier),true);
            ModHelper.SetModData(DoctorMod.ModId,WorkshopDebriefKey(tier),"archived");
        }

        private static bool SilvaSupportPack(string key) => key == "pulselift" || key == "clearflow";
        private string SilvaSupportKey => doctorStore.runID + "/" + doctorStore.saveSlotId + "/silva.farewell";

        private static void SaveSilvaSupport(string key,DoseResult result)
        {
            if (SilvaSupportPack(key) && result != DoseResult.Unavailable)
                ModHelper.SetModDataInt(DoctorMod.ModId,SilvaSupportResult,(int)result);
        }

        private void ReleaseSilvaSupport()
        {
            if (silvaSupportEncounter == null) return;
            if (EmporiumEntry.Instance != null && doctorStore == PlayerStore.Instance)
                DoctorSupplies.Release(silvaSupportEncounter,SaveSilvaSupport);
            silvaSupportEncounter = null;
        }

        private void QueueSilva(StoreClientManager manager)
        {
            int stage = DueSilvaVisit();
            if (stage == 0 || silva != null || manager.clientStack.Exists(c => c != null && c.identifier == SilvaId)) return;
            var client = new StoreClient
            {
                identifier = SilvaId, displayName = DoctorVisitor.MentorName, spriteName = DoctorVisitor.MentorPortrait,
                clientIntent = StoreClient.ClientIntent.DIALOGUE, dismissable = false, arrestable = false,
                nonShootable = true, CanReturn = false, CanReturnAsBuyer = false
            };
            int generation = visitGeneration;
            bool workshop = stage < 4, counterVisit = stage >= VisitA;
            string debriefKey = WorkshopDebriefKey(stage);
            if (workshop && WorkshopDebriefDue(stage))
                ModHelper.SetModData(DoctorMod.ModId, debriefKey, "pending");
            bool Current() => generation == visitGeneration && silva == client && SilvaAtCounter();
            void Next(Action action) { if (Current() && nextSilvaAction == null) nextSilvaAction = action; }
            void Leave() { if (Current()) doctorStore.DismissCurrentClient(false, true, true); }
            void FinishFarewell()
            {
                if (!Current()) return;
                DoctorSupplies.Release(SilvaSupportKey,SaveSilvaSupport);
                var route = SilvaRoute;
                ModHelper.SetModData(DoctorMod.ModId, FarewellKey, "complete");
                RecordFarewell(route);
                // R3: the examiner is not queued here on any route. The morning queue brings him tomorrow with the note.
                if (route != FarewellRoute.Crew) HoldFarewellDay(manager);
                if (route == FarewellRoute.Counter)
                {
                    var close = new Dialogue().SetText("PLAYER", Texts.T("You push the stool back where it was. No clinic today."));
                    close.SetEndAction(() => Next(Leave));
                    DialogUIManager.Instance.StartDialogue(close, true);
                    return;
                }
                Leave();
            }
            void LastWords(bool afterCare)
            {
                if (!Current()) return;
                if (bedside != null && bedside.HasSilvaVisit) bedside.EndSilvaVisit();
                ReleaseSilvaSupport();
                bool crew = afterCare && ClinicInvoice.ReadRecordedOutcome(FarewellCareRecord) == VisitDisposition.CrewTakeover;
                ModHelper.SetModData(DoctorMod.ModId, FarewellKey, crew ? "crew-words" : afterCare ? "bedside-words" : "counter-words");
                DialogUIManager.Instance.StartDialogue(crew ? DoctorVisitor.SilvaCrewReply(() => Next(FinishFarewell)) :
                    DoctorVisitor.LastWords(afterCare, () => Next(FinishFarewell), InternStart), true);
            }
            void SignChart()
            {
                if (!Current() || ModHelper.GetModDataBool(DoctorMod.ModId, FarewellChartSigned, false)) return;
                ModHelper.SetModDataBool(DoctorMod.ModId, FarewellChartSigned, true);
                Next(() => LastWords(true));
            }
            void Admit()
            {
                if (!Current()) return;
                DialogUIManager.Instance.InterruptDialog();
                EnsureView();
                ModHelper.SetModData(DoctorMod.ModId, FarewellKey, "bedside");
                bedside.StartSilvaFarewell(SignChart,result =>
                {
                    if (!Current()) return;
                    ClinicInvoice.RecordOutcome(FarewellCareRecord,result);
                    bedside.FileObservations(FarewellCareRecord);
                    if (result != VisitDisposition.CrewTakeover ||
                        ModHelper.GetModDataBool(DoctorMod.ModId,SilvaWardConfirmed,false) ||
                        ModHelper.GetModDataInt(DoctorMod.ModId,SilvaWardReport,0) > 0) return;
                    int due = visitDay + 1;
                    string record = SilvaWardReport + "." + due;
                    ModHelper.SetModData(DoctorMod.ModId,record+".line",
                        "I brought the signed ward report. Dr. Silva died after we took him upstairs. We stayed with him.");
                    ModHelper.SetModData(DoctorMod.ModId,record+".portrait",SpriteDict.GetRandomMedMaleSpriteName());
                    ModHelper.SetModDataInt(DoctorMod.ModId,SilvaWardReport,due);
                });
                string supportKey = SilvaSupportKey;
                // Resolve a saved pending debit before reconstructing the bedside or offering another pack.
                DoctorSupplies.Release(supportKey,SaveSilvaSupport);
                if (DoctorSupplies.TryReserve(supportKey,null,false)) silvaSupportEncounter = supportKey;
                bool HasSupportHold() => Current() && silvaSupportEncounter == supportKey;
                DoseResult ApplySupport(string key,GameItem pack)
                {
                    if (!HasSupportHold() || !SilvaSupportPack(key) ||
                        ModHelper.GetModDataInt(DoctorMod.ModId,SilvaSupportResult,0) != 0) return DoseResult.Unavailable;
                    var result = DoctorSupplies.TryAdminister(supportKey,key,pack);
                    SaveSilvaSupport(key,result);
                    return result;
                }
                bedside.ConfigureMedicalSupplies(
                    key => HasSupportHold() && (key == "tray" || SilvaSupportPack(key)) &&
                        DoctorSupplies.Available(supportKey,key),
                    key => HasSupportHold() && SilvaSupportPack(key) ? DoctorSupplies.PreviewPurity(supportKey,key) : -1,
                    key => ApplySupport(key,null));
                bedside.ConfigureMedicineLots(
                    key => HasSupportHold() && SilvaSupportPack(key) ? DoctorSupplies.DoseLots(supportKey,key) : null,ApplySupport);
                bedside.RestoreSilvaSupport((DoseResult)ModHelper.GetModDataInt(DoctorMod.ModId,SilvaSupportResult,0));
            }
            Dialogue CounterCompany()
            {
                var scene = new Dialogue().SetText("PLAYER",Texts.T("You pull the stool over and sit beside Silva."));
                var response = scene.NextDialogue().SetText(DoctorVisitor.MentorName,
                    Texts.T("I left a note with your clinic papers. Read it when you have time."));
                AddFarewellChoice(response,"Take him to the bedside.","toolbox",Admit);
                AddFarewellChoice(response,"Stay beside him.","yes",() => LastWords(false));
                return scene;
            }
            void AddFarewellChoice(Dialogue prompt,string text,string icon,Action action)
            {
                string label = Texts.T(text);
                prompt.AddChoice(DirectoryMaster.Item(icon,true),label,"",new Dialogue().SetText("PLAYER",label),() => Next(action));
            }
            void OfferComfort()
            {
                var prompt = new Dialogue().SetText(DoctorVisitor.MentorName,Texts.T("Will you stay with me a little?"));
                AddFarewellChoice(prompt,"Take him to the bedside.","toolbox",Admit);
                AddFarewellChoice(prompt,"Sit with him.","yes",() =>
                {
                    ModHelper.SetModData(DoctorMod.ModId,FarewellKey,"counter-sitting");
                    DialogUIManager.Instance.StartDialogue(CounterCompany(),true);
                });
                DialogUIManager.Instance.StartDialogue(prompt,true);
            }
            void SilvaPersonalReply(string line, Action continueVisit)
            {
                Next(() =>
                {
                    if (!Current()) return;
                    ModHelper.SetModDataBool(DoctorMod.ModId, "silva.asked-about-him", true);
                    var reply = new Dialogue().SetText(DoctorVisitor.MentorName, line);
                    reply.SetEndAction(() => Next(continueVisit));
                    DialogUIManager.Instance.StartDialogue(reply, true);
                });
            }
            void FinishDebrief()
            {
                if (!Current() || !WorkshopDebriefDue(stage)) return;
                ModHelper.SetModData(DoctorMod.ModId, debriefKey, "heard");
                Leave();
            }
            Dialogue WorkshopDebrief()
            {
                var opening = new Dialogue().SetText(DoctorVisitor.MentorName, Texts.T(stage == 2 ?
                    "Good. That strip still shows the rhythm you saw before the shock." :
                    "You saw the pressure drop on the arterial line. The next cuff reading confirmed it."));
                var last = opening.NextDialogue().SetText(DoctorVisitor.MentorName, Texts.T(stage == 2 ?
                    "When you hand over, show the crew the strip and tell them what changed after the shock." :
                    "Tell the crew which reading changed first. They need to know before they move the patient."));
                if (stage == 3 && InternStart)
                    last = last.NextDialogue().SetText(DoctorVisitor.MentorName, string.Format(Texts.T(
                        "{0} handovers. You can stop calling yourself an intern. You're a doctor."), DoctorRack.Cases));
                if (stage == 3)
                    last = last.NextDialogue().SetText(DoctorVisitor.MentorName,Texts.T(
                        "I sent someone upstairs once with a pressure slip like this. I never saw the next one."))
                        .SetStartAction(() =>
                        {
                            if (Current()) ModHelper.SetModDataBool(DoctorMod.ModId, SilvaNoteOverleaf.PressureSlipHeard, true);
                        });
                string answer = Texts.T(stage == 2 ? "I'll file the strip. Get home safe, Doc." : "I'll put that in the chart.");
                last.AddChoice(DirectoryMaster.Item("yes", true), answer, "",
                    new Dialogue().SetText("PLAYER", answer), () => Next(FinishDebrief));
                if (stage == 3)
                {
                    string question = Texts.T("What happened to them afterwards?");
                    last.AddChoice(DirectoryMaster.Item("yes", true), question, "",
                        new Dialogue().SetText("PLAYER", question), () =>
                        SilvaPersonalReply(Texts.T("If I knew, I wouldn't have brought it up."), FinishDebrief));
                }
                return opening;
            }
            void FinishLesson()
            {
                if (!Current() || ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(stage), false)) return;
                ModHelper.SetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(stage), true);
                ModHelper.SetModDataInt(DoctorMod.ModId, WorkshopReferralKey, stage);
                ModHelper.SetModData(DoctorMod.ModId, debriefKey, "pending");
                Next(() =>
                {
                    if (!Current()) return;
                    if (bedside.HasSilvaVisit) bedside.EndSilvaVisit();
                    client.mainDialogue = WorkshopDebrief();
                    DialogUIManager.Instance.StartDialogue(client.mainDialogue, true);
                });
            }
            void StartLesson()
            {
                if (!Current() || (bedside != null && bedside.HasSilvaVisit) ||
                    ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(stage), false)) return;
                DialogUIManager.Instance.InterruptDialog();
                EnsureView();
                bedside.StartSilvaLesson(stage, FinishLesson);
            }
            // R2: a counter-only visit. Record the answer, open Silva's reply on the next Update,
            // and wait for the player to acknowledge the final line.
            Dialogue CounterVisit() => DoctorVisitor.SilvaCounterVisit(stage, DoctorSentinel.Get(MaraSlipVisitKey) > 0, option => Next(() =>
            {
                // A visit that has reached the counter plays out, even if a handover meanwhile met its drop rule.
                if (!Current() || CounterVisitSeen(stage)) return;
                SetCounterVisit(stage, "seen");
                var reply = DoctorVisitor.SilvaCounterReply(stage, option, DoctorRack.Cases);
                var end = reply;
                while (end.nextDialogue != null) end = end.nextDialogue;
                StoryChoice(end, "Continue.", () => Next(Leave));
                DialogUIManager.Instance.StartDialogue(reply, true);
            }));
            client.OnArrival = () =>
            {
                if (generation != visitGeneration || silva != client) return;
                MarkSilvaVisit(stage);
                string saved = ModHelper.GetModData(DoctorMod.ModId, FarewellKey, "");
                bool signed = stage == 4 && ModHelper.GetModDataBool(DoctorMod.ModId, FarewellChartSigned, false);
                if (stage == 4 && (saved == "crew-words" || signed &&
                    ClinicInvoice.ReadRecordedOutcome(FarewellCareRecord) == VisitDisposition.CrewTakeover))
                    client.mainDialogue = DoctorVisitor.SilvaCrewReply(() => Next(FinishFarewell));
                else if (stage == 4 && (signed || saved == "bedside-words" || saved == "counter-words"))
                    client.mainDialogue = DoctorVisitor.LastWords(signed || saved == "bedside-words", () => Next(FinishFarewell), InternStart);
                else if (stage == 4 && saved == "bedside")
                    client.mainDialogue = DoctorVisitor.MentorVisit(4, () => Next(Admit), InternStart);
                else if (stage == 4 && saved == "counter-sitting")
                    client.mainDialogue = CounterCompany();
                else if (workshop && WorkshopDebriefDue(stage))
                    client.mainDialogue = WorkshopDebrief();
                else if (counterVisit)
                    client.mainDialogue = CounterVisit();
                else
                    client.mainDialogue = DoctorVisitor.MentorVisit(stage, () =>
                    {
                        // R6: the Grade II greeting ends on his pocket line; its answer sits under it, so it was read.
                        if (stage == 2 && Current()) ModHelper.SetModDataBool(DoctorMod.ModId, PocketGreeting, true);
                        Next(stage == 4 ? (Action)OfferComfort : StartLesson);
                    }, InternStart, stage == 3 ? (Action)(() =>
                         SilvaPersonalReply(Texts.T("The one on the bed today is the manikin. Go on."), StartLesson)) : null);
            };
            client.OnDismiss = () =>
            {
                if (silva != client) return;
                ReleaseSilvaSupport();
                silva = null;
                silvaStage = 0;
                nextSilvaAction = null;
                if (bedside != null && bedside.HasSilvaVisit) bedside.EndSilvaVisit();
                if (generation == visitGeneration && workshop && WorkshopDebriefDue(stage))
                    nextSilvaAction = () => QueueSilva(manager);
            };
            ModHelper.SetClientSource(client, DoctorMod.ModId);
            client.CompleteClientCreation(false);
            manager.AddClient(client);
            if (manager.clientStack.Contains(client)) { silva = client; silvaStage = stage; }
        }

        // The morning retry and the examiner's visit. Keyed to the delivered note, it files the paper at any grade;
        // the research assignment still waits for Grade IV.
        private void IssueSilvaJournal()
        {
            if (doctorStore == null || !SilvaNoteDelivered) return;
            if (DoctorRack.Tier >= 4 && !ModHelper.GetModDataBool(DoctorMod.ModId, ResearchKey, false))
            {
                ModHelper.SetModDataBool(DoctorMod.ModId, ResearchKey, true);
                if (ModHelper.GetModDataInt(DoctorMod.ModId, ResearchDay, 0) == 0)
                    ModHelper.SetModDataInt(DoctorMod.ModId, ResearchDay, Math.Max(1, visitDay));
            }
            if (!ModHelper.GetModDataBool(DoctorMod.ModId, "silva.case-note-issued", false) &&
                DoctorGuide.TryIssuePaper(doctorStore, DoctorGuide.SilvaNoteId))
                ModHelper.SetModDataBool(DoctorMod.ModId, "silva.case-note-issued", true);
        }

        private Dialogue ThankAfterCare(bool training)
        {
            int generation = visitGeneration;
            StoreClient speaker = visitor;
            thankDialogueOpen = true;
            releaseVisitor = false;
            bool Current() => generation == visitGeneration && visitor == speaker && AtCounter();
            void CloseReply()
            {
                if (!Current()) return;
                if (!training && paidReplyPending)
                {
                    ModHelper.SetModDataBool(DoctorMod.ModId, VisitKey + ".reply-pending", false);
                    paidReplyPending = false;
                }
                thankDialogueOpen = false;
                releaseVisitor = true;
            }
            var result = ClinicInvoice.ReadRecordedOutcome(VisitKey);
            Action book = null;
            if (!training && result == Clinic.VisitDisposition.Discharged && DoctorNightDesk.CanFileRecheck(caseSeed) &&
                !ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-recheck",false))
                book = () =>
                {
                    if (Current() && paidReplyPending) DoctorNightDesk.FileRecheck(caseSeed,speaker.spriteName);
                    CloseReply();
                };
            Action bookQuietRecovery = null;
            if (!training && result == Clinic.VisitDisposition.Discharged &&
                Clinic.CriticalCatalog.HasQuietPurchaseHistory(caseSeed) && !QuietRecoveryPending)
                bookQuietRecovery = () =>
                {
                    if (Current() && paidReplyPending && !QuietRecoveryPending) BookQuietRecovery(speaker.spriteName);
                    CloseReply();
                };
            var reply = DoctorVisitor.HandoverReply(speaker,caseSeed,training,CloseReply,result,
                ModHelper.GetModData(DoctorMod.ModId,VisitKey+".speaker",DoctorVisitor.WitnessRole(speaker.clientFaction,caseSeed)),book,bookQuietRecovery,
                DoctorNightDesk.ChaseFiledStrips(VisitKey),InternStart);
            if (!training) reply = WithCrewRecognition(AddRevolutionReceiptReply(reply,result),result);
            if (!training && result != Clinic.VisitDisposition.Unknown &&
                Clinic.CriticalCatalog.IndexForSeed(caseSeed) == Clinic.CriticalCatalog.PatrolBlackout &&
                ClinicInvoice.PatrolSlipConsent(VisitKey) is bool share)
            {
                int charge = ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".paid",-1);
                string paperwork = share && charge >= 0
                    ? string.Format(Texts.T("Here's the patrol slip. Day {0}, {1} credits paid."),visitDay,charge)
                    : !share ? Texts.T("I'll file the receipt here at the clinic.") : null;
                if (paperwork != null)
                {
                    var copy = new Dialogue().SetText("PLAYER",paperwork);
                    copy.nextDialogue = reply;
                    return copy;
                }
            }
            if (BuildingFinance == 1 || RideFinance == 1)
            {
                var slip = ClinicInvoice.ReadBuildingCharge(VisitKey);
                if (slip.Day > 0)
                {
                    var copy = new Dialogue().SetText("PLAYER",string.Format(
                        Texts.T("Copy for building accounts. Day {0}. Charge {1} credits."),slip.Day,slip.Charge));
                    copy.nextDialogue = reply;
                    return copy;
                }
            }
            return reply;
        }

        private Dialogue WithCrewRecognition(Dialogue reply, VisitDisposition result)
        {
            const string key = "silva.crew-recognized-doctor";
            if (result != VisitDisposition.CrewTakeover || SilvaFarewellDone ||
                ModHelper.GetModDataBool(DoctorMod.ModId,key,false)) return reply;
            var recognition = new Dialogue().SetText(Texts.T("Medbay attendant"), Texts.T(InternStart ?
                "You're the one Joe sent? Dr. Silva's mentioned you upstairs. Says your hands are steady." :
                "It's you. Nobody's chased us for a second reading since you left nights."));
            recognition.nextDialogue = reply;
            ModHelper.SetModDataBool(DoctorMod.ModId,key,true);
            return recognition;
        }
    }
}
