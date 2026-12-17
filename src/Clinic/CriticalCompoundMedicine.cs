using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string PressorBridgeKey = "pressor_bridge", RhythmBufferKey = "rhythm_buffer", EpinephrineKey = "epinephrine";
        internal const int CompoundDoseLimit = 2;
        private double _pressorBridgeAt = -1, _rhythmBufferAt = -1;
        private int _pressorBridgeAttempts, _rhythmBufferAttempts;
        private int _bridgeDoseRecord, _bufferDoseRecord;
        private bool _documentedRecurrentRhythm;
        private const double EpinephrinePressureLimit = 90, EpinephrinePressureDwell = 4;
        private const double EpinephrinePulseLifetime = 45;
        private const double EpinephrineDuration = 39;
        private double _epinephrineAt = -1, _epinephrineLowPressureSeconds, _epinephrineLowArterialSeconds;
        private double _epinephrinePulseAt = -1;
        private double _absentArterialPulseAt = -1;
        private double _epinephrineEvidenceChangedAt = -1;
        private bool _epinephrinePulseFelt;
        private int _epinephrineAttempts;
        private bool _resumeEpinephrine, _epinephrineForPressure;

        internal static bool IsCompoundKey(string key) => key == PressorBridgeKey || key == RhythmBufferKey || key == EpinephrineKey;

        private double CompoundWindow(double givenAt,double ramp,double hold,double end)
        {
            if (givenAt < 0) return 0;
            double elapsed = _time - givenAt;
            return Math.Min(Clamp(elapsed/ramp,0,1),Clamp((end-elapsed)/(end-hold),0,1));
        }

        internal double PressorBridgeEffect => CompoundWindow(_pressorBridgeAt,6,27,41);
        internal double RhythmBufferEffect => CompoundWindow(_rhythmBufferAt,7,39,56);
        internal bool ChaseEpinephrineGiven => _epinephrineAt >= 0 || _resumeEpinephrine;
        internal double ChaseEpinephrineEffect => EpinephrineEffect;
        internal double EpinephrineEffect => CompoundWindow(_epinephrineAt,4,24,EpinephrineDuration);
        internal bool EpinephrineLicensed => _licenseTier >= 4 && !Manikin && !_recoveryMonitor && _silva != SilvaEncounter.Farewell;
        internal bool ShowEpinephrineShortcut => EpinephrineLicensed && IsEquipmentEligible &&
            (ObservedArrestForEpinephrine || MeasuredLowEpinephrinePressure);

        private bool FreshEpinephrinePulse => _pulseWork <= 0 && _epinephrinePulseAt >= 0 &&
            _time - _epinephrinePulseAt <= EpinephrinePulseLifetime;
        private bool ObservedArrestForEpinephrine => !_hasPulse && _pulseWork<=0 &&
            (FreshEpinephrinePulse && !_epinephrinePulseFelt || MonitorPulse==false ||
             MechanicalCpr && _arterialConnected && _monitorChannelPowered && _absentArterialPulseAt>=0 &&
             _time-_absentArterialPulseAt<=EpinephrinePulseLifetime);
        private bool EpinephrinePressureSupport => _hasPulse && !MechanicalCpr;
        private bool ReadableEpinephrineArterial => _monitorChannelPowered && _arterialConnected && !double.IsNaN(ArtSystolic);
        private bool FreshEpinephrineCuff => FreshHandoverCuff &&
            _cuffMeasuredAt > Math.Max(_epinephrineEvidenceChangedAt,_circulationRestoredAt);
        private double ObservedEpinephrineSystolic => ReadableEpinephrineArterial ? ArtSystolic :
            FreshEpinephrineCuff ? _view.Systolic.Value : double.NaN;
        private bool MeasuredLowEpinephrinePressure => EpinephrinePressureSupport &&
            _epinephrineLowPressureSeconds >= EpinephrinePressureDwell && CurrentSystolic < EpinephrinePressureLimit &&
            ObservedEpinephrineSystolic < EpinephrinePressureLimit &&
            (!ReadableEpinephrineArterial || _epinephrineLowArterialSeconds >= EpinephrinePressureDwell);

        private void ClearEpinephrineCirculationEvidence()
        {
            _adequateWristPulseAt = -1;
            _epinephrinePulseAt = -1;
            _absentArterialPulseAt = -1;
            _epinephrineEvidenceChangedAt = _time;
            _epinephrineLowPressureSeconds = _epinephrineLowArterialSeconds = 0;
        }

        private void AdvanceEpinephrineCare()
        {
            if (!EpinephrineLicensed || !IsEquipmentEligible) return;
            double pressure = EpinephrinePressureSupport ? CurrentSystolic : double.PositiveInfinity;
            bool lowPressure = pressure < EpinephrinePressureLimit;
            _epinephrineLowPressureSeconds = lowPressure ? _epinephrineLowPressureSeconds + Step : 0;
            _epinephrineLowArterialSeconds = lowPressure && _monitorChannelPowered && _arterialConnected &&
                Math.Round(pressure) < EpinephrinePressureLimit ?
                _epinephrineLowArterialSeconds + Step : 0;
            // Replay a previously committed dose through physiology. The player-facing
            // controls for a new dose still wait for a current bedside observation.
            if (_resumeEpinephrine && (!_hasPulse || lowPressure))
            {
                _resumeEpinephrine = false;
                StartEpinephrineEffect();
            }
        }

        private void StartEpinephrineEffect()
        {
            _epinephrineAt = _time;
            _epinephrineForPressure = _hasPulse;
        }

        private string EpinephrineRepeatIssue()
        {
            if (_epinephrineAttempts >= CompoundDoseLimit)
                return "The bedside has already given as much of this compound as it can.";
            if (_resumeEpinephrine || _epinephrineAt >= 0 && _time - _epinephrineAt < EpinephrineDuration)
                return "The previous epinephrine pack is still active.";
            return null;
        }

        private string EpinephrineIssue()
        {
            if (!EpinephrineLicensed) return "Grade IV license required.";
            if (EpinephrineRepeatIssue() is string repeatIssue) return repeatIssue;
            if (ObservedArrestForEpinephrine || MeasuredLowEpinephrinePressure) return null;
            double observedPressure = ObservedEpinephrineSystolic;
            if (_circulationRestoredAt >= 0 && _synchronizedAt < _circulationRestoredAt)
                return double.IsNaN(observedPressure) ? "Take a fresh pressure after the pulse returns." :
                    "Pressure needs to stay low after the pulse returns.";
            if (double.IsNaN(observedPressure)) return _hasPulse && (FreshEpinephrinePulse || MonitorPulse==true || _synchronizedAt >= 0) ?
                BloodPressureCue : "Check the wrist for a pulse.";
            return observedPressure < EpinephrinePressureLimit && EpinephrinePressureSupport ?
                "Watch for sustained low blood pressure." : "Save epinephrine for severe circulatory failure.";
        }

        private bool TryEpinephrine(BodyPart site, Func<string,DoseResult> administer)
        {
            var result = administer?.Invoke(EpinephrineKey) ?? DoseResult.Unavailable;
            if (result == DoseResult.Unavailable) return Reject("No eligible stock is reserved.");
            _epinephrineAttempts++;
            ShowSpentDose(EpinephrineKey,site,result,DoseDelivery.OpenPack);
            CareJournal.Add(CareRecordKind.CompoundDose,_time,site,value:2,
                secondaryValue:result == DoseResult.Responded ? 1 : 0);
            if (result == DoseResult.NoResponse) return Accept("No response. Reassess before using another compound.");
            StartEpinephrineEffect();
            return Accept(_hasPulse ? "Epinephrine given. Watch the pressure and recheck circulation." :
                "Epinephrine given. Keep compressions going and recheck circulation.");
        }

        internal void RestoreEpinephrine(Func<string,DoseResult> saved, int committedAttempts)
        {
            if (!EpinephrineLicensed || saved == null) return;
            var response = saved(EpinephrineKey);
            _epinephrineAttempts = Math.Max(_epinephrineAttempts,Math.Min(CompoundDoseLimit,
                Math.Max(committedAttempts,response != DoseResult.Unavailable ? 1 : 0)));
            if (response == DoseResult.Responded && !ChaseEpinephrineGiven) _resumeEpinephrine = true;
        }

        internal void NoteRecurrentRhythmEvidence() { _documentedRecurrentRhythm = true; }

        private string CompoundIssue(CriticalAction action)
        {
            bool pressure = action == CriticalAction.GivePressorBridge;
            if (_licenseTier < (pressure ? 3 : 4)) return pressure ? "Grade III license required." : "Grade IV license required.";
            if ((pressure ? _pressorBridgeAttempts : _rhythmBufferAttempts) >= CompoundDoseLimit ||
                (pressure ? _pressorBridgeAt : _rhythmBufferAt) >= 0)
                return "The bedside has already given as much of this compound as it can.";
            if (!_hasPulse) return "Restore circulation first.";
            if (!RecentPressure) return CirculationPackPressureNeeded;
            if (pressure)
                return ObservedSystolic < 94 ? null : CirculationPackPressureAdequate;
            if (!MonitorReadable) return "Connect ECG first.";
            if (!ChaseDispatch || !_documentedRecurrentRhythm) return "Review the recorded rhythm episodes first.";
            return null;
        }

        private bool TryCompound(CriticalAction action,BodyPart site,Func<string,DoseResult> administer)
        {
            string key = StockFor(action);
            var result = administer == null ? DoseResult.Unavailable : administer(key);
            if (result == DoseResult.Unavailable) return Reject("No eligible stock is reserved.");
            ShowSpentDose(key,site,result,DoseDelivery.OpenPack);
            bool bridge = action == CriticalAction.GivePressorBridge;
            if (bridge) _pressorBridgeAttempts++;
            else _rhythmBufferAttempts++;
            int record = CareJournal.Add(CareRecordKind.CompoundDose,_time,site,value:bridge ? 0 : 1,
                secondaryValue:result == DoseResult.Responded ? 1 : 0);
            if (result == DoseResult.NoResponse) return Accept("No response. Reassess before using another compound.");
            if (bridge) { _pressorBridgeAt = _time; _bridgeDoseRecord = record; }
            else { _rhythmBufferAt = _time; _bufferDoseRecord = record; }
            return Accept(bridge ? "Pressor Bridge given. Recheck the pressure and ECG." :
                "Rhythm Buffer given. Watch the ECG and recheck pressure.");
        }

        private void RestoreCompoundMedicine(Func<string,DoseResult> saved)
        {
            var bridge = saved(PressorBridgeKey);
            var buffer = saved(RhythmBufferKey);
            if (bridge == DoseResult.Responded && _pressorBridgeAt < 0) _pressorBridgeAt = _time;
            if (buffer == DoseResult.Responded && _rhythmBufferAt < 0) _rhythmBufferAt = _time;
            if (bridge == DoseResult.NoResponse) _pressorBridgeAttempts = Math.Max(_pressorBridgeAttempts,1);
            if (buffer == DoseResult.NoResponse) _rhythmBufferAttempts = Math.Max(_rhythmBufferAttempts,1);
            RestoreEpinephrine(saved,0);
        }

        private void RecordCompoundPressure(BodyPart site,double bridgePressure,double bufferPressure)
        {
            if (_bridgeDoseRecord > 0 && bridgePressure >= 3)
                CareJournal.Add(CareRecordKind.BridgePressure,_time,site,MeasurementValidity.Reliable,
                    Math.Round(bridgePressure),_bridgeDoseRecord);
            if (_bufferDoseRecord > 0 && bufferPressure <= -3)
                CareJournal.Add(CareRecordKind.BufferPressure,_time,site,MeasurementValidity.Reliable,
                    Math.Round(bufferPressure),_bufferDoseRecord);
        }

        private void ApplyCompoundPressure(ref double systolic,ref double diastolic,out double bridgePressure,out double bufferPressure)
        {
            double bridge = PressorBridgeEffect;
            bridgePressure = Math.Min(17,Math.Max(0,103-systolic))*bridge;
            bufferPressure = 0;
            if (bridge > 0)
            {
                systolic += bridgePressure;
                diastolic += Math.Min(10,Math.Max(0,66-diastolic))*bridge;
            }
            double buffer = RhythmBufferEffect;
            if (buffer > 0 && ChaseDispatch)
            {
                bufferPressure = -9*buffer;
                systolic += bufferPressure;
                diastolic -= 5*buffer;
            }
        }
    }
}
