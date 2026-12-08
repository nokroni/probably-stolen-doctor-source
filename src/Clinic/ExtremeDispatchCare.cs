using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private bool FreightBayCall => _criticalIndex == 40;
        private bool PlatformCall => _criticalIndex == 41;
        private bool ServiceWardCall => _criticalIndex == 42;
        private uint DispatchComplicationRoll => AdmissionSample(_seed ^ 0x62fd4c31);

        internal const string FreightRepeatScanCue = "Pressure is falling again. Repeat the abdominal scan.";
        private const string FreightIncreasingFluid = "The dressing is dry, but free fluid has increased in the abdomen.";
        private const string EastIncreasingFluid = "Free fluid has increased around the abdominal organs.";
        private string DispatchRebleedFinding => EastDeep ? EastIncreasingFluid : FreightIncreasingFluid;
        private double _bloodCompletionAt = -1, _dispatchRebleedAt = -1;
        private bool _freightRepeatScan;
        private bool FreightScanBeforeRepair => _dispatchRebleedAt >= 0 && !_repaired && !_freightRepeatScan;
        private double DispatchBloodLossRate => _dispatchRebleedAt >= 0 && _time - _dispatchRebleedAt < 9 ? 3.6 : 1;

        internal const string PlatformRepeatTraceCue = "Circulation has returned. Record the new rhythm.";
        private const string PlatformPressureWarning = "The arterial pressure is falling while the rhythm is still organized.";
        private double _platformWarningAt = -1;
        private bool _platformReperfusionWarning;
        private double PlatformIschemicOnset => 27 + (CoronaryRoll >> 21) % 5;
        private bool PlatformCirculatoryWarning => PlatformCall && _hasPulse && _platformWarningAt >= 0 &&
            (_platformReperfusionWarning ? !_reperfusionArrest : !_ischemicArrest && !CoronaryReperfused);
        private bool PlatformPressureWarningVisible => PlatformCirculatoryWarning && ArterialReadingPossible && MonitorReadable;
        private bool PlatformBreathingSupported => BagMaskDelivering || _ventRunning && BreathReachesPatient;
        private double PlatformIschemiaRate => PlatformCirculatoryWarning && !CoronaryReperfused &&
            (BagMaskDelivering || _ventRunning && _ventStarted >= _platformWarningAt && BreathReachesPatient) ? .4 : 1;
        private bool PlatformPressureComparisonDue => PlatformCall && _platformWarningAt >= 0;
        private double PlatformComparisonAfter => Math.Max(_platformWarningAt,_coronaryPulseRestored);
        private bool PlatformTraceCurrent => MonitorReadable && _lastPrint >= 0 &&
            (_coronaryPulseRestored < 0 || _lastPrint > _coronaryPulseRestored);
        private bool PlatformPressureCurrent => _hasPulse && (_arterialConnected && ArterialReadingPossible ||
            FreshHandoverCuff && _view.Systolic.LastUpdated > PlatformComparisonAfter);
        private bool PlatformCrewTakeoverReady => PlatformCall && !CoronaryReperfused && IsCriticalAlive &&
            _hasPulse && CrewBooked && CriticalCrewSeconds == 0 && PlatformPressureComparisonDue &&
            PlatformTraceCurrent && PlatformPressureCurrent &&
            PlatformBreathingSupported && !_view.CprActive;

        internal const string ServiceWardRecoveryCue = "Oxygen fell again. Maintain ventilation until it recovers.";
        private const string ServiceWardShallowChest = "Chest rise has become shallow again on the working ventilator.";
        private double _serviceWardRelapseAt = -1;
        private bool ServiceWardOxygenFalling => _serviceWardRelapseAt >= 0 && _time - _serviceWardRelapseAt < 10;
        private bool ServiceWardVentilationLimited => _serviceWardRelapseAt >= 0 && _oxygen < 91;
        private string ServiceWardAlert => ServiceWardVentilationLimited && OpticalReliable ? ServiceWardRecoveryCue : null;

        private void AdvanceExtremeDispatch()
        {
            if ((FreightBayCall || EastDeep) && _transfused && !_repaired && _repairEnd <= 0)
            {
                if (_bloodCompletionAt < 0) _bloodCompletionAt = _time;
                if (_dispatchRebleedAt < 0 && _time - _bloodCompletionAt >= 4 + (DispatchComplicationRoll >> 12) % 3 &&
                    DiseaseComplicationDraw(DispatchComplicationRoll,42))
                    _dispatchRebleedAt = _time;
            }
            if (ServiceWardCall && _serviceWardRelapseAt < 0 && _ventRunning && BreathReachesPatient &&
                _time - _ventStarted >= 10 + (DispatchComplicationRoll >> 12) % 4 && _oxygen >= 92 &&
                DiseaseComplicationDraw(DispatchComplicationRoll,40))
                _serviceWardRelapseAt = _time;
            if (ServiceWardOxygenFalling && _ventRunning && BreathReachesPatient)
                _oxygen = Math.Max(Math.Min(81,_oxygen),_oxygen - 4 * Step);
            AdvanceWardCotBreathing();
            if (!PlatformCall || !_hasPulse) return;
            bool warnIschemia = _platformWarningAt < 0 && !_ischemicArrest && !CoronaryReperfused &&
                _ischemiaTime >= PlatformIschemicOnset - 11;
            bool warnAfterReperfusion = CoronaryReperfused && !_platformReperfusionWarning && !_reperfusionArrest &&
                !TamponadePending && ReperfusionArrestDraw && _time - _reperfusedAt >= ReperfusionArrestOnset - 4;
            if (!warnIschemia && !warnAfterReperfusion) return;
            _platformWarningAt = _time;
            _platformReperfusionWarning = warnAfterReperfusion;
        }

        private void ApplyExtremeDispatchPressure(ref double systolic,ref double diastolic)
        {
            if (PlatformCirculatoryWarning)
            {
                double lost = 28 * Clamp((_time - _platformWarningAt) / 7,0,1);
                systolic -= lost;
                diastolic -= .64 * lost;
            }
        }

        private string ExtremeDispatchAbdominalScanFinding()
        {
            if (!FreightScanBeforeRepair || _time - _dispatchRebleedAt < 1.5)
                return null;
            _freightRepeatScan = true;
            return DispatchRebleedFinding;
        }

        private string ExtremeDispatchExamFinding(BodyPart site)
        {
            if (site == BodyPart.Chest && ServiceWardVentilationLimited && _ventRunning && BreathReachesPatient)
                return ServiceWardShallowChest;
            return null;
        }

        private string ExtremeDispatchCauseIssue()
        {
            if (FreightScanBeforeRepair) return FreightRepeatScanCue;
            if (PlatformPressureComparisonDue)
            {
                if (!PlatformTraceCurrent) return PlatformRepeatTraceCue;
                if (!PlatformPressureCurrent) return BloodPressureCue;
            }
            if (_serviceWardRelapseAt >= 0 && (ServiceWardOxygenFalling || _oxygen < 89))
                return ServiceWardRecoveryCue;
            return "";
        }
    }
}
