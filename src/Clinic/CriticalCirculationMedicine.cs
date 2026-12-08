using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private double _circulationPackAt = -1;

        internal const string CirculationPackNote = "PulseLift given. Recheck BP and treat the source.";
        internal const string KidneyFluidNote = "ClearFlow given. Recheck BP and send the findings to Medbay.";
        internal const string CirculationPackPressureNeeded = "Check BP before giving circulation support.";
        internal const string CirculationPackPressureAdequate = "Current BP does not need this support.";

        // A short bridge gives time to treat the underlying condition. Replaying a paid
        // encounter restores its support without consuming another pack.
        private double MedicineBridgeEffect(double givenAt)
        {
            if (givenAt < 0) return 0;
            double elapsed = _time - givenAt;
            return Math.Min(Clamp(elapsed / 6,0,1),Clamp((40 - elapsed) / 16,0,1));
        }

        private bool CirculationPackAdjunct => _medicalCase == MedicalCase.Infection ||
            CriticalHas(Care.Infect) && CriticalHas(Care.Flow | Care.Vent);
        private bool CirculationPackExamined => (IsCriticalReferral ? _criticalExam : _examAt) >= 0;
        internal bool ShowCirculationPackAdjunct => CirculationPackAdjunct && CirculationPackExamined && _circulationPackAt < 0;
        internal bool ShowPrimaryCriticalPulseLift => IsCriticalAlive && _criticalExam >= 0 &&
            !_packGiven && CriticalHas(Care.Slow | Care.Allergy | Care.Bronch);
        internal bool ShowSlowCoronaryPulseLift => SlowCoronary && _examAt >= 0 && !_liftGiven && !CoronaryReperfused;
        internal bool ShowKidneyClearFlow => KidneyVisit && _abdominalHistoryTaken && _examAt >= 0 && !_flowGiven;

        private string PulseLiftBridgeIssue()
        {
            if (!_hasPulse || _view.CprActive) return "Restore circulation first.";
            if (!ShowCirculationPackAdjunct) return "The findings don't support another dose of this pack.";
            if (!RecentPressure) return CirculationPackPressureNeeded;
            return ObservedSystolic < 90 && CurrentSystolic < 95 ? null : CirculationPackPressureAdequate;
        }

        internal string MedicalPackIssue(string key)
        {
            if (key == "pulselift" && CirculationPackAdjunct) return PulseLiftBridgeIssue();
            if (key == "pulselift" && SlowCoronary && ShowSlowCoronaryPulseLift)
            {
                if (!MonitorReadable) return "Connect ECG first.";
                if (!CurrentLowPressure) return RecentPressure ? CirculationPackPressureAdequate : CirculationPackPressureNeeded;
                if (_view.HeartRate.Validity != MeasurementValidity.Reliable || _view.HeartRate.Value >= 55)
                    return "The findings don't support another dose of this pack.";
            }
            if (key == "clearflow" && KidneyVisit)
            {
                if (!ShowKidneyClearFlow) return "The findings don't support another dose of this pack.";
                if (!RecentPressure) return CirculationPackPressureNeeded;
                return _hasPulse && !_view.CprActive && ObservedSystolic <= 105 && CurrentSystolic <= 105 ?
                    null : CirculationPackPressureAdequate;
            }
            return null;
        }

        private double CurrentSystolic
        {
            get { PatientPressure(out double systolic,out _); return systolic; }
        }
        private double ObservedSystolic => _arterialConnected && _hasPulse ? ArtSystolic : _view.Systolic.Value;

        private bool GiveCirculationPack()
        {
            _circulationPackAt = _time;
            return Accept(CirculationPackNote);
        }

        private void RestoreCirculationPack(Func<string,DoseResult> saved)
        {
            if (CirculationPackAdjunct && _circulationPackAt < 0 && saved("pulselift") == DoseResult.Responded)
                _circulationPackAt = _time;
        }

        private void ApplyCirculationPackPressure(ref double systolic,ref double diastolic)
        {
            double response = MedicineBridgeEffect(_circulationPackAt);
            if (response == 0) return;
            // Keep any still-needed infusion eligible. PulseLift buys time without doing
            // the pump's work or concealing hypotension from the next assessment.
            double maximum = CriticalHas(Care.Flow) && !_infused ? 98 : 103;
            systolic += Math.Min(15,Math.Max(0,maximum - systolic)) * response;
            diastolic += Math.Min(9,Math.Max(0,65 - diastolic)) * response;
        }
    }
}
