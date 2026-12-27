using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        // One once-only line per opening of the empty bed (Silva's request, the first S-17 file, the pillow), taken
        // from the host's saved state and kept until the bedside closes.
        private string _emptyBedNotice;
        private string EmptyBedThought()
        {
            _emptyBedNotice ??= DoctorHost.TakeEmptyBedNotice() ?? "";
            if (_emptyBedNotice.Length > 0) return Texts.T(_emptyBedNotice);
            if (DoctorHost.FarewellDayHeld) return Texts.T("No clinic today.");
            if (InteractiveWard && !string.IsNullOrEmpty(_vacantBedHint)) return Texts.T(_vacantBedHint);
            return Texts.T("Bed's free. I'll see who's at the counter.");
        }

        private string BedsideThought(bool empty)
        {
            ClinicView v = _session.View;
            if (empty) return EmptyBedThought();
            if (_session.PowerNeedsIsolation) return Texts.T("I need to unplug that cable before I touch them.");
            if (LiveCare && _session.CompressorNeedsPower)
                return Texts.T("I'll restore power to the compressor, then restart it.");
            if (_silvaVisit == SilvaEncounter.Farewell)
                return _session.BodyExamRunning ? ExamThought(_session) : Texts.T(_session.Disposition == VisitDisposition.Death ? "I'll take a moment before I sign." :
                    _session.Disposition == VisitDisposition.CrewTakeover ? "I'll sign the chart. The ward can tell me more later." :
                    _session.SilvaCrewReady && LiveCare ? "The crew's here. I can let them take over." :
                    SilvaWristSilent(v) ? "I check again. The second time, still nothing." : _instruction);
            if (!LiveCare)
            {
                if (!HasDayOneVisit) return Texts.T(_instruction);
                return Texts.T(v.Stage == ClinicStage.AwaitingAdmission ? "I'll read the intake notes before I examine them." :
                    _session.Disposition == VisitDisposition.Death ? "I need a moment. I'll go over the chart when I'm ready." :
                    DoctorHost.FirstCaseThoughtShowing ?
                        "After every drill he waited at the counter to hear it. No one's waiting now. It all goes in the chart, then." :
                    "I can go back to the counter now.");
            }
            if (_session.BodyExamRunning) return ExamThought(_session);
            if (Workflow && _session.CheckingPulse) return Texts.T("Checking pulse and breathing.");
            if (UrgentPulse) return Format("In {0}, select {1}.",RescueTarget,Texts.T("Check pulse"));
            if (_session.PumpRoomAftercare is string aftercare) return Texts.T(aftercare);
            if (_session.PumpRoomRescueCue is string rescue)
                return rescue == ClinicSession.InfusionCue ? InfusionThought() : Texts.T(rescue);
            if (EmergencyBeforeSurvey()!=CaseSymptom.None)
                return Texts.T("I’ll finish the exam once they’re stable.");
            if ((_session.DelayedHypoxiaThought ?? _session.DreamDustThought) is string deterioration)
                return Texts.T(deterioration);
            if (InteractiveWard && TransportAirCue(instruments:_criticalOpen,thought:true) is string airway) return airway;
            if (InteractiveWard && PumpRoomAirwayThought(v) is string pumpAirway) return pumpAirway;
            if (_session.ColdMachineRoomCarePrompt(_fitted[3]) is string prompt) return Texts.T(prompt);
            if (_session.SortingNeedsExam)
                return Texts.T("Sugar's back up. I'll repeat Body exam and compare both hands.");
            var chestStep = ChestTriage();
            if (chestStep == ChestTriageStep.CallMedbay && _session.HandoverDisplayReason == ClinicSession.EsophagealSurgeryCue)
                return CareThought(ClinicSession.EsophagealSurgeryCue);
            if (chestStep is ChestTriageStep.BreathingSupport or ChestTriageStep.CallMedbay)
                return ChestTriageThought(chestStep);
            var exit=_session.ExitDecision;
            if (exit.staffed)
                return Texts.T(_session.PneumothoraxTakeoverReady ?
                    "Medbay is here. They can keep breathing support going while they treat the chest." :
                    "The crew's here. I can let them take over.");
            if (_session.BleedInProgress && v.HandoverReason==_session.BleedCue)
            {
                if (_session.BleedNeedsFlow && _session.BleedFlowCue is string flow &&
                    (flow==ClinicSession.BloodPressureCue ? EquipmentIssue(ClinicalAction.MeasureCuff)==null && !v.CuffMeasuring :
                        HasStock("clearflow") && CriticalEquipmentIssue(CriticalAction.Pump)==null))
                    return flow==ClinicSession.InfusionCue ? InfusionThought() : Texts.T(flow);
                if (_session.BleedPhase is BleedStep.Watch or BleedStep.Recover)
                    return Format("{0} · {1}s",Texts.T(_session.BleedCue),_session.BleedSeconds);
                if (_session.BleedScan && CriticalEquipmentIssue(CriticalAction.Scan)!=null ||
                    _session.BleedLab && CriticalEquipmentIssue(CriticalAction.SampleChemistry)!=null ||
                    _session.BleedPhase==BleedStep.Support && _session.BleedKind==ReturnBleed.Concealed)
                    return _session.CrewBooked ? CrewWaitThought(_session.CriticalCrewSeconds) :
                        Texts.T("Call Medbay. The crew can continue the workup.");
                return Texts.T(_session.BleedCue);
            }
            if (_session.RecoveryVisit && !v.HandsBusy && (v.CanHandover ||
                v.HandoverReason == "Give them a quiet moment, then check how they feel."))
            {
                if (_session.CanDiscussRecovery || _session.RecoveryDosePending)
                {
                    if (Workflow) return Texts.T(v.CanHandover ?
                        "Ready for discharge. I can still offer Synaprest under Interview in the chart." :
                        "While they rest, I can ask about Synaprest under Interview in the chart.");
                    return Texts.T(v.CanHandover ? "Ready to go. We can still discuss Synaprest in Chart > History." :
                        "While they rest, open Chart > History to discuss Synaprest.");
                }
                if (!v.CanHandover) return Workflow ? Texts.T("I'll let them rest, then ask how they feel.") :
                    Format("Resting. {0} s left.",_session.RecoveryWait);
            }
            if (exit.ready)
            {
                if (_session.CurrentRide == RideRoute.ApprovedShuttle)
                    return Texts.T("The shuttle's here. I'll send both ECGs with the patient.");
                return Texts.T(_session.DischargeInShop ? "They're ready. I can discharge them now." :
                    "The crew can take over. I'll hand them the chart.");
            }
            if (Workflow && TimedWatch(exit.reason)) return CareThought(exit.reason);
            if (Workflow && exit.reason==ClinicSession.ObservationPaused)
                return Texts.T("Once they’re stable, observation resumes on its own.");
            string feedback = v.Time < _feedbackUntil && (!_session.IsChartDiagnosisCue(v.ActionFeedback) || _session.ChartDiagnosisPending) ?
                CareThought(v.ActionFeedback,procedureResult:_showingProcedureResult) : null;
            if (InteractiveWard && feedback != null) return feedback;
            if (Workflow && EcmoHandoverIssue(exit.reason))
                return Texts.T("I’ll check the ECMO console before handover.");
            if (chestStep != ChestTriageStep.None) return ChestTriageThought(chestStep);
            if (_session.BodyExamAt < 0 && !_observedCritical && !_session.CprEngaged &&
                !_session.NeedsBedsideBag && (!ShowsHandoverReason || String.IsNullOrEmpty(_instruction)))
                return Texts.T("I'll start with Body exam and check them over.");
            if (ShowsHandoverReason)
            {
                if (_session.OneRideVisit && _instruction == "Call the Medbay crew." && _session.RideShuttleIssue() == null)
                    return Texts.T("I've checked both ECGs and their pressure. I'll look at the transfer options.");
                if (exit.booked && exit.eta>0 && (_instruction=="Call the Medbay crew." || _instruction=="Crew called"))
                    return CrewWaitThought(exit.eta);
                return CareThought(_instruction) ?? CareThought(exit.reason);
            }
            return feedback ?? CareThought(_session.HandoverDisplayReason) ?? Texts.T(_instruction);
        }

        private ChestTriageStep ChestTriage()
        {
            if (!_session.ChestTriageVisit || IsLesson) return ChestTriageStep.None;
            bool ecg = EquipmentIssue(ClinicalAction.AttachEcg) == null;
            bool recorder = ecg && ShowsChestTwelveLead && CriticalEquipmentIssue(CriticalAction.TwelveLead) == null;
            return _session.GetChestTriageStep(ecg,recorder,EquipmentIssue(ClinicalAction.MeasureCuff) == null,
                EquipmentIssue(ClinicalAction.AttachOximeter) == null,EquipmentIssue(ClinicalAction.SupportAirway) == null);
        }

        private static string ChestTriageThought(ChestTriageStep step) => Texts.T(step switch
        {
            ChestTriageStep.BreathingSupport => "They're struggling to breathe. I'll fit the mask first.",
            ChestTriageStep.CallMedbay => "I should call Medbay now and keep working while they come.",
            ChestTriageStep.AttachEcg => "I'll attach the ECG leads at the chest.",
            ChestTriageStep.RecordEcg => "I'll record a 12-lead tracing.",
            ChestTriageStep.WaitForEcg => "I'll give the ECG a moment to finish.",
            ChestTriageStep.Pressure => "I'll take an upper-arm blood pressure.",
            ChestTriageStep.Oximeter => "I'll clip on the finger probe and wait for a steady reading.",
            ChestTriageStep.History => "I'll ask when the chest symptoms started and what brought them on.",
            _ => "I'll run Body exam and take a closer look at the chest."
        });

        private string PumpRoomAirwayThought(ClinicView view)
        {
            if (_shopContext || _patientSeed != PumpRoomCollapsePracticeSeed || view.Stage != ClinicStage.Active ||
                view.AttendantStatus != ClinicSession.TransportAirWeak || !_fitted[3] || view.HandsBusy ||
                _session.CprEngaged || _session.VentilatorRunning || (_defibOpen && view.ManualDefibrillator))
                return null;
            return Texts.T(_criticalOpen ? "I'll close Instruments, select Head, then use Support airway." :
                "I'll select Head, then use Support airway.");
        }

        private string ExamThought(ClinicSession session) =>
            Format("I'm checking: {0}.",PartName(ExamFocus(session,BodyPart.None)));

        private string LessonThought()
        {
            ClinicView v = _session.View;
            if (_session.BodyExamRunning) return ExamThought(_session);
            string step = _lessonOperation switch
            {
                LessonOperation.BodyExam => "I'll run Body exam on the manikin.",
                LessonOperation.StoreStrip => "I've got enough tracing. I'll save the strip.",
                LessonOperation.OpenDefibrillator => "I'll open the defibrillator.",
                LessonOperation.AttachDefibPads => "I'll put both pads on the manikin's chest.",
                LessonOperation.SelectEnergy => "I'll set the dial to 300 J for this drill.",
                LessonOperation.ZeroLine => "I'll zero the line on the M4.",
                LessonOperation.CycleCuff => _automaticCuff ? "I'll stop the cuff and compare the readings." :
                    "I'll start the automatic cuff.",
                LessonOperation.FlagPressure => "Both readings are low. I'll flag them on the chart.",
                LessonOperation.Finish => _archivedSilvaLesson ? "I'll file the practice chart." :
                    "I'll tell Silva what I saw.",
                _ => null
            };
            if (step == null) step = _suggestedAction switch
            {
                ClinicalAction.Admit => "I'll open a chart for the manikin.",
                ClinicalAction.AssessPulse => "I'll feel for a pulse at the wrist.",
                ClinicalAction.StartCpr => "I can't feel a pulse. I'll start compressions.",
                ClinicalAction.AttachEcg => "I'll attach the ECG leads at the chest.",
                ClinicalAction.SupportAirway => "I'll fit the bag and mask at the head.",
                ClinicalAction.AedAnalyze => "I'll let the AED read the rhythm.",
                ClinicalAction.ChargeDefibrillator => _silvaVisit == SilvaEncounter.StripLesson ? "I'll charge the manual unit." :
                    "The AED advises a shock. I'll charge it.",
                ClinicalAction.StopCpr => "It's charged. I'll stop manual compressions and stand clear.",
                ClinicalAction.Shock => "Charged. I'll stand clear and deliver the shock.",
                ClinicalAction.AttachOximeter => "I'll clip on the finger probe and wait for a steady reading.",
                ClinicalAction.MeasureCuff => "I need a current pressure reading.",
                ClinicalAction.Handover => "I've got the readings. I'll hand the chart to Silva.",
                _ => null
            };
            if (step != null) return Texts.T(step);
            if (v.AedAnalyzing) return Texts.T("I'll stand clear while the AED reads the rhythm.");
            if (v.DefibCharging) return Texts.T("It's charging. I'll keep an eye on the patient.");
            if (v.PulseFinding == "Assessing...") return Texts.T("I'll keep my fingers there a moment longer.");
            if (v.CuffMeasuring) return Texts.T("I'll wait for the cuff to finish.");
            if (_silvaVisit == SilvaEncounter.FirstLesson && v.CprActive && _session.CompressionCount < 3)
                return Texts.T("Three steady taps on Space. I can do that.");
            return Texts.T("I'll watch what changes before I move on.");
        }

        private string CrewWaitThought(int seconds) => Workflow ? Texts.T(seconds>0 ?
            "The crew's on the way. I'll keep watching the patient." : "I'll watch what changes before I move on.") :
            Format("Crew ETA · {0}s",seconds);

        private string InfusionDevice => Workflow ? "Pump / blood" :
            WardFitted(CriticalGear.BloodStation) ? "Blood station" : "Infusion pump";

        private string InfusionThought()
        {
            if (_session.MachineSeconds(CriticalAction.Pump)>0) return Texts.T("ClearFlow infusion is running.");
            if (_session.View.CuffMeasuring) return Texts.T("I'll wait for the cuff to finish.");
            var arm=Workflow ? WardAccessSite() :
                _session.SiteAbsent(BodyPart.LeftForearm) ? BodyPart.RightForearm : BodyPart.LeftForearm;
            if (_session.CriticalActionIssue(CriticalAction.Pump,arm) is string issue) return Texts.T(issue);
            if (!HasStock("clearflow") || CriticalEquipmentIssue(CriticalAction.Pump)!=null)
                return _session.CrewBooked ? CrewWaitThought(_session.CriticalCrewSeconds) :
                    Texts.T("Call Medbay. The crew can continue the workup.");
            if (Workflow)
            {
                if (!_criticalOpen || !WardPumpFace)
                    return Format("Open {0} and select {1}.",Texts.T(InfusionDevice),Texts.T("ClearFlow infusion"));
                return _selectedTreatment.HasValue ? Texts.T("Check the arm and confirm.") :
                    Format("{0} selected · Choose {1}.",PartName(arm),Texts.T("ClearFlow infusion"));
            }
            if (!Workflow && (!WardBloodConsole || _criticalOpen && !WardPumpFace && !WardFocusedInstrument))
                return Texts.T("In Clinical instruments, open Support and select Start infusion.");
            return Format("Open {0}, choose a forearm, then select {1}.",Texts.T(InfusionDevice),Texts.T("ClearFlow infusion"));
        }

        private string CareThought(string cue,bool procedureResult = false)
        {
            if (cue==ClinicSession.InfusionCue) return InfusionThought();
            if (Workflow && cue=="Connect and zero the arterial transducer.")
                return Format("In {0}, select {1}.",Texts.T("Tests"),Texts.T("Connect / zero ART"));
            if (cue == ClinicSession.BreakerDiagnosisCue && _session.WorkingDiagnosis != null)
                return Format("{0} conflicts with the ECG and pulse. Revise the chart diagnosis.",
                    Texts.T(_session.WorkingDiagnosis));
            if (Workflow && cue=="Observe the patient a little longer." && _session.ThermalResponsePending && WatchRemaining>0)
                return Texts.T("I'll watch their temperature first.");
            if (!Workflow && cue == "Observe the patient a little longer." && _session.DispositionObservationRemaining > 0)
                return Format("Observing. {0} s of stable readings left.",(int)Math.Ceiling(_session.DispositionObservationRemaining));
            cue = _session.CirculationInstruction(cue);
            if (cue == ClinicSession.NoPulseTransfer)
            {
                if (Workflow && _session.MonitorPulse==false && !_session.CprEngaged)
                    return Format("In {0}, select {1}.",RescueTarget,_session.ManualCompressionsAvailable ? _startCpr.text : CompressorActionName);
                if (!_session.CprEngaged)
                    return CareThought("No pulse felt. Start CPR at the chest.");
                if (!_session.View.EcgConnected) return CareThought("Attach the ECG at the chest.");
                if (!_session.View.ManualDefibrillator) return CareThought("Use the AED to check the rhythm.");
                cue = ClinicSession.RhythmReview;
            }
            if (cue is ClinicSession.SyncReview or ClinicSession.RhythmReview)
            {
                if (_session.View.DefibCharging) return Texts.T("Charging. Watch the capacitor and the patient.");
                if (_session.View.CanShock) return Texts.T("Charge ready. Stand clear and select Deliver.");
                if (InteractiveWard && !DefibPadsAttached) return Texts.T("Select Chest and attach the defibrillator pads.");
                return Texts.T(cue);
            }
            if (cue == ClinicSession.WorkOrderReportCue && !_session.ChartWorkOrderActionPending(CriticalAction.WorkOrderFacts)) return null;
            if (cue == ClinicSession.IschemicDiagnosisTooBroadCue)
                return Format("{0} is too broad for handover. I'll use Select diagnosis in the chart to match the ECG and troponin results.",
                    Texts.T(_session.WorkingDiagnosis));
            if (cue == ClinicSession.IschemicDiagnosisMismatchCue)
                return Format("The troponin result doesn't fit {0}. I'll revise it with Select diagnosis in the chart before handover.",
                    Texts.T(_session.WorkingDiagnosis));
            string thought = cue switch
            {
                "Your hands are busy. Finish the current task first." =>
                    "I'll finish what I'm doing first.",
                "Restore circulation before transport." =>
                    "They can't travel like this. I'll work on getting their pulse back.",
                "Seal the work kit before the crew moves the patient." =>
                    "I'll seal their work kit before it goes with the crew.",
                "Reassess the chest before transfer." =>
                    "I'll check their chest again before the crew takes them.",
                ClinicSession.RideRepeatTracingCue =>
                    "Their chest feels tight again. I'll compare a fresh 12-lead with the last one.",
                "Select a working diagnosis for handover." or "Record the measured rhythm on the chart." or
                "Record a working diagnosis for monitored transfer." or "Record a coronary diagnosis first." or
                "Compare the packet label and slow breathing with the working diagnosis." or
                "Compare the chest scan with the chest and thigh diagnosis." or ClinicSession.BreakerDiagnosisCue or
                ClinicSession.PleuralDiagnosisIssue or ClinicSession.TraumaDiagnosisCue or
                "Record both the abdominal injury and the thigh fracture." =>
                    "I'll use Select diagnosis in the chart before they go.",
                ClinicSession.EsophagealSurgeryCue =>
                    "The pain came after retching. I’ll call Medbay to get surgery involved.",
                ClinicSession.CardiacMarkerCue =>
                    "I'll select a forearm and use Check chemistry for the cardiac marker test.",
                ClinicSession.CardiacMarkerPendingCue =>
                    "I'll keep them on the monitor while the lab runs.",
                "Update the working diagnosis after reassessment." or "Reconcile the working diagnosis with the repeat exam." or
                "Use the repeat abdominal exam to update the working diagnosis." =>
                    "I'll use Select diagnosis to update the chart with what I found on the recheck.",
                "Review the transfer CT and record the working diagnosis." => _session.PulmonaryScanRead ?
                    "I'll use Select diagnosis in the chart and choose Pulmonary embolism (CT confirmed)." :
                    _session.CanReadPulmonaryScan ? Workflow ? "I'll open Interview in the chart and select Read transfer scan." :
                        InteractiveWard ? "I'll select Read transfer scan under History in the chart." :
                        "I'll select Chest and open Read transfer scan." :
                    "I'll run Body exam and take a closer look at the chest.",
                "Check for active bleeding before heparin." or
                "Obstructive shock persists. Call the pulmonary catheter team." when !_session.PulmonaryBleedingChecked =>
                    "I'll select Chest and open Review bleeding history.",
                "Let the patient rest upright." =>
                    "I'll select Chest and click Rest upright.",
                "Recheck the chest before discharge." =>
                    "I'll repeat Body exam and see if their chest still hurts.",
                ClinicSession.CheckAfterStrip or "Check the wrist for a pulse." when _session.ProbeAcquiring =>
                    "Oximeter attached. Searching for a pulse signal.",
                ClinicSession.CheckAfterStrip when CanOfferPulseProbe => "Select a hand. Use the probe or check the pulse.",
                ClinicSession.CheckAfterStrip => "New strip recorded. Select either hand and check the pulse again.",
                "Check the wrist for a pulse." or "Check the pulse. Read the finding in the intake notes." =>
                    "Select either hand and check the pulse.",
                "Give the wrist check a moment." =>
                    "I'll keep my fingers there a moment longer.",
                "No pulse felt. Start CPR at the chest." or
                "The rhythm changed. There's still no pulse. Resume CPR." or ClinicSession.UsePoweredCompressions
                    when !_session.ManualCompressionsAvailable => _session.View.PoweredCprActive ?
                        "The compressor is running. I'll keep treating the patient." :
                        _session.CompressorAttached ? "I'll restart the chest compressor." : "I'll fit the chest compressor.",
                "No pulse felt. Start CPR at the chest." =>
                    "I can't feel a pulse. I'll start compressions.",
                "Stop CPR" =>
                    "I can stop compressions and reassess.",
                "Patient deteriorating. Recheck breathing and pulse." or "Assess, treat, then recheck the response." =>
                    CollapsePractice ? CollapseAssessmentThought : "I'll check their breathing and feel for a pulse.",
                "Pulse felt. Support breathing." or "Fit the bedside bag and mask at the head." or "Fit the bag and mask at the head." =>
                    "I'll fit the bag and mask at the head.",
                "Fit the bag at the head. Check the pulse at the wrist." =>
                    "I'll fit the bag at the head, then check the wrist.",
                "Watch for chest rise while fitting the mask." =>
                    "I'll watch the chest as the mask goes on.",
                "Attach the ECG at the chest." or "Record a readable rhythm before transfer." =>
                    "I'll attach the ECG leads at the chest.",
                "Stand clear for the AED." =>
                    "I'll stand clear while the AED reads the rhythm.",
                "Use the AED to check the rhythm." =>
                    "I'll let the AED read the rhythm.",
                "Shock advised. Charge the defibrillator." =>
                    "The AED advises a shock. I'll charge it.",
                "Charging. Watch the capacitor and the patient." =>
                    "It's charging. I'll keep an eye on the patient.",
                "Charge ready. Stand clear and select Deliver." =>
                    "Charged. I'll stand clear and deliver the shock.",
                "Charged. Stop compressions and stand clear." when !_session.ManualCompressionsAvailable =>
                    "Charged. I'll stand clear and deliver the shock.",
                "Charged. Stop compressions and stand clear." =>
                    "It's charged. I'll stop manual compressions and stand clear.",
                "Call the Medbay crew." =>
                    "I should call Medbay now.",
                "The Medbay crew is on its way." =>
                    "The crew's on the way. I'll keep watching the patient.",
                "Observe the patient a little longer." =>
                    "I'll watch a little longer and see if they stay stable.",
                ClinicSession.ObservationPaused =>
                    "Something's changed. I'll recheck them before I restart the watch.",
                ClinicSession.ChaseObservationCue =>
                    "I'll keep the ECG running. If the fast rhythm comes back, I'll start the watch again.",
                "Luo isn't breathing. Support ventilation." =>
                    "His chest's still. I'll get breaths into him.",
                "Shock the ventricular rhythm in unsynchronized mode." =>
                    "That's a ventricular rhythm. I'll use an unsynchronized shock.",
                "The rhythm changed. There's still no pulse. Resume CPR." =>
                    "The ECG changed, but there's still no pulse. Back on the chest.",
                ClinicSession.ChaseEpinephrineCue =>
                    "Keep the chest moving. I'll get epinephrine from the forearm tray.",
                ClinicSession.ChaseSupportCue =>
                    "The rhythm alone isn't enough. I'll keep up breaths and compressions.",
                "Luo is breathing again. Stop the ventilator and watch." =>
                    "He's breathing on his own again. I'll stop the ventilator and keep watching.",
                "Record myocardial infarction on the chart." =>
                    "Luo's stable. I'll choose Myocardial infarction under Select diagnosis.",
                "Prepare heparin at a forearm." =>
                    "I'll get the heparin ready at a forearm.",
                "Use the surgery core to restore coronary flow." =>
                    "Time to set up the surgery core and restore blood flow.",
                "Recheck Luo's pressure before discharge." =>
                    "I'll take one more pressure reading before Luo goes.",
                "The wide complexes are changing shape. Reassess before using SYNC." =>
                    "Those beats keep changing shape. The defibrillator can't lock onto them.",
                "Observe breathing until oxygen recovers." =>
                    "I'll keep watching their breathing until oxygen comes back up.",
                "Control the bleeding before handover." =>
                    "I'll get the bleeding under control first.",
                "Splint the injured limbs before handover." =>
                    "I'll splint the injured limb before they go.",
                "Reduce the dislocated joint before handover." =>
                    "I'll put the joint back in place before they go.",
                "Watch for fresh bleeding." =>
                    "I'll watch the dressing for fresh blood.",
                "Let the arm rest a moment." =>
                    "I'll give their arm a moment to settle.",
                "Examine the site described by the witness." =>
                    "I'll run Body exam and look at the area they described.",
                "Examine the chest." =>
                    "I'll run Body exam and take a closer look at the chest.",
                "Ask the patient about their cough and breathing." =>
                    "I'll ask about the cough and whether walking gets them winded.",
                "Measure temperature before clearing the patient to go home." =>
                    "I'll take their temperature before I send them home.",
                "Review the breathing and cough findings before choosing a diagnosis." =>
                    "I'll use Select diagnosis to record what the cough and breathing findings point to.",
                "Fast breathing and a change low on the right need a ward assessment. Call Medbay." =>
                    "They're breathing fast, and the lower right side sounds off. I'll call Medbay.",
                "Ask about the pressure before deciding." =>
                    "I'll ask when the pressure comes on and what makes it ease.",
                "Acquire a 12-lead for the second opinion." =>
                    "I'll connect the leads at the chest and take a 12-lead.",
                ClinicSession.BuildingNoTraceCue =>
                    "The 12-lead's unavailable. I'll call Medbay with the findings I have.",
                "Record the chest pain as a provisional diagnosis." =>
                    "I can't pin down the cause here. I'll use Select diagnosis to record the chest pain.",
                "Examine the shoulder and give them a moment to rest." =>
                    "I'll check the left shoulder with Body exam, then give it a moment.",
                "Recheck the left shoulder after rest." =>
                    "I'll recheck the shoulder with another body exam, or ask how it feels.",
                "Recheck breathing before discharge." =>
                    "I'll check how they're breathing before I send them home.",
                "Ask about symptoms before choosing pain relief." =>
                    "I'll ask how they hurt the shoulder before I reach for anything.",
                "They said the last injector left them drowsy. Choose another option." =>
                    "That shot left them drowsy. I'll leave the Oxymore on the shelf.",
                "Examine the abdomen." =>
                    "I'll run Body exam and check their abdomen.",
                ClinicSession.LeftFlankCue =>
                    "It hurts under their left ribs. I'll ask what else they've noticed.",
                ClinicSession.RightFlankCue =>
                    "It hurts under their right ribs. I'll ask what else they've noticed.",
                ClinicSession.FlankHistoryCue =>
                    "It burns when they pee. I'll tell Medbay about that and the sore flank.",
                ClinicSession.LowerRightCue =>
                    "Moving makes the pain low on the right worse. I'll call Medbay.",
                ClinicSession.RepeatLowerRightCue =>
                    "They're still sore low on the right. I'll call Medbay.",
                ClinicSession.RecordTenderSpotCue =>
                    "I'll mark where it hurt so the crew knows where to check.",
                "Ask when the chest pain started." =>
                    "I'll ask when their chest started hurting.",
                "Sudden pain on breathing with recent immobility. Call Medbay." =>
                    "It hurts when they breathe in. I'll tell Medbay about the leg brace too.",
                "Record the sudden chest pain and fast breathing for Medbay." =>
                    "I'll note how fast they're breathing and when the pain started.",
                "Ask when the headache started." =>
                    "I'll ask how quickly their headache came on.",
                "Examine the bleeding left thigh." =>
                    "I'll run Body exam and look at the left thigh.",
                "Update the diagnosis using the left thigh findings." =>
                    "The bleeding's at the left thigh. I'll update it under Select diagnosis.",
                ClinicSession.RevolutionPressureCue =>
                    "I've treated the left thigh. I'll take a fresh pressure reading.",
                "Secure the projecting fragment for transport." =>
                    "I'll brace the fragment so it can't shift on the way.",
                "Review the exam and eligible treatment packs." =>
                    "I'll check the medication tray for a pack that fits their symptoms.",
                "Oxygen saturation or blood pressure is critically low. Recheck the patient." =>
                    "Those readings worry me. I'll recheck the patient.",
                "Check the face and mouth." =>
                    "I'll check their face and mouth with Body exam.",
                ClinicSession.LockerFirstExam =>
                    "I'll check for a response and watch how they're breathing.",
                ClinicSession.LockerLabelCue =>
                    "I'll read both labels at the head, then ask what they saw.",
                ClinicSession.LockerFileCue when Workflow =>
                    "I'll file the account in Procedures under Exposure & transport.",
                ClinicSession.LockerFileCue =>
                    "I'll file what they saw under Source / transfer in Instruments.",
                "Check the limb caught in the lift." =>
                    "I'll run Body exam and check the limb caught in the lift.",
                "Examine the right forearm." or "Examine the right forearm under the sleeve." or "Examine the mark on the right forearm." =>
                    "I'll use Body exam and look under the right sleeve.",
                "Check the patient's speech and movement." =>
                    "I'll use Body exam to check their speech and movement.",
                "Ask the patrol partner when the officer last spoke clearly." =>
                    "I'll ask his partner when he was last speaking clearly.",
                "Compare the right hand and speech findings with the working diagnosis." =>
                    "I'll use Select diagnosis to record what the right hand and speech findings point to.",
                ClinicSession.NativeGlucoseTestCue when _observedCritical =>
                    "I'll check their breathing and feel for a pulse.",
                ClinicSession.StimulantDiagnosisCue =>
                    "Sugar's in range. They started shaking after those tablets. I'll use Select diagnosis.",
                (ClinicSession.NativeGlucoseTestCue or "Check glucose at a fingertip.") when
                    _session.CanReferWithoutGlucose(GlucoseAvailable) =>
                    "I can't check their blood sugar here. I'll call Medbay from the hand menu.",
                "Check glucose at a fingertip." or "Check glucose and rule out low blood sugar." or
                    ClinicSession.NativeGlucoseTestCue =>
                    "I'll check their blood sugar with a fingerstick.",
                "Check their pressure after the faint." => "I'll see what their pressure's like now.",
                "Let them sit for a moment and ask whether the dizziness came back." =>
                    "I'll give them a moment, then ask if the dizziness came back.",
                "Ask when the last label was written." =>
                    "I'll ask when they last managed to write a label.",
                ClinicSession.SortingStrokeDiagnosisCue =>
                    "The left hand is still weak. I'll record a suspected stroke.",
                ClinicSession.SortingGlucoseDiagnosisCue =>
                    "Both hands recovered as sugar came up. I'll record low blood sugar.",
                "Blue Blood recorded. Repeat the speech and arm exam." =>
                    "Blue Blood's in. I'll recheck their speech and arms.",
                "Medbay is reviewing the station scan." =>
                    "Medbay's looking at the scan. I'll keep watching the patient.",
                "Medbay sees a recent blockage." =>
                    "The scan's back. I'll read what Medbay found.",
                "Check blood pressure with the cuff or arterial line." =>
                    "I need a current pressure reading.",
                "Repeat the cuff pressure before handover." =>
                    "I'll take a fresh cuff reading before handover.",
                "Take a fresh cuff pressure on the cot." =>
                    "I'll take a fresh cuff reading now they're on the cot.",
                "Take a baseline pressure before bracing the fragment." =>
                    "I'll take a cuff reading before I brace the fragment.",
                "Recheck pressure after bracing the fragment." =>
                    "The fragment's braced. I'll take another cuff reading.",
                ClinicSession.RepeatCapturePressureCue =>
                    "The rod's out. I'll check blood pressure again.",
                ClinicSession.BroadGuardReferralCue =>
                    "I’m out of usable BroadGuard. I’ll call Medbay to take over the infection care.",
                "Measuring blood pressure." =>
                    "I'll wait for the cuff to finish.",
                "Fit the finger probe and wait for a steady reading." =>
                    "I'll clip on the finger probe and wait for a steady reading.",
                "Acquire the diagnostic tracing." =>
                    "I'll record a 12-lead tracing.",
                "Take a repeat 12-lead after reperfusion." =>
                    "I'll record a fresh 12-lead now that the rhythm has settled.",
                "Reperfusion underway. Keep the ECG connected." =>
                    "I'll keep the ECG connected while the core restores blood flow.",
                "Establish machine breaths and check chest rise." or "Poor chest rise. Start the ventilator." or "Chest barely rises on the cot. Start the ventilator." =>
                    "I'll start the ventilator and watch the chest rise.",
                "Poor chest rise and low CO₂. Refit the mask at the head." =>
                    "That breath didn't get through. I'll refit the mask.",
                "Compare chest rise and CO₂ over several breaths." =>
                    "I'll watch the chest and CO₂ over a few breaths.",
                "A full breath has passed. Examine the chest again." =>
                    "The chest rose that time. I'll repeat Body exam.",
                "Examine the chest and check the transfer slip." =>
                    "I'll check their chest and read the transfer slip.",
                "Ask the porter where the pressure was taken." =>
                    "I'll ask the porter where they took that pressure.",
                "Pulse signal dropped after the move. Check the right hand." =>
                    "Lost the signal after the move. I'll check the right hand.",
                "Scan the abdomen to check for internal bleeding." =>
                    "I'll scan the abdomen for signs of bleeding.",
                "Free fluid and low pressure. Select a forearm for screened blood." =>
                    "Fluid on the scan, low pressure. I'll set up screened blood at a forearm.",
                "Blood is running. Watch the pressure." =>
                    "Blood's running. I'll watch their pressure.",
                "Dress the wound on the right forearm." =>
                    "I’ll put a clean dressing on the right forearm.",
                "Support the chest rise for transport." =>
                    "I need to see the chest rise before they go.",
                "Cover the burn on the right forearm." =>
                    "I'll cover the burn on the right forearm.",
                ClinicSession.DialysisExamCue =>
                    "I'll read the filtration card on their left forearm.",
                "Check chemistry at the left forearm while CPR continues." =>
                    "I'll start a chemistry test at the left forearm while CPR continues.",
                "Electrolyte imbalance. Use ClearFlow at a forearm. Keep CPR going." =>
                    "The test shows an imbalance. I'll use ClearFlow and keep compressions going.",
                "ClearFlow is taking effect. Keep compressing and watch for a pulse." =>
                    "ClearFlow's in. I'll keep compressing and watch for a pulse.",
                "Use Body exam to check all sites." =>
                    "I'll start with Body exam and check them over.",
                "Check the wet boot and the clenched hand." =>
                    "Wet boot, clenched hand. I'll start with Body exam.",
                "Support breathing and recheck the patient." =>
                    "I'll support their breathing, then check them again.",
                "Read the packet the coworker brought." =>
                    "I'll read the packet their coworker brought.",
                "Check the lunch tin the coworker brought." =>
                    "I'll see what's in the lunch tin their coworker brought.",
                "The shuttle cannot monitor this change. Call the staffed ward." =>
                    "The shuttle can't monitor this change. I'll call the staffed ward.",
                "The approved shuttle is on its way." =>
                    "The shuttle's on the way. I'll keep the ECG connected.",
                "Recheck the current tracing and pressure before the shuttle leaves." =>
                    "I'll get a fresh trace and pressure before the shuttle leaves.",
                "Open the jacket and examine the right chest." =>
                    "I'll open the jacket and check the right side of the chest.",
                "Check the left thigh. The trouser leg is wet." =>
                    "That trouser leg is soaking through. I'll check the left thigh.",
                "Oxygen is only one reading. Check pressure again." =>
                    "The oxygen reading is only one clue. I'll check pressure again.",
                ClinicSession.WorkOrderDiagnosisCue =>
                    "I'll use Select diagnosis in the chart to record the chest and thigh findings.",
                ClinicSession.WorkOrderReportCue when Workflow => "I'll open Interview in the chart and choose what to send.",
                ClinicSession.WorkOrderReportCue => InteractiveWard ? "I'll choose what to send under History in the handover record." :
                    "I'll open the handover record and choose what goes with the patient.",
                "Control bleeding at the left thigh." =>
                    "I'll stop the bleeding at the left thigh first.",
                ClinicSession.LimbPressureCue =>
                    "Those dressings are on. I'll check their pressure again.",
                ClinicSession.LimbBloodCue =>
                    "Pressure's still low. I'll set up screened blood at an intact arm.",
                "Restore circulation first." or "Reassess circulation before giving blood." =>
                    "I'll check their pulse. Circulation comes first.",
                "Ask what the coworker saw." =>
                    "I'll ask their coworker what they saw.",
                "Ask about symptoms." =>
                    "I'll ask how they're feeling and when it started.",
                "Give the glucose pack and repeat the reading after it rises." =>
                    "I'll give the glucose pack, then check their sugar again once it's had time to work.",
                ClinicSession.RetryPackCue or "You can try another pack or call the Medbay crew." =>
                    "I can try another pack or call Medbay to take over.",
                ClinicSession.NoRetryDoseCue =>
                    "I can't give a second dose here. I'll call Medbay.",
                "Let the patient rest and check the shaking again." =>
                    "I'll give them a minute, then see if they're still shaking.",
                "Give them a quiet moment, then check how they feel." =>
                    "Resting. No repeat interview needed.",
                "Capturing the selected region." =>
                    "I'll give the scanner a moment to finish.",
                "Pressure is not low. Recheck before giving blood." =>
                    "Pressure's holding for now. I'll check it again before I give blood.",
                "Replacement blood is already recorded." =>
                    "I've recorded the blood. I'll keep watching their pressure.",
                _ => null
            };
            if (thought != null) return Texts.T(thought);
            // Results and quotations already appear with the finding or in the chart.
            return procedureResult || String.IsNullOrEmpty(cue) ? null : Texts.T(cue);
        }
    }
}
