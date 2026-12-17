using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum FindingStatus { Blocking, FollowUp, Corrected }

    internal readonly struct BedsideFinding
    {
        internal readonly CaseSymptom Kind;
        internal readonly FindingStatus Status;
        internal readonly double ChangedAt;
        internal BedsideFinding(CaseSymptom kind,FindingStatus status,double changedAt)
        { Kind=kind; Status=status; ChangedAt=changedAt; }
    }

    public sealed partial class ClinicSession
    {
        private static readonly CaseSymptom[] FindingKinds = (CaseSymptom[])Enum.GetValues(typeof(CaseSymptom));
        private const CaseSymptom UrgentRhythms = CaseSymptom.VF | CaseSymptom.VT | CaseSymptom.Asystole | CaseSymptom.PEA;
        private const CaseSymptom InjuryFindings = CaseSymptom.Bleeding | CaseSymptom.Fracture | CaseSymptom.Dislocation;
        private readonly List<BedsideFinding> _bedsideFindings = new List<BedsideFinding>();
        private readonly CaseSymptom[] _observedInjuries = new CaseSymptom[(int)BodyPart.LeftFoot + 1];
        private CaseSymptom _knownFindings, _examFindings;
        private bool _breathingChecked, _internalBloodSeen;
        private double _findingWristAt = -1, _findingGlucoseAt = -1, _findingCuffAt = -1;
        private double _seenPressorAt = -1, _seenSedativeAt = -1, _seenPressureInjuryAt = -1;
        internal IReadOnlyList<BedsideFinding> BedsideFindings => _bedsideFindings;

        private void ObserveBedsideExam(BodyPart site, PartInjury injury)
        {
            if (site == BodyPart.Chest)
            {
                var signs = CurrentSigns();
                _breathingChecked = true;
                _examFindings |= signs & (CaseSymptom.ChestPressure | CaseSymptom.ChestDiscomfort |
                    CaseSymptom.Dyspnea | CaseSymptom.NoSpontaneousBreathing);
                if (MonitorReadable && _monitorChannelPowered && !MechanicalCpr && !ShockArtifact)
                    _examFindings |= signs & CaseSymptom.HypoxicBradycardia;
                _seenSedativeAt = SedativeReactionUnsettled ? _extraSedativeAt : -1;
            }
            if (site == BodyPart.Abdomen) _examFindings |= CurrentSigns() & CaseSymptom.AbdominalPain;
            if (site == BodyPart.Head)
            {
                _examFindings |= CurrentSigns() & CaseSymptom.Headache;
                if (BodyExamAt == _time)
                    _seenPressureInjuryAt = PressureInjuryUnsettled ? _pressureInjuryAt : -1;
            }
            _observedInjuries[(int)site] = ActiveInjuryFindings(injury);
        }

        private static CaseSymptom ActiveInjuryFindings(PartInjury injury)
        {
            var symptoms = CaseSymptom.None;
            if ((injury & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding)
                symptoms |= CaseSymptom.Bleeding;
            if ((injury & (PartInjury.Fracture | PartInjury.Splinted)) == PartInjury.Fracture)
                symptoms |= CaseSymptom.Fracture;
            if ((injury & (PartInjury.Dislocation | PartInjury.Reduced)) == PartInjury.Dislocation)
                symptoms |= CaseSymptom.Dislocation;
            return symptoms;
        }

        private CaseSymptom OngoingObservedInjuries()
        {
            var symptoms = CaseSymptom.None;
            foreach (var site in BodyExamOrder)
            {
                ref var observed = ref _observedInjuries[(int)site];
                if (observed == CaseSymptom.None) continue;
                observed &= ActiveInjuryFindings(InjuryAt(site));
                symptoms |= observed;
            }
            return symptoms;
        }

        private bool ActiveInternalBleeding => !_repaired && (GuidingAbdominalBlood || ChestTrauma && PleuralBlood);
        private bool InternalBloodBlocksHandover => !SecondWorkOrderVisit && !EcmoChestTakeoverReady &&
            (EcmoChestReferral || CriticalHas(Care.Blood) && !_transfused ||
             CriticalHas(Care.Repair | Care.ChestRepair) && (_criticalIndex == CriticalCatalog.Count || !CrewBooked));

        private void UpdateBedsideFindings(CaseSymptom rhythm,CaseSymptom signs)
        {
            bool rhythmReadable = MonitorReadable && _monitorChannelPowered && !MechanicalCpr && !ShockArtifact;
            var oxygen = _view.OxygenSaturation;
            bool reliableOxygen = oxygen.Validity == MeasurementValidity.Reliable && !double.IsNaN(oxygen.Value);
            bool measuredDesaturation = reliableOxygen && oxygen.Value < 90;
            bool checkedBreathing = _breathingChecked;
            _breathingChecked = false;
            var injuries = OngoingObservedInjuries();
            bool activeConfirmedInternalBlood = _internalBloodSeen && ActiveInternalBleeding;
            bool observedExternalBleed = (injuries & CaseSymptom.Bleeding) != 0;
            bool newBleeding=BleedAlert && BleedPhase!=BleedStep.Examine;
            if (newBleeding || activeConfirmedInternalBlood) injuries |= CaseSymptom.Bleeding;
            var discovered = (_examFindings & signs) | injuries;
            _examFindings = CaseSymptom.None;
            if (rhythmReadable || _lastPrint >= 0 && _time - _lastPrint < Step * 2)
                discovered |= rhythm;
            bool newWrist = _epinephrinePulseAt > _findingWristAt;
            bool? pulse=MonitorPulse;
            if (newWrist)
            {
                _findingWristAt = _epinephrinePulseAt;
                pulse=_epinephrinePulseFelt;
            }
            if (pulse==false) discovered |= CaseSymptom.NoPulse;
            if (measuredDesaturation)
            {
                discovered |= signs & CaseSymptom.Dyspnea;
                if (rhythmReadable) discovered |= signs & CaseSymptom.HypoxicBradycardia;
            }
            if (_cuffMeasuredAt > _findingCuffAt && _view.Systolic.Validity == MeasurementValidity.Reliable)
            {
                _findingCuffAt = _cuffMeasuredAt;
                _seenPressorAt = PressorReactionUnsettled && _cuffMeasuredAt > _extraPressorAt ? _extraPressorAt : -1;
            }
            bool observedReaction = PressorReactionUnsettled && _seenPressorAt == _extraPressorAt ||
                SedativeReactionUnsettled && _seenSedativeAt == _extraSedativeAt ||
                _seenPressureInjuryAt >= 0 && _seenPressureInjuryAt == _pressureInjuryAt &&
                    (PressureInjuryUnsettled || NeedsPressureInjuryExam);
            if (observedReaction) discovered |= CaseSymptom.MedicationReaction;
            double glucoseAt = Math.Max(_glucoseAt,_glucoseTime);
            bool newGlucose = glucoseAt > _findingGlucoseAt && !double.IsNaN(MeasuredGlucose);
            if (newGlucose)
            {
                _findingGlucoseAt = glucoseAt;
                if (MeasuredGlucose < StableGlucose) discovered |= CaseSymptom.LowGlucose;
            }
            if (_dreamDustFindingAt >= 0) discovered |= signs & CaseSymptom.Hyperthermia;
            // The flags for these diagnoses are set by objective test or study results.
            discovered |= signs & (CaseSymptom.Infarction | CaseSymptom.Stroke | CaseSymptom.PulmonaryEmbolism |
                CaseSymptom.AorticDissection | CaseSymptom.AorticRupture | CaseSymptom.AtrialRapidRate);
            if (!PulmonaryRightHeartFailure || _pulmonaryFailureSeen) discovered |= signs & CaseSymptom.PumpFailure;
            if (_pulmonaryScanRead && RecentPressure)
                discovered |= signs & CaseSymptom.PulmonaryShock;
            if (TamponadeConfirmed) discovered |= CaseSymptom.CardiacTamponade;
            _knownFindings |= discovered;
            if (_knownFindings == CaseSymptom.None) return;

            const CaseSymptom rhythms = UrgentRhythms | CaseSymptom.AF | CaseSymptom.SVT | CaseSymptom.EscapeRhythm |
                CaseSymptom.AtrioVentricularBlock;
            var current = rhythm | (signs & ~(InjuryFindings | CaseSymptom.MedicationReaction)) | injuries;
            var blockers = rhythm & UrgentRhythms;
            blockers |= signs & (CaseSymptom.NoPulse | CaseSymptom.PulmonaryShock);
            if (TamponadeConfirmed && (ChaseDispatch || InfarctComplicationDispositionIssue().Length != 0))
                blockers |= CaseSymptom.CardiacTamponade;
            if (observedReaction)
            {
                current |= CaseSymptom.MedicationReaction;
                blockers |= CaseSymptom.MedicationReaction;
            }
            if (newBleeding && !BleedCanTransfer || observedExternalBleed || activeConfirmedInternalBlood && InternalBloodBlocksHandover)
                blockers |= CaseSymptom.Bleeding;
            if (SplintsRemaining > 0 && (UsesLimbHandover || DetailedTrauma && !MajorLimbLoss))
                blockers |= injuries & CaseSymptom.Fracture;
            if (UsesLimbHandover && _jointNeedsReduction)
                blockers |= injuries & CaseSymptom.Dislocation;
            var breathingSigns = signs & (CaseSymptom.NoSpontaneousBreathing | CaseSymptom.Dyspnea | CaseSymptom.HypoxicBradycardia);
            if (breathingSigns != CaseSymptom.None && !BreathReachesPatient && (_oxygen < 84 || !BreathingUnaided))
            {
                bool crewCanContinueSupport = EcmoChestTakeoverReady ||
                    PumpFailureVisit && EcmoCirculationSupported && CardiacDispositionIssue().Length == 0;
                if (!crewCanContinueSupport) blockers |= breathingSigns;
            }
            foreach (CaseSymptom kind in FindingKinds)
            {
                if ((_knownFindings & kind) == 0) continue;
                bool ongoing = (current & kind) != 0;
                if (kind == CaseSymptom.NoPulse)
                {
                    if (!pulse.HasValue) continue;
                    ongoing = !pulse.Value;
                }
                else if (kind == CaseSymptom.LowGlucose)
                {
                    if (!newGlucose) continue;
                    ongoing = MeasuredGlucose < StableGlucose;
                }
                int index = 0;
                while (index < _bedsideFindings.Count && _bedsideFindings[index].Kind != kind) index++;
                if (index == _bedsideFindings.Count) index = -1;
                if (index >= 0 && _bedsideFindings[index].Status == FindingStatus.Corrected &&
                    (!ongoing || (discovered & kind) == 0)) continue;
                bool needsRecheck = kind switch
                {
                    CaseSymptom.Dyspnea => !checkedBreathing && (!reliableOxygen || measuredDesaturation),
                    CaseSymptom.NoSpontaneousBreathing => !checkedBreathing,
                    CaseSymptom.HypoxicBradycardia => !rhythmReadable ||
                        !checkedBreathing && (!reliableOxygen || measuredDesaturation),
                    CaseSymptom.MedicationReaction => _seenPressorAt >= 0 || _seenSedativeAt >= 0 || _seenPressureInjuryAt >= 0,
                    _ => false,
                };
                bool isRhythm = (rhythms & kind) != 0;
                if (isRhythm && !rhythmReadable && (discovered & kind) == 0) continue;
                bool canVerifyCorrection = !isRhythm || rhythmReadable && (rhythm & UrgentRhythms) == 0;
                if (!ongoing && (rhythms & kind) != 0 && (rhythm & UrgentRhythms) != 0)
                {
                    if (index >= 0) _bedsideFindings.RemoveAt(index);
                    continue;
                }
                if (!ongoing && !canVerifyCorrection) continue;
                var status = FindingStatus.FollowUp;
                if (!ongoing && !needsRecheck)
                    status = FindingStatus.Corrected;
                else if (ongoing && (kind == CaseSymptom.NoPulse || (blockers & kind) != 0))
                    status = FindingStatus.Blocking;
                if (index < 0) _bedsideFindings.Add(new BedsideFinding(kind,status,_time));
                else if (_bedsideFindings[index].Status != status)
                    _bedsideFindings[index] = new BedsideFinding(kind,status,_time);
            }
        }
    }
}
