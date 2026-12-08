using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string PleuralAirDiagnosis = "Pneumothorax";
        internal const string PleuralBloodDiagnosis = "Hemothorax";
        internal const string PleuralDiagnosisIssue = "Compare the chest scan with your working diagnosis.";
        internal const string PneumothoraxTakeoverCaption = "Ask Medbay to take over breathing support";

        private bool PneumothoraxPressureTransfer => _criticalIndex == CriticalCatalog.CargoStrap &&
            !PleuralBlood && ObservationInterrupted && !EcmoRunning && !_ecmoStoppedWhileDependent;

        internal bool PneumothoraxTakeoverReady => IsCriticalAlive && PneumothoraxPressureTransfer &&
            !AdverseMedicationUnsettled && !NeedsPressureInjuryExam &&
            CriticalCauseIssue().Length == 0 && PneumothoraxCrewIssue() == null;

        private string PneumothoraxCrewIssue()
        {
            if (!_hasPulse || UnsynchronizedRhythm) return "Recheck the wrist and compare it with the rhythm.";
            if (!BreathReachesPatient || CirculatingOxygen < StabilityObservation.RecoveryFloor)
                return "Support breathing and check the injured chest.";
            if (!_scanAtSource || !PleuralDiagnosisMatches) return PleuralDiagnosisIssue;
            if (!RecentPressure || !_arterialConnected && _cuffMeasuredAt < _stabilityObservation.InterruptedAt)
                return "Repeat the cuff pressure before handover.";
            if (HandsOccupied || _view.CprActive) return "Your hands are busy. Finish the current task first.";
            if (_repairEnd > 0 || _bloodEnd > 0) return "Observe the patient a little longer.";
            if (!CrewBooked) return "Call Medbay for chest care.";
            return CriticalCrewSeconds > 0 ? "The Medbay crew is on its way." : null;
        }

        private double _timeAtLowOxygen, _pleuralStressTime;
        private bool _hypoxicBradycardia, _infectionAf;
        private bool _doubleShiftRelapsed;

        private bool BackupAirLine => _criticalIndex == CriticalCatalog.BackupAirLine;
        private bool BackupAirTakeoverReady => BackupAirLine && !_saltsGiven && _chemSampled &&
            BreathReachesPatient && (_ventRunning || _view.AirwaySupported) &&
            (MechanicalCpr || _time - _lastEstablishedCompression <= 3);

        private void AdvanceDoubleShift()
        {
            if (_criticalIndex != CriticalCatalog.DoubleShift || _doubleShiftRelapsed || _packGiven ||
                !_hasPulse || !_criticalConverted || _synchronizedAt < 0 || _time - _synchronizedAt < 14) return;

            // A successful synchronized shock temporarily restores rhythm without correcting low glucose.
            _doubleShiftRelapsed = true;
            _criticalConverted = false;
            _synchronizedAt = _pulseMeasuredAt = -1;
            _rhythm = ElectricalRhythm.AF;
            _nextAfInterval = _time;
            ClearEpinephrineCirculationEvidence();
            ResetDefibrillator();
            Emit(ClinicEventKind.ClinicalAlert,"The pulse is fast and uneven again. Their hands are still shaking.");
        }

        private bool ChestTrauma { get { return IsCriticalReferral && (_criticalIndex == CriticalCatalog.CargoStrap || SecondWorkOrderVisit); } }
        private bool ChestInjuryOnRight => SecondWorkOrderVisit || OneNameChestInjury || ((uint)_seed >> 4 & 1) != 0;
        private string CargoChestFinding => ChestInjuryOnRight ?
            "The right side of the chest barely rises. They can't finish a sentence." :
            "The left side of the chest barely rises. They can't finish a sentence.";
        private bool PleuralBlood { get { return SecondWorkOrderVisit ? WorkOrderChestBlood : CriticalCatalog.CargoStrapHasPleuralBlood(_seed); } }
        private bool SevereChestInfection { get { return CriticalHas(Care.Infect) && CriticalHas(Care.Vent); } }
        private bool PleuralDiagnosisMatches
        { get { return SecondWorkOrderVisit ? WorkingDiagnosis == (PleuralBlood ? WorkOrderBloodDiagnosis : WorkOrderAirDiagnosis) :
            WorkingDiagnosis == (PleuralBlood ? PleuralBloodDiagnosis : PleuralAirDiagnosis); } }

        private string PleuralScanFinding
        {
            get
            {
                if (SecondWorkOrderVisit) return WorkOrderChestScan();
                if (PleuralBlood) return ChestInjuryOnRight ?
                    "Fluid has collected at the right lung base." : "Fluid has collected at the left lung base.";
                return ChestInjuryOnRight ? "Sliding stops on the right. No fluid is visible there." :
                    "Sliding stops on the left. No fluid is visible there.";
            }
        }

        private void ChestTraumaPressure(out double systolic,out double diastolic)
        {
            double strain = BreathReachesPatient ? .4 : 1;
            double loss = Math.Min(1,(_pleuralStressTime * .014 + strain * _deathProgress * .012) / 2);
            double untreatedSystolic = (PleuralBlood ? 92 : 97) - (PleuralBlood ? 19 : 18) * loss;
            double untreatedDiastolic = (PleuralBlood ? 62 : 65) - 15 * loss;
            double response = PleuralDrainRecovery;
            systolic = untreatedSystolic + response * (PleuralBlood ? 4 : 113 - untreatedSystolic);
            diastolic = untreatedDiastolic + response * (PleuralBlood ? 2 : 73 - untreatedDiastolic);
        }

        private void AdvanceCriticalComplications(bool breathing)
        {
            AdvancePneumoniaBreathing();
            // For the contained cargo-strap injuries, breathing support buys a
            // window for a staffed transfer. Imaging still shows the source.
            if (ChestTrauma && !SecondWorkOrderVisit && !_repaired)
            {
                if (!breathing) _pleuralStressTime += Step;
                else if (!PleuralBlood) _pleuralStressTime = Math.Max(0,_pleuralStressTime - .25 * Step);
            }
            if (!_hasPulse || !CriticalHas(Care.Air | Care.Vent)) return;

            // A brief interruption should show on the probe before it changes the ECG.
            _timeAtLowOxygen = _oxygen < 72 ? _timeAtLowOxygen + Step : 0;
            if (_timeAtLowOxygen >= 4) _hypoxicBradycardia = true;
            if (_oxygen >= 84) _hypoxicBradycardia = false;

            if (!SevereChestInfection) return;
            bool responding = _packGiven && _time >= _responseAt + 7 ||
                RedTagVisit && DressingsRemaining == 0 && breathing && _oxygen >= 90;
            if (_infectionAf)
            {
                if (_rhythm != ElectricalRhythm.AF) _infectionAf = false;
                else if (responding && breathing && _oxygen >= 84)
                {
                    _rhythm = ElectricalRhythm.Sinus;
                    _infectionAf = false;
                }
            }
            else if (!responding && _rhythm == ElectricalRhythm.Sinus && _time >= 21 + _seed % 9)
            {
                _rhythm = ElectricalRhythm.AF;
                _infectionAf = true;
                _nextAfRate = 123;
                _nextAfInterval = _time;
            }
        }
    }
}
