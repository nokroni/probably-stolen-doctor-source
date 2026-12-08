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
            ? "The crew needs a pulse before transfer." : _view.HandoverReason;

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
