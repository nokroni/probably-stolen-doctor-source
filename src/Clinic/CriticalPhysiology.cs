using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private double[] _arterialHistory, _co2History;
        private double _arterialPhase, _arterialLinePressure;
        private const double TransfusionSeconds = 9;
        private double _abdominalBloodLoss;

        // The station pauses the same prepaid bag if power is lost. Its remaining
        // work also tells us how much blood has actually reached the patient.
        private double TransfusionProgress => _transfused ? 1 : _bloodEnd <= 0 ? 0 :
            Clamp(1 - (_bloodEnd - _time) / TransfusionSeconds,0,1);
        private void RecordCriticalChannels()
        {
            if (!IsCriticalReferral && !PressureLesson && !_arterialConnected && !CapnographyConnected) return;
            if (_arterialHistory == null)
            {
                _arterialHistory = new double[HistoryCapacity];
                _co2History = new double[HistoryCapacity];
                ClearSignalHistory(_arterialHistory);
                ClearSignalHistory(_co2History);
            }
            _arterialPhase += Step * PeripheralRate / 60;
            _arterialPhase -= Math.Floor(_arterialPhase);
            if (_arterialConnected)
            {
                if (ArterialReadingPossible) PatientPressure(out _,out _arterialLinePressure);
                else _arterialLinePressure *= 1 - Step / 2.5;
            }
            _arterialHistory[_historyHead] = CriticalWave(true,_time);
            _co2History[_historyHead] = CriticalWave(false,_time);
        }
        private static void ClearSignalHistory(double[] history)
        {
            if (history == null) return;
            for (int i=0; i<history.Length; i++) history[i]=double.NaN;
        }
        private void DisconnectArterial()
        {
            if (!_arterialConnected) return;
            _arterialConnected = false;
            _absentArterialPulseAt = -1;
            _arterialLinePressure = 0;
            ClearSignalHistory(_arterialHistory);
        }
        public void FillCriticalSweep(double[] samples, bool arterial)
        {
            if (samples == null || samples.Length == 0 || samples.Length > HistoryCapacity) throw new ArgumentOutOfRangeException(nameof(samples));
            int width = samples.Length, newest = (int)(Math.Round(_time * WaveformSampleRate) % width);
            int visible = Math.Min(_historyCount,width - Math.Max(1,width / 48));
            var history = arterial ? (_arterialConnected ? _arterialHistory : null) :
                (CapnographyConnected ? _co2History : null);
            CopySweep(samples,history,newest,visible);
        }
        public bool CriticalBusy { get { return _machineEnd > 0 || _pumpEnd > 0 || _bloodEnd > 0 || _repairEnd > 0; } }
        public int MachineSeconds(CriticalAction action)
        {
            double end = action == CriticalAction.Pump ? _pumpEnd : action == CriticalAction.Blood ? _bloodEnd :
                action == CriticalAction.Repair ? _repairEnd : _machine == action ? _machineEnd : 0;
            return end <= 0 ? 0 : Math.Max(1,(int)Math.Ceiling(end - _time));
        }
        private bool ArterialReadingPossible => _arterialConnected && (_hasPulse || MechanicalCpr);
        // Preserve a newly measured low cuff warning for its result window. Once
        // that passes a live line takes priority. Never rewrite the recorded NIBP.
        internal double BedsideWarningSystolic
        {
            get
            {
                var cuff=_view.Systolic;
                bool reliable=cuff.Validity==MeasurementValidity.Reliable && !double.IsNaN(cuff.Value);
                if (_monitorChannelPowered && _arterialConnected && _hasPulse && !MechanicalCpr)
                {
                    double live=ArtSystolic;
                    return reliable && cuff.Age<=4 ? Math.Min(live,cuff.Value) : live;
                }
                return reliable && cuff.Age<=30 ? cuff.Value : double.NaN;
            }
        }
        public double ArtSystolic { get { if (!ArterialReadingPossible) return double.NaN; PatientPressure(out var s,out _); return Math.Round(s); } }
        public double ArtDiastolic { get { if (!ArterialReadingPossible) return double.NaN; PatientPressure(out _,out var d); return Math.Round(d); } }
        internal double NonpulsatileArterialPressure => _arterialConnected && !ArterialReadingPossible && !EcmoCirculationSupported ?
            Math.Round(Math.Max(0,_arterialLinePressure)) : double.NaN;
        public bool RMarkers { get { return _sync && _monitorChannelPowered && (!MechanicalCpr || _view.PoweredCprActive) && CanHearQrs; } }
        private double PeripheralRate { get { return InfarctAvBlockActive ? InfarctVentricularRate :
            _rhythm == ElectricalRhythm.AF ? ElectricalRate * .73 : ElectricalRate; } }

        private void CriticalPressure(out double s,out double d)
        {
            if (RevolutionCompanionVisit) { RevolutionPressure(out s,out d); return; }
            if (SecondWorkOrderVisit) { WorkOrderPressure(out s,out d); return; }
            if (ChaseDispatch && _rhythm == ElectricalRhythm.VT) { ChaseVentricularPressure(out s,out d); return; }
            if (RedTagVisit) { RedTagPressure(out s,out d); return; }
            if (OneRideVisit) { OneRidePressure(out s,out d); return; }
            if (OneNameMissingVisit) { OneNamePressure(out s,out d); return; }
            if (PressureLesson)
            {
                double drop = _firstWorkshopPressureAt < 0 ? 0 : Clamp((_time - _firstWorkshopPressureAt - 3) / 10, 0, 1);
                s = 114 - 28 * drop;
                d = 74 - 20 * drop;
                return;
            }
            bool low = CriticalHas(Care.Blood) && !_repaired || CriticalHas(Care.Sync) && !_criticalConverted ||
                CriticalHas(Care.Infect) && CriticalHas(Care.Vent) && !_packGiven ||
                CriticalHas(Care.Flow) && !_infused || CriticalHas(Care.Slow | Care.Allergy) && !_packGiven;
            s = low ? 87 - Math.Min(17,_deathProgress * .16) + (_transfused ? 17 : 0) : 115;
            d = low ? 53 - Math.Min(8,_deathProgress * .08) + (_transfused ? 10 : 0) : 74;
            if (SealantReferral && SealantResponse < 1)
            {
                s = 115 - (28 + Math.Min(17,_deathProgress * .16)) * (1 - SealantResponse);
                d = 74 - (21 + Math.Min(8,_deathProgress * .08)) * (1 - SealantResponse);
            }
            if (GuidingAbdominalBlood && !_repaired)
            {
                double retainedPressure = Ramp ? Clamp(1 - 2.2 * _abdominalBloodLoss,0,1) : 0;
                s = 95 + 10 * retainedPressure - 27 * _abdominalBloodLoss + 19 * TransfusionProgress;
                d = 61 + 7 * retainedPressure - 18 * _abdominalBloodLoss + 12 * TransfusionProgress;
            }
            if (ChestTrauma && !_repaired) ChestTraumaPressure(out s,out d);
            if (_biogel) { s += 4; d += 2; }
            if (CriticalHas(Care.Neuro) && !CriticalHas(Care.Glucose)) { s = 152; d = 89; }
            if (_criticalIndex == CriticalCatalog.RanchRelapse && _packGiven && _time >= _responseAt+7) { s = 86; d = 54; }
            ApplyPotassiumRhythmPressure(ref s,ref d);
            ApplyExtremeDispatchPressure(ref s,ref d);
            double externalLoss = ExternalBleedingPressureLoss()+BleedDrop;
            s -= externalLoss;
            d -= .64 * externalLoss;
            if (MajorLimbLoss) ApplyLimbPressure(ref s,ref d);
            if (RodCaptured) BlendPressureAfterSeal(ref s,ref d);
        }
        public double CriticalWave(bool arterial, double time)
        {
            if (!IsEquipmentEligible && !(PressureLesson && _view.Stage == ClinicStage.Recovery)) return double.NaN;
            if (arterial)
            {
                if (!_arterialConnected) return double.NaN;
                const double displayScale = 220;
                if (!_hasPulse)
                {
                    if (!MechanicalCpr) return EcmoCirculationSupported ? double.NaN : Clamp(_arterialLinePressure / displayScale,0,1);
                    PatientPressure(out double pressed,out double recoil);
                    return Clamp((recoil + (pressed - recoil) * Math.Exp(-6*SecondsSinceCompression)) / displayScale,0,1);
                }
                PatientPressure(out double systolic,out double diastolic);
                if (InfarctAvBlockActive && !AvMechanicalBeat) return Clamp(diastolic / displayScale,0,1);
                double phase = (InfarctAvBlockActive ? BeatPhase(AvMechanicalCycles) : _arterialPhase) - .10;
                phase -= Math.Floor(phase);
                double wave = phase < .10 ? phase / .10 : Math.Exp(-(phase - .1) * 4.8) - .12 * Gaussian(phase,.38,.026);
                return Clamp((diastolic + (systolic - diastolic) * wave) / displayScale,0,1);
            }
            return CapnogramSample();
        }
        private double CriticalRate()
        {
            double medicineRate = NativeMedicineHeartRate();
            if (medicineRate > 0 && _hasPulse && _rhythm == ElectricalRhythm.Sinus) return medicineRate;
            if (_rhythm == ElectricalRhythm.VT) return ChasePolymorphic ? 206 + 25 * Math.Sin(4 * _time) : 178;
            if (_rhythm == ElectricalRhythm.SVT) return 178;
            if (_hasPulse && _hypoxicBradycardia)
                return _rhythm == ElectricalRhythm.AF ? 37 + .35 * (_nextAfRate - 92) : 41 + .45 * Math.Max(0,_oxygen - 58);
            if (_rhythm == ElectricalRhythm.AF) return _nextAfRate;
            if (CriticalHas(Care.Slow) && !_packGiven) return 42;
            if (ChestTrauma && !_repaired)
                return 106 + .28 * _deathProgress - PleuralDrainRecovery * (PleuralBlood ? 5 : 27);
            if (CriticalHas(Care.Blood) && !_repaired) return 125 - 20 * TransfusionProgress;
            if (CriticalHas(Care.Infect) && !_packGiven) return 117;
            if (_hasPulse && CriticalHas(Care.Heat | Care.Cold))
            {
                double exposureRate = CriticalHas(Care.Heat) ? 128 : 48;
                return exposureRate + (79 - exposureRate) * ExposureRecovery;
            }
            if (!_hasPulse) return 44;
            PatientPressure(out var systolic,out _);
            return 79 + .35 * Math.Max(0,94 - _oxygen) + .42 * Math.Max(0,105 - systolic);
        }
        private void MarkPrimaryPackMissed(string key)
        {
            _primaryPackMissed = true;
            _missedPrimaryPacks.Add(key);
        }

        // Once the crew is at the door it can take the patient without the primary pack.
        // After a pack with no effect, a referral sent for local care still needs the same
        // bedside support first, as in 1.0.46. A pack never given needs none: that support
        // is not always at hand (a fluid chart's crew would wait for blood or Pressor Bridge
        // the clinic may not have). The handover files each pack not given.
        private bool ReadyAfterDrug(bool given,string key,bool localSupport)
        {
            if (given) return true;
            if (!CrewBooked || CriticalCrewSeconds > 0) return false;
            return !_missedPrimaryPacks.Contains(key) || _localCareReason == null || localSupport;
        }

        internal const string UndosedHandoverNote = "The crew took over before the pack was given.";

        // The primary packs a dose gate below is waiting for: indicated now, neither given nor missed.
        private List<string> UndosedPrimaryPacks()
        {
            var keys = new List<string>(2);
            // The Red Tag ward path has its own transfer rule and no primary pack.
            if (!IsCriticalReferral || RedTagVisit) return keys;
            bool Open(string key) => !_missedPrimaryPacks.Contains(key);
            if (!_glucoseReferred && CriticalHas(Care.Glucose) && _glucoseTime >= 0 && !_packGiven && Open("glucorescue"))
                keys.Add("glucorescue");
            if (CriticalHas(Care.Infect))
            {
                if (CriticalAntimicrobialPending && !BroadGuardNeedsMedbay && Open("broadguard")) keys.Add("broadguard");
            }
            else if (CriticalHas(Care.Slow | Care.Bronch | Care.Allergy) && _criticalExam >= 0 && !_packGiven && Open("pulselift"))
                keys.Add("pulselift");
            if (CriticalHas(Care.Flow) && _criticalExam >= 0 && !_infused && _pumpEnd <= 0 && Open("clearflow"))
                keys.Add("clearflow");
            return keys;
        }

        // A shop-discharge chart offers Medbay while its pack is due, so a declined pack has a way out.
        internal bool UndosedPrimaryPackDue => IsCriticalReferral ? UndosedPrimaryPacks().Count > 0 : MedicalUndosedPack != null;

        // A crew called in place of a shop-discharge chart's due pack. If the pack is given after all
        // and the patient can go home, the crew is stood down: the call neither lowers the discharge
        // fee nor brings a crew to the door for a patient who leaves.
        private bool _crewInsteadOfPack;

        private void NoteCrewInsteadOfPack() => _crewInsteadOfPack = DischargeInShop && UndosedPrimaryPackDue;

        private void StandDownCrewAfterPack()
        {
            if (!_crewInsteadOfPack || IsTerminal || UndosedPrimaryPackDue) return;
            _crewInsteadOfPack = false;
            // A pack with no effect keeps the crew, and the visit stays a transfer.
            if (!DischargeInShop) return;
            if (IsCriticalReferral) _criticalCrew = -1;
            else _medbayCalledAt = -1;
            _crewArrivalRecorded = false;
        }

        private bool RecordUndosedPacks(IEnumerable<string> keys)
        {
            bool any = false;
            foreach (string key in keys)
            {
                var medicine = CareDecisions.MedicineFor(key);
                // The same pack given outside the care plan was still given.
                if (DoseRecorded(medicine)) continue;
                CareJournal.Add(CareRecordKind.MedicineDose,_time,BodyPart.None,value:(int)medicine,
                    secondaryValue:(int)DoseResult.Unavailable);
                any = true;
            }
            return any;
        }

        private bool DoseRecorded(CareMedicine medicine)
        {
            foreach (var record in CareJournal.Records)
                if (record.Kind == CareRecordKind.MedicineDose && record.Value == (int)medicine &&
                    (record.SecondaryValue == (int)DoseResult.Responded || record.SecondaryValue == (int)DoseResult.NoResponse))
                    return true;
            return false;
        }
        private string CriticalCauseIssue()
        {
            if (RevolutionCompanionVisit) return RevolutionCompanionCauseIssue();
            if (SecondWorkOrderVisit) return WorkOrderCauseIssue();
            if (LaundryVisit) return LaundryAssessmentIssue();
            if (PatrolVisit) return PatrolAssessmentIssue();
            if (IsElective)
            {
                if (_criticalExam < 0) return "Examine the left forearm scar.";
                if (!_consents) return "Discuss the proposed revision with the patient.";
                if (!_scarMarked) return "Mark the outline agreed with the patient.";
                if (!_repaired) return "Confirm pressure and run the surface repair.";
                return "";
            }
            if (ElectricInjury && !_powerIsolated) return "Isolate the damaged power connection before touching the patient.";
            if (BreakerRoom && !_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (_criticalExam < 0) return DialysisArrest ? DialysisExamCue :
                ElectricInjury ? "Examine the mark on the right forearm." :
                GateLockers ? LockerFirstExam : "Examine the site described by the witness.";
            if (BurnReferral && !BurnDressed) return "Cover the burn on the right forearm.";
            string fieldIssue = FieldCauseIssue();
            if (fieldIssue.Length != 0) return fieldIssue;
            if (FragmentNeedsBrace) return "Secure the projecting fragment for transport.";
            if (Overdose && !_exposureChecked) return "Read the product label.";
            if (DressingsRemaining > 0) return "Control the bleeding before handover.";
            string traumaIssue = TraumaCareIssue();
            if (traumaIssue.Length != 0) return traumaIssue;
            if (CriticalHas(Care.Circuit) && !_circuitServiced) return "Check the airway connection first.";
            if (CriticalHas(Care.Implant) && !_portReviewed) return "Inspect the implant service port.";
            if (CriticalHas(Care.Salts) && !_chemSampled) return "Collect a bedside chemistry sample.";
            if (CriticalHas(Care.Salts) && !CriticalHas(Care.Flow) && !_saltsGiven) return "Give ClearFlow at a forearm.";
            if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (CriticalHas(Care.Vent) && !_ventRunning) return "Establish machine breaths and check chest rise.";
            if (!CriticalSupported) return "Pulse felt. Support breathing.";
            if (!_glucoseReferred && CriticalHas(Care.Neuro | Care.Glucose) && _glucoseTime < 0) return "Check glucose at a fingertip.";
            if (!_glucoseReferred && CriticalHas(Care.Glucose) && (!ReadyAfterDrug(_packGiven,"glucorescue",false) || _packGiven && !_glucoseRechecked))
                return _packGiven ? "Give the pack a moment, then recheck glucose." : "The glucose reading is low. Check the tray.";
            if (CriticalHas(Care.ST | Care.ACS) && _lastPrint < 0) return "Acquire the diagnostic tracing.";
            if (CriticalHas(Care.Sync) && !_criticalConverted) return "Compare wrist, rhythm and pressure before choosing a mode.";
            if (CriticalHas(Care.Radiation) && !_thermalCare) return "Isolate the exposed kit and send the badge with the crew.";
            if (CriticalHas(Care.Heat | Care.Cold))
            {
                if (!_thermalCare) return "Choose warming or cooling in More procedures.";
                if (ExposureRecovery < ThermalResponseThreshold) return "Observe the patient a little longer.";
            }
            bool infection = CriticalHas(Care.Infect);
            bool oxygenSupport = (_view.AirwaySupported || _ventRunning) && BreathReachesPatient;
            if (BroadGuardNeedsMedbay)
            {
                if (!BreathReachesPatient) return "Pulse felt. Support breathing.";
                if (!CrewBooked) return BroadGuardReferralCue;
            }
            else if (CriticalHas(Care.Infect | Care.Slow | Care.Bronch | Care.Allergy) &&
                !ReadyAfterDrug(_packGiven,infection ? "broadguard" : "pulselift",oxygenSupport || infection && _infused))
                return CriticalAntimicrobialPending ? "Use BroadGuard at either forearm." : "Review the exam and eligible treatment packs.";
            if (SealantTakingEffect) return "Observe the patient a little longer.";
            if (CriticalHas(Care.ART) && !_arterialConnected && !PlatformPressureComparisonDue)
                return "Connect and zero the arterial transducer.";
            if (CriticalHas(Care.Flow) && !ReadyAfterDrug(_infused,"clearflow",_transfused || PressorBridgeEffect > .1))
                return InfusionCue;
            if (CriticalHas(Care.Scan) && !_scanAtSource) return "Scan the region that was tender on exam.";
            if (CriticalHas(Care.Blood) && !MajorLimbLoss && !_transfused) return "Recheck pressure and the blood station.";
            string dispatch = ExtremeDispatchCauseIssue();
            if (dispatch.Length != 0) return dispatch;
            if (CriticalHas(Care.Repair | Care.ChestRepair) && !_repaired && (_criticalIndex == CriticalCatalog.Count || !CrewBooked))
                return _criticalIndex == CriticalCatalog.Count ? "Prepare powered repair of the confirmed source." :
                    ChestTrauma ? "Call Medbay for chest care." : "Book a crew for source control or use the surgery core.";
            return "";
        }
        private string CriticalHandoverIssue()
        {
            if (IsNativeMedicineChart) return NativeMedicineHandoverIssue();
            string cause = CriticalCauseIssue();
            if (cause.Length != 0) return cause;
            if (LaundryVisit && WorkingDiagnosis != null && !LaundryDiagnosisMatches)
                return "Review the breathing and cough findings before choosing a diagnosis.";
            if (PatrolVisit && WorkingDiagnosis != null && WorkingDiagnosis != PatrolDiagnosis)
                return "Compare the right hand and speech findings with the working diagnosis.";
            if (FentanylVisit && WorkingDiagnosis is not (null or OpioidOverdoseDiagnosis or "Drug reaction"))
                return "Compare the packet label and slow breathing with the working diagnosis.";
            string sortingIssue = SortingDiagnosisIssue();
            if (sortingIssue != null) return sortingIssue;
            if (BreakerRoom && WorkingDiagnosis != null && !BreakerDiagnosisFits) return BreakerDiagnosisCue;
            if (SecondWorkOrderVisit && WorkingDiagnosis != null && !WorkOrderDiagnosisFits)
                return "Compare the chest scan with the chest and thigh diagnosis.";
            if (ChestTrauma && !SecondWorkOrderVisit && WorkingDiagnosis != null && !PleuralDiagnosisMatches) return PleuralDiagnosisIssue;
            if (DetailedTrauma && WorkingDiagnosis != null && WorkingDiagnosis != TraumaDiagnosis) return DetailedTraumaDiagnosisCue;
            if (CoronaryCase)
            {
                string coronary = CoronaryDispositionIssue();
                if (coronary.Length != 0) return coronary;
                if (NeedsLocalCoronaryObservation && !DischargeInShop && !CoronaryCareBeforeTransfer)
                    return CoronaryObservationCue;
            }
            if (PotassiumCrewPreparationIssue is string potassiumCrew) return potassiumCrew;
            if (WardLift && (!FreshHandoverCuff || _cuffMeasuredAt <= WardMovedAt))
                return "Repeat the cuff pressure before handover.";
            if (ObservationInterrupted)
                return PneumothoraxPressureTransfer ? PneumothoraxCrewIssue() ?? PneumothoraxTakeoverCaption : ObservationPaused;
            if (_criticalStable < 0) return "Observe the patient a little longer.";
            if ((_criticalArrested || CriticalHas(Care.Vent) || _glucoseReferred) && _oxygen < 84)
                return "Observe breathing until oxygen recovers.";
            if (!DischargeInShop && !CrewBooked) return "Call the Medbay crew.";
            if (!DischargeInShop && CriticalCrewSeconds > 0) return "The Medbay crew is on its way.";
            if ((!SealantSupportedTransfer && RemainingObservation > .01) || _repairEnd > 0 || _pumpEnd > 0 || _bloodEnd > 0)
                return "Observe the patient a little longer.";
            return "";
        }
        private void AdvanceCriticalPatient()
        {
            AdvanceCriticalDevices();
            AdvanceRevolutionCompanion();
            AdvanceWorkOrder();
            AdvanceLimbLoss();
            AdvanceDigitFlow();
            if (ChaseDispatch) AdvanceChase();
            if (GuidingAbdominalBlood && !_repaired)
            {
                double lossTime = CriticalCatalog.IsEmergency(_criticalIndex) ? 65 : 78;
                double captureSupport = NeedsRodSeal && (InjuryAt(BodyPart.Abdomen) & PartInjury.Dressed) != 0 ? .24 :
                    NeedsRodSeal ? .8 * ExternalBleedRateMultiplier : 1;
                _abdominalBloodLoss = Math.Min(1,_abdominalBloodLoss + Step / lossTime * captureSupport * DispatchBloodLossRate);
            }
            if (_rhythm == ElectricalRhythm.AF && _time >= _nextAfInterval)
            {
                // Predetermined varying R-R intervals keep the same patient's tracing reproducible.
                uint v = unchecked((uint)(_seed + 911 * ++_afBeat) * 2654435761u);
                _nextAfRate = (CriticalHas(Care.Sync) ? 140 : 92) + ((v >> 23) % 49);
                _nextAfInterval = _time + 60 / _nextAfRate;
            }
            AdvanceBreathing();
            bool breathing = BreathReachesPatient;
            if (ChaseDispatch) AdvanceChaseOxygen(breathing);
            else _oxygen = Clamp(_oxygen + Step * (breathing ? 1.5 : MaskLeaks ? -.9 : -.21),27,LungOxygenLimit);
            if (LaundryVisit && LaundryNeedsWard && !_ventRunning && !_view.AirwaySupported && _hasPulse)
                _oxygen = Math.Min(93,_oxygen);
            AdvanceStockRoomExposure(breathing);
            if (RedTagVisit) AdvanceRedTagBreathing();
            if (OneNameMissingVisit) AdvanceOneNameMissing(breathing);
            AdvanceCriticalComplications(breathing);
            AdvanceDoubleShift();
            AdvancePotassiumRhythm();
            AdvanceExtremeDispatch();
            if (CoronaryCase) AdvanceCoronaryRisk();
            if (OneRideVisit) AdvanceRideCondition();
            if (!ChaseDispatch && CriticalHas(Care.Sync) && !_criticalConverted && _hasPulse && _deathProgress >= 82)
                BeginCriticalArrest(ElectricalRhythm.VT);
            bool causeReady = DialysisArrest ? _saltsGiven && _time - _dialysisCorrectionAt >= 4 :
                !CriticalHas(Care.Salts) || _saltsGiven || CriticalHas(Care.Flow) && _infused;
            AdvanceNonShockableResuscitation(breathing,causeReady);
            bool stable = _hasPulse && CriticalCauseIssue().Length == 0;
            if (stable && _criticalStable < 0)
            {
                _criticalStable = _time;
                _view.Stage = ClinicStage.Recovery;
            }
            else if (!stable && _criticalStable >= 0)
            { _criticalStable = -1; _view.Stage = ClinicStage.Active; }
            if (!IsElective)
            {
                PatientPressure(out double systolic,out _);
                double perfusion = BodyPerfusion(systolic);
                if (_criticalIndex == CriticalCatalog.BreakerLoss && _hasPulse && !_criticalConverted && !_criticalArrested)
                {
                    // Accumulate ineffective circulation during sustained VT. A quick assessment or a
                    // printout leaves the course unchanged, while converting the rhythm ends the insult.
                    _breakerLowFlowDebt = Math.Max(0,_breakerLowFlowDebt + Step * (1 - perfusion / AdequatePerfusion));
                    if (_breakerLowFlowDebt >= BreakerLowFlowTolerance)
                    {
                        BeginCriticalArrest(ElectricalRhythm.VT);
                        _view.PulseFinding = "Earlier finding is stale - reassess circulation";
                        perfusion = 0;
                    }
                }
                double injuryScale = CriticalTriageInjuryScale * AcuteCoronaryInjuryScale;
                AdvanceBodyCondition(perfusion,BodyOxygenation(_oxygen),CriticalBodyInsult(),injuryScale);
            }
        }

        private double CriticalBodyInsult()
        {
            if (RevolutionCompanionVisit) return RevolutionCompanionInsult;
            if (SecondWorkOrderVisit) return WorkOrderInsult;
            if (MajorLimbLoss) return LimbLossInsult;
            if (CoronaryCase) return CoronaryInsult * (CoronarySettled ? .85 : 1);
            if (EarlyIschemicStroke) return StrokeInsult;
            if (ChestTrauma && !_repaired)
                return PleuralBlood ? .38 - .15 * PleuralDrainRecovery : .28 * (1 - PleuralDrainRecovery);
            if (GuidingAbdominalBlood && !_repaired)
                return (.19 + .08 * _abdominalBloodLoss) * (1 - .83 * TransfusionProgress) +
                    (DressingsRemaining > 0 ? .08 * ExternalBleedRateMultiplier : 0);
            if (CriticalHas(Care.Blood) && !_repaired) return _transfused ? .12 : .52;
            if (DressingsRemaining > 0 && _critical.Tier > 1) return .45 * ExternalBleedRateMultiplier;
            if (CriticalHas(Care.Infect) && CriticalHas(Care.Flow | Care.Vent) && !_packGiven) return _infused ? .35 : .75;
            if (CriticalHas(Care.Heat | Care.Cold)) return .65 * (1 - ExposureRecovery);
            if (SealantReferral) return .65 * (1 - SealantResponse);
            if (CriticalHas(Care.Allergy) && !_packGiven) return .65;
            if (CriticalHas(Care.Salts) && !_saltsGiven && !_infused) return .45;
            return 0;
        }
        private void BeginCriticalArrest(ElectricalRhythm rhythm)
        {
            LosePulse();
            _rhythm = rhythm; _criticalArrested = true; _criticalStable = -1;
            // A pre-arrest lab can no longer recommend measuring pressure.
            if (PumpRoomPotassiumVisit && _chemSampled && !_saltsGiven)
                SampleFinding = PotassiumChemistryResult();
            _waitingForR = _sync = false;
            _view.AirwaySupported = false;
        }
        private void AdvanceCriticalDevices()
        {
            if (_machineEnd > 0)
            {
                if (!CriticalDevice(NeedsFor(_machine)) || !_monitorChannelPowered &&
                    (_machine == CriticalAction.Arterial || _machine == CriticalAction.TwelveLead) ||
                    _machine == CriticalAction.TwelveLead && (!MonitorReadable || MechanicalCpr || ShockArtifact))
                { _machineEnd = 0; CriticalFeedback("Capture interrupted. Reconnect and repeat."); }
                else if (_time >= _machineEnd)
                {
                    _machineEnd = 0;
                    if (_machine == CriticalAction.Arterial)
                    {
                        _arterialConnected = true;
                        Emit(ClinicEventKind.DeviceLatched, "");
                        RecordEquipmentUseIf(ClinicEquipmentUse.Arterial,CriticalHas(FlowWorkup) || MajorLimbLoss || RevolutionCompanionVisit || WardLift);
                        CriticalFeedback("Arterial line zeroed.");
                    }
                    else if (_machine == CriticalAction.TwelveLead) CapturePrint();
                    else
                    {
                        _scanTime = _time;
                        bool thighScan = SecondWorkOrderVisit && _scanSite == BodyPart.LeftThigh;
                        if (thighScan) _workOrderThighScan = true;
                        bool cardiacScan = PumpFailureVisit && _scanSite == BodyPart.Chest;
                        if (cardiacScan) _cardiacEchoSeen = true;
                        bool tamponadeScan = TamponadePending && _scanSite == BodyPart.Chest;
                        if (tamponadeScan) _tamponadeScannedAt = _time;
                        bool chaseSealScan = RecordChaseSealScan();
                        string workOrderRescan = SecondWorkOrderVisit && _scanSite == BodyPart.Chest ? RecordWorkOrderChestRescan() : null;
                        bool source = IsCriticalReferral && _scanSite == _critical.Site &&
                            (CriticalHas(Care.Scan) || _criticalIndex == CriticalCatalog.RanchRelapse);
                        if (source)
                        {
                            _scanAtSource = true;
                            _internalBloodSeen |= ActiveInternalBleeding;
                        }
                        bool hiddenBleed=BleedKind==ReturnBleed.Concealed && (BleedScan || BleedPhase==BleedStep.Support) && _scanSite==BodyPart.Abdomen;
                        if (hiddenBleed && BleedScan) ChangeBleed(BleedStep.Support,null);
                        ScanFinding = hiddenBleed ? HiddenResult : tamponadeScan ? TamponadeFinding : chaseSealScan ? ChaseSealScanFinding :
                            workOrderRescan != null ? workOrderRescan :
                            thighScan ? WorkOrderThighFragment ? WorkOrderThighScan() : "The scan shows no retained material at the left thigh." :
                            _medicalCase == MedicalCase.AbdominalPain && _scanSite == BodyPart.Abdomen ?
                            AbdominalScanFinding : cardiacScan ? CardiovascularEchoFinding :
                            PulmonaryTransferVisit && _scanSite==BodyPart.Chest ? ReadPulmonaryEcho() :
                            !source ? "No focal finding in this view." : _repaired ? "Repair intact on repeat view." :
                            CriticalHas(Care.Blood) ? ExtremeDispatchAbdominalScanFinding() ?? AbdominalFreeFluid :
                            ChestTrauma && ChestDrainPlaced ? ChestDrainNote :
                            ChestTrauma ? PleuralScanFinding : "A fluid pocket beneath the skin.";
                        RecordBillableMeasurement(ClinicEquipmentUse.Ultrasound,hiddenBleed || thighScan || source || cardiacScan || tamponadeScan || chaseSealScan ||
                            PulmonaryTransferVisit && _scanSite==BodyPart.Chest ||
                            _medicalCase == MedicalCase.AbdominalPain && _scanSite == BodyPart.Abdomen,_repaired || ChestDrainPlaced ? 1 : 0,1);
                        CareJournal.Filings.Add(ChartFilingKind.Imaging);
                        CriticalFeedback(ScanFinding,finding:true);
                    }
                }
            }
            if (FinishMachine(ref _pumpEnd,CriticalGear.Pump))
            {
                _infused = true;
                if (_chemSampled && CriticalHas(Care.Salts)) _saltsGiven = true;
                RecordBillableTreatment(ClinicEquipmentUse.Pump);
                CriticalFeedback(PumpRoomNoPulse ? PumpRoomCorrected :
                    "Infusion complete. Compare the next pressure.",finding:true);
            }
            if (FinishMachine(ref _bloodEnd,CriticalGear.BloodStation))
            {
                _transfused = true;
                RecordBillableTreatment(ClinicEquipmentUse.Blood);
                if (RevolutionCompanionVisit) _revolutionBloodCompleteAt = _time;
                CriticalFeedback("Replacement complete. Reassess the source.",finding:true);
            }
            if (TamponadePending && FinishMachine(ref _repairEnd,CriticalGear.Surgery,_hasPulse && BreathReachesPatient))
                CompleteTamponadeRepair();
            else if (!TamponadePending && FinishMachine(ref _repairEnd,CriticalGear.Surgery, CriticalSupported && RecentPressure))
            {
                _repaired = true;
                Emit(ClinicEventKind.CarriageParked,"");
                RecordBillableTreatment(ClinicEquipmentUse.Surgery,_critical.Site);
                if (IsElective)
                    CareJournal.Add(CareRecordKind.ProcedureCompleted,_time,_critical.Site,value:(int)PartTreatment.SurfaceRevision);
                CriticalFeedback("Carriage parked. Source controlled. Recheck the patient.");
            }
            if (_waitingForR)
            {
                var blocker = SyncBlocker;
                if (blocker == CareBlocker.None && _time >= _syncDeadline) blocker = CareBlocker.SyncMarkers;
                if (blocker != CareBlocker.None)
                {
                    InterruptSync(blocker);
                    CriticalFeedback(CareDecisions.BlockerText(blocker));
                }
            }
        }
        private bool FinishMachine(ref double end, CriticalGear gear,bool support = true)
        {
            if (end <= 0) return false;
            if (!CriticalDevice(gear) || !support) { end += Step; return false; }
            if (_time < end) return false;
            end = 0; return true;
        }
        private void CriticalFeedback(string message,bool finding = false)
        { _view.ActionFeedback = message; Emit(ClinicEventKind.Treatment,message,finding:finding); }
        private double _firstPrint = -1;
        internal const string EcgFiled = "ECG filed in the bedside folder.";
        internal const string EcgSignalMissing = "No readable tracing. Check the chest leads.";

        private void CapturePrint()
        {
            if (_firstPrint < 0) _firstPrint = _time;
            _printChangedAt = _lastPrint; PreviousPrintFinding = PrintFinding;
            _lastPrint = _time;
            bool regionalElevation = CoronaryStElevation && CoronaryBeatReadable;
            bool reperfused = CoronaryReperfused;
            PrintRaised = regionalElevation && (!reperfused || RemainingStElevation > .12);
            PrintFinding = regionalElevation && reperfused && PrintRaised ? "Inferior ST elevation is falling after reperfusion." :
                regionalElevation && reperfused && _convexInferior ? "Inferior ST elevation has subsided. T waves are inverted in II, III and aVF." :
                reperfused ? regionalElevation ? "ST elevation has eased after reperfusion." : "No new ST elevation after reperfusion." :
                PrintRaised && _lastPrint - _firstPrint >= 14 ? "Inferior ST elevation persists on the repeat tracing." : PrintRaised ? "Regional ST elevation in II, III and aVF. Reciprocal change in aVL." :
                CoronaryCase ? CoronaryTreatmentLicensed ? "No regional elevation. Persistent pressure still needs treatment." :
                "No regional elevation. Persistent pressure still needs urgent transfer." :
                _rhythm == ElectricalRhythm.AF ? "Irregular narrow complexes without consistent P waves." :
                _rhythm == ElectricalRhythm.SVT ? "Rapid regular narrow complexes with no clear P waves." :
                _rhythm == ElectricalRhythm.VT ? "Rapid broad complexes. Check for a pulse." :
                "No regional ST elevation on this tracing.";
            if (ChaseDispatch)
            {
                if (PrintRaised) _chaseConfirmedStemi = true;
                if (reperfused && ChaseOrganized) _chaseRecoveryPrintAt = _time;
                if (!CoronaryBeatReadable) PrintFinding = ChasePolymorphic ?
                    "Wide complexes vary from beat to beat. ST segments cannot be assessed on this tracing." :
                    "Rapid broad complexes. Check for a pulse.";
            }
            if (!ChaseDispatch && CoronaryCase && !CoronaryBeatReadable)
                PrintFinding = "ST segments cannot be assessed on this tracing.";
            RecordPrintedEcgInterpretation();
            RecordInfarctAvBlockPrint();
            PrintSamples = FillTwelveLeadPrint();
            bool filed = RecordDiagnosticStrip(CareStripKind.TwelveLead,PrintSamples);
            if (NonElevationAcsVisit && filed && CoronaryBeatReadable && !PrintRaised) _cardiacIschemicTrace = true;
            RecordBillableMeasurement(ClinicEquipmentUse.TwelveLead,NeedsRhythmWorkup,
                (int)_rhythm * 4 + (PrintRaised ? _lastPrint - _firstPrint >= 14 ? 2 : 1 : 0),1);
            CriticalFeedback(filed ? EcgFiled : EcgSignalMissing,finding:true);
        }
        private void DeliverSynchronized()
        {
            _waitingForR = false; _sync = false;
            _syncRequestRecord = 0;
            _syncDeadline = 0;
            var rhythm = _rhythm;
            StartShockTrace(); _deliveryCount++;
            int delivery = RecordShockEvidence(_syncEnergy,true);
            Emit(ClinicEventKind.ShockDelivered,"Shock delivered.");
            // SYNC has already waited for a detected complex. Grade the rhythm at delivery.
            // A VT discharge can change the rhythm even when the pump has stopped.
            if (rhythm != ElectricalRhythm.VT && !(_hasPulse && SyncRhythm))
            {
                RecordUnsafeCare("Synchronized shock delivered without an indication.",BodyPart.Chest);
                ChangeBurden(4);
                CriticalFeedback("Synchronized discharge. Reassess pulse and pressure.",finding:true);
                return;
            }
            _shockAdvised = false;
            RecordBillableShock();
            if (ShockConverts(_syncEnergy))
            {
                if (ChaseDispatch) RecordChaseConversion();
                if (_hasPulse)
                {
                    ConvertPerfusingRhythm();
                    RecordCardiacElectricalConversion(rhythm);
                }
                else ResolveNonPerfusingShockConversion();
                _adequateFailures = _refractoryFailures = _failedSyncJoules = 0;
                CriticalFeedback("Synchronized discharge. Reassess pulse and pressure.",finding:true);
            }
            else
            {
                _view.LastShockPersisted = true;
                CareJournal.Add(CareRecordKind.ShockNoConversion,_time,BodyPart.Chest,value:delivery);
                _failedSyncRhythm = _rhythm;
                _failedSyncJoules = Math.Max(_failedSyncJoules, _syncEnergy);
                if (RefractoryManualShock)
                {
                    if (_syncEnergy >= 360) _refractoryFailures++;
                }
                else if (_syncEnergy >= 200) _adequateFailures++;
                CriticalFeedback("Fast rhythm persists. Reassess the wrist and mode.",finding:true);
            }
        }
        private void ConvertPerfusingRhythm()
        {
            PatientPressure(out _synchronizedSystolic,out _synchronizedDiastolic,out _,out _,applyHeartReserve:false);
            _synchronizedAt = _time;
            _rhythmPressureSeconds = PulmonaryAfActive ? 6 : PressureRecoveryDuration;
            _criticalConverted = true;
            _rhythm = ElectricalRhythm.Sinus;
            _pulseMeasuredAt = -1;
            ClearEpinephrineCirculationEvidence();
            _view.PulseFinding = "Earlier finding is stale - reassess circulation";
        }
        public void RestoreCriticalDoses(Func<string,DoseResult> saved)
        {
            if (!IsCriticalReferral || saved == null) return;
            foreach (string key in CriticalCatalog.RequiredStock(_criticalIndex))
                if (saved(key) == DoseResult.NoResponse) MarkPrimaryPackMissed(key);
            bool glucoseDose = CriticalHas(Care.Glucose) && saved("glucorescue") == DoseResult.Responded;
            if (glucoseDose && _glucoseDoseAt < 0) _glucoseDoseAt = _time;
            _packGiven = (CriticalHas(Care.Infect) && saved("broadguard") == DoseResult.Responded) ||
                glucoseDose ||
                (CriticalHas(Care.Slow | Care.Bronch | Care.Allergy) && saved("pulselift") == DoseResult.Responded);
            if (saved("clearflow") == DoseResult.Responded)
            {
                if (CriticalHas(Care.Salts) || ChaseElectrolyteDriver) _saltsGiven = true;
                if (DialysisArrest && _dialysisCorrectionAt < 0) _dialysisCorrectionAt = _time;
                if (ChaseElectrolyteDriver && _chaseSaltsAt < 0) _chaseSaltsAt = _time;
                if (CriticalHas(Care.Flow)) _infused = true;
                if (RedTagVisit && _redTagInfusionAt < 0)
                {
                    _redTagInfusionAt = _time;
                    _redTagVolumeDelivered = 8;
                }
            }
            _transfused = saved("redblood") == DoseResult.Responded;
            _biogel = !StrokeWorkup && !CoronaryCase && saved("blueblood") == DoseResult.Responded;
            RestoreChestDrain(saved);
            RestoreCirculationPack(saved);
            RestoreCompoundMedicine(saved);
            RestoreCoreProcedure(saved);
            RestoreCoronaryDose(saved);
            RestoreStrokeSupport(saved);
            _antidoteGiven = saved("naloxgone") == DoseResult.Responded;
            // Resume the paid repair job after restoring its assessments and mounted device.
            if (saved("sterile") == DoseResult.Responded && !RodCaptured)
            {
                _repairEnd = _time + 12;
                if (IsElective) { _criticalExam = _time; _consents = true; _scarMarked = true; }
            }
            if (_transfused && RevolutionCompanionVisit) _revolutionBloodCompleteAt = _time;
            else if (_transfused && !SecondWorkOrderVisit) { _scanAtSource = true; _criticalExam = _time; }
        }
        private void ScoreCriticalHandover()
        {
            if (_glucoseReferred)
            {
                ScoreLimitedService();
                _view.SettlementNote = GlucoseReferralNote;
                return;
            }
            // A pack never given settles like a missed pack, and the chart shows which one.
            bool undosed = RecordUndosedPacks(UndosedPrimaryPacks());
            double attention = 25 * Clamp((90 - _criticalExam) / 65,0,1);
            double support = 25 * Clamp((95 - _criticalCrew - _unsupportedCirculationSeconds) / 70,0,1);
            if (_primaryPackMissed || BroadGuardNeedsMedbay || undosed)
                ScoreLimitedService();
            else
            {
                int score = 50 + (int)Math.Round(attention + support);
                SetReviewedSatisfaction(score,
                    score < 100 && attention < 25 ? SatisfactionReason.ExamDelayed : SatisfactionReason.None,
                    score < 100 && support < 25 && _criticalCrew > 25 ?
                        SatisfactionReason.TransferRequestDelayed : SatisfactionReason.None,
                    score < 100 && support < 25 && _unsupportedCirculationSeconds > 0 ?
                        SatisfactionReason.UnsupportedCirculation : SatisfactionReason.None);
            }
            _view.SettlementNote = _strokeSupportAt >= 0 ? StrokeSupportSummary :
                BroadGuardNeedsMedbay ? "Medbay took over infection care. The infection still needs treatment." :
                undosed ? UndosedHandoverNote :
                IsElective ? "Agreed scar revised. Recovery complete." : _repaired ? "Source repaired. Repeat observations sent with the crew." :
                ChestTrauma && ChestDrainPlaced ? "Medbay received the chest drain and repeat observations." :
                _scanAtSource && CriticalHas(Care.Repair | Care.ChestRepair) ? "Crew accepted source control with the scan and support record." :
                _criticalArrested ? "Circulation returned. Post-arrest observations handed over." :
                _lastPrint >= 0 ? "Diagnostic print and repeat observations sent to Medbay." :
                DischargeInShop ? "Treatment complete. The patient went home." : "Findings, treatment and repeat observations sent to Medbay.";
        }
    }
}

