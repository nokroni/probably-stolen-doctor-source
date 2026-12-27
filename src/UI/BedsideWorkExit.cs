using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private double WatchRemaining => _session.BedsideWatch.left;
        private string WatchProgress() => Format(_session.ThermalResponsePending ? "Temperature response · {0}s" :
            _session.PulmonaryTransferVisit ? "Watch for {0}s, then examine the chest again." :
            "Observing · {0}s left",(int)Math.Ceiling(WatchRemaining));
        private bool TimedWatch(string reason) => WatchRemaining > .001 && reason is
            "Observe the patient a little longer." or "Monitor for rhythm changes after reperfusion." or
            "Watch for fresh bleeding." or "Let the arm rest a moment." or "Give him a moment to rest." or
            "Give them a quiet moment, then check how they feel." or "Let the patient rest and watch for changes." or
            "Let them sit for a moment and ask whether the dizziness came back." or
            "Examine the shoulder and give them a moment to rest." or
            "Recheck breathing and circulation before monitored transfer." or ClinicSession.ChaseObservationCue;

        private CaseSymptom ObservedBlocker()
        {
            foreach (var entry in _session.BedsideFindings)
                if (entry.Status == FindingStatus.Blocking) return entry.Kind;
            return CaseSymptom.None;
        }

        private string WatchInterruption()
        {
            var known=ObservedBlocker();
            if (known!=CaseSymptom.None) return Format("Observation paused · {0}",Texts.T(FindingCaption(known)));
            var v=_session.View;
            if (v.OxygenSaturation.Validity==MeasurementValidity.Reliable && v.OxygenSaturation.Age<=10 &&
                v.OxygenSaturation.Value<92) return Format("Observation paused · {0}",Texts.T("Check oxygen"));
            if (_session.BedsideWarningSystolic<96)
                return Format("Observation paused · {0}",Texts.T("Recheck pressure"));
            return Texts.T("Wait for stable readings. Observation restarts on its own.");
        }

        private void ReviewWatch()
        {
            if (!_session.ObservationInterrupted) return;
            switch (ObservedBlocker())
            {
                case CaseSymptom.VT: case CaseSymptom.VF: case CaseSymptom.Asystole:
                case CaseSymptom.PEA: case CaseSymptom.NoPulse: EnterRescue(); break;
                case CaseSymptom.NoSpontaneousBreathing: case CaseSymptom.Dyspnea:
                    GoToSite(BodyPart.Head); break;
                case CaseSymptom.Bleeding: ChooseArea(WorkArea.Care); break;
                case CaseSymptom.LowGlucose: GoToSite(_session.PreferredFinger); break;
                case CaseSymptom.ChestPressure: case CaseSymptom.ChestDiscomfort:
                    GoToSite(BodyPart.Chest); break;
                default:
                    var v=_session.View;
                    if (v.OxygenSaturation.Validity==MeasurementValidity.Reliable && v.OxygenSaturation.Age<=10 &&
                        v.OxygenSaturation.Value<92) GoToSite(BodyPart.Head);
                    else if (_session.BedsideWarningSystolic<96) WorkCuff();
                    else ChooseArea(WorkArea.Site);
                    break;
            }
        }

        // Prefer the event the player just witnessed to a routine intake reminder.
        // A missing or noisy trace is not evidence of a rhythm on its own.
        private bool UrgentSurvey => _observedCritical && Workflow && !_session.PowerNeedsIsolation &&
            _session.View.HandoverReason is ("Examine the site described by the witness." or
            "Examine the chest." or "Use Body exam to check all sites.");

        // When the player saw the collapse but has no rhythm or current wrist result,
        // point to the actual bedside control. Never infer the rhythm from the case seed.
        private bool UrgentPulse => UrgentSurvey && !_session.MonitorPulse.HasValue &&
            _session.View.ClinicalAlert=="Patient deteriorating. Recheck breathing and pulse." &&
            EmergencyBeforeSurvey()==CaseSymptom.None;

        private string RescueTarget => Texts.T(_workArea==WorkArea.Rescue && !WorkBusy ? "Emergency controls" : "Emergency");

        private CaseSymptom EmergencyBeforeSurvey()
        {
            if (!UrgentSurvey) return CaseSymptom.None;
            var findings=_session.BedsideFindings;
            for (int i=0;i<findings.Count;i++)
            {
                var item=findings[i];
                if (item.Status==FindingStatus.Blocking && item.Kind is CaseSymptom.VT or CaseSymptom.VF or
                    CaseSymptom.Asystole or CaseSymptom.PEA or CaseSymptom.NoPulse) return item.Kind;
            }
            return CaseSymptom.None;
        }

        private bool EcmoHandoverIssue(string reason) => _session.EcmoRunning &&
            !String.IsNullOrEmpty(reason) && reason==_session.EcmoIssue(EcmoMode.Clamped);

        private bool ExaminedSiteTask(string reason,out BodyPart site,out CriticalAction task)
        {
            site=_session.ExaminedSource;
            switch (reason)
            {
                case "Inspect the implant service port.": task=CriticalAction.ReviewPort; break;
                case "Check the airway connection first.": task=CriticalAction.ServiceCircuit; break;
                case "Isolate the exposed kit and send the badge with the crew.": task=CriticalAction.IsolateExposure; break;
                default: task=default; return false;
            }
            return site!=BodyPart.None && _session.LocalProcedure(site)==task;
        }

        // At the hand, offer only methods the player can actually use. The
        // sensor itself does not clear the blocker until a fresh signal arrives.
        private bool CanOfferPulseProbe => Workflow && !_session.View.OximeterConnected &&
            EquipmentIssue(ClinicalAction.AttachOximeter)==null;

        private string CurrentDestinationText()
        {
            var exit=_session.ExitDecision;
            if (exit.staffed) return Texts.T("Crew ready to take over.");
            if (exit.ready) return Texts.T(ShuttleBooked ? "The shuttle is here. Hand over both tracings." :
                _session.DischargeInShop ? "Ready for discharge." : "Ready for handover.");
            if (_session.CheckingPulse) return Texts.T("Checking pulse and breathing.");
            if (exit.busy) return Texts.T("Finish the current task first.");
            if (UrgentPulse) return RescueTarget+" · "+Texts.T("Check pulse");
            if (_session.PumpRoomAftercare is string aftercare) return Texts.T(aftercare);
            if (_session.PumpRoomRescueCue is string rescue)
                return rescue == ClinicSession.InfusionCue ? Texts.T("Open pump / blood") : Texts.T(rescue);
            var urgent=EmergencyBeforeSurvey();
            if (urgent!=CaseSymptom.None)
                return Format("{0} · Open {1}",Texts.T(FindingCaption(urgent)),Texts.T("Emergency controls"));
            if (ExaminedSiteTask(exit.reason,out var site,out var task))
                return Format("In {0}, select {1}.",PartName(site),Texts.T(CriticalCaption(task)));
            if (_session.ProbeAcquiring && exit.reason is ClinicSession.CheckAfterStrip or "Check the wrist for a pulse.")
                return Texts.T("SpO₂ awaiting pulse signal");
            if (exit.reason==ClinicSession.CheckAfterStrip && CanOfferPulseProbe)
                return Format("{0} or {1}",_attachOx.text,_assess.text);
            if (exit.reason is ClinicSession.RhythmReview or ClinicSession.SyncReview && _defibId!=null && !DefibPadsAttached)
                return Texts.T("Attach pads to chest");
            if (exit.reason=="Select a working diagnosis for handover." && String.IsNullOrEmpty(_session.WorkingDiagnosis))
                return Texts.T("Patient chart")+" · "+Texts.T("Select diagnosis");
            if (_session.ChartDiagnosisPending && !String.IsNullOrEmpty(_session.WorkingDiagnosis))
                return Format("Review {0} · {1}",Texts.T(_session.WorkingDiagnosis),Texts.T(exit.reason));
            if (_session.View.CuffMeasuring) return Texts.T("I'll wait for the cuff to finish.");
            if (GuideInfusion) return Format("Fluid support · {0}",Texts.T(InfusionDevice));
            if (exit.reason==ClinicSession.ObservationPaused) return WatchInterruption();
            if (TimedWatch(exit.reason)) return WatchProgress();
            if (exit.reason==ClinicSession.LockerFileCue)
                return Texts.T("I'll file the account in Procedures under Exposure & transport.");
            if (exit.booked && exit.eta>0 && (String.IsNullOrEmpty(exit.reason) ||
                exit.reason=="Crew called" || exit.reason=="Call the Medbay crew."))
                return Format("Crew ETA · {0}s",exit.eta);
            return String.IsNullOrWhiteSpace(exit.reason) ? Texts.T("Review next step") :
                Texts.T(exit.reason=="Stop CPR" ? "Stop compressions before ending care." : exit.reason);
        }

        // Only the explicitly labelled exam shortcut may start an exam. Opening a chart,
        // a device or the handover plan never submits a treatment or a disposition.
        private bool ExamShortcut(string reason) =>
            _session.BodyExamIssue==null && !_observedCritical &&
            (reason is "Use Body exam to check all sites." or "Examine the site described by the witness." ||
             _session.SortingNeedsExam || _session.BleedPhase==BleedStep.Examine && reason==_session.BleedCue &&
             !(_session.BleedNeedsFlow && _session.BleedFlowCue==ClinicSession.BloodPressureCue));

        private bool NeedsDiagnosisLink(string reason) =>
            _session.ChartDiagnosisPending || _session.IsChartDiagnosisCue(reason) && _session.NeedsWorkingDiagnosis;

        private bool NeedsPumpLink(string reason) => GuideInfusion || reason is ClinicSession.InfusionCue or
            ClinicSession.BloodTransfusionCue or "Recheck pressure and the blood station.";

        // Use the same prerequisites as the pump controls before sending the player to the pump.
        private string RouteReason(string reason)
        {
            if (_session.PumpRoomRescueCue is string rescue) return rescue;
            if (reason=="Recheck pressure and the blood station.") return _session.CriticalCarePrompt(reason);
            if (_session.BleedNeedsFlow && reason==_session.BleedCue && _session.BleedFlowCue==ClinicSession.BloodPressureCue)
                return ClinicSession.BloodPressureCue;
            if (reason!=ClinicSession.InfusionCue) return reason;
            string issue=_session.CriticalActionIssue(CriticalAction.Pump,WardAccessSite());
            return issue is ClinicSession.BloodPressureCue or "Collect a bedside chemistry sample." or
                "Use Body exam to check all sites." or "ClearFlow infusion is running." ? issue : reason;
        }

        private string WorkLinkLabel()
        {
            string reason=RouteReason(_session.ExitDecision.reason);
            if (UrgentPulse || (!_session.PumpRoomRescue && EmergencyBeforeSurvey()!=CaseSymptom.None) || reason==ClinicSession.NoPulseTransfer)
                return Texts.T("Open emergency controls");
            if (NeedsPumpLink(reason)) return Texts.T("Open pump / blood");
            if (ExamShortcut(reason)) return Texts.T("Start full exam");
            if (reason==ClinicSession.ObservationPaused) return WatchInterruption();
            if (NeedsDiagnosisLink(reason)) return Texts.T(String.IsNullOrEmpty(_session.WorkingDiagnosis)
                ? "Diagnosis missing · Record it" : "Check recorded diagnosis");
            return reason!=_session.ExitDecision.reason ? Texts.T(reason) : CurrentDestinationText();
        }

        private void WorkNextStep()
        {
            var exit=_session.ExitDecision;
            string reason=RouteReason(exit.reason);
            string cue=String.IsNullOrEmpty(reason) ? _instruction : reason;
            if (exit.ready || exit.staffed) { ChooseArea(WorkArea.Site); return; }
            if (_session.PowerNeedsIsolation || exit.busy)
            {
                ChooseArea(WorkArea.Site);
                WorkNotice(CurrentDestinationText());
                return;
            }
            if (UrgentPulse || (!_session.PumpRoomRescue && EmergencyBeforeSurvey()!=CaseSymptom.None))
            {
                EnterRescue();
                return;
            }
            if (NeedsPumpLink(reason))
            {
                ChooseArea(WorkArea.Support);
                if (WorkPumpIssue is string issue) WorkNotice(WorkIssue(issue),6);
                else OpenWardInstrument(WardInstrument.Pump);
                return;
            }
            if (ExamShortcut(reason))
            {
                ChooseArea(WorkArea.Site);
                if (_session.TryStartBodyExam())
                {
                    _bodyExamReportStart=0;
                    _showEarlierBodyExam=false;
                    RefreshText();
                }
                return;
            }
            if (_session.BleedAlert && reason==_session.BleedCue)
            {
                ChooseArea(WorkArea.Site);
                if (_session.BleedNeedsFlow && _session.BleedFlowCue==ClinicSession.BloodPressureCue)
                    WorkCuff();
                else if (_session.BleedPhase==BleedStep.Examine)
                    WorkNotice(Texts.T(_session.BodyExamIssue ?? _session.BleedCue));
                else if (_session.CurrentBleedFinding(_selectedPart)==null)
                    _selectedPart=_session.BleedScan ? BodyPart.Abdomen : BodyPart.RightForearm;
                return;
            }
            if (reason==ClinicSession.ObservationPaused || TimedWatch(reason)) { ReviewWatch(); return; }
            if (VisitDeviceLink(cue)) return;
            if (reason==ClinicSession.LockerFileCue)
            {
                ChooseArea(WorkArea.Care);
                OpenWorkInstrument(3);
                return;
            }
            if (NeedsDiagnosisLink(reason))
            {
                OpenWorkRecord(WardChartPage.Destination,select:true);
                return;
            }
            if (cue==ClinicSession.NoPulseTransfer ||
                reason=="The crew needs a pulse before transfer." || _session.View.CprActive)
            {
                EnterRescue();
                return;
            }
            // The disposition may already know exactly what is missing. An optional
            // ECG, cuff or remembered selection must not intercept that request.
            if (_session.IsComplaintVisit && reason is
                "Let the patient rest upright." or "Offer water and let the patient rest." or
                "Offer a quiet place to rest." or "Recheck the chest before discharge." or
                "Recheck the abdomen before discharge." or "Recheck speech, movement and the headache." or
                "Examine the abdomen." or "Check the patient's speech and movement." or
                "Recheck breathing and circulation before monitored transfer." or "Check for active bleeding before heparin.")
            {
                GoToSite(_session.ComplaintSite);
                return;
            }
            if (_session.ChartTransferScanPending ||
                _session.ChartHistoryActionsPending && reason is "Ask when the headache started." or
                    "Ask when the chest pain started." or "Take the history and examine the chest." or ClinicSession.WardAskPorterCue)
            {
                OpenWorkRecord(WardChartPage.History);
                return;
            }
            if (cue is ClinicSession.WristAgain or ClinicSession.CheckAfterStrip or "Check the wrist for a pulse." or
                "Compare the wrist and finger clip." or ClinicSession.WardProbeCue)
            {
                GoToSite(cue==ClinicSession.WardProbeCue ? BodyPart.RightHand : _session.PreferredFinger);
                return;
            }
            if (cue==ClinicSession.CardiacMarkerCue)
            {
                GoToSite(WorkTestSite(CriticalAction.SampleChemistry));
                return;
            }
            var step=ChestTriage();
            if (step==ChestTriageStep.History && _session.ChartHistoryActionsPending)
            {
                OpenWorkRecord(WardChartPage.History);
                return;
            }
            if (step==ChestTriageStep.Pressure || _session.AbdominalCuffNeeded ||
                _session.View.CuffMeasuring || cue is ClinicSession.WardPressureCue or ClinicSession.BloodPressureCue ||
                reason is "Repeat the cuff pressure before handover." or "Recheck Luo's pressure before discharge." or
                    ClinicSession.LimbPressureCue or ClinicSession.BaselineFragmentPressureCue or
                    ClinicSession.RepeatFragmentPressureCue or ClinicSession.RepeatCapturePressureCue or
                    ClinicSession.RevolutionPressureCue or ClinicSession.SyncPressureNeeded)
            {
                WorkCuff();
                return;
            }
            if (step==ChestTriageStep.BreathingSupport || _session.NeedsBedsideBag ||
                cue is ClinicSession.SmokeLeakCue or "Refit the mask before the next breath.")
            {
                GoToSite(BodyPart.Head);
                return;
            }
            if (cue is ClinicSession.InfusionCue or ClinicSession.BloodTransfusionCue || _session.AbdominalBloodReady)
            {
                ChooseArea(WorkArea.Support);
                if (WorkPumpIssue is string issue) WorkNotice(WorkIssue(issue),6);
                else OpenWardInstrument(WardInstrument.Pump);
                return;
            }
            if (step is ChestTriageStep.AttachEcg or ChestTriageStep.RecordEcg or ChestTriageStep.WaitForEcg ||
                _session.RideRepeatTracingDue || reason is "Attach the ECG at the chest." or
                "Acquire a 12-lead for the second opinion." or "Connect ECG first.")
            {
                GoToSite(BodyPart.Chest);
                return;
            }
            if (step==ChestTriageStep.Oximeter)
            {
                GoToSite(_session.PreferredFinger);
                return;
            }
            if (_session.ChartHistoryActionsPending || _session.ChartExposurePending)
            {
                OpenWorkRecord(ChartDestination());
                return;
            }
            if (cue==ClinicSession.AbdomenScanCue || _session.AbdominalReviewPending)
            {
                GoToSite(BodyPart.Abdomen);
                return;
            }
            if (_session.ExaminedFragmentSite!=BodyPart.None && reason=="Secure the projecting fragment for transport.")
            {
                GoToSite(_session.ExaminedFragmentSite);
                return;
            }
            if (reason=="Review the exam and eligible treatment packs." || _session.UndosedPrimaryPackDue)
            {
                ChooseArea(WorkArea.Site);
                OpenQuickCare(QuickPanel.Medicines);
                return;
            }
            if (_session.ObservationInterrupted) { ReviewWatch(); return; }
            if (_observedCritical) { EnterRescue(); return; }
            ChooseArea(WorkArea.Site);
            if (_session.BodyExamAt<0 || _session.SortingNeedsExam || step==ChestTriageStep.Exam)
            {
                _selectedPart=BodyPart.None;
                WorkNotice(Texts.T("Choose Body exam at the lower left."));
            }
            else
            {
                if (_session.LocalProcedure(_selectedPart)==null) _workArea=WorkArea.Tests;
                WorkNotice(CurrentDestinationText());
            }
        }

        // Follow the reason displayed to the player, even when the patient has optional
        // referral papers. Opening those papers also files their previous ECGs.
        private bool VisitDeviceLink(string cue)
        {
            if (ExaminedSiteTask(cue,out var site,out _))
            {
                GoToSite(site);
                return true;
            }
            if (EcmoHandoverIssue(cue))
            {
                ChooseArea(WorkArea.Support);
                OpenWardInstrument(WardInstrument.Ecmo);
                return true;
            }
            switch (cue)
            {
                case "Collect a bedside chemistry sample.":
                    ChooseArea(WorkArea.Tests);
                    _selectedPart=WardAccessSite();
                    return true;
                case "Check glucose at a fingertip.":
                case "Give the pack a moment, then recheck glucose.":
                    ChooseArea(WorkArea.Tests);
                    _selectedPart=_session.PreferredFinger;
                    return true;
                case "Scan the region that was tender on exam." when _session.ExaminedSource!=BodyPart.None:
                    ChooseArea(WorkArea.Tests);
                    _selectedPart=_session.ExaminedSource;
                    return true;
                case "Choose warming or cooling in More procedures.":
                    ChooseArea(WorkArea.Support);
                    OpenWorkInstrument(1);
                    if (_session.ExaminedSource!=BodyPart.None) _selectedPart=_session.ExaminedSource;
                    return true;
                case "Cover the burn on the right forearm.":
                case "Examine the mark on the right forearm.":
                    GoToSite(BodyPart.RightForearm);
                    return true;
                case "Read the product label." when _session.ChartExposurePending:
                    OpenWorkRecord(WardChartPage.Exposure);
                    return true;
                case "Connect and zero the arterial transducer.":
                    ChooseArea(WorkArea.Tests);
                    _selectedPart=WardAccessSite();
                    return true;
                case "Establish machine breaths and check chest rise.":
                case "Luo isn't breathing. Support ventilation.":
                case "Luo is breathing again. Stop the ventilator and watch.":
                case ClinicSession.SmokeStartCue:
                case ClinicSession.WardVentCue:
                    ChooseArea(WorkArea.Support);
                    if (WardFitted(CriticalGear.Ventilator)) OpenWardInstrument(WardInstrument.Ventilator,BodyPart.Head);
                    return true;
                case "Open the ECMO console to disconnect before handover.":
                    ChooseArea(WorkArea.Support);
                    if (EcmoConsoleVisible) OpenWardInstrument(WardInstrument.Ecmo);
                    return true;
                case ClinicSession.CompressorClearChest:
                case ClinicSession.CompressorPowerRecovery:
                case ClinicSession.UsePoweredCompressions:
                case "Fit the frame, then start the motor.":
                case "Frame fitted. Start the motor.":
                    ChooseArea(WorkArea.Support);
                    if (HasCompressorDevice) OpenCompressorPanel();
                    return true;
                case "Shock the ventricular rhythm in unsynchronized mode.":
                case "Use the AED to check the rhythm.":
                case ClinicSession.SyncReview:
                case ClinicSession.RhythmReview:
                    EnterRescue();
                    if (_defibId!=null) OpenWardDefibrillator();
                    return true;
                case "Prepare heparin at a forearm.":
                case ClinicSession.ChaseEpinephrineCue:
                    GoToSite(WardAccessSite());
                    return true;
                case "Examine the chest.":
                case "Take a repeat 12-lead after reperfusion.":
                case "Acquire a 12-lead of the slow rhythm for Medbay.":
                case "Acquire the diagnostic tracing.":
                case "Use the surgery core to restore coronary flow.":
                case "ECG signal lost - check leads.":
                case ClinicSession.TamponadeScanCue:
                case ClinicSession.TamponadeRepairCue:
                    GoToSite(BodyPart.Chest);
                    return true;
                default: return false;
            }
        }

        private void GoToSite(BodyPart part)
        {
            ChooseArea(WorkArea.Site);
            _selectedPart=_session.SiteAbsent(part) ? BodyPart.None : part;
        }

        private void OpenReferringChart()
        {
            if (Workflow) LeaveWorkFace();
            _session.ReadChaseReferral();
            _chaseReferralOpen=true;
        }

        private bool ShuttleBooked => _session.OneRideVisit && _session.CurrentRide==RideRoute.ApprovedShuttle;

        private string ArrivalText(int seconds) => ShuttleBooked ?
            (seconds>0 ? Format("Shuttle ETA · {0}s",seconds) : Texts.T("Shuttle at the door")) :
            (seconds>0 ? Format("Crew ETA · {0}s",seconds) : Texts.T("Crew at the door"));

        private bool HasWorkFollowup => _shopContext && LiveCare && RecoveryDate>0 && RecoveryKey!=null &&
            (_session.RecoveryReturnOffer || ReturnAgreed);

        // A clock or an operation in progress isn't a button. Restore the route on
        // the next draw if a finding interrupts the wait or another step comes due.
        private bool WaitingForCrew(string reason) => _session.ExitDecision.booked &&
            _session.ExitDecision.eta>0 && reason is "" or null or "Crew called" or
            "Call the Medbay crew." or "The Medbay crew is on its way.";

        private bool WaitingForSignal(string reason) => _session.CheckingPulse ||
            _session.BodyExamRunning || _session.ProbeAcquiring &&
            reason is ClinicSession.CheckAfterStrip or "Check the wrist for a pulse." ||
            _session.View.CuffMeasuring && !NeedsDiagnosisLink(reason) && !UrgentPulse &&
                EmergencyBeforeSurvey()==CaseSymptom.None && reason!=ClinicSession.NoPulseTransfer ||
            reason==ClinicSession.ObservationPaused && WatchInterruption()==Texts.T("Wait for stable readings. Observation restarts on its own.") ||
            reason is ClinicSession.BloodRunningCue or "ClearFlow infusion is running.";

        private bool RoutePending(string reason) =>
            !TimedWatch(reason) && !WaitingForCrew(reason) && !WaitingForSignal(reason);

        private void DrawWorkRoute(Rect rect,bool active)
        {
            var exit=_session.ExitDecision;
            var reason=RouteReason(exit.reason);
            if (exit.ready || exit.staffed)
                DrawSingleLineStatusPlate(rect,CurrentDestinationText());
            else if (_diagnosisOpen && NeedsDiagnosisLink(reason))
                DrawStatusPlate(rect,Texts.T("Choose a diagnosis on the left."));
            else if (exit.busy || WaitingForSignal(reason))
                DrawStatusPlate(rect,_session.BodyExamRunning ? Texts.T("Body exam in progress.") :
                    !exit.busy && reason!=exit.reason && !_session.View.CuffMeasuring ? Texts.T(reason) : CurrentDestinationText());
            else if (TimedWatch(reason))
                DrawWorkWatch(rect);
            else if (WaitingForCrew(reason))
                DrawStatusPlate(rect,Texts.T("The Medbay crew is on its way."));
            else if (_criticalOpen && WardPumpFace && NeedsPumpLink(reason))
                DrawStatusPlate(rect,Texts.T(_selectedTreatment.HasValue ? "Check the arm and confirm." : InfusionDevice));
            else
            {
                string label=WorkLinkLabel()+"  ›";
                if (rect.Contains(_pointer)) _hoverReason=CurrentDestinationText();
                if (Control(rect,label,active,captionStyle:_roomRailKey,
                    tone:_observedCritical ? ControlTone.Resuscitation :
                    reason==ClinicSession.ObservationPaused || NeedsDiagnosisLink(reason) && !String.IsNullOrEmpty(_session.WorkingDiagnosis)
                    ? ControlTone.Warning : ControlTone.Assessment))
                    WorkNextStep();
            }
        }

        private void DrawWorkExit(bool active)
        {
            var exit=_session.ExitDecision;
            bool ready=exit.ready || exit.staffed;
            bool act=active && !_diagnosisOpen && !_chestPadsOpen && _session.ActiveProcedure==null;
            bool crew=CanOfferTransport(out bool canCall);
            bool local=_session.DischargeInShop;
            var main=WardFinishAction;
            var side=new Rect(822,649,194,45);
            var last=new Rect(1022,649,235,45);
            var why=WardFinishReason;
            // Keep repeat bookings and staff arrival in the same location, including over device panels.
            bool callHere=!ready && !local && (crew || exit.booked) && !_session.ChaseDispatch;
            if (callHere)
            {
                if (canCall && !exit.booked) WorkCall(main,act);
                else DrawSingleLineStatusPlate(main,ArrivalText(exit.eta));
            }
            else DrawVisitFinish(main,act);
            if (!LiveCare) { LeaveWorkFace(); return; }

            bool prescription=local && exit.ready && DrawDischargePrescription(act);
            if (!prescription) DrawWorkRoute(why,act);

            if (_session.ChaseDispatch)
            {
                if (Control(side,Texts.T("Referring chart"),act)) OpenReferringChart();
            }
            else if (_session.OneRideVisit)
            {
                if (Control(side,Texts.T("Transfer options"),act,tone:ControlTone.Handover))
                {
                    bool open=_chaseReferralOpen;
                    LeaveWorkFace();
                    _chaseReferralOpen=!open;
                }
            }
            else if (!WorkBleedAtSite && _session.BleedCanTransfer && _session.CanSecureBleed)
            {
                if (ProcedureControl(side,Texts.T("Use station clotting pack"),act,tone:ControlTone.Treatment) &&
                    _session.SecureBleed(_selectedPart)) { ShowProcedureResult(); RefreshText(); }
            }
            else if (crew && !callHere && canCall && !exit.booked && !exit.staffed) WorkCall(side,act);
            else if (!ready && WatchRemaining>0 && (!TimedWatch(exit.reason) || exit.busy || WaitingForSignal(exit.reason)))
                DrawWorkWatch(side);
            else if (!ready && _session.ObservationInterrupted && exit.reason!=ClinicSession.ObservationPaused)
                DrawSingleLineStatusPlate(side,Texts.T("Watch paused"));
            // Some patients only become eligible once the crew can actually take them.
            // The main control already says "Hand over" at this point.
            else if (HasWorkFollowup)
            {
                if (Control(side,Format(ReturnAgreed ? "Booked · day {0}" : "Follow-up · day {0}?",RecoveryDate),
                    act && !ReturnAgreed && !exit.busy,tone:ControlTone.Handover))
                {
                    ReturnAgreed=true;
                    ModHelper.SetModDataBool(DoctorMod.ModId,RecoveryKey+".return-agreed",true);
                }
            }
            else
            {
                if (exit.booked && !callHere)
                    DrawSingleLineStatusPlate(side,ArrivalText(exit.eta));
                else if (local || exit.booked || canCall || ready)
                    DrawSingleLineStatusPlate(side,Texts.T(local ? "Local care" : "Medbay"));
            }

            if (Control(last,Texts.T("Plan & costs"),act)) OpenWorkRecord(WardChartPage.Destination);
            if (last.Contains(_pointer)) _hoverReason=VisitCostLine()+"\n"+VisitOutcomeLine();
        }

        private void DrawWorkWatch(Rect side)
        {
            var clock=_session.BedsideWatch;
            string status=side.width<300 ? Format("Watch · {0}s",(int)Math.Ceiling(clock.left)) :
                _session.PulmonaryTransferVisit || _session.ThermalResponsePending ? WatchProgress() :
                Format("Observing · {0}s left · No action needed",(int)Math.Ceiling(clock.left));
            DrawStatusPlate(side,status,FitSingleLineStatusText(StatusPlateTextBounds(side),status),EcgInk);
            float width=side.width-12;
            var rail=new Rect(side.x+6,side.yMax-6,width,3);
            Fill(rail,Grid);
            rail.width=clock.duration>0 ? width*Mathf.Clamp01((float)(1-clock.left/clock.duration)) : 0;
            if (rail.width>0) Fill(rail,EcgInk);
        }

        private void WorkCall(Rect rect,bool active)
        {
            if (!Control(rect,Texts.T("Call Medbay"),active,tone:ControlTone.Handover)) return;
            RequestTransport();
            if (LiveCare && !_session.ExitDecision.booked) WorkNotice(Texts.T(_session.View.ActionFeedback));
        }
    }
}
