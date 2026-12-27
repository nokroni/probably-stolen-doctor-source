namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string AbdomenScanCue = "Scan the abdomen to check for internal bleeding.";
        internal const string BloodPressureCue = "Check blood pressure with the cuff or arterial line.";
        internal const string BloodTransfusionCue = "Free fluid and low pressure. Select a forearm for screened blood.";
        internal const string BloodRunningCue = "Blood is running. Watch the pressure.";
        internal const string BaselineFragmentPressureCue = "Take a baseline pressure before bracing the fragment.";
        internal const string RepeatFragmentPressureCue = "Recheck pressure after bracing the fragment.";
        internal const string RepeatCapturePressureCue = "Recheck pressure after removing the rod.";
        internal const string AbdominalFreeFluid = "Free fluid around the abdominal organs.";
        internal const string SmokeStartCue = "Poor chest rise. Start the ventilator.";
        internal const string SmokeLeakCue = "Poor chest rise and low CO₂. Refit the mask at the head.";
        internal const string SmokeSealedCue = "A full breath has passed. Examine the chest again.";
        internal const string WardAskPorterCue = "Ask the porter where the pressure was taken.";
        internal const string WardProbeCue = "Pulse signal dropped after the move. Check the right hand.";
        internal const string WardVentCue = "Chest barely rises on the cot. Start the ventilator.";
        internal const string WardPressureCue = "Take a fresh cuff pressure on the cot.";
        private bool ColdMachineRoomWithoutPulse => IsCriticalReferral && _criticalIndex == CriticalCatalog.ColdMachineRoom && !_hasPulse;
        internal string HandoverDisplayReason => ColdMachineRoomWithoutPulse
            ? "The crew needs a pulse before transfer." : CirculationInstruction(_view.HandoverReason);

        // All bedside consumers resolve the same live state. Eligibility still comes
        // from the case-specific rules (including signatures and local discharge).
        internal (bool staffed,bool ready,bool busy,bool booked,int eta,string reason) ExitDecision
        {
            get
            {
                bool localCrew=IsCriticalReferral || ComplicationCrewAvailable;
                bool booked=localCrew ? CrewBooked : TransferBooked;
                int eta=booked ? localCrew ? CriticalCrewSeconds : TransferSeconds : 0;
                bool busy=_view.HandsBusy || HandsOccupied;
                bool staffed=!busy && StaffedTakeoverOffered;
                return (staffed,!busy && _view.CanHandover,busy,booked,eta,
                    staffed || _view.CanHandover ? "" : HandoverDisplayReason);
            }
        }

        internal const string WristAgain = "Recheck the wrist and compare it with the rhythm.";
        internal const string ChooseMode = "Compare wrist, rhythm and pressure before choosing a mode.";
        internal const string CheckAfterStrip = "Check the wrist after the strip.";
        internal const string ManualReview = "Compare the ECG with the wrist before choosing a shock.";
        internal const string NoPulseTransfer = "No pulse felt. Transfer must wait.";
        internal const string SyncReview = "Open the manual defibrillator and review SYNC.";
        internal const string RhythmReview = "Check the rhythm on the defibrillator.";

        // Use the signals that are actually on the glass. A blank probe, a held
        // saturation and a compression-derived waveform say nothing about native
        // beats. Only the zeroed ABP line can explicitly report a lost pulse.
        internal bool? MonitorPulse
        {
            get
            {
                if (!_monitorChannelPowered || MechanicalCpr || IsTerminal ||
                    _view.Stage==ClinicStage.AwaitingAdmission) return null;
                if (_arterialConnected)
                {
                    if (!double.IsNaN(ArtSystolic)) return true;
                    if (!double.IsNaN(NonpulsatileArterialPressure)) return false;
                }
                var oxygen=_view.OxygenSaturation;
                var rate=_view.PulseRate;
                if (OpticalReliable && oxygen.Validity==MeasurementValidity.Reliable &&
                    rate.Validity==MeasurementValidity.Reliable && !double.IsNaN(oxygen.Value) &&
                    rate.Value>0 && _time-oxygen.LastUpdated<=1 && _time-rate.LastUpdated<=1)
                    return true;
                return null;
            }
        }
        internal bool PulseAssessed => _pulseMeasuredAt>=0 || MonitorPulse.HasValue;

        // Keep the actual wrist result, timestamps and journal untouched. The
        // monitor counts for assessment and scoring, not as a manual procedure.
        private void ObserveMonitorCirculation()
        {
            bool? pulse=MonitorPulse;
            if (!pulse.HasValue) return;
            if (_firstPulseCheck<0) _firstPulseCheck=_time;
            if (pulse.Value) _complicationPulseAssessed=true;
            else _absentArterialPulseAt=_time;
            if (ChaseDispatch) ClosePulseReviewWindow(used:true);
        }

        internal string CirculationInstruction(string reason)
        {
            if (reason is not (WristAgain or ChooseMode or CheckAfterStrip or ManualReview)) return reason;
            if (_pulseWork > 0) return "Give the wrist check a moment.";
            if (reason == CheckAfterStrip && !MonitorPulse.HasValue) return CheckAfterStrip;
            if (!PulseAssessed && !_view.PoweredCprActive) return "Check the wrist for a pulse.";
            if (!_hasPulse) return PumpRoomRescueCue ?? NoPulseTransfer;
            if (_view.CprActive) return "Stop CPR";
            if (reason == ChooseMode)
            {
                if (ManualEcgIssue != null) return ManualEcgIssue;
                if (_view.CuffMeasuring) return "Measuring blood pressure.";
                if (!RecentPressure) return BloodPressureCue;
                if (_view.ManualDefibrillator) return SyncReview;
            }
            return RhythmReview;
        }

        internal string ColdMachineRoomCarePrompt(bool bagFitted)
        {
            if (!ColdMachineRoomWithoutPulse) return null;
            if (_view.AedAnalyzing || ShockAvailable) return _view.AttendantStatus;
            if (_airwayWork > 0) return "Fitting the mask.";
            if (BreathReachesPatient) return "Keep breaths going. Continue CPR until a pulse returns.";
            return bagFitted ? "Select Head, then Support airway." : "Fit a bag and mask.";
        }

        internal bool GuidingAbdominalBlood => CriticalHas(Care.Blood) && _critical.Site == BodyPart.Abdomen;
        internal bool NeedAbdomenScan => GuidingAbdominalBlood && _criticalExam >= 0 &&
            (!_scanAtSource || FreightScanBeforeRepair);
        internal bool NeedsScreenedBlood => GuidingAbdominalBlood && _scanAtSource && !_transfused;
        internal bool AbdominalScanRunning => GuidingAbdominalBlood && _scanSite == BodyPart.Abdomen &&
            MachineSeconds(CriticalAction.Scan) > 0;
        private string FragmentPressureCue
        {
            get
            {
                if (!PenetratingWound || _criticalExam < 0) return null;
                if (RodCaptured) return !_arterialConnected && _cuffMeasuredAt <= _securedAt ? RepeatCapturePressureCue : null;
                if (!_fragmentSecured) return _hasSuccessfulCuff ? null : BaselineFragmentPressureCue;
                return _cuffMeasuredAt <= _securedAt ? RepeatFragmentPressureCue : null;
            }
        }
        private bool GuidedAbdominalAssessment => Ramp || GuidingAbdominalBlood && (!EastLock || _checkedLeg);
        internal bool AbdominalCuffNeeded => GuidedAbdominalAssessment && _bloodEnd <= 0 &&
            (FragmentPressureCue != null || (AbdominalScanRunning || NeedsScreenedBlood) && !LowPressureObserved);
        internal bool AbdominalReviewPending => GuidedAbdominalAssessment &&
            (_criticalExam < 0 || NeedAbdomenScan && !AbdominalScanRunning || LocalProcedure(BodyPart.Abdomen).HasValue ||
            ShowCoreCapture || NeedsRodSeal);
        internal bool AbdominalBloodReady => NeedsScreenedBlood && AbdominalBloodIssue() == null;
        internal bool CanStartGuidedVentilation => !_ventRunning &&
            ((SmokeReferral || SealantReferral) && _criticalExam >= 0 || _criticalIndex == CriticalCatalog.NightBreathing && WardMovedAt >= 0);
        internal string AbdominalUltrasoundResult => GuidingAbdominalBlood && _scanAtSource && !_repaired ?
            _freightRepeatScan ? DispatchRebleedFinding : AbdominalFreeFluid : null;

        private string AbdominalBloodIssue()
        {
            if (_bloodEnd > 0) return BloodRunningCue;
            if (_transfused) return "Replacement blood is already recorded.";
            if (!_scanAtSource) return AbdomenScanCue;
            if (!LowPressureObserved && _view.CuffMeasuring) return "Measuring blood pressure.";
            if (!RecentPressure) return BloodPressureCue;
            return LowPressureObserved ? null : "Pressure is not low. Recheck before giving blood.";
        }

        internal string CriticalCarePrompt(string blocker)
        {
            if (LaundryVisit && blocker == "Call the Medbay crew.")
                return "Fast breathing and a change low on the right need a ward assessment. Call Medbay.";
            if (MajorLimbLoss && DressingsRemaining > 0) return "Control the bleeding before handover.";
            if (SealantReferral)
            {
                if (blocker == "Examine the site described by the witness.") return SealantChestCue;
                if (blocker == "Establish machine breaths and check chest rise.") return SmokeStartCue;
                if (blocker == "Review the exam and eligible treatment packs.")
                    return _primaryPackMissed ? SealantFailedDoseCue : SealantDoseCue;
                if (SealantTakingEffect && blocker == "Observe the patient a little longer.") return SealantResponseCue;
            }
            if (EastLock && !_checkedLeg && blocker == "Examine the site described by the witness.")
                return "Check the limb caught in the lift.";
            if (GuidedAbdominalAssessment)
            {
                if (blocker == "Examine the site described by the witness.") return "Examine the abdomen.";
                if (FragmentPressureCue is string pressureCue &&
                    (blocker == "Secure the projecting fragment for transport." ||
                     blocker == "Repeat the cuff pressure before handover.")) return pressureCue;
                if (blocker == "Scan the region that was tender on exam.")
                {
                    if (!AbdominalScanRunning) return AbdomenScanCue;
                    return !LowPressureObserved && !_view.CuffMeasuring ? BloodPressureCue : "Capturing the selected region.";
                }
                if (blocker == "Recheck pressure and the blood station.")
                {
                    return AbdominalBloodIssue() ?? BloodTransfusionCue;
                }
            }
            if (SmokeReferral)
            {
                if (blocker == "Examine the site described by the witness.") return "Examine the chest.";
                if (blocker == "Establish machine breaths and check chest rise.") return SmokeStartCue;
                if (blocker == CompareBreaths) return SmokeLeakCue;
                if (blocker == RecheckMask && SealedBreathComplete) return SmokeSealedCue;
                if (_maskFit == MaskFit.WorkingLoose && _ventRunning && blocker == "Observe the patient a little longer.")
                    return "Compare chest rise and CO₂ over several breaths.";
            }
            if (WardLift)
            {
                if (blocker == "Examine the site described by the witness.") return "Examine the chest and check the transfer slip.";
                if (blocker == "Check where the transfer pressure was taken.") return WardAskPorterCue;
                if (blocker == "Compare the wrist and finger clip.") return WardProbeCue;
                if (blocker == "Establish machine breaths and check chest rise.") return WardVentCue;
                if (blocker == "Repeat the cuff pressure before handover.") return WardPressureCue;
                if (WardCotBreathing && blocker == CompareBreaths)
                    return _wardMaskLeakExamined ? "Refit the mask before the next breath." :
                        "The ventilator is cycling, but the chest barely moves. Check the mask at the head.";
            }
            return blocker;
        }
    }
}
