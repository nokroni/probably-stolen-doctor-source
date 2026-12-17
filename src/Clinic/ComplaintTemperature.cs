using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum ThermometerMode { None, Mercury, Digital, Continuous }

    public sealed partial class ClinicSession
    {
        private double _temperatureTakenAt = -1, _temperatureCareAt = -1;
        private double _thermalOffsetAt = -1, _thermalOffset;
        private double _temperatureDueAt;
        private ThermometerMode _temperatureActive;
        private bool _mercuryReady, _digitalReady, _continuousReady;
        private bool _continuousSampled;
        private const double ThermalResponseThreshold = .25;
        private double ExposureSeconds => CriticalHas(Care.Cold) ? 80 : 64;
        private double ExposureRecovery => _temperatureCareAt < 0 ? 0 :
            Clamp((_time - _temperatureCareAt) / ExposureSeconds, 0, 1);
        internal bool ThermalResponsePending => _thermalCare && _temperatureCareAt >= 0 &&
            CriticalHas(Care.Heat | Care.Cold) && ExposureRecovery < ThermalResponseThreshold;
        internal double TemperatureCelsius { get; private set; } = double.NaN;
        internal ThermometerMode LastTemperatureMode { get; private set; }
        internal double TemperatureAge => _temperatureTakenAt < 0 ? double.NaN : _time - _temperatureTakenAt;
        internal ThermometerMode ActiveTemperatureMode => IsEquipmentEligible ? _temperatureActive : ThermometerMode.None;
        internal ThermometerMode TemperatureMode => ActiveTemperatureMode != ThermometerMode.None ? ActiveTemperatureMode :
            _continuousReady ? ThermometerMode.Continuous : _digitalReady ? ThermometerMode.Digital :
            _mercuryReady ? ThermometerMode.Mercury : ThermometerMode.None;
        internal bool TemperatureRunning => ActiveTemperatureMode == ThermometerMode.Continuous;
        internal bool TemperatureLive => TemperatureRunning && _continuousSampled;
        internal double TemperaturePendingSeconds => ActiveTemperatureMode == ThermometerMode.None ? 0 :
            Math.Max(0, _temperatureDueAt - _time);
        internal string TemperatureIssue => !IsEquipmentEligible ? "Action is unavailable." :
            PowerNeedsIsolation ? "Isolate the damaged power connection before touching the patient." :
            HandsOccupied || _view.CprActive || ShockAvailable || _waitingForR ?
                "Your hands are busy. Finish the current task first." : null;

        internal void ConfigureThermometers(bool mercury, bool digital, bool continuous)
        {
            _mercuryReady = mercury;
            _digitalReady = digital;
            _continuousReady = continuous;
            if (_temperatureActive != ThermometerMode.None && !TemperatureModeReady(_temperatureActive))
                StopTemperatureMeasurement();
        }

        internal bool TryMeasureTemperature() => TryMeasureTemperature(TemperatureMode);

        internal bool TryMeasureTemperature(ThermometerMode mode)
        {
            string issue = TemperatureIssue;
            if (issue != null) return Reject(issue);
            if (_temperatureActive != ThermometerMode.None || !TemperatureModeReady(mode)) return false;

            _temperatureActive = mode;
            if (mode == ThermometerMode.Continuous) Emit(ClinicEventKind.ProbeAttached, "");
            _continuousSampled = false;
            _temperatureDueAt = _time + (mode == ThermometerMode.Mercury ? 5 : mode == ThermometerMode.Digital ? 1.2 : 2);
            return Accept("Measuring temperature.");
        }

        internal void StopTemperatureMeasurement()
        {
            _temperatureActive = ThermometerMode.None;
            _temperatureDueAt = 0;
        }

        private bool TemperatureModeReady(ThermometerMode mode)
        {
            switch (mode)
            {
                case ThermometerMode.Mercury: return _mercuryReady;
                case ThermometerMode.Digital: return _digitalReady;
                case ThermometerMode.Continuous: return _continuousReady;
                default: return false;
            }
        }

        private void AdvanceTemperature()
        {
            if (_temperatureActive == ThermometerMode.None) return;
            if (!IsEquipmentEligible || PowerNeedsIsolation)
            {
                StopTemperatureMeasurement();
                return;
            }
            if (_time + 1e-9 < _temperatureDueAt) return;

            TemperatureCelsius = Math.Round(CurrentTemperature(), 1, MidpointRounding.AwayFromZero);
            if (!_continuousSampled)
            {
                RecordBillableMeasurement(ClinicEquipmentUse.Temperature,NeedsTemperatureWorkup,TemperatureCelsius,.8);
                // A continuous probe updates the live display, not the timeline, after its first sample.
                CareJournal.Add(CareRecordKind.TemperatureReading,_time,BodyPart.Head,
                    MeasurementValidity.Reliable,TemperatureCelsius);
            }
            _temperatureTakenAt = _time;
            if (DreamDustHyperthermia && TemperatureCelsius >= 38)
                RecordDreamDustFinding(BodyPart.Head);
            LastTemperatureMode = _temperatureActive;
            if (_temperatureActive == ThermometerMode.Continuous)
            {
                _continuousSampled = true;
                _temperatureDueAt = _time + 2;
                return;
            }
            StopTemperatureMeasurement();
            _view.ActionFeedback = "Temperature recorded.";
            Emit(ClinicEventKind.Treatment, _view.ActionFeedback, finding:true);
        }

        private bool ThermalCareIndicated(CriticalAction action, double current) =>
            action == CriticalAction.Warm ? current < 36 : current >= 38;

        private bool ApplyThermalCare(CriticalAction action)
        {
            double temperature = CurrentTemperature();
            bool warm = action == CriticalAction.Warm;
            if (ThermalCareIndicated(action,temperature))
            {
                _thermalCare = true;
                _temperatureCareAt = _time;
                if (!CriticalHas(warm ? Care.Cold : Care.Heat) && (warm || !DreamDustHyperthermia))
                {
                    _thermalOffsetAt = _time;
                    _thermalOffset = warm ? .65 : -.65;
                }
                RecordBillableTreatment(ClinicEquipmentUse.ThermalCare);
                CareJournal.Add(CareRecordKind.ThermalCare,_time,value:warm ? 1 : 0);
                return Accept("Temperature returning toward baseline.");
            }
            if (ThermalCareIndicated(warm ? CriticalAction.Cool : CriticalAction.Warm,temperature))
            {
                _thermalOffsetAt = _time;
                _thermalOffset = warm ? .85 : -.85;
                ChangeBurden(4);
                RecordUnsafeCare("Thermal care pushed an abnormal temperature farther from baseline.",BodyPart.Head);
                return Accept("Temperature moved farther from baseline. Recheck the patient.");
            }
            return Accept("Temperature is near baseline. No change from thermal care.");
        }

        private double CurrentTemperature()
        {
            double age = _time - _thermalOffsetAt;
            double effect = _thermalOffsetAt < 0 ? 0 :
                _thermalOffset * Clamp(age / 13,0,1) * Clamp((65 - age) / 35,0,1);
            return TemperatureBeforeThermalOffset() + effect;
        }

        private double TemperatureBeforeThermalOffset()
        {
            // A fixed variation keeps repeat readings meaningful across a visit.
            // Shared headache presentations have overlapping normal temperatures.
            uint sample = AdmissionSample(_seed & ~1);
            double baseline = 36.5 + (sample % 7) * .1;
            if (DreamDustHyperthermia)
            {
                double riseUntil = _thermalCare ? _temperatureCareAt : _time;
                double peak = baseline + 1.2 + 2.4 * Clamp((riseUntil - _dreamDustOnsetAt) / 24,0,1);
                return TemperatureTowardBaseline(peak,baseline,_temperatureCareAt,48);
            }
            if (LaundryVisit) return LaundryNeedsWard ? 38.4 + (sample % 5) * .1 : baseline;
            if (CriticalHas(Care.Heat | Care.Cold))
            {
                double exposure = CriticalHas(Care.Heat) ? 39.8 + (sample % 6) * .1 : 34.0 + (sample % 7) * .1;
                return exposure + (baseline - exposure) * ExposureRecovery;
            }
            if (CriticalHas(Care.Infect))
            {
                bool systemic = CriticalHas(Care.Flow | Care.Vent);
                double initial = systemic ? (sample % 8 == 0 ? 35.6 : 38.8 + (sample % 8) * .1) :
                    37.2 + (sample % 13) * .1;
                return TemperatureTowardBaseline(initial, baseline, _responseAt, 70);
            }
            if (_medicalCase == MedicalCase.Infection)
                return TemperatureTowardBaseline(38.3 + (sample % 9) * .1, baseline, _packAt, 65);
            if (KidneyVisit) return TemperatureTowardBaseline(38.3 + (sample % 9) * .1, baseline, _packAt, 65);
            if (_medicalCase == MedicalCase.AbdominalPain)
            {
                // The focal-pain chart can be afebrile. History and exam still
                // determine whether to hand over on either side of that range.
                return UrgentComplaintVisit ? 36.9 + (sample % 14) * .1 : 36.7 + (sample % 9) * .1;
            }
            if (SickLowerVisit) return 37.6 + (sample % 9) * .1;
            return baseline;
        }

        private double TemperatureTowardBaseline(double initial, double baseline, double careAt, double seconds)
        {
            return careAt < 0 ? initial : initial + (baseline - initial) * Clamp((_time - careAt) / seconds, 0, 1);
        }
    }
}
