using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum MonitorAlarmChannel { Ecg, Oxygen, Arterial, Capnography, Power, Patient, Count }
    internal enum MonitorAlarmLevel { None, Status, Technical, Warning, Urgent }

    internal readonly struct MonitorAlarm
    {
        internal readonly MonitorAlarmLevel Level;
        internal readonly string Message;

        internal MonitorAlarm(MonitorAlarmLevel level, string message)
        { Level = level; Message = message; }

        internal bool Matches(MonitorAlarm other) => Level == other.Level && Message == other.Message;
    }

    public sealed partial class ClinicSession
    {
        private readonly AlarmQualification[] _monitorAlarms = new AlarmQualification[(int)MonitorAlarmChannel.Count];
        private bool _monitoredEcg, _monitoredOxygen, _monitoredArterial, _monitoredCapnography;
        private double _alarmCapSample = -1, _alarmCapInterval = BreathPeriod;
        private MonitorAlarm _sampledCapAlarm, _pendingCapAlarm;
        private static readonly string[] MonitorNoticeLabels =
        {
            "Monitor power lost", "ECG leads off", "ECG leads unstable", "Check ECG rhythm", "Heart rate low", "Heart rate high",
            "SpO₂ probe off", "SpO₂ signal weak", "SpO₂ low", "ABP line disconnected", "ABP pulse not detected",
            "Arterial pressure low", "Arterial pressure high", "CO₂ line disconnected", "Exhaled CO₂ low", "Exhaled CO₂ high", "No breath detected",
            "Patient needs assessment"
        };

        internal static bool IsArchivedMonitorNotice(double value,double level) =>
            value >= 0 && value < MonitorNoticeLabels.Length && value == Math.Truncate(value) &&
            level >= (int)MonitorAlarmLevel.Technical && level <= (int)MonitorAlarmLevel.Urgent && level == Math.Truncate(level);

        internal static string ArchivedMonitorNotice(int value) => MonitorNoticeLabels[value];

        internal MonitorAlarm ObservePatientAlarm(bool patientThreat)
        {
            ref AlarmQualification state = ref _monitorAlarms[(int)MonitorAlarmChannel.Patient];
            state.Observe(patientThreat && !IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission ?
                new MonitorAlarm(MonitorAlarmLevel.Urgent, "Patient needs assessment") : default,_time,0);
            return state.Current;
        }

        internal void RecordAudibleAlarm(MonitorAlarmChannel channel, MonitorAlarm alarm)
        {
            if (_recoveryMonitor || Manikin) return;
            ref AlarmQualification state = ref _monitorAlarms[(int)channel];
            if (state.AudibleRecorded || !alarm.Matches(state.Current)) return;
            int reason = Array.IndexOf(MonitorNoticeLabels,alarm.Message);
            if (IsArchivedMonitorNotice(reason,(int)alarm.Level))
                state.AudibleRecorded = CareJournal.Add(CareRecordKind.AudibleAlarm,_time,value:reason,
                    secondaryValue:(int)alarm.Level) > 0;
        }

        private struct AlarmQualification
        {
            internal MonitorAlarm Current;
            internal bool AudibleRecorded;
            private MonitorAlarm _candidate;
            private double _candidateSince;

            internal void Observe(MonitorAlarm proposed, double time, double dwell)
            {
                if (!proposed.Matches(_candidate)) { _candidate = proposed; _candidateSince = time; }
                // Losing the data source clears its clinical alarm immediately.
                if (!proposed.Matches(Current) &&
                    (proposed.Level <= MonitorAlarmLevel.Technical || time - _candidateSince + 1e-9 >= dwell))
                {
                    Current = proposed;
                    AudibleRecorded = false;
                }
            }
        }

        internal MonitorAlarm GetMonitorAlarm(MonitorAlarmChannel channel) => _monitorAlarms[(int)channel].Current;

        private void QualifyAlarm(MonitorAlarmChannel channel, MonitorAlarm alarm, double dwell = 0)
        {
            ref AlarmQualification state = ref _monitorAlarms[(int)channel];
            var previous = state.Current;
            state.Observe(alarm,_time,dwell);
            var current = state.Current;
            if (current.Level < MonitorAlarmLevel.Technical || current.Matches(previous) || _recoveryMonitor || Manikin) return;
            int reason = Array.IndexOf(MonitorNoticeLabels,current.Message);
            if (reason>=0)
                CareJournal.Add(CareRecordKind.MonitorNotice,_time,value:reason,secondaryValue:(int)current.Level);
        }

        private void UpdateMonitorAlarms()
        {
            if (_view.Stage == ClinicStage.AwaitingAdmission || IsTerminal)
            {
                Array.Clear(_monitorAlarms, 0, _monitorAlarms.Length);
                return;
            }
            _monitoredEcg |= _view.EcgConnected;
            _monitoredOxygen |= _view.OximeterConnected;
            _monitoredArterial |= _arterialConnected;
            _monitoredCapnography |= CapnographyConnected;
            bool powered = _monitorChannelPowered;
            QualifyAlarm(MonitorAlarmChannel.Power, !powered && (_monitoredEcg || _monitoredOxygen || _monitoredArterial || _monitoredCapnography) ?
                new MonitorAlarm(MonitorAlarmLevel.Urgent, "Monitor power lost") : default);

            var ecg = powered ? ObserveEcgAlarm() : default;
            var oxygen = powered ? ObserveOxygenAlarm() : default;
            var arterial = powered ? ObserveArterialAlarm() : default;
            QualifyAlarm(MonitorAlarmChannel.Ecg, ecg, ecg.Level == MonitorAlarmLevel.Urgent ? 1.25 : 2.5);
            QualifyAlarm(MonitorAlarmChannel.Oxygen, oxygen, 2.5);
            QualifyAlarm(MonitorAlarmChannel.Arterial, arterial, arterial.Level == MonitorAlarmLevel.Urgent ? 1.5 : 2.5);
            QualifyAlarm(MonitorAlarmChannel.Capnography, ObserveCapnographyAlarm());
        }

        private MonitorAlarm ObserveEcgAlarm()
        {
            if (!_view.EcgConnected) return ConnectionAlarm(_monitoredEcg, "ECG leads off");
            if (!_ecgGood) return new MonitorAlarm(MonitorAlarmLevel.Technical, "ECG leads unstable");
            if (ShockArtifact) return new MonitorAlarm(MonitorAlarmLevel.Status, "ECG amplifier recovering");
            if (MechanicalCpr) return new MonitorAlarm(MonitorAlarmLevel.Status, "Compression artifact");
            if (_rhythm == ElectricalRhythm.VentricularFibrillation || _rhythm == ElectricalRhythm.VT || _rhythm == ElectricalRhythm.Asystole)
                return new MonitorAlarm(MonitorAlarmLevel.Urgent, "Check ECG rhythm");
            var rate = _view.HeartRate;
            if (rate.Validity != MeasurementValidity.Reliable) return default;
            return RangeAlarm(MonitorAlarmChannel.Ecg, rate.Value, 30, 45, 145, 180, 4,
                "Heart rate low", "Heart rate high");
        }

        private MonitorAlarm ObserveOxygenAlarm()
        {
            if (!_view.OximeterConnected) return ConnectionAlarm(_monitoredOxygen, "SpO₂ probe off");
            if (!_oxGood) return new MonitorAlarm(MonitorAlarmLevel.Technical, "SpO₂ signal weak");
            var saturation = _view.OxygenSaturation;
            if (!(OpticalReliable || CompressionOximetry) || double.IsNaN(saturation.Value))
                return new MonitorAlarm(MonitorAlarmLevel.Status, "SpO₂ awaiting pulse signal");
            return RangeAlarm(MonitorAlarmChannel.Oxygen, saturation.Value, 86, 92, double.PositiveInfinity,
                double.PositiveInfinity, 2, "SpO₂ low", null);
        }

        private MonitorAlarm ObserveArterialAlarm()
        {
            if (!_arterialConnected)
            {
                if (_machine == CriticalAction.Arterial && _machineEnd > _time)
                    return new MonitorAlarm(MonitorAlarmLevel.Status, "ABP zeroing");
                return _monitoredArterial ? new MonitorAlarm(MonitorAlarmLevel.Technical, "ABP line disconnected") : default;
            }
            if (MechanicalCpr) return new MonitorAlarm(MonitorAlarmLevel.Status, "Compression artifact");
            double systolic = ArtSystolic;
            if (double.IsNaN(systolic)) return new MonitorAlarm(MonitorAlarmLevel.Urgent, "ABP pulse not detected");
            return RangeAlarm(MonitorAlarmChannel.Arterial, systolic, 70, 90, 170, 205, 5,
                "Arterial pressure low", "Arterial pressure high");
        }

        private MonitorAlarm ObserveCapnographyAlarm()
        {
            if (!CapnographyConnected || _lastExhalation < 0)
            {
                _sampledCapAlarm = _pendingCapAlarm = default;
                _alarmCapSample = -1;
                _alarmCapInterval = BreathPeriod;
                if (!_monitorChannelPowered || !IsEquipmentEligible) return default;
                if (!_capnographyLineAttached) return _ventRunning ?
                    new MonitorAlarm(MonitorAlarmLevel.Technical, "CO₂ line disconnected") : default;
                if (_capnographyConnectedAt < 0) _capnographyConnectedAt = _time;
                if (_time - _capnographyConnectedAt > 2 * CapnographyPeriod + .20)
                    return new MonitorAlarm(MonitorAlarmLevel.Urgent, "No breath detected");
                return new MonitorAlarm(MonitorAlarmLevel.Status, "Awaiting CO₂ sample");
            }
            if (_lastExhalation != _alarmCapSample)
            {
                double previousSample = _alarmCapSample;
                _alarmCapSample = _lastExhalation;
                double interval = _alarmCapSample - previousSample;
                // A leak can produce an observed exhalation every other cycle.
                // Use an eligible normal interval, never treat that doubled gap as a new cadence.
                double expected = CapnographyPeriod;
                if (previousSample >= 0 && interval >= .75 * expected && interval <= 1.25 * expected)
                    _alarmCapInterval = interval;
                else if (!_ventRunning) _alarmCapInterval = expected;
                var observed = RangeAlarm(MonitorAlarmChannel.Capnography, _measuredCo2, 10, 23, 52, 65, 3,
                    "Exhaled CO₂ low", "Exhaled CO₂ high");
                if (observed.Level == MonitorAlarmLevel.None || observed.Matches(_pendingCapAlarm)) _sampledCapAlarm = observed;
                _pendingCapAlarm = observed;
            }
            if (_time - _alarmCapSample > 2 * _alarmCapInterval + .20)
                return new MonitorAlarm(MonitorAlarmLevel.Urgent, "No breath detected");
            return FreshExhalation ? _sampledCapAlarm : default;
        }

        private static MonitorAlarm ConnectionAlarm(bool previouslyConnected, string message)
            => new MonitorAlarm(previouslyConnected ? MonitorAlarmLevel.Technical : MonitorAlarmLevel.Status, message);

        private MonitorAlarm RangeAlarm(MonitorAlarmChannel channel, double value, double criticalLow, double warningLow,
            double warningHigh, double criticalHigh, double recoveryBand, string lowMessage, string highMessage)
        {
            MonitorAlarm held = GetMonitorAlarm(channel);
            double lowBand = held.Message == lowMessage ? recoveryBand : 0;
            double highBand = held.Message == highMessage && highMessage != null ? recoveryBand : 0;
            if (value < warningLow + lowBand)
            {
                double urgentBand = held.Level == MonitorAlarmLevel.Urgent ? lowBand : 0;
                return new MonitorAlarm(value < criticalLow + urgentBand ? MonitorAlarmLevel.Urgent : MonitorAlarmLevel.Warning, lowMessage);
            }
            if (value > warningHigh - highBand)
            {
                double urgentBand = held.Level == MonitorAlarmLevel.Urgent ? highBand : 0;
                return new MonitorAlarm(value > criticalHigh - urgentBand ? MonitorAlarmLevel.Urgent : MonitorAlarmLevel.Warning, highMessage);
            }
            return default;
        }
    }
}
