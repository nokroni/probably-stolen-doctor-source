using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal bool RedTagVisit => _criticalIndex == CriticalCatalog.RedTag;
        private bool FluidSensitive => RedTagVisit && (_seed & 1) != 0;
        private const double RedTagBaseSystolic = 89, RedTagMaximumIllnessDrop = 13, RedTagInfusionEffectSeconds = 52;
        internal const int RedTagMinimumPressureRise = 8, RedTagMinimumOxygenFall = 5;
        private const double RedTagBaselineLifetime = 15;
        private double _redTagInfusionAt = -1, _redTagVolumeDelivered;
        private bool _redTagOxygenLimited, _redTagTradeoffRecorded, _redTagBreathingDeclined;
        private int _redTagDoseRecord;
        private (double At, double Pressure, double Oxygen, BodyPart Cuff, BodyPart Probe,
            double PulseSignalSince, double VentilatorSince, bool ChestRise, bool Bag, int OpenDressings, bool Antimicrobial)? _redTagBaseline;
        private bool RedTagVolumeHasWornOff => RedTagVisit && _redTagInfusionAt >= 0 && _redTagVolumeDelivered > 0 &&
            _time - _redTagInfusionAt >= RedTagInfusionEffectSeconds;

        private double RedTagLateFluidEffect
        {
            get
            {
                if (!FluidSensitive || (_seed & 4) == 0 || _redTagInfusionAt < 0 || _redTagVolumeDelivered < 3) return 0;
                double elapsed = _time - _redTagInfusionAt - (49 + (uint)(_seed >> 3) % 4);
                return elapsed < 0 ? 0 : Clamp(1 - (elapsed - 6) / 18,0,1) * (_redTagVolumeDelivered / 8);
            }
        }

        // The two observed responses peak on different clocks. A pressure reading retains
        // the value acquired before the infusion until the player measures again.
        private double RedTagVolumeEffect
        {
            get
            {
                if (_redTagInfusionAt < 0 || _redTagVolumeDelivered <= 0) return 0;
                double elapsed = _time - _redTagInfusionAt;
                return Clamp(_redTagVolumeDelivered / 8,0,1) * Clamp(elapsed / 10,0,1) *
                    Clamp((RedTagInfusionEffectSeconds - elapsed) / 25,0,1);
            }
        }

        private void RedTagPressure(out double systolic,out double diastolic)
        {
            double treatment = _packGiven ? Clamp((_time - _responseAt) / 26,0,1) : 0;
            double woundLoss = DressingsRemaining > 0 ? 5 : 0;
            double support = RedTagVolumeEffect;
            systolic = RedTagBaseSystolic - woundLoss - Math.Min(RedTagMaximumIllnessDrop,.14 * _deathProgress) + 6 * treatment + 23 * support;
            diastolic = 58 - .6 * woundLoss - Math.Min(8,.08 * _deathProgress) + 5 * treatment + 14 * support;
        }

        private void AdvanceRedTagBreathing()
        {
            if (_redTagBaseline.HasValue && !RedTagObservationMatches()) _redTagBaseline = null;
            if (_pumpEnd > 0 && CriticalDevice(CriticalGear.Pump))
                _redTagVolumeDelivered = Clamp(_redTagVolumeDelivered + Step,0,8);
            if (!FluidSensitive || _redTagInfusionAt < 0) return;
            double effect = RedTagVolumeEffect;
            double lateEffect = RedTagLateFluidEffect;
            if (effect <= 0 && lateEffect <= 0) return;
            // Some patients recover from the first dip, then develop another oxygenation drop as fluid redistributes.
            // Maintaining machine support limits the second fall; the observation follows measured recovery.
            double burden = Math.Max((_ventRunning ? 10 : 23) * effect, (_ventRunning ? 18 : 30) * lateEffect);
            double ceiling = (_ventRunning ? 97 : 96) - burden;
            if (_oxygen > ceiling)
            {
                _oxygen = Math.Max(ceiling,_oxygen - 3.4 * Step);
                _redTagOxygenLimited = true;
                if (_oxygen < 89) _redTagBreathingDeclined = true;
            }
        }

        private string RedTagBreathingAlert
        {
            get
            {
                if (!RedTagVisit || !_redTagBreathingDeclined || _oxygen >= 90 ||
                    !_monitorChannelPowered || !OpticalReliable || !BreathReachesPatient) return null;
                if (RedTagLateFluidEffect > 0) return "Oxygen is falling again after the initial recovery.";
                return RedTagVolumeEffect > 0 ? "Oxygen is falling after the infusion. The chest is still moving." : null;
            }
        }

        private string RedTagBreathingFinding(BodyPart site)
        {
            if (!RedTagVisit || !_redTagBreathingDeclined || site != BodyPart.Chest) return null;
            if (!BreathReachesPatient || !RedTagObservationReady)
                return "Chest rise and oxygen still need reassessment after the infusion.";
            return _ventRunning ? "The chest rises with the ventilator. Oxygen has recovered." :
                "Both sides of the chest rise evenly.";
        }

        private bool RedTagObservationMatches() => _redTagBaseline is { } baseline &&
            _monitorChannelPowered && OpticalReliable && _view.OximeterSite == baseline.Probe &&
            _pulseSignalSince == baseline.PulseSignalSince && _ventStarted == baseline.VentilatorSince &&
            BreathReachesPatient == baseline.ChestRise && _view.AirwaySupported == baseline.Bag &&
            DressingsRemaining == baseline.OpenDressings && _packGiven == baseline.Antimicrobial;

        private void StartRedTagInfusion(int doseRecord)
        {
            if (!RedTagObservationMatches() || _time - _redTagBaseline.Value.At > RedTagBaselineLifetime ||
                _view.Systolic.Validity != MeasurementValidity.Reliable)
                _redTagBaseline = null;
            _redTagInfusionAt = _time;
            _redTagDoseRecord = doseRecord;
        }

        private void RecordRedTagCuff(BodyPart site)
        {
            var oxygen = _view.OxygenSaturation;
            if (!FluidSensitive || _redTagTradeoffRecorded || !_monitorChannelPowered || !OpticalReliable ||
                oxygen.Validity != MeasurementValidity.Reliable || _time - oxygen.LastUpdated > .55 ||
                site is not (BodyPart.LeftUpperArm or BodyPart.RightUpperArm)) return;

            double pressure = _view.Systolic.Value;
            if (_redTagInfusionAt < 0)
            {
                _redTagBaseline = (_time,pressure,oxygen.Value,site,_view.OximeterSite,_pulseSignalSince,
                    _ventStarted,BreathReachesPatient,_view.AirwaySupported,DressingsRemaining,_packGiven);
                return;
            }
            if (_redTagDoseRecord <= 0 || !_redTagOxygenLimited || RedTagVolumeEffect * 23 < RedTagMinimumPressureRise ||
                !RedTagObservationMatches() || _redTagBaseline.Value.Cuff != site ||
                oxygen.LastUpdated <= _redTagInfusionAt) return;

            double pressureRise = pressure - _redTagBaseline.Value.Pressure;
            double oxygenFall = _redTagBaseline.Value.Oxygen - oxygen.Value;
            if (pressureRise >= RedTagMinimumPressureRise && oxygenFall >= RedTagMinimumOxygenFall)
            {
                _redTagTradeoffRecorded = true;
                _redTagBaseline = null;
                CareJournal.RecordRedTagTradeoff(_time,site,pressureRise,oxygenFall,_redTagDoseRecord);
            }
        }

        private string RedTagLocalCareIssue()
        {
            if (_criticalExam < 0) return "Examine the right forearm under the sleeve.";
            if (DressingsRemaining > 0) return "Control the bleeding before handover.";
            if (!BreathReachesPatient) return "Establish machine breaths and check chest rise.";
            return WorkingDiagnosis == null ? "Select a working diagnosis for handover." : "";
        }

        private bool RedTagObservationReady => !_hypoxicBradycardia && _rhythm == ElectricalRhythm.Sinus && _oxygen >= 90;

        private string RedTagTransferIssue()
        {
            if (!CrewBooked) return "Call the Medbay crew.";
            return CriticalCrewSeconds > 0 ? "The Medbay crew is on its way." : "";
        }

        private bool CompleteRedTagHandover()
        {
            _view.Stage = ClinicStage.HandedOver;
            _view.CprActive = false;
            ActiveProcedure = null;
            _completeProcedure = null;
            ResetDefibrillator();
            SetReviewedSatisfaction(87,SatisfactionReason.SupportedWardTransfer);
            _view.FeeCredits = 150;
            _view.SettlementNote = "The ward team took over breathing support and the wound.";
            CommitDisposition(VisitDisposition.Transfer);
            Emit(ClinicEventKind.Disposition,_view.SettlementNote);
            return Accept(_view.SettlementNote);
        }
    }
}
