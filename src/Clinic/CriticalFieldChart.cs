using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private bool _heardWitness, _recordedProperty, _repeatExam, _checkedLeg, _sensorReseated;
        private double _breakerLowFlowDebt;
        internal const string BreakerDiagnosisCue = "Compare your diagnosis with the ECG and pulse.";
        private double _securedAt = -1;
        internal double WardMovedAt { get; private set; } = -1;
        internal const string MovePatient = "Move the patient onto the porter's cot.";
        private double _firstWorkshopPressureAt = -1;
        internal bool PressureLesson { get { return _silva == SilvaEncounter.CuffLesson; } }
        internal bool HasPressureNote { get { return FeedStore || PressureLesson; } }
        internal bool PressureFiled { get; private set; }
        internal const string ComparePressure = "Compare the repeat cuff and the arterial pressure.";
        internal bool RanchPressureReview => _criticalIndex == CriticalCatalog.RanchRelapse && _repeatExam &&
            _hasPulse && !PressureFiled;
        internal bool CanFilePressure => HasPressureNote && !PressureFiled && FreshHandoverCuff &&
            (PressureLesson ? _view.SuccessfulCuffReadings >= 2 : _repeatExam && _cuffMeasuredAt > _responseAt + 7) &&
            (_arterialConnected || !PressureLesson && _criticalIndex != CriticalCatalog.RanchRelapse);
        internal bool FilePressure(bool low)
        {
            if (!CanFilePressure) return Reject(ComparePressure);
            if (low != (_view.Systolic.Value < 95) || (_arterialConnected && (double.IsNaN(ArtSystolic) || low != (ArtSystolic < 95))))
                return Reject("Check the two readings again before filing.");
            PressureFiled = true;
            CareJournal.Filings.Add(ChartFilingKind.Observation);
            return Accept(low ? "Low pressure flagged for the receiving crew." : "Pressure holding on the repeat check.");
        }
        private bool SortingLine { get { return _criticalIndex == CriticalCatalog.LunchPlain || _criticalIndex == CriticalCatalog.LunchDeficit; } }
        private bool _leftGripChecked, _rightGripChecked;
        internal const string SortingLeftGripCue = "Glucose is back in range. Check the left hand's grip.";
        internal const string SortingRightGripCue = "Glucose is back in range. Check the right hand's grip.";
        internal const string SortingLeftWeak = "The left hand still cannot grip the pen.";
        internal const string SortingLeftRecovered = "The left hand grips the pen firmly now.";
        internal const string SortingRightNormal = "The right hand grips the pen firmly.";
        internal const string SortingStrokeDiagnosisCue = "Left grip is still weak after glucose recovered. Record suspected stroke.";
        internal const string SortingGlucoseDiagnosisCue = "Both grips are steady after glucose recovered. Record low blood sugar.";
        private bool SortingReview => SortingLine && _criticalExam >= 0 && _packGiven && _glucoseRechecked && !_glucoseReferred;
        private bool SortingGripCompared => _leftGripChecked && _rightGripChecked;
        internal bool SortingDischarge => _criticalIndex == CriticalCatalog.LunchPlain && SortingReview && SortingGripCompared;
        internal const string BodyExamSortingCue = "Glucose is back in range. Repeat Body exam to compare both hands.";
        internal bool SortingNeedsExam => SortingReview && !SortingGripCompared;
        internal bool SortingGripAt(BodyPart site) => SortingReview && (site == BodyPart.LeftHand || site == BodyPart.RightHand);
        private string SortingDiagnosisIssue()
        {
            if (!SortingReview || !SortingGripCompared) return null;
            return _criticalIndex == CriticalCatalog.LunchDeficit ?
                WorkingDiagnosis == "Suspected stroke" ? null : SortingStrokeDiagnosisCue :
                WorkingDiagnosis == "Low blood sugar" ? null : SortingGlucoseDiagnosisCue;
        }
        private bool BreakerRoom { get { return _criticalIndex == CriticalCatalog.BreakerPulse || _criticalIndex == CriticalCatalog.BreakerLoss; } }
        private bool BreakerDiagnosisFits => WorkingDiagnosis == "Rapid arrhythmia" || WorkingDiagnosis == "Electrical injury" ||
            _criticalArrested && WorkingDiagnosis == "Cardiac arrest";
        internal bool GateLockers { get { return _criticalIndex == CriticalCatalog.LockerOwned || _criticalIndex == CriticalCatalog.LockerMixed; } }
        internal const string LockerFirstExam = "Select the head. Check for a response and watch their breathing.";
        internal const string LockerLabelCue = "Read both labels at the head and ask the witness what they saw.";
        internal const string LockerFileCue = "File the witness account in Instruments, under Source / transfer.";
        private bool Ramp { get { return _criticalIndex == CriticalCatalog.PalletSurface || _criticalIndex == CriticalCatalog.PalletDeep; } }
        private bool FeedStore { get { return _criticalIndex == CriticalCatalog.RanchLocal || _criticalIndex == CriticalCatalog.RanchRelapse; } }
        private bool EastLock { get { return _criticalIndex == CriticalCatalog.EastSurface || _criticalIndex == CriticalCatalog.EastDeep; } }
        private bool EastDeep => _criticalIndex == CriticalCatalog.EastDeep;
        private double _eastAbdomenRecheckedAt = -1;
        internal const string WardCotBreathRecoveryCue = "Keep the mask sealed for a full breath.";
        private const string WardCotLeakWarning = "Chest rise has faded since the cot move.";
        private bool WardCotBreathing => _criticalIndex == CriticalCatalog.NightBreathing && WardMovedAt >= 0;
        private bool _wardMaskLeakExamined;
        private bool _wardMaskRelapsed;
        internal bool HasBedsideMaskCheck => SmokeReferral || WardCotBreathing;
        private string WardCotBreathingAlert => WardCotBreathing && _ventRunning && MaskLeaks ? WardCotLeakWarning : null;

        private void AdvanceWardCotBreathing()
        {
            if (!WardCotBreathing || !_ventRunning) return;
            if (!_wardMaskRelapsed && _oxygen >= 88 && _time - Math.Max(WardMovedAt,_ventStarted) >=
                8 + (DispatchComplicationRoll >> 12) % 4 && DiseaseComplicationDraw(DispatchComplicationRoll,38))
            {
                _wardMaskRelapsed = true;
                _maskFit = MaskFit.Leaking;
            }
            if (_maskFit == MaskFit.Reseated && SealedBreathComplete)
                _maskFit = MaskFit.Checked;
        }
        internal bool WardLift { get { return CriticalCatalog.IsWardLift(_criticalIndex); } }
        internal bool HasWitnessSlip { get { return SortingLine || GateLockers || EastLock || WardLift || OneNameMissingVisit || PatrolVisit; } }
        internal bool NeedsPropertyEntry { get { return GateLockers || EastLock; } }
        internal bool HasMovingProbe { get { return WardLift; } }
        internal string PropertyCaption(bool first)
        {
            if (EastLock) return first ? "Send the loader's badge" : "Send the spare badge";
            return first ? "Oxymore use confirmed" : "Use unconfirmed";
        }
        internal string WitnessText
        {
            get
            {
                if (!_heardWitness) return "";
                if (PatrolVisit) return PatrolWitnessAccount;
                if (OneNameMissingVisit) return "I was in the service tunnel when the warning went off. By the time I got to the stairs he was down. I didn’t see a reading on the badge.";
                if (SortingLine) return "I stamped the last good label at 12:10. They wrote it themselves.";
                if (EastLock) return "Mine has a notch by the clip. The spare's smooth. Here, feel the edge.";
                if (WardLift) return "We took that pressure upstairs. I've brought the ward cot. What do you need me to do?";
                return _criticalIndex == CriticalCatalog.LockerOwned ?
                    "The injector was theirs. I saw them use it. The Dream Dust pouch is mine." :
                    "Both our names are on one slip. I didn't see them take anything. I can't tell which bag was theirs.";
            }
        }
        private bool FaultAffectsOptics { get { return _criticalIndex == CriticalCatalog.NightProbe && WardMovedAt >= 0 && !_sensorReseated; } }
        internal string LocalReassessment(BodyPart site)
        {
            if (ExtremeDispatchExamFinding(site) is string dispatchFinding) return dispatchFinding;
            if (RedTagBreathingFinding(site) is string redTagFinding) return redTagFinding;
            if (OneNameMissingVisit && site == BodyPart.Chest && OneNameExam(site) is { Length: > 0 } oneName)
                return oneName;
            if (SmokeReferral && _criticalExam >= 0) return MaskFinding(site);
            if (WardCotBreathing && _ventRunning &&
                (site == BodyPart.Chest || site == BodyPart.Head && (!MaskLeaks || _wardMaskLeakExamined)))
                return MaskFinding(site);
            if (SortingReview)
            {
                if (site == BodyPart.Head) return "They are more alert after glucose has recovered.";
                if (site == BodyPart.LeftHand && _leftGripChecked)
                    return _criticalIndex == CriticalCatalog.LunchDeficit ? SortingLeftWeak : SortingLeftRecovered;
                if (site == BodyPart.RightHand && _rightGripChecked) return SortingRightNormal;
            }
            if (GateLockers && site == BodyPart.Chest && _repeatExam) return "Both sides rise with support. Breathing still needs watching in transit.";
            if (EastLock && site == BodyPart.Abdomen && _eastAbdomenRecheckedAt >= 0)
                return !EastDeep ? "The abdomen is soft. No tenderness on the exam." :
                    _repaired ? "The abdomen is less tense after the repair." : "The abdomen is still tight after the replacement blood.";
            if (EastLock && site == BodyPart.LeftLowerLeg && _checkedLeg) return EastDeep ?
                "The shin is bruised. They wince when you touch the abdomen too." :
                "Tender over the shin.";
            if (FeedStore && site == _critical.Site && _repeatExam) return _criticalIndex == CriticalCatalog.RanchRelapse ?
                "Still tender beneath the sleeve. The hand is cold again." : "The hand is warm. The redness hasn't spread.";
            if (WardMovedAt >= 0 && _criticalExam >= 0 && site == BodyPart.RightHand) return FaultAffectsOptics ?
                "The finger clip twists loose. The wrist still beats." : "The clip is seated flat against the finger.";
            if (WardMovedAt >= 0 && site == BodyPart.Chest && _criticalExam >= 0) return _criticalIndex == CriticalCatalog.NightBreathing && !_ventRunning ?
                "The chest barely rises. The finger clip is in place." : "Both sides of the chest rise evenly.";
            return "";
        }
        private void RecordFieldExamSite(BodyPart site)
        {
            if (site == BodyPart.Chest && NeedsLocalCoronaryObservation && _hasPulse && !_view.CprActive &&
                CanObserve(site) && !CoronaryAssessmentCurrent)
                _coronaryObservationAt = _time;
            if (site == BodyPart.LeftUpperArm && QuietPurchaseRecheck && !_shoulderRechecked &&
                _hasPulse && _organs.Brain >= AlertBrainReserve && QuietPurchaseRecheckIssue == null)
                _shoulderRechecked = true;
            if (site == BodyPart.Chest && _maskFit == MaskFit.Reseated && SealedBreathComplete)
                _maskFit = MaskFit.Checked;
            if (EastLock && site == BodyPart.LeftLowerLeg) _checkedLeg = true;
            if (EastLock && site == BodyPart.Abdomen && _eastAbdomenRecheckedAt < 0 && (!EastDeep || _transfused))
                _eastAbdomenRecheckedAt = _time;
            if (WardCotBreathing && site == BodyPart.Head && _ventRunning && MaskLeaks)
                _wardMaskLeakExamined = true;
            if (_hasPulse && SortingGripAt(site))
            {
                if (site == BodyPart.LeftHand) _leftGripChecked = true;
                else _rightGripChecked = true;
            }
            if (GateLockers && site == BodyPart.Chest && _recordedProperty && CriticalSupported ||
                FeedStore && site == _critical.Site && _packGiven && _time - _responseAt >= 7) _repeatExam = true;
        }
        private string FieldCauseIssue()
        {
            if (MaskLeaks && _ventRunning) return CompareBreaths;
            if (_maskFit == MaskFit.WorkingLoose && _ventRunning) return "Observe the patient a little longer.";
            if (_maskFit == MaskFit.Reseated && _ventRunning) return WardCotBreathing ? WardCotBreathRecoveryCue : RecheckMask;
            if (SortingReview)
            {
                if (!_leftGripChecked) return SortingLeftGripCue;
                if (!_rightGripChecked) return SortingRightGripCue;
                if (_criticalIndex == CriticalCatalog.LunchDeficit && !_heardWitness) return "Ask when the last label was written.";
            }
            if (BreakerRoom && _lastPrint < 0) return "Acquire the diagnostic tracing.";
            if (BreakerRoom && _pulseMeasuredAt < _lastPrint && !_criticalConverted && !MonitorPulse.HasValue)
                return CheckAfterStrip;
            if (GateLockers && !CriticalSupported) return "Fit the bag and mask at the head.";
            if (GateLockers && (!_exposureChecked || !_heardWitness)) return LockerLabelCue;
            if (GateLockers && !_recordedProperty) return LockerFileCue;
            if (GateLockers && CriticalSupported && !_repeatExam) return "Look at chest rise again.";
            if ((Ramp || EastLock) && !_hasSuccessfulCuff) return "Repeat the cuff pressure before handover.";
            if (Ramp && !_fragmentSecured) return "Secure the projecting fragment for transport.";
            if (Ramp && _cuffMeasuredAt <= _securedAt) return "Repeat the cuff pressure before handover.";
            if (FeedStore && _packGiven && !_repeatExam) return "Check the sleeve and hand again after the pack.";
            if (_criticalIndex == CriticalCatalog.RanchRelapse && _repeatExam && (!_arterialConnected || _cuffMeasuredAt <= _responseAt+7))
                return !_arterialConnected ? "Connect and zero the arterial transducer." : "Repeat the cuff pressure before handover.";
            if (_criticalIndex == CriticalCatalog.RanchRelapse && _repeatExam && !PressureFiled)
                return FreshHandoverCuff ? ComparePressure : "Repeat the cuff pressure before handover.";
            if (_criticalIndex == CriticalCatalog.RanchRelapse && _repeatExam && !_scanAtSource && !CrewBooked)
                return "Book a crew for source control or use the surgery core.";
            if (EastLock && !_checkedLeg) return "Check the limb caught in the lift.";
            if (EastLock && (!_heardWitness || !_recordedProperty)) return "Match the badge to its owner.";
            if (WardLift && !_heardWitness) return "Check where the transfer pressure was taken.";
            if (WardLift && WardMovedAt < 0) return WardMoveIssue() ?? MovePatient;
            if (WardLift && FaultAffectsOptics) return "Compare the wrist and finger clip.";
            return "";
        }
        private string WardMoveIssue()
        {
            if (!WardLift || WardMovedAt >= 0) return "Action is unavailable.";
            if (_criticalExam < 0 || !_heardWitness) return "Check where the transfer pressure was taken.";
            if (!_monitorChannelPowered || !MonitorReadable || !_view.OximeterConnected)
                return "Connect the ECG and finger clip before the move.";
            if (_view.CuffMeasuring) return "Measuring blood pressure.";
            return null;
        }
        private string FieldActionIssue(CriticalAction a,BodyPart site)
        {
            if (a == CriticalAction.AskWitness) return HasWitnessSlip ? null : "Action is unavailable.";
            if (a == CriticalAction.FileFirst || a == CriticalAction.FileSecond) return NeedsPropertyEntry && _heardWitness &&
                (EastLock ? _thermalCare : _exposureChecked) && !_recordedProperty ? null : "Check the property and witness first.";
            if (a == CriticalAction.MoveToCot) return WardMoveIssue();
            if (a == CriticalAction.ReseatProbe)
            {
                if (!WardLift || site != BodyPart.RightHand || !_view.OximeterConnected)
                    return "Select the hand with the finger clip.";
                return null;
            }
            return null;
        }
        private bool DoFieldAction(CriticalAction a)
        {
            if (a == CriticalAction.MoveToCot)
            {
                WardMovedAt = _time;
                RecordBillableTreatment(ClinicEquipmentUse.Cot);
                Emit(ClinicEventKind.CotLatched,"");
                return Accept("The porter locks the cot wheels. Check the patient here.");
            }
            if (a == CriticalAction.AskWitness)
            {
                if (PatrolVisit && !_heardWitness) CareJournal.Add(CareRecordKind.PatrolWitness,_time);
                if (!PatrolVisit && !_heardWitness) CareJournal.Filings.Add(ChartFilingKind.History);
                _heardWitness = true;
                return Accept(WitnessText);
            }
            if (a == CriticalAction.ReseatProbe)
            {
                if (!FaultAffectsOptics) return Accept("The clip is seated flat against the finger.");
                _sensorReseated = true;
                _pulseSignalSince = _time;
                return Accept("Clip seated. Watch for an optical wave.");
            }
            bool correct = (a == CriticalAction.FileFirst) == (EastLock || _criticalIndex == CriticalCatalog.LockerOwned);
            if (!correct) return Reject("That doesn't match the witness and the label. Check them again.");
            _recordedProperty = true;
            CareJournal.Filings.Add(ChartFilingKind.Exposure);
            return Accept(EastLock ? "The notched badge is clipped to the transfer slip." :
                _criticalIndex == CriticalCatalog.LockerOwned ? "Confirmed use entered in the chart." : "Use unconfirmed. Both labels go with the crew.");
        }
    }
}
