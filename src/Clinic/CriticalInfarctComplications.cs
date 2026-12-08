using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string TamponadeFinding = "Ultrasound shows blood around the heart, restricting its filling.";
        internal const string TamponadeScanCue = "Pressure is falling. Scan the chest for a complication of the infarct.";
        internal const string TamponadeRepairCue = "Use the Surgery Core at the chest to drain the blood and close the tear.";
        internal const string TamponadeTransferCue = "Call Medbay for urgent cardiac surgery.";
        internal const string TamponadeRepairCaption = "Repair heart wall";
        internal const string TamponadeRepairRunning = "Repairing the heart wall. Maintain breathing support.";
        internal const string TamponadeRepaired = "The tear is closed and the heart can fill again. Recheck pressure.";
        private const string AvBlockReferral = "Call Medbay for pacing and cardiac care.";
        private const double AvBlockAtrialRate = 84, AvBlockEscapeRate = 44;
        private double _tamponadeAt = -1, _tamponadeScannedAt = -1, _tamponadeRepairedAt = -1;
        private double _infarctAvBlockAt = -1, _avBlockResolvedAt = -1, _avBlockPrintAt = -1;
        private bool _infarctHighGradeAvBlock;

        internal bool TamponadePending => _tamponadeAt >= 0 && _tamponadeRepairedAt < 0;
        internal bool TamponadeConfirmed => TamponadePending && _tamponadeScannedAt >= _tamponadeAt;
        internal bool TamponadeRepairInProgress => TamponadePending && _repairEnd > 0;
        internal string TamponadeScanReport => _chaseSealScanned ? ChaseSealScanFinding :
            _tamponadeRepairedAt >= 0 ? TamponadeRepaired : TamponadeConfirmed ? TamponadeFinding : null;
        private bool InfarctAvBlockActive => _infarctAvBlockAt >= 0 && _avBlockResolvedAt < 0 && _hasPulse &&
            _rhythm is ElectricalRhythm.Sinus or ElectricalRhythm.Organized;
        private bool InfarctNeedsCardiacCrew => !ChaseDispatch && (TamponadePending || _infarctHighGradeAvBlock);
        private bool InfarctStaffedTakeoverReady => !IsTerminal && InfarctNeedsCardiacCrew &&
            (IsCriticalReferral ? CrewBooked && CriticalCrewSeconds == 0 : TransferBooked && TransferSeconds == 0);
        private bool RecentInfarctPressure => RecentPressure && (_arterialConnected ||
            _cuffMeasuredAt >= Math.Max(_tamponadeAt,_infarctAvBlockAt));
        private double InfarctVentricularRate => _infarctHighGradeAvBlock ? AvBlockEscapeRate : .75 * AvBlockAtrialRate;
        private double AvAtrialCycles => AvAtrialCyclesAt(_time);
        private double AvAtrialCyclesAt(double time) => (time - _infarctAvBlockAt) * AvBlockAtrialRate / 60;
        private double AvVentricularPhase => AvVentricularPhaseAt(_time);
        private double AvVentricularPhaseAt(double time) => _infarctHighGradeAvBlock ?
            BeatPhase((time - _infarctAvBlockAt) * AvBlockEscapeRate / 60 + .37) : BeatPhase(AvAtrialCyclesAt(time));
        private bool AvVentricularBeat => AvVentricularBeatAt(_time);
        private bool AvVentricularBeatAt(double time) => _infarctHighGradeAvBlock || (int)AvAtrialCyclesAt(time) % 4 != 3;
        private double AvMechanicalCycles => (_time - _infarctAvBlockAt) *
            (_infarctHighGradeAvBlock ? AvBlockEscapeRate : AvBlockAtrialRate) / 60 +
            (_infarctHighGradeAvBlock ? .37 : 0) - RPeakPhase;
        private bool AvMechanicalBeat => AvMechanicalCycles >= 0 && (_infarctHighGradeAvBlock || (int)AvMechanicalCycles % 4 != 3);

        private static double BeatPhase(double cycles) => cycles - Math.Floor(cycles);

        private void AdvanceInfarctComplications()
        {
            if (ChaseDispatch || OneRideVisit || !(_hasPulse && _rhythm is ElectricalRhythm.Sinus or ElectricalRhythm.Organized)) return;
            if (_infarctAvBlockAt >= 0)
            {
                if (!_infarctHighGradeAvBlock && _avBlockResolvedAt < 0 && (CoronaryReperfused &&
                    _time - _infarctAvBlockAt >= 20 || _time - _infarctAvBlockAt >= 48))
                {
                    _avBlockResolvedAt = _time;
                    if (MonitorReadable) CriticalFeedback("The ventricular beats are conducting regularly again.",finding:true);
                }
                return;
            }
            if (_tamponadeAt >= 0 || !CoronaryStElevation && _anteriorCoronary != AnteriorCoronaryPresentation.DeWinter) return;
            if (DiseaseComplicationDraw(AdmissionSample(_seed ^ 0x264e091f),1))
            {
                if (CoronaryReperfused ? (CriticalCoronaryRisk || _ischemiaTime >= 35) && _time - _reperfusedAt >= 16 :
                    _ischemiaTime >= 58)
                    StartInfarctTamponade();
                return;
            }
            if (_anteriorCoronary != AnteriorCoronaryPresentation.None || _ischemiaTime < 17) return;
            uint draw = AdmissionSample(_seed ^ 0x4019ae67);
            if (!DiseaseComplicationDraw(draw,8)) return;
            _infarctAvBlockAt = _time;
            _infarctHighGradeAvBlock = DiseaseComplicationDraw(draw,2);
            _electricalPhase = 0;
            if (MonitorReadable) CriticalFeedback(_infarctHighGradeAvBlock ?
                "The atrial and ventricular beats are running separately." :
                "Some atrial beats are not followed by a ventricular beat.",finding:true);
        }

        private void StartInfarctTamponade()
        {
            _tamponadeAt = _time;
            _chaseObservationStarted = -1;
            _view.Stage = ClinicStage.Active;
            Emit(ClinicEventKind.ClinicalAlert,TamponadeScanCue);
        }

        private void ApplyInfarctComplicationPressure(ref double systolic,ref double diastolic)
        {
            if (_tamponadeAt >= 0)
            {
                double fall = Clamp((_time - _tamponadeAt) / 8,0,1);
                double remaining = _tamponadeRepairedAt < 0 ? 1 : 1 - Clamp((_time - _tamponadeRepairedAt) / 10,0,1);
                systolic -= Math.Min(39,Math.Max(0,systolic - 66)) * fall * remaining;
                diastolic -= Math.Min(23,Math.Max(0,diastolic - 40)) * fall * remaining;
            }
            if (InfarctAvBlockActive)
            {
                systolic -= _infarctHighGradeAvBlock ? 22 : 9;
                diastolic -= _infarctHighGradeAvBlock ? 13 : 5;
            }
        }

        private double SampleInfarctAvBlock(double time,double phaseAdvance)
        {
            double atrial = .12 * Gaussian(BeatPhase(AvAtrialCyclesAt(time)),.12,.025);
            if (!AvVentricularBeatAt(time)) return atrial;
            double phase = AvVentricularPhaseAt(time);
            if (_infarctHighGradeAvBlock) return atrial + .92 * Gaussian(phase,RPeakPhase,.023) -
                .29 * Gaussian(phase,.353,.025) - .19 * Gaussian(phase,.55,.065);
            return atrial + SampleNarrowComplex(phase,phaseAdvance) - .12 * Gaussian(phase,.12,.025);
        }

        private void RecordInfarctAvBlockPrint()
        {
            if (!InfarctAvBlockActive) return;
            _avBlockPrintAt = _time;
            PrintFinding = _infarctHighGradeAvBlock ? PrintRaised ? "Inferior ST elevation with high-grade AV block." :
                "High-grade AV block. Atrial waves and the slow ventricular rhythm are separate." : PrintRaised ?
                "Inferior ST elevation with intermittent AV block." :
                "Intermittent AV block. Some atrial waves have no following ventricular complex.";
        }

        private string InfarctComplicationDispositionIssue()
        {
            if (!TamponadePending && !_infarctHighGradeAvBlock) return "";
            bool booked = IsCriticalReferral ? CrewBooked : TransferBooked;
            if (!ChaseDispatch && booked)
            {
                if ((IsCriticalReferral ? CriticalCrewSeconds : TransferSeconds) > 0) return "The Medbay crew is on its way.";
                if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
                if (!BreathReachesPatient) return "Pulse felt. Support breathing.";
                return !RecentInfarctPressure ? BloodPressureCue : "";
            }
            if (TamponadePending)
            {
                if (TamponadeRepairInProgress) return TamponadeRepairRunning;
                if (!ChaseDispatch && (_licenseTier < 4 || !CriticalDevice(CriticalGear.Surgery) || !CriticalDevice(CriticalGear.Ultrasound)))
                    return TamponadeTransferCue;
                if (!TamponadeConfirmed) return TamponadeScanCue;
                return TamponadeRepairCue;
            }
            return _avBlockPrintAt < _infarctAvBlockAt && CriticalDevice(CriticalGear.TwelveLead) ?
                "Acquire a 12-lead of the slow rhythm for Medbay." : AvBlockReferral;
        }

        private string TamponadeOperationIssue()
        {
            if (_licenseTier < 4) return "Grade IV license required.";
            if (!TamponadeConfirmed) return TamponadeScanCue;
            if (TamponadeRepairInProgress) return TamponadeRepairRunning;
            if (!_hasPulse || !BreathReachesPatient) return "Establish circulation and breathing support first.";
            if (!RecentInfarctPressure) return BloodPressureCue;
            return null;
        }

        private bool StartTamponadeRepair(Func<string,DoseResult> administer,Func<CriticalGear,double,bool> spend,
            Func<CriticalGear,double,Func<bool>,bool> runPoweredOperation)
        {
            const string stock = "sterile";
            bool rejectedStock = false;
            bool CommitStock()
            {
                var outcome = administer?.Invoke(stock) ?? DoseResult.Unavailable;
                RecordDose(stock,BodyPart.Chest,outcome,DoseDelivery.Bedside);
                return !(rejectedStock = outcome != DoseResult.Responded);
            }
            int charge = DeviceCost(CriticalAction.Repair);
            bool committed = runPoweredOperation != null ? runPoweredOperation(CriticalGear.Surgery,charge,CommitStock) :
                spend?.Invoke(CriticalGear.Surgery,charge) == true && CommitStock();
            if (!committed) return Reject(rejectedStock ? "No eligible stock is reserved." : "Not enough battery power.");
            _repairEnd = _time + 12;
            Emit(ClinicEventKind.CoreDriveEngaged,"");
            return Accept(TamponadeRepairRunning);
        }

        private void CompleteTamponadeRepair()
        {
            _tamponadeRepairedAt = _time;
            _chaseObservationStarted = -1;
            _pulseMeasuredAt = -1;
            CareJournal.Add(CareRecordKind.CoreSeal,_time,BodyPart.Chest);
            Emit(ClinicEventKind.CarriageParked,"");
            RecordBillableTreatment(ClinicEquipmentUse.Surgery,BodyPart.Chest);
            CriticalFeedback(TamponadeRepaired,finding:true);
        }
    }
}
