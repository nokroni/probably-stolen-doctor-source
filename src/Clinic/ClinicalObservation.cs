using System;

namespace ProbablyStolenDoctor.Clinic
{
    [Flags]
    internal enum ObservationSymptoms
    {
        None = 0, Pulseless = 1, VentricularRhythm = 2, AtrialFibrillation = 4,
        HypoxicBradycardia = 8, BreathingLost = 16, ChestPressure = 32, NewBleeding = 64,
        SupraventricularTachycardia = 128, MedicationReaction = 256
    }

    internal struct StabilityObservation
    {
        internal const double SamplePeriod = .25;
        internal const double RecoveryFloor = 84;
        private const double VitalsDwell = 1.5, StableDwell = 2;
        private double _bestOxygen, _bestPressure, _lastOxygen, _lastPressure;
        private double _worseSince, _stableSince, _restart;
        private ObservationSymptoms _lastSymptoms, _unresolved;

        internal bool Tracking { get; private set; }
        internal bool Interrupted { get; private set; }
        internal double InterruptedAt { get; private set; }
        internal bool HasRestarted { get; private set; }

        // The authored start remains useful to other care systems and to scoring.
        internal double Elapsed(double now, double authoredStart) => Interrupted ? 0 :
            Math.Max(0, now - (HasRestarted ? Math.Max(_restart, authoredStart) : authoredStart));

        internal void Sample(double now, bool watching, double oxygen, double pressure, ObservationSymptoms symptoms,
            double pressureRecoveryFloor = RecoveryFloor)
        {
            if (!Tracking)
            {
                if (!watching) return;
                Tracking = true;
                _bestOxygen = _lastOxygen = oxygen;
                _bestPressure = _lastPressure = pressure;
                _lastSymptoms = symptoms;
                _worseSince = _stableSince = -1;
                return;
            }

            ObservationSymptoms newSymptoms = symptoms & ~_lastSymptoms;
            bool worse = oxygen < 92 && _bestOxygen - oxygen >= 6 ||
                pressure < 96 && _bestPressure - pressure >= 12 ||
                oxygen < RecoveryFloor && _bestOxygen >= RecoveryFloor ||
                pressure < RecoveryFloor && _bestPressure >= RecoveryFloor;
            _worseSince = worse ? (_worseSince < 0 ? now : _worseSince) : -1;
            if (!Interrupted && (newSymptoms != ObservationSymptoms.None ||
                _worseSince >= 0 && now - _worseSince >= VitalsDwell))
            {
                Interrupted = true;
                InterruptedAt = now;
                _stableSince = -1;
            }

            if (Interrupted)
            {
                _unresolved = (_unresolved | newSymptoms) & symptoms;
                bool falling = oxygen < _lastOxygen - .05 || pressure < _lastPressure - .075;
                bool stabilized = watching && _unresolved == ObservationSymptoms.None &&
                    (symptoms & ObservationSymptoms.Pulseless) == 0 && oxygen >= RecoveryFloor && pressure >= pressureRecoveryFloor && !falling;
                _stableSince = stabilized ? (_stableSince < 0 ? now : _stableSince) : -1;
                if (_stableSince >= 0 && now - _stableSince >= StableDwell)
                {
                    Interrupted = false;
                    HasRestarted = true;
                    _restart = now;
                    _bestOxygen = oxygen;
                    _bestPressure = pressure;
                    _worseSince = -1;
                }
            }
            else
            {
                _bestOxygen = Math.Max(_bestOxygen, oxygen);
                _bestPressure = Math.Max(_bestPressure, pressure);
            }

            _lastOxygen = oxygen;
            _lastPressure = pressure;
            _lastSymptoms = symptoms;
        }
    }

    public sealed partial class ClinicSession
    {
        internal const string ObservationPaused = "Observation paused. Recheck the patient.";
        private StabilityObservation _stabilityObservation;
        private double _nextObservationSample;
        private double _localTransferObservationAt = -1;
        private int _lastObservationDressings;
        private bool _observationRebleeding;

        internal bool ObservationInterrupted => _stabilityObservation.Interrupted;

        internal double DispositionObservationRemaining
        {
            get
            {
                if (IsCriticalReferral || IsMedicalReferral || StoryLimb || !UsesLimbHandover)
                    return RemainingObservation;
                return _recoveryStarted < 0 || ObservationInterrupted ? double.NaN :
                    Math.Max(0, LimbObservationDuration - StableObservationElapsed(_recoveryStarted));
            }
        }

        private double StableObservationElapsed(double start) => _stabilityObservation.Elapsed(_time, start);

        private double ObservationStartedAt
        {
            get
            {
                if (AbdominalVisit && UrgentComplaintVisit) return Math.Max(_recoveryStarted, _examAt);
                if (StoryVascular || !IsCriticalReferral) return Math.Max(_recoveryStarted, _reperfusedAt);
                if (UsesLocalTransferObservation)
                    return _localTransferObservationAt >= 0 ? _localTransferObservationAt :
                        OneRideVisit && _rideRoute == RideRoute.ApprovedShuttle ? _criticalCrew : -1;
                if (IsNativeMedicineChart) return Math.Max(_nativeHistoryAt, _criticalStable);
                return Math.Max(_criticalStable, _reperfusedAt);
            }
        }

        private void AdvanceStabilityObservation()
        {
            if (Manikin || ChaseDispatch || _recoveryMonitor || IsTerminal || _time + 1e-9 < _nextObservationSample) return;
            _nextObservationSample = _time + StabilityObservation.SamplePeriod;
            if (UsesLocalTransferObservation && _localTransferObservationAt < 0 && LocalCareBeforeTransferIssue().Length == 0 &&
                (!RedTagVisit || RedTagObservationReady))
                _localTransferObservationAt = _time;
            double start = ObservationStartedAt;
            if (start >= 0 && DressingsRemaining > _lastObservationDressings && _time - start > StabilityObservation.SamplePeriod)
                _observationRebleeding = true;
            if (DressingsRemaining == 0) _observationRebleeding = false;
            _lastObservationDressings = DressingsRemaining;
            if (start < 0 && !_stabilityObservation.Tracking) return;

            ObservationSymptoms symptoms = ObservationSymptoms.None;
            if (!_hasPulse) symptoms |= ObservationSymptoms.Pulseless;
            if (_rhythm == ElectricalRhythm.VT || _rhythm == ElectricalRhythm.VentricularFibrillation ||
                _rhythm == ElectricalRhythm.Asystole) symptoms |= ObservationSymptoms.VentricularRhythm;
            if (_rhythm == ElectricalRhythm.AF) symptoms |= ObservationSymptoms.AtrialFibrillation;
            if (_rhythm == ElectricalRhythm.SVT) symptoms |= ObservationSymptoms.SupraventricularTachycardia;
            if (_hypoxicBradycardia) symptoms |= ObservationSymptoms.HypoxicBradycardia;
            if (IsCriticalReferral ? !BreathReachesPatient : !BreathingUnaided && !_view.AirwaySupported && !_ventRunning)
                symptoms |= ObservationSymptoms.BreathingLost;
            if (RideSymptomsUnsettled) symptoms |= ObservationSymptoms.ChestPressure;
            if (_observationRebleeding) symptoms |= ObservationSymptoms.NewBleeding;
            if (AdverseMedicationUnsettled) symptoms |= ObservationSymptoms.MedicationReaction;

            PatientPressure(out double pressure, out _);
            // An optional Red Tag infusion can peak above the patient's supported transfer
            // baseline. Its fall still interrupts observation, and the stable underlying
            // plateau can support a fresh watch once the transient effect has fully worn off.
            if (RedTagVolumeHasWornOff)
                _stabilityObservation.Sample(_time, start >= 0 && RedTagObservationReady && DressingsRemaining == 0 && BreathReachesPatient,
                    _oxygen, pressure, symptoms,
                    RedTagBaseSystolic - RedTagMaximumIllnessDrop);
            else
            {
                // An arrived crew can continue support at a lower stable pressure in these two courses.
                // The same trend and symptom checks still interrupt the watch when the patient worsens.
                double pressureFloor = OneNameSupportedCrewWatch ? OneNameVentTransportPressure :
                    WorkOrderSupportedCrewWatch ? WorkOrderBleedingTransportPressure : StabilityObservation.RecoveryFloor;
                _stabilityObservation.Sample(_time, start >= 0, _oxygen, pressure, symptoms, pressureFloor);
            }
        }

        private string ObservationDispositionIssue()
        {
            if (ObservationInterrupted) return ObservationPaused;
            if (RedTagVisit && !RedTagObservationReady) return "Observe breathing until oxygen recovers.";
            if (UsesLocalTransferObservation)
                return _localTransferObservationAt >= 0 && StableObservationElapsed(_localTransferObservationAt) >= RequiredObservation ?
                    "" : "Observe the patient a little longer.";
            double start = ObservationStartedAt;
            if (!_stabilityObservation.HasRestarted || start < 0) return "";
            double seconds = ObservationTime;
            if (CoronaryReperfused) seconds = Math.Max(seconds, CoronaryArrest ? 35 : 24);
            else if (StoryVascular) seconds = _storyAdjunct ? 45 : 75;
            else if (QuietPurchaseVisit) seconds = _nativePainAt >= 0 ? 8 : 12;
            else if (DependenceFollowup) seconds = _synaprestGiven ? 8 : 15;
            else if (StimulantOrGlucose || FirstAidFainting) seconds = 12;
            else if (IsCriticalReferral) seconds = RequiredObservation;
            else if (AbdominalVisit) seconds = AbdominalObservation;
            else if (ChestComplaintVisit) seconds = ChestComplaintObservation;
            else if (_medicalCase == MedicalCase.Headache) seconds = HeadacheObservationSeconds;
            else if (IsMedicalReferral) seconds = _medicalCase == MedicalCase.Infection ? 10 : 8;
            else if (UsesLimbHandover) seconds = LimbObservationDuration;
            else seconds = 35;
            return StableObservationElapsed(start) + 1e-8 < seconds ? "Observe the patient a little longer." : "";
        }

        private string HandoverAfterObservation(string careIssue) => careIssue.Length == 0 ? ObservationDispositionIssue() : careIssue;
    }
}
