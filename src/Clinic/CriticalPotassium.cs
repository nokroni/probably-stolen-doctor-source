namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string PumpRoomHighPotassium = "Potassium is high. Check pressure before the ClearFlow infusion.";
        internal const string PumpRoomLowPotassium = "Potassium is low. Check pressure before the ClearFlow infusion.";
        private double _potassiumRunEndsAt = -1, _potassiumNextRunAt = -1;
        private int _potassiumRuns;

        private bool PumpRoomPotassiumVisit => _criticalIndex == CriticalCatalog.PumpRoomCramps;
        internal const string PumpRoomVentilate = "Keep CPR going. Open Emergency controls and choose Bag-mask.";
        internal const string PumpRoomCorrected = "Infusion complete. Electrolytes corrected.";
        internal bool PumpRoomInfusing => PumpRoomPotassiumVisit && _pumpEnd>0;
        internal bool PumpRoomCorrectedByPump => PumpRoomPotassiumVisit && _infused && _saltsGiven;
        internal bool PumpRoomNoPulse => PumpRoomPotassiumVisit && !_hasPulse;
        internal string PumpRoomAftercare => !PumpRoomCorrectedByPump || !IsCriticalAlive || !NonShockableArrest ?
            null : !_view.CprActive ? "No pulse felt. Start CPR at the chest." :
            _airwayWork > 0 ? "Fitting the mask." :
            BreathReachesPatient ? "Keep breaths going. Continue CPR until a pulse returns." : PumpRoomVentilate;

        internal bool PumpRoomRescue => IsCriticalAlive && PumpRoomPotassiumVisit &&
            NonShockableArrest && !_hasPulse && !_saltsGiven && !_infused && _view.CprActive;
        internal string PumpRoomRescueCue => !PumpRoomRescue ? null :
            _criticalExam < 0 ? "Use Body exam to check all sites." :
            !_chemSampled ? "Collect a bedside chemistry sample." :
            _pumpEnd > 0 ? "ClearFlow infusion is running." : InfusionCue;

        private uint PotassiumDraw => AdmissionSample(_seed ^ 0x0436a9d7);
        private bool HighPotassium => (PotassiumDraw & 1) == 0;
        private ElectricalRhythm PotassiumRunRhythm => HighPotassium ? ElectricalRhythm.Escape : ElectricalRhythm.VT;
        private bool PotassiumRhythmActive => _potassiumRunEndsAt >= 0 && _hasPulse && _rhythm == PotassiumRunRhythm;
        private string PotassiumRhythmAlert => PotassiumRhythmActive && MonitorReadable ?
            HighPotassium ? "Slow, wide beats interrupt the rhythm." :
                "A run of fast, wide beats interrupts the rhythm." : null;
        private bool PotassiumCrewAwaitingPatient => PumpRoomPotassiumVisit && !_saltsGiven && _pumpEnd <= 0 &&
            _criticalExam >= 0 && _chemSampled && _hasPulse && CrewBooked && CriticalCrewSeconds == 0;
        private bool PotassiumCurrentPressure => ArterialReadingPossible || FreshHandoverCuff;
        private bool PotassiumCrewTakeoverReady => PotassiumCrewAwaitingPatient && MonitorReadable &&
            PotassiumCurrentPressure && CriticalSupported;
        private string PotassiumCrewPreparationIssue => !PotassiumCrewAwaitingPatient ? null :
            !MonitorReadable ? "Connect ECG first." :
                !PotassiumCurrentPressure ? "Check blood pressure with the cuff or arterial line." : null;

        private string PotassiumChemistryResult()
        {
            if (_saltsGiven) return null;
            if (PumpRoomPotassiumVisit && !_hasPulse)
                return HighPotassium ? "Potassium is high. Use the ClearFlow pump during CPR." :
                    "Potassium is low. Use the ClearFlow pump during CPR.";
            if (PumpRoomPotassiumVisit) return HighPotassium ? PumpRoomHighPotassium : PumpRoomLowPotassium;
            return DialysisArrest || BackupAirLine ?
                "Potassium is high. An electrolyte correction pack is indicated." : null;
        }

        private void AdvancePotassiumRhythm()
        {
            if (!PumpRoomPotassiumVisit || !_hasPulse) return;
            if (_potassiumRunEndsAt >= 0)
            {
                if (PotassiumRhythmActive && _time < _potassiumRunEndsAt && !_saltsGiven) return;
                if (PotassiumRhythmActive) _rhythm = ElectricalRhythm.Sinus;
                _potassiumRunEndsAt = -1;
            }
            if (_saltsGiven || _rhythm != ElectricalRhythm.Sinus) return;
            if (_potassiumNextRunAt < 0) _potassiumNextRunAt = 13 + (PotassiumDraw >> 4) % 9;
            if (_time < _potassiumNextRunAt) return;

            // Draw each run from the existing encounter seed. A temporary return
            // to sinus rhythm still leaves the untreated cause in place.
            uint episode = AdmissionSample(unchecked(_seed + (++_potassiumRuns * 1379)));
            double run = (HighPotassium ? 5 : 3) + .5 * ((episode >> 8) % 7);
            double interval = (HighPotassium ? 8 : 6) + .5 * ((episode >> 20) % 9);
            _rhythm = PotassiumRunRhythm;
            _potassiumRunEndsAt = _time + run;
            _potassiumNextRunAt = _potassiumRunEndsAt + interval;
        }

        private void ApplyPotassiumRhythmPressure(ref double systolic,ref double diastolic)
        {
            if (!PotassiumRhythmActive) return;
            double loss = HighPotassium ? 12 : 16;
            systolic -= loss;
            diastolic -= loss * .55;
        }
    }
}
