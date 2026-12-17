using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    // All durations and response curves are game balance, not treatment guidance.
    public enum ClinicStage { AwaitingAdmission, Active, Recovery, HandedOver, Failed, DiedPeacefully }
    public enum SilvaEncounter { None, FirstLesson, StripLesson, CuffLesson, Farewell }
    public enum ReferralOrigin { LowerLevelWorker, SecurityPatrol, UpperLevelResident }
    public enum MeasurementValidity { NotMeasured, Measuring, Reliable, Uncertain, Unavailable }
    public enum ClinicalAction
    {
        Admit, AssessPulse, AttachEcg, AttachOximeter, StartCpr, StopCpr,
        SupportAirway, MeasureCuff, AedAnalyze, Shock, Handover, CheckConnections, ChargeDefibrillator, OfferComfort, StayBeside,
        ConfirmManualShock
    }
    public enum ClinicEventKind
    {
        EcgQrs, ClinicalAlert, TechnicalAlert, Treatment, Disposition, ShockDelivered,
        ExamStarted, ExamCompleted, LeadsAttached, ProbeAttached, CuffReleased, CapacitorReady, CompressionTap,
        DressingSecured, BraceLatched, DoseOpened, PadsSeated, CuffWrapped, CoreLatched,
        ObservedMaskLeak, CapacitorDisarmed, InfusionConnected, CotLatched, SensorReleased, CuffInterrupted,
        BagBreath, SpontaneousBreath, DeviceLatched, CoreDriveEngaged, TransducerContact, CarriageParked, CarriageInterrupted,
        SyringeInjected, SkinPrepared, OpticalBeat
    }

    public struct ClinicEvent
    {
        public ClinicEventKind Kind;
        public double Time;
        public BodyPart Site;
        public string Message;
        public ClinicEvent(ClinicEventKind kind, double time, string message)
        { Kind = kind; Time = time; Message = message; Site = BodyPart.None; }
    }

    public sealed class Measurement
    {
        public double Value = double.NaN;
        public double Age;
        public double LastUpdated;
        public double AveragingSeconds;
        public string Source = "";
        public MeasurementValidity Validity = MeasurementValidity.NotMeasured;
        internal void Set(double value, MeasurementValidity validity, double time)
        { Value = value; Validity = validity; LastUpdated = time; Age = 0; }
        internal void UpdateAge(double time)
        { Age = Math.Max(0, time - LastUpdated); }
    }

    // This instance is reused for the lifetime of a session. The host/UI may read it,
    // but should not mutate it. No hidden case ID, prognosis or reserve is exposed.
    public sealed class ClinicView
    {
        public double ChestRise;
        public ClinicStage Stage;
        public double Time;
        public string PatientName = "Patient";
        public string Complaint = "Unresponsive adult. Breathing is abnormal.";
        public string Summary = "Bed ready. Admit the patient to begin.";
        public string ClinicalAlert = "";
        public string TechnicalAlert = "";
        public string PulseFinding = "Not assessed";
        public string AedAdvice = "Not analyzed";
        public string ActionFeedback = "";
        public string CuffStatus = "Not measured";
        public string AttendantStatus = "";
        public string DoctorTask = "";
        public string HandoverReason = "", SettlementNote = "";
        public int TransportAirSecondsRemaining;
        public bool SettlementReady { get { return SatisfactionScore >= 0; } }
        public int SatisfactionScore = -1;
        public int FeeCredits;
        public bool EcgConnected, OximeterConnected, CprActive, AirwaySupported;
        internal BodyPart OximeterSite = BodyPart.RightHand;
        public bool CompressorAttached, PoweredCprActive;
        public string CompressionFeedback = "Tap Space for each compression.";
        public double CompressionDepth;
        public bool CuffMeasuring, AedAnalyzing, CanShock, CanHandover;
        public bool ManualDefibrillator, DefibCharging, CanCharge, ShockAdvised;
        public int SelectedJoules = 200, ChargedJoules;
        public double ChargeProgress, ChargeSecondsRemaining, AnalysisSecondsRemaining;
        public bool LastShockPersisted;
        public double LastShockTime = -1, PracticeDefibPower = 100;
        public bool CuffLastAttemptSucceeded, ComfortGiven, SittingWithSilva;
        public bool HandsBusy, SilvaSpoke, SilvaPulseLost;
        public int SuccessfulCuffReadings;
        public readonly Measurement HeartRate = new Measurement { Source = "ECG" };
        public readonly Measurement PulseRate = new Measurement { Source = "Oximeter" };
        public readonly Measurement OxygenSaturation = new Measurement { Source = "Oximeter", AveragingSeconds = 8 };
        public readonly Measurement Systolic = new Measurement { Source = "Cuff" };
        public readonly Measurement Diastolic = new Measurement { Source = "Cuff" };
    }

    public sealed partial class ClinicSession
    {
        public const int WaveformSampleRate = 120;
        private const double Step = 1.0 / WaveformSampleRate;
        private const double ShockTraceSeconds = 10 * Step;
        private const double MonophasicEcgRecovery = 2.1, BiphasicEcgRecovery = 1.55;
        private const double RPeakPhase = .30;
        private const int HistoryCapacity = WaveformSampleRate * 24;
        private const double TransportAirSeconds = 30;
        internal const string TransportAirEmpty = "Transport air empty. Connect the bedside supply.";
        internal const string TransportAirWeak = "Poor chest rise with the bag. Transport air: {0}s.";
        private enum ElectricalRhythm { VentricularFibrillation, Organized, Sinus, Escape, Asystole, AF, VT, SVT }
        private readonly bool _initialHypoxicCause, _freightInjury, _rapidDeterioration;
        private ElectricalRhythm _rhythm;
        private readonly ClinicView _view = new ClinicView();
        private readonly Queue<ClinicEvent> _events = new Queue<ClinicEvent>();
        private readonly double[] _ecgHistory = new double[HistoryCapacity];
        private readonly double[] _monitorEcgHistory;
        private readonly double[] _plethHistory = new double[HistoryCapacity];
        private int _historyHead, _historyCount;
        private long _ticks;
        private double _time, _accumulator, _deathProgress, _oxygen, _cprSeconds;
        private DoseResult _silvaSupport;
        private double _silvaSupportAt = -1;
        private double _declineStarted = -1;
        private double _rateAtDecline;
        private bool _terminalFlat;
        private double _recoveryStarted = -1, _pulseMeasuredAt = -1, _cuffMeasuredAt = -1;
        private double _airwayWork, _pulseWork, _cuffWork, _analysisWork;
        private double _lastAnalysisAt = -1000, _pulseSignalSince = -1;
        private double _probeAcquireUntil;
        private double _electricalPhase, _pulsePhase, _nextReadout;
        private const double OpticalHoldSeconds = 6;
        private double _smoothedSpo2 = double.NaN, _lastOpticalSampleAt = -1;
        private bool _opticalFromCompressions;
        private bool _hasPulse, _ecgGood = true, _oxGood = true;
        private bool _resumeCprAfterAnalysis, _resumeCprAfterPulse, _resumeCprAfterAirway;
        private double _firstPulseCheck = -1, _unsupportedCirculationSeconds;
        private double _silvaWristAt = -1;
        // R3: the first completed wrist check while Silva can still answer. His bedside line speaks to it.
        internal double SilvaWristCheckedAt => _silvaWristAt;
        private bool _feeClaimed;
        private bool _shockAdvised;
        private readonly int _seed;
        private readonly bool _doubleDiseaseComplications;
        private readonly uint _ventricularShape;
        private readonly bool _roundedVentricularTachycardia;
        private bool _defibAvailable = true;
        private double _performance = .75, _quality = .75;
        private double _cuffCycleSeconds = 6, _opticalSettleSeconds = 3;
        private Func<double, bool> _spendPower;
        private double _chargeDuration, _chargeWork, _readySince;
        private int _deliveryCount, _adequateFailures, _refractoryFailures;
        private int _failedSyncJoules;
        private ElectricalRhythm _failedSyncRhythm;
        private bool _hasSuccessfulCuff;
        private string _previousClinical = "", _previousTechnical = "";

        private readonly SilvaEncounter _silva;
        internal bool Manikin { get { return _silva >= SilvaEncounter.FirstLesson && _silva <= SilvaEncounter.CuffLesson; } }

        internal bool DischargeInShop
        {
            get
            {
                if (ChaseDispatch) return true;
                if (CardiovascularVisit) return CardiacArrhythmia && !TransferBooked;
                if (IsComplaintVisit) return !UrgentComplaintVisit;
                if (OneRideVisit) return false;
                if (LaundryVisit) return BodyExamAt >= 0 && !LaundryNeedsWard;
                if (PatrolVisit) return BodyExamAt >= 0 && !PatrolFocalSigns;
                if (BuildingTransferWithoutTrace) return false;
                if (IsElective || SickLowerVisit || ChestWallVisit) return true;
                if (CoronaryReperfused) return !_coronaryWardRequested;
                // A crew called while the pack is still due takes the patient without it.
                if (IsMedicalReferral) return !_glucoseReferred && !UnresolvedDose && _burnTransferAt < 0 &&
                    (_medicalCase == MedicalCase.LowGlucose || _medicalCase == MedicalCase.Infection) &&
                    !(TransferBooked && MedicalUndosedPack != null);
                if (IsCriticalReferral) return !_glucoseReferred && !BroadGuardNeedsMedbay && (!_primaryPackMissed || _packGiven) &&
                    (_criticalIndex == 16 || _criticalIndex == 20 || _criticalIndex == 28 ||
                     _criticalIndex == 33 || _criticalIndex == 34 || SortingDischarge || NativeMedicineDischarge) &&
                    !(CrewBooked && UndosedPrimaryPackDue);
                return StoryLimb ? _story == StoryVisit.WoundedMan || _story == StoryVisit.Aftercare || ReliefArmRecheck : _distalSite != BodyPart.None;
            }
        }

        private ClinicSession(int seed, SilvaEncounter silva = SilvaEncounter.None, int licenseTier = 1, InjuryPattern practiceInjury = InjuryPattern.None,
            bool paidReferral = false, bool doubleDiseaseComplications = false)
        {
            _licenseTier = licenseTier;
            _doubleDiseaseComplications = doubleDiseaseComplications;
            _ventricularShape = AdmissionSample(seed ^ 0x2acf96b1) % 3;
            _roundedVentricularTachycardia = AdmissionSample(seed ^ 0x1b8735ec) % 4 == 0;
            _medicalCase = paidReferral ? MedicalCaseForSeed(seed) : MedicalCase.None;
            _criticalIndex = paidReferral ? CriticalCatalog.IndexForSeed(seed) : -1;
            if (_criticalIndex >= 0) _critical = CriticalCatalog.Variant(seed,_criticalIndex);
            _localCareReason = paidReferral ? LocalCareReason(seed,licenseTier) : null;
            bool includeWalkIns = paidReferral && seed >= 0 && !IsMedicalReferral && !IsCriticalReferral;
            if (paidReferral) seed = OriginalReferralSeed(seed);
            _seed = seed;
            _ecgVariation = AdmissionSample(seed ^ 0x1d4f2a61);
            _anteriorCoronary = IsCoronaryReferral ? SelectAnteriorPresentation(seed) : AnteriorCoronaryPresentation.None;
            // Fixed conduction trait for a subset of patients with and without ischemia.
            _leftBundleMorphology = CardiogenicShockVisit || IsCoronaryReferral &&
                _anteriorCoronary == AnteriorCoronaryPresentation.None && !CoronaryStElevation &&
                AdmissionSample(seed ^ 0x29ab63dd) % 5 == 2;
            _rightHeartStrainMorphology = PulmonaryTransferVisit &&
                (PulmonaryPresentation is 1 or 2 || AdmissionSample(seed ^ 0x31ba792d) % 4 == 1);
            // The bedside lead can show regional elevation in some patients.
            // Use a separate draw so their severity and complications stay the same.
            if (CoronaryCase)
            {
                _convexInferior = CriticalCoronaryRisk && CoronaryStElevation && AdmissionSample(seed ^ 0x34b8ca03) % 100 < 40;
            }
            if (_leftBundleMorphology || CoronaryCase && (_convexInferior || AdmissionSample(seed ^ 0x47e51493) % 100 < 35))
                _monitorEcgHistory = new double[HistoryCapacity];
            _silva = silva;
            _initialHypoxicCause = practiceInjury == InjuryPattern.CartFall || (seed & 1) != 0;
            int burden = AdmissionBurden(seed,licenseTier,out _rapidDeterioration);
            if (includeWalkIns && seed >= 92 && seed <= GratePalmSeed) { burden = 0; _rapidDeterioration = false; }
            InjuryPattern pattern = IsCriticalReferral ? (CriticalHas(Care.Wound) ? InjuryPattern.RightFootCut : InjuryPattern.None) :
                practiceInjury != InjuryPattern.None ? practiceInjury : silva == SilvaEncounter.None && !IsMedicalReferral ? ReferralInjuries(seed,burden,includeWalkIns) : InjuryPattern.None;
            PrepareInjuries(pattern);
            _distalSite = IsCriticalReferral ? BodyPart.None : DistalSite(pattern);
            _isolatedDislocation = pattern == InjuryPattern.RightShoulder || pattern == InjuryPattern.LeftShoulder;
            _minorWound = _distalSite != BodyPart.None && !_isolatedDislocation;
            _freightInjury = silva == SilvaEncounter.None && !IsMedicalReferral && !IsCriticalReferral && (practiceInjury == InjuryPattern.CartFall || IsFreightInjury(seed,burden));
            if (IsCriticalReferral || IsMedicalReferral)
            {
                uint sample = AdmissionSample(seed);
                CaseAcuity acuity = IsCriticalReferral ? CriticalCatalog.Acuity(_criticalIndex,_critical,licenseTier,sample) :
                    CardiovascularVisit ? (AorticRuptureVisit || CardiogenicShockVisit ? CaseAcuity.VeryHard :
                        AorticSurgeryVisit || PumpFailureVisit ? CaseAcuity.Hard : CaseAcuity.Moderate) :
                    IsComplaintVisit ? (UrgentComplaintVisit ? CaseAcuity.Moderate : CaseAcuity.Easy) :
                    (_medicalCase == MedicalCase.LowGlucose || ScavengerVisit || licenseTier == 1 ? CaseAcuity.Easy : CaseAcuity.Moderate);
                burden = BurdenFor(acuity, sample);
                _rapidDeterioration = acuity == CaseAcuity.VeryHard;
            }
            else if (_minorWound) { burden = 0; _rapidDeterioration = false; }
            _deathProgress = silva == SilvaEncounter.Farewell ? 90 : Manikin ? 0 : burden;
            _oxygen = _initialHypoxicCause ? 24 : 74;
            _view.Complaint = _initialHypoxicCause ?
                "The patient's chest barely moves with each squeeze of the bag." :
                "The patient collapsed. Their chest rises with each squeeze of the transport bag.";
            _rhythm = _initialHypoxicCause ? ElectricalRhythm.Organized : ElectricalRhythm.VentricularFibrillation;
            if (silva == SilvaEncounter.CuffLesson || silva == SilvaEncounter.Farewell || _freightInjury || _distalSite != BodyPart.None)
            {
                _hasPulse = true;
                _rhythm = ElectricalRhythm.Sinus;
                _oxygen = _freightInjury ? 76 : silva == SilvaEncounter.Farewell ? 84 : 95;
                _view.AirwaySupported = silva == SilvaEncounter.CuffLesson;
                if (_isolatedDislocation) _view.Complaint = DislocationHistory;
                else if (_minorWound) _view.Complaint = GrateVisit ? GrateHistory : seed == CourierWoundSeed ? CourierHistory :
                    seed == RevolutionWoundSeed ? RevolutionWoundHistory :
                    _distalSite == BodyPart.LeftFoot || _distalSite == BodyPart.RightFoot ? FootWoundHistory : ArmWoundHistory;
                else if (_freightInjury) _view.Complaint = _partInjuries == null ? FreightHistory : CartFallHistory;
            }
            if (IsMedicalReferral)
            {
                _hasPulse = true;
                _rhythm = ElectricalRhythm.Sinus;
                _oxygen = ScavengerVisit ? 92 : 95;
                _view.Complaint = IsBuildingSecondOpinion(seed) ? BuildingSecondOpinionHistory :
                    IsPulmonaryTransferSeed(seed) ? PulmonaryArrival :
                    seed == SickLowerCitizenSeed ? SickLowerCitizenHistory : MedicalHistory(_medicalCase,seed);
                if (CardiovascularVisit) InitializeCardiovascular();
            }
            if (IsCriticalReferral) InitializeCritical();
            InitializeOrganCondition();
            _view.Stage = ClinicStage.AwaitingAdmission;
            for (int i = 0; i < HistoryCapacity; i++)
            { _ecgHistory[i] = double.NaN; _plethHistory[i] = double.NaN; }
            RefreshView();
        }

        // Even and odd seeds exercise the two authored internal graphs. Names and
        // instructions presented to players never disclose that implementation detail.
        public static ClinicSession CreatePractice(int seed) { return new ClinicSession(seed); }
        public static ClinicSession CreateReferral(int seed, int licenseTier)
        { return CreateReferral(seed,licenseTier,false); }
        public static ClinicSession CreateReferral(int seed, int licenseTier,bool doubleDiseaseComplications)
        { return new ClinicSession(seed,SilvaEncounter.None,licenseTier,paidReferral:true,doubleDiseaseComplications:doubleDiseaseComplications); }

        // This draw belongs to the referral, so opening its chart or reloading the shop never rerolls it.
        // Tier II admits moderate cases, III adds hard cases, and IV adds the upper end of the hard band.
        private static int AdmissionBurden(int seed,int tier) { return AdmissionBurden(seed,tier,out _); }

        private static uint AdmissionSample(int seed)
        {
            uint sample = unchecked((uint)seed + 0x9e3779b9u);
            unchecked
            {
                sample = (sample ^ (sample >> 16)) * 0x7feb352du;
                sample = (sample ^ (sample >> 15)) * 0x846ca68bu;
                sample ^= sample >> 16;
            }
            return sample;
        }

        private static int BurdenFor(CaseAcuity acuity, uint sample)
        {
            int draw = (int)(sample >> 8);
            if (acuity >= CaseAcuity.VeryHard) return 60 + draw % 11;
            if (acuity == CaseAcuity.Hard) return 40 + draw % 31;
            return acuity == CaseAcuity.Moderate ? 25 + draw % 16 : 0;
        }

        private static int AdmissionBurden(int seed,int tier,out bool rapid)
        {
            uint sample = AdmissionSample(seed);
            CaseAcuity acuity = StandardAdmissionAcuity(tier,sample);
            rapid = acuity == CaseAcuity.VeryHard;
            return BurdenFor(acuity,sample);
        }

        private static CaseAcuity StandardAdmissionAcuity(int tier,uint sample)
        {
            if (tier < 2) return CaseAcuity.Easy;
            int roll = (int)(sample % 100);
            if (tier >= 4 && roll >= 75) return CaseAcuity.VeryHard;
            if (tier >= 3 && roll >= (tier == 3 ? 65 : 40)) return CaseAcuity.Hard;
            return roll >= (tier == 2 ? 45 : tier == 3 ? 25 : 15) ? CaseAcuity.Moderate : CaseAcuity.Easy;
        }

        private static bool IsFreightInjury(int seed,int burden) { return (seed & 3) == 3 && burden >= 41; }
        private const string FreightHistory = "A load shifted at the freight gate. It caught him across the chest. He was still breathing when we lifted it off.";

        // Simulation checks use this to verify changes in reserve independently of visible cues.
        internal double ConditionBurdenFraction
        { get { return Manikin || _view.Stage == ClinicStage.AwaitingAdmission ? 0 : _deathProgress * .01; } }
        public static ClinicSession CreateSilva(SilvaEncounter visit)
        {
            if (visit < SilvaEncounter.FirstLesson || visit > SilvaEncounter.Farewell) throw new ArgumentOutOfRangeException("visit");
            return new ClinicSession(100, visit);
        }
        private static readonly string[] WitnessAccounts = {
            "A dock porter collapsed while moving crates. A coworker saw them fall and called Medbay.",
            "A pump-room mechanic was carried out after a ventilation fan failed. Their breathing grew shallow on the way here.",
            "We were counting freight at the loading bay. They put down the tally sheet and fell across the scales.",
            "We pulled them out of a stalled service lift. The air in there was foul. They barely breathed on the way over.",
            "They said their chest felt heavy halfway through the shift. A minute later they slipped off the dock bench.",
            "The pump room flooded. We got them above water, but their breathing faded before we reached the shop.",
            "The freight alarm went off. I found them down beside the cart. They had been talking to me moments before.",
            "Smoke filled the service corridor. They made it through the hatch with us, then stopped answering."
        };
        // Keep the witness account and observed care pathway consistent across checkpoint reloads.
        public static int ReferralSeed(int day, string runId)
        {
            if (day <= 1) return CourierWoundSeed;
            uint hash = 2166136261u;
            unchecked
            {
                foreach (char c in runId ?? "") hash = (hash ^ c) * 16777619u;
                hash = (hash ^ (uint)day) * 16777619u;
                hash ^= hash >> 16;
            }
            return 100 + (int)(hash % 1000000u);
        }
        public static string ReferralHistory(int seed)
        {
            if (IsBuildingSecondOpinion(seed)) return BuildingSecondOpinionHistory;
            if (seed == RevolutionWoundSeed) return RevolutionWoundHistory;
            if (seed == SickLowerCitizenSeed) return SickLowerCitizenHistory;
            if (IsGrateSeed(seed)) return GrateHistory;
            int index = CriticalCatalog.IndexForSeed(seed);
            if (index >= 0) return CriticalCatalog.Variant(seed,index).History;
            if (IsPulmonaryTransferSeed(seed)) return PulmonaryArrival;
            if (MedicalCaseForSeed(seed) != MedicalCase.None) return MedicalHistory(MedicalCaseForSeed(seed),seed);
            return WitnessAccounts[unchecked((uint)(OriginalReferralSeed(seed) - 100)) % WitnessAccounts.Length];
        }
        public static string ReferralHistory(int seed,int licenseTier)
        {
            if (IsBuildingSecondOpinion(seed)) return BuildingSecondOpinionHistory;
            if (seed == RevolutionWoundSeed) return RevolutionWoundHistory;
            if (seed == SickLowerCitizenSeed) return SickLowerCitizenHistory;
            if (IsGrateSeed(seed)) return GrateHistory;
            int index = CriticalCatalog.IndexForSeed(seed);
            if (index >= 0) return CriticalCatalog.Variant(seed,index).History;
            if (IsPulmonaryTransferSeed(seed)) return PulmonaryArrival;
            if (MedicalCaseForSeed(seed) != MedicalCase.None) return MedicalHistory(MedicalCaseForSeed(seed),seed);
            int story = ReferralStory(seed,licenseTier);
            if (story == -6) return CourierHistory;
            if (story == -5) return FootWoundHistory;
            if (story == -4) return DislocationHistory;
            if (story == -3) return ArmWoundHistory;
            if (story == -2) return CartFallHistory;
            if (story < 0) return FreightHistory;
            if (story < WitnessAccounts.Length) return WitnessAccounts[story];
            return OtherWitnessAccounts[story - WitnessAccounts.Length];
        }

        // Even seeds retain sudden collapse; odd seeds retain respiratory histories.
        // The advanced freight injury takes precedence over the regular witness rotation.
        private static readonly string[] OtherWitnessAccounts = {
            "We were checking passes. My partner grabbed the rail, then dropped. I called Medbay from the gate.",
            "A vent fire filled our stairwell. I got my neighbor outside. Their breaths kept getting farther apart.",
            "My neighbor sat down by the upper lifts and said their chest hurt. By the time I called for help they'd stopped answering.",
            "We got the last people out of the smoke. My partner took off their mask and slid down the wall. I could hardly see them breathing."
        };
        private static int ReferralStory(int seed,int tier)
        {
            bool includeWalkIns = seed >= 0;
            seed = OriginalReferralSeed(seed);
            int burden = AdmissionBurden(seed,tier);
            InjuryPattern pattern = ReferralInjuries(seed,burden,includeWalkIns);
            if (includeWalkIns && seed == CourierWoundSeed) return -6;
            if (pattern == InjuryPattern.LeftFootCut || pattern == InjuryPattern.RightFootCut) return -5;
            if (pattern == InjuryPattern.RightShoulder || pattern == InjuryPattern.LeftShoulder) return -4;
            if (pattern == InjuryPattern.LeftArmCut || pattern == InjuryPattern.RightArmCut) return -3;
            if (pattern != InjuryPattern.None) return -2;
            if (IsFreightInjury(seed,burden)) return -1;
            return (int)(unchecked((uint)(seed-100)) % (WitnessAccounts.Length+OtherWitnessAccounts.Length));
        }
        internal static bool IsFreightReferral(int seed,int tier) { return CriticalCatalog.IndexForSeed(seed) < 0 && MedicalCaseForSeed(seed) == MedicalCase.None && ReferralStory(seed,tier)<0; }
        internal static bool IsSelfPresenting(int seed)
        {
            int index = CriticalCatalog.IndexForSeed(seed);
            return IsBuildingSecondOpinion(seed) || IsComplaintSeed(seed) ||
                index == CriticalCatalog.CosmeticIndex || index == CriticalCatalog.SpareStamp ||
                index == CriticalCatalog.GloveLeftBehind || index == CriticalCatalog.LastKettle || index == CriticalCatalog.HalfShift ||
                index == CriticalCatalog.BriefFaint || index == CriticalCatalog.QuietPurchase ||
                index == CriticalCatalog.LaundryQueue ||
                index == CriticalCatalog.OneRideApproved ||
                seed == SickScavengerSeed || seed == SickLowerCitizenSeed;
        }
        public static ReferralOrigin PatientOrigin(int seed,int tier)
        {
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.LaundryQueue) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.PatrolBlackout) return ReferralOrigin.SecurityPatrol;
            if (IsBuildingSecondOpinion(seed) || CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneRideApproved)
                return ReferralOrigin.UpperLevelResident;
            if (CriticalCatalog.IsSponsoredRod(seed)) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed))) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IsLimbLoss(CriticalCatalog.IndexForSeed(seed))) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IsNativeMedicineChart(CriticalCatalog.IndexForSeed(seed))) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IsRevolutionSeed(seed)) return ReferralOrigin.LowerLevelWorker;
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.CosmeticIndex) return ReferralOrigin.UpperLevelResident;
            if (CriticalCatalog.IndexForSeed(seed) >= 0) return (ReferralOrigin)((seed / 43) % 3);
            if (MedicalCaseForSeed(seed) != MedicalCase.None) return (ReferralOrigin)((seed / 4) % 3);
            int other = ReferralStory(seed,tier) - WitnessAccounts.Length;
            if (other == 0 || other == 3) return ReferralOrigin.SecurityPatrol;
            if (other == 1 || other == 2) return ReferralOrigin.UpperLevelResident;
            return ReferralOrigin.LowerLevelWorker;
        }
        public ClinicView View { get { return _view; } }
        public double WaveformTime { get { return _time + Math.Max(0, _accumulator); } }

        public void ConfigureNativeMonitor(int performancePercent, int qualityPercent)
        {
            _cuffCycleSeconds = 6 / Clamp(1 + performancePercent / 100.0, .25, 4);
            _opticalSettleSeconds = 3 / Clamp(1 + qualityPercent / 100.0, .25, 4);
        }

        public void ConfigureNativeDefibrillator(bool available, bool manual, int performancePercent, int qualityPercent,
            Func<double, bool> spendPower)
        {
            ConfigureDefibrillator(available, manual, .75, .75, spendPower);
            _speedMultiplier = Clamp(1 + performancePercent / 100.0, .25, 4);
            _conversionMultiplier = Clamp(1 + qualityPercent / 100.0, .25, 4);
        }
        private double _speedMultiplier = 1, _conversionMultiplier = 1;

        public void ConfigureMonitor(double performance01, double quality01)
        {
            _cuffCycleSeconds = 6 - 2 * MonitorBonus(performance01);
            _opticalSettleSeconds = 3 - MonitorBonus(quality01);
        }

        private static double MonitorBonus(double rating)
        {
            // DoctorPower's serviceable, unmodified native device is rated 0.65.
            double delta = Fraction(rating) - .65;
            return delta < 0 ? delta / .65 : delta / .35;
        }

        // Performance changes the wait; quality changes conversion odds. The native
        // rack supplies a debit callback for its fitted cell. Practice has its own cell.
        public void ConfigureDefibrillator(bool available, bool manual, double performance01,
            double quality01, Func<double, bool> spendPower)
        {
            if (available != _defibAvailable || manual != _view.ManualDefibrillator)
            {
                ResetDefibrillator(syncReason:CareBlocker.DefibUnavailable);
                _view.SelectedJoules = 200;
            }
            _defibAvailable = available;
            _view.ManualDefibrillator = manual;
            _performance = Fraction(performance01);
            _quality = Fraction(quality01);
            _speedMultiplier = _conversionMultiplier = 1;
            _spendPower = spendPower;
            RefreshView();
        }

        public bool TrySelectShockEnergy(int joules)
        {
            if (!_defibAvailable || !_view.ManualDefibrillator || IsTerminal ||
                (joules != 100 && joules != 150 && joules != 200 && joules != 300 && joules != 360))
                return Reject("Energy selection unavailable.");
            if (joules != _view.SelectedJoules)
            {
                Disarm();
                _view.SelectedJoules = joules;
            }
            return Accept("Energy selected.");
        }

        public void DropMissingEquipment(bool ecg, bool probe, bool cuff, bool bag, bool aed)
            => DropMissingEquipment(ecg,probe,cuff,bag,aed,false);

        internal void DropMissingEquipment(bool ecg, bool probe, bool cuff, bool bag, bool aed, bool powerLoss)
        {
            if (!powerLoss && (!ecg && _view.EcgConnected || !probe && _view.OximeterConnected))
                Emit(ClinicEventKind.SensorReleased,"");
            if (!ecg)
            {
                _view.EcgConnected = false;
                if (_view.ManualDefibrillator) Disarm();
            }
            if (!probe) { _view.OximeterConnected = false; ResetOpticalSignal(); }
            if (!cuff)
            {
                if (_cuffWork > 0) Emit(ClinicEventKind.CuffInterrupted,"");
                _cuffWork = 0; _cuffMeasuredAt = -1; _hasSuccessfulCuff = false;
                _view.CuffLastAttemptSucceeded = false;
                _view.Systolic.Set(double.NaN, MeasurementValidity.NotMeasured, _time);
                _view.Diastolic.Set(double.NaN, MeasurementValidity.NotMeasured, _time);
                _view.CuffStatus = "Not measured";
            }
            if (!bag)
            {
                if (_airwayWork > 0 && _resumeCprAfterAirway && !_hasPulse && ManualCompressionsAvailable) _view.CprActive = true;
                _view.AirwaySupported = false; _airwayWork = 0; _resumeCprAfterAirway = false;
                CloseBagMaskSupport();
            }
            if (!aed)
            {
                _defibAvailable = false;
                ResetDefibrillator(syncReason:CareBlocker.DefibUnavailable);
            }
            RefreshMeasurements(); RefreshView();
        }

        public bool TryClaimFee(out int credits)
        {
            credits = 0;
            if (_silva != SilvaEncounter.None || _view.Stage != ClinicStage.HandedOver || _feeClaimed) return false;
            credits = _view.FeeCredits;
            _feeClaimed = true;
            return true;
        }

        public void Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException("seconds");
            if (seconds == 0 || _view.Stage == ClinicStage.AwaitingAdmission || IsTerminal) return;
            _accumulator += seconds;
            while (_accumulator + 1e-10 >= Step && !IsTerminal)
            {
                _accumulator -= Step;
                Tick();
                AdvanceBodyExam();
                AdvanceBleed();
                AdvanceDreamDustDeterioration();
                AdvanceDelayedHypoxia();
                RecordCaseSymptoms();
            }
            if (IsTerminal) _accumulator = 0;
            RefreshView();
        }

        public bool TryAction(ClinicalAction action) { return TryAction(action, null, BodyPart.None); }
        public bool TryStartCuff(Func<bool> spendPower) => TryStartCuff(spendPower,BodyPart.None);
        internal bool TryStartCuff(Func<bool> spendPower, BodyPart site) => TryAction(ClinicalAction.MeasureCuff,spendPower,site);
        internal BodyPart ActiveCuffSite => _view.CuffMeasuring ? _cuffMeasurementSite : BodyPart.None;
        internal bool TryActionAtSite(ClinicalAction action, BodyPart site) => TryAction(action,null,site);

        internal string HandsIssue(ClinicalAction action)
        {
            return HandsOccupied && action != ClinicalAction.StopCpr ? "Your hands are busy. Finish the current task first." : null;
        }

        internal bool CprEngaged => _view.CprActive ||
            _analysisWork > 0 && _resumeCprAfterAnalysis ||
            _pulseWork > 0 && _resumeCprAfterPulse ||
            _airwayWork > 0 && _resumeCprAfterAirway;

        private bool TryAction(ClinicalAction action, Func<bool> spendCuffPower, BodyPart site)
        {
            if (action == ClinicalAction.Admit)
            {
                if (_view.Stage != ClinicStage.AwaitingAdmission) return Reject("This patient is already admitted.");
                _view.Stage = _silva == SilvaEncounter.CuffLesson ? ClinicStage.Recovery : ClinicStage.Active;
                CareJournal.Add(CareRecordKind.Admission,_time);
                RecordLimbCustody();
                if (_silva == SilvaEncounter.CuffLesson) _recoveryStarted = _time;
                return Accept(IsComplaintVisit ? "Patient admitted. Ask what happened." : "Patient admitted. Check breathing and pulse.");
            }
            if (_view.Stage == ClinicStage.AwaitingAdmission) return Reject("Admit the patient before bedside actions.");
            if (IsTerminal) return Reject("This encounter has ended.");
            string siteIssue = ClinicalSiteIssue(action,site);
            if (siteIssue != null) return Reject(siteIssue);
            if (_silva == SilvaEncounter.Farewell)
            {
                if (action == ClinicalAction.OfferComfort && !_view.ComfortGiven)
                {
                    _view.ComfortGiven = true;
                    return Accept("You adjust the pillow under his head.");
                }
                if (action == ClinicalAction.StayBeside && !_view.SittingWithSilva)
                {
                    _view.SittingWithSilva = true;
                    return Accept("You take Silva's hand.");
                }
                if (action == ClinicalAction.Handover || action == ClinicalAction.Shock || action == ClinicalAction.ChargeDefibrillator ||
                    action == ClinicalAction.StartCpr && _hasPulse) return false;
            }
            if (ElectricInjury && !_powerIsolated && action != ClinicalAction.Handover)
                return RejectAction(action,CareBlocker.Isolation,"Isolate the damaged power connection before touching the patient.");
            string handsIssue = (RedTagVisit || OneNameMissingVisit || OneRideVisit && CurrentRide == RideRoute.StaffedWard) &&
                action == ClinicalAction.Handover ? null : HandsIssue(action);
            if (handsIssue != null) return RejectAction(action,CareBlocker.HandsBusy,handsIssue);
            switch (action)
            {
                case ClinicalAction.AttachEcg:
                    if (!_view.EcgConnected) Emit(ClinicEventKind.LeadsAttached,"");
                    _view.EcgConnected = true; _ecgGood = true;
                    return Accept(MonitorPulse.HasValue ? "ECG connected." : "ECG connected. Check the patient for a pulse.");
                case ClinicalAction.AttachOximeter:
                    BodyPart finger = site == BodyPart.None ? PreferredFinger : site;
                    if (!_view.OximeterConnected || _view.OximeterSite != finger)
                    {
                        ResetOpticalSignal();
                        // The first sample starts on the next simulation step.
                        // A missing pulse cannot extend this initial search.
                        _probeAcquireUntil = _time + _opticalSettleSeconds + 2 * Step;
                        Emit(ClinicEventKind.ProbeAttached,"");
                    }
                    _view.OximeterSite = finger;
                    _view.OximeterConnected = true; _oxGood = true;
                    return Accept("Oximeter attached. Searching for a pulse signal.");
                case ClinicalAction.CheckConnections:
                    _ecgGood = true; _oxGood = true;
                    return Accept("Connections checked. Reassess the patient.");
                case ClinicalAction.AssessPulse:
                    ClosePulseReviewWindow(used:true);
                    _pulseMeasurementSite = site == BodyPart.None ? PreferredFinger : site;
                    CancelBodyExam();
                    _examSite = BodyPart.None;
                    _pulseWork = 2;
                    _resumeCprAfterPulse = ManualCprActive;
                    if (_resumeCprAfterPulse) _view.CprActive = false;
                    _view.PulseFinding = "Assessing...";
                    return Accept("Checking pulse and breathing.");
                case ClinicalAction.StartCpr:
                    if (!ManualCompressionsAvailable) return Reject(UsePoweredCompressions);
                    if (!IsEquipmentEligible && _pulseMeasuredAt >= 0 && _hasPulse && _time - _pulseMeasuredAt < 10)
                        return Reject("Pulse confirmed. Support breathing and monitor.");
                    CancelBodyExam();
                    _view.CprActive = true;
                    _view.CompressionFeedback = "Tap Space for each compression.";
                    return Accept(_view.CompressionFeedback);
                case ClinicalAction.StopCpr:
                    StopPoweredCompressions();
                    _view.CprActive = false;
                    _resumeCprAfterAnalysis = false; _resumeCprAfterPulse = false; _resumeCprAfterAirway = false;
                    return Accept("Compressions stopped. Reassess the patient.");
                case ClinicalAction.SupportAirway:
                    if (_view.AirwaySupported) return Reject("Assisted breathing is already established.");
                    CancelBodyExam();
                    _airwayWork = 3;
                    _resumeCprAfterAirway = ManualCprActive;
                    if (_resumeCprAfterAirway) _view.CprActive = false;
                    return Accept(_resumeCprAfterAirway ? "Adjusting the mask. Return to the chest after the switch." :
                        "Adjusting the mask and connecting the bedside air supply.");
                case ClinicalAction.MeasureCuff:
                    if (_cuffWork > 0) return Reject("The cuff is already measuring.");
                    if (spendCuffPower != null && !spendCuffPower()) return Reject("Not enough battery power.");
                    _cuffMeasurementSite = site == BodyPart.None ? PreferredUpperArm : site;
                    _cuffWork = _cuffCycleSeconds;
                    _view.CuffLastAttemptSucceeded = false;
                    _view.CuffStatus = _hasSuccessfulCuff ? "Measuring - previous result shown" : "Measuring";
                    if (!_hasSuccessfulCuff)
                    {
                        _view.Systolic.Set(double.NaN, MeasurementValidity.Measuring, _time);
                        _view.Diastolic.Set(double.NaN, MeasurementValidity.Measuring, _time);
                    }
                    return Accept("Measuring blood pressure.");
                case ClinicalAction.AedAnalyze:
                    if (!_defibAvailable) return Reject("No defibrillator connected.");
                    Disarm();
                    _analysisWork = (4.5 - 2 * _performance) / _speedMultiplier;
                    _shockAdvised = false;
                    _resumeCprAfterAnalysis = ManualCprActive;
                    if (_resumeCprAfterAnalysis) _view.CprActive = false;
                    _view.AedAdvice = "Analyzing - keep clear";
                    return Accept("AED analyzing. Keep clear.");
                case ClinicalAction.ChargeDefibrillator:
                    if (!ChargeAvailable) return BlockDefib(DefibAttempt.Charge,_defibAvailable ? CareBlocker.ChargeSettings :
                        CareBlocker.DefibUnavailable,"Check the rhythm and energy before charging.");
                    double units = _view.SelectedJoules / 50.0;
                    if (_spendPower == null)
                    {
                        if (_view.PracticeDefibPower + 1e-9 < units) return BlockDefib(DefibAttempt.Charge,CareBlocker.Battery);
                        _view.PracticeDefibPower = Math.Max(0, _view.PracticeDefibPower - units);
                    }
                    else if (!_spendPower(units)) return BlockDefib(DefibAttempt.Charge,CareBlocker.Battery);
                    _chargeDuration = (2 + _view.SelectedJoules / 100.0) * (1.25 - .6 * _performance) / _speedMultiplier;
                    _chargeWork = _chargeDuration;
                    return Accept("Capacitor charging.");
                case ClinicalAction.Shock:
                case ClinicalAction.ConfirmManualShock:
                    var attempt = _sync ? DefibAttempt.Synchronized : DefibAttempt.Deliver;
                    if (!ShockAvailable)
                    {
                        bool compressions = ManualCprActive && _view.ChargedJoules > 0;
                        var blocker = !_defibAvailable ? CareBlocker.DefibUnavailable : compressions ? CareBlocker.Compressions : CareBlocker.Uncharged;
                        return BlockDefib(attempt,blocker,compressions ? "Stop compressions and stand clear before shock." :
                            "Charge the defibrillator before delivery.");
                    }
                    bool inappropriate = ManualShockRequiresConfirmation;
                    if (inappropriate && action == ClinicalAction.Shock)
                        return BlockDefib(attempt,CareBlocker.Confirmation);
                    if (action == ClinicalAction.ConfirmManualShock && !inappropriate)
                        return BlockDefib(attempt,CareBlocker.RhythmChanged,"Rhythm changed. Recheck the ECG and pulse.");
                    if (_sync && SyncBlocker != CareBlocker.None) return BlockDefib(attempt,SyncBlocker);
                    int energy = _view.ChargedJoules;
                    if (_sync)
                    {
                        Disarm(forDelivery:true); _waitingForR = true; _syncEnergy = energy;
                        _syncDeadline = _time + SyncWaitSeconds;
                        RecordSyncRequest(energy);
                        return Accept("Waiting for an R wave.");
                    }
                    Disarm(forDelivery:true);
                    _shockAdvised = false;
                    StartShockTrace();
                    _deliveryCount++;
                    int delivery = RecordShockEvidence(energy,false);
                    Emit(ClinicEventKind.ShockDelivered, "Shock delivered.");
                    bool wasShockable = CriticalShockable;
                    if (wasShockable) RecordBillableShock();
                    if (inappropriate) RecordUnsafeCare("Manual shock delivered to a non-shockable rhythm.",BodyPart.Chest);
                    bool hadPulse = _hasPulse;
                    bool inducedArrest = inappropriate && _hasPulse;
                    bool converted = wasShockable && ShockConverts(energy);
                    if (converted)
                    {
                        _adequateFailures = _refractoryFailures = 0;
                        if (ChaseDispatch) RecordChaseConversion();
                        if (hadPulse) ConvertPerfusingRhythm();
                        else ResolveNonPerfusingShockConversion();
                    }
                    else if (wasShockable)
                    {
                        _view.LastShockPersisted = true;
                        CareJournal.Add(CareRecordKind.ShockNoConversion,_time,BodyPart.Chest,value:delivery);
                        if (RefractoryManualShock && energy >= 360) _refractoryFailures++;
                        if (!RefractoryManualShock && energy >= 200) _adequateFailures++;
                    }
                    else if (inducedArrest)
                    {
                        BeginCriticalArrest(ElectricalRhythm.VT);
                        CareJournal.Add(CareRecordKind.ShockComplication,_time,BodyPart.Chest,value:delivery);
                        if (IsCoronaryReferral) _coronaryArrestAt = _time;
                        ChangeBurden(6);
                    }
                    else if (inappropriate)
                        ChangeBurden(4);
                    _view.AedAdvice = wasShockable && !converted ? ShockFailed : "Shock delivered - resume the care cycle";
                    bool resumeManualCpr = (!ChaseDispatch && wasShockable && !hadPulse) || !_hasPulse;
                    if (!_view.PoweredCprActive)
                        _view.CprActive = ManualCompressionsAvailable && _silva != SilvaEncounter.StripLesson && resumeManualCpr;
                    if (inducedArrest) return Accept(ManualShockPulseLost,finding:true);
                    if (inappropriate) return Accept("The shock did not help this rhythm. Reassess the patient.",finding:true);
                    if (wasShockable && !converted) return Accept(ShockFailed,finding:true);
                    if (_view.PoweredCprActive) return Accept("Shock delivered. The compressor is still running.",finding:true);
                    return Accept(_view.CprActive ? "Shock delivered. Return to the chest and reassess." : "Shock delivered. Reassess the patient.",finding:true);
                case ClinicalAction.Handover:
                    string outstanding = HandoverIssue();
                    if (outstanding.Length != 0) return Reject(outstanding);
                    if (RedTagVisit) return CompleteRedTagHandover();
                    if (OneRideVisit) return CompleteOneRideHandover();
                    if (OneNameMissingVisit) return CompleteOneNameTransfer();
                    _view.Stage = ClinicStage.HandedOver;
                    _view.CprActive = false;
                    ResetDefibrillator();
                    if (Manikin)
                    {
                        CommitDisposition(VisitDisposition.Practice);
                        return Accept("Silva has your handover. Drill complete.");
                    }
                    if (CoronaryReperfused && DischargeInShop) ScoreCoronaryDischarge();
                    else if (IsCriticalReferral) ScoreCriticalHandover();
                    else if (IsMedicalReferral) ScoreMedicalHandover();
                    else if (UsesLimbHandover)
                    {
                        // The required observation does not reduce the fee.
                        double treatment = 25 * Clamp((65 - _recoveryStarted) / 50,0,1);
                        int score = 75 + (int)Math.Round(treatment);
                        SetReviewedSatisfaction(score,score < 100 ? SatisfactionReason.RecoveryDelayed : SatisfactionReason.None);
                        _view.SettlementNote = _isolatedDislocation ? "Joint reduced and stable." :
                            _bleedingSeconds > 30 ? "The wound bled for a while before it was dressed." : "The dressing stayed dry.";
                    }
                    else
                    {
                        double pulseDelay = _firstPulseCheck < 0 ? 40 : _firstPulseCheck;
                        double assessment = 25 * Clamp((40 - pulseDelay) / 30, 0, 1);
                        double circulation = 25 * Clamp((45 - _unsupportedCirculationSeconds - _bleedingSeconds) / 35, 0, 1);
                        int score = 50 + (int)Math.Round(assessment + circulation);
                        SetReviewedSatisfaction(score,
                            score < 100 && assessment < 25 ? (_firstPulseCheck < 0 ? SatisfactionReason.PulseUnchecked :
                                SatisfactionReason.PulseDelayed) : SatisfactionReason.None,
                            score < 100 && circulation < 25 && _unsupportedCirculationSeconds > 0 ?
                                SatisfactionReason.UnsupportedCirculation : SatisfactionReason.None,
                            score < 100 && circulation < 25 && _bleedingSeconds > 0 ?
                                SatisfactionReason.ActiveBleeding : SatisfactionReason.None);
                        _view.SettlementNote = "Medbay received the treatment record.";
                    }
                    if (StoryLimb && RecheckOnly)
                        _view.SettlementNote = StoryVascular ? "Vascular observation complete. The incision stayed dry." : "Assessment recorded.";
                    _view.FeeCredits = ReliefArmRecheck ? 0 : _limitedService ? 100 : _view.SatisfactionScore >= 90 ? 200 : _view.SatisfactionScore >= 70 ? 150 : 100;
                    string completed = IsElective ? _view.SettlementNote :
                        DischargeInShop ? "Discharged from the clinic." : "Handover complete. Medbay has the patient.";
                    CommitDisposition(DischargeInShop ? VisitDisposition.Discharged : VisitDisposition.Transfer);
                    Emit(ClinicEventKind.Disposition, completed);
                    return Accept(completed);
                default: return Reject("Action is unavailable.");
            }
        }

        // Used by host fault scenarios/tests. A connection problem changes observation,
        // never the patient's underlying oxygenation or circulation.
        public void SetSensorContact(bool ecgGood, bool oximeterGood)
        {
            _ecgGood = ecgGood; _oxGood = oximeterGood;
            if (_view.ManualDefibrillator && !MonitorReadable) Disarm();
            if (!oximeterGood) ResetOpticalSignal();
            RefreshMeasurements(); RefreshView();
        }

        public bool DequeueEvent(out ClinicEvent item)
        {
            if (_events.Count == 0) { item = default(ClinicEvent); return false; }
            item = _events.Dequeue(); return true;
        }

        // Caller owns and reuses arrays. ECG is approximately -1..1, pleth 0..1.
        // Missing/invalid histories are NaN. History is recorded as observed; rescue
        // never retrospectively redraws an earlier arrest as a normal tracing.
        public void FillWaveforms(double[] ecg, double[] pleth, double historySeconds = 6)
        {
            if (ecg == null || pleth == null) throw new ArgumentNullException();
            if (historySeconds <= 0 || double.IsNaN(historySeconds) || double.IsInfinity(historySeconds))
                throw new ArgumentOutOfRangeException("historySeconds");
            FillHistory(ecg, _monitorEcgHistory ?? _ecgHistory, historySeconds);
            FillHistory(pleth, _plethHistory, historySeconds);
        }

        // Paper records keep the acquired samples, including gaps. Each lead fits in a short save string.
        internal static string EncodeStrip(double[] samples)
        {
            var bytes = new byte[samples.Length];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = double.IsNaN(samples[i]) ? (byte)255 : (byte)Math.Round((Clamp(samples[i], -1, 1) + 1) * 127);
            return Convert.ToBase64String(bytes);
        }

        internal static double[] ReadStrip(string paper, int count)
        {
            if (String.IsNullOrEmpty(paper) || paper.Length != 4 * ((count + 2) / 3)) return null;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(paper); }
            catch (FormatException) { return null; }
            if (bytes.Length != count) return null;
            var samples = new double[count];
            for (int i = 0; i < count; i++)
                samples[i] = bytes[i] == 255 ? double.NaN : bytes[i] / 127.0 - 1;
            return samples;
        }

        // Each live monitor sample keeps its display column for a full sweep.
        // The paper recorder observes the same patient with its own sample clock.
        public void FillSweepWaveforms(double[] ecg, double[] pleth)
        {
            int width = ecg.Length;
            if (width == 0 || width != pleth.Length || width > HistoryCapacity) throw new ArgumentOutOfRangeException();
            int newest = (int)(Math.Round(_time * WaveformSampleRate) % width);
            int visible = Math.Min(_historyCount, width - Math.Max(1, width / 48));
            CopySweep(ecg,_monitorEcgHistory ?? _ecgHistory,newest,visible);
            CopySweep(pleth,_plethHistory,newest,visible);
        }

        private void CopySweep(double[] samples, double[] history, int newest, int visible)
        {
            if (history == null || visible == 0)
            {
                Array.Fill(samples,double.NaN);
                return;
            }

            int width = samples.Length;
            int gap = width - visible;
            int gapStart = (newest + 1) % width;
            int gapTail = Math.Min(gap,width-gapStart);
            Array.Fill(samples,double.NaN,gapStart,gapTail);
            if (gapTail < gap) Array.Fill(samples,double.NaN,0,gap-gapTail);

            // Both rings run forward from their oldest retained sample. Copy to the next wrap.
            int column = newest + 1 - visible;
            if (column < 0) column += width;
            int entry = _historyHead - visible;
            if (entry < 0) entry += HistoryCapacity;
            while (visible > 0)
            {
                int count = Math.Min(visible,Math.Min(width-column,HistoryCapacity-entry));
                Array.Copy(history,entry,samples,column,count);
                visible -= count;
                column += count;
                if (column == width) column = 0;
                entry += count;
                if (entry == HistoryCapacity) entry = 0;
            }
        }

        private bool IsTerminal { get { return _view.Stage == ClinicStage.HandedOver || _view.Stage == ClinicStage.Failed || _view.Stage == ClinicStage.DiedPeacefully; } }
        private bool MonitorReadable { get { return _view.EcgConnected && _ecgGood; } }
        private bool _biphasicShock;
        private bool ShockArtifact => ShockArtifactAt(_time);
        private bool ShockArtifactAt(double time) => _view.LastShockTime >= 0 &&
            time - _view.LastShockTime < (_biphasicShock ? BiphasicEcgRecovery : MonophasicEcgRecovery) - 1e-9;

        private void StartShockTrace()
        {
            _view.LastShockPersisted = false;
            _view.LastShockTime = _time;
            _biphasicShock = _view.ManualDefibrillator;
            if (MonitorReadable) _view.HeartRate.Set(double.NaN, MeasurementValidity.Unavailable, _time);
        }

        private double ShockTraceSample(double time)
        {
            double age = time - _view.LastShockTime;
            if (age > ShockTraceSeconds + 1e-9) return double.NaN;
            // Stretch the discharge artifact enough for both polarities to survive the lo-fi raster.
            if (_biphasicShock && age >= 5 * Step - 1e-9)
                return -.97 * Math.Exp(-16 * Math.Max(0,age - 6 * Step));
            return Math.Exp(-23 * Math.Max(0,age - 3 * Step));
        }
        internal bool CanHearQrs { get { return MonitorReadable && !IsTerminal && !ShockArtifact &&
            (_rhythm == ElectricalRhythm.Organized || _rhythm == ElectricalRhythm.Sinus || _rhythm == ElectricalRhythm.Escape ||
             SyncRhythm || _rhythm == ElectricalRhythm.VT); } }
        private bool RhythmPermitsCharge { get { return _silva != SilvaEncounter.Farewell && (_view.ManualDefibrillator ? MonitorReadable :
            _shockAdvised && (Manikin || _time - _lastAnalysisAt <= 25) && CriticalShockable); } }
        private bool DeviceUsable { get { return _defibAvailable && !IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission &&
            !HandsOccupied && !_waitingForR; } }
        private bool ChargeAvailable { get { return DeviceUsable && RhythmPermitsCharge && _chargeWork <= 0 && _view.ChargedJoules == 0; } }
        private bool ShockAvailable { get { return DeviceUsable && RhythmPermitsCharge &&
            !ManualCprActive && _view.ChargedJoules > 0; } }
        internal const string ManualShockWarning = "Shock not indicated. This can cause cardiac arrest.";
        internal const string ManualShockPulseLost = "Pulse lost after the shock. Reassess immediately.";
        internal const string ShockFailed = "Rhythm persists after the shock. Reassess ECG and pulse.";
        internal bool ManualShockRequiresConfirmation => _view.ManualDefibrillator && !_sync && !Manikin && !CriticalShockable;

        private static double Fraction(double value)
        { return double.IsNaN(value) ? 0 : Clamp(value, 0, 1); }

        private void Disarm(bool forDelivery = false)
        {
            bool hadCharge = _chargeWork > 0 || _view.ChargedJoules > 0;
            _chargeWork = 0;
            _chargeDuration = 0;
            _view.ChargedJoules = 0;
            if (hadCharge && !forDelivery && !IsTerminal) Emit(ClinicEventKind.CapacitorDisarmed,"");
        }

        private void ResetDefibrillator(CareBlocker syncReason = CareBlocker.RhythmChanged)
        {
            InterruptSync(syncReason);
            _sync = false;
            Disarm();
            if (_analysisWork > 0 && _resumeCprAfterAnalysis && !_hasPulse && ManualCompressionsAvailable)
                _view.CprActive = true;
            _analysisWork = 0;
            _shockAdvised = false;
            _resumeCprAfterAnalysis = false;
            _view.AedAdvice = "Not analyzed";
        }

        internal const int RefractoryFullPowerAttempts = 4;
        private bool RefractoryManualShock => _view.ManualDefibrillator && UnsynchronizedRhythm && CriticalCatalog.IsEmergency(_criticalIndex);

        private bool ShockConverts(int energy)
        {
            if (Manikin) return true;
            bool refractory = RefractoryManualShock;
            // A weak pump raises the repeat-attempt limit wherever it occurs.
            // Keep the extra headroom within the equipment budget for refractory referrals.
            int ordinaryFailures = !UnsynchronizedRhythm ? 1 :
                HeartHealth < WeakPumpReserve ? 3 : HeartReserveDeficit > 0 ? 2 : 1;
            if (refractory ? energy >= 360 && _refractoryFailures >= RefractoryFullPowerAttempts - 1 :
                energy >= 200 && _adequateFailures >= ordinaryFailures)
                return true;
            double multiplier = _conversionMultiplier * (1 - .8 * HeartReserveDeficit);
            // The regular SVT simulation often responds at the first dial stop. For organized
            // rhythms, extra energy yields less on the first attempt. A persisting rhythm
            // after a delivered discharge gives the next higher settings more room to help.
            double effectiveEnergy = energy;
            if (SyncRhythm)
            {
                int initialBand = _rhythm == ElectricalRhythm.SVT ? 100 : 200;
                int band = _failedSyncJoules > 0 && _failedSyncRhythm == _rhythm
                    ? Math.Max(initialBand, _failedSyncJoules + 100) : initialBand;
                effectiveEnergy = Math.Min(energy, band) + .2 * Math.Max(0, energy - band);
                if (_rhythm == ElectricalRhythm.SVT) effectiveEnergy += 100;
            }
            double chance = refractory ? Clamp((.30 * energy / 360 + .24 * (_quality - .75)) * multiplier,.05,.90) :
                Clamp((.15 + .0018 * effectiveEnergy + .36 * _quality) * multiplier,.1,.97);
            uint sample;
            unchecked
            {
                sample = (uint)_seed + (uint)_deliveryCount * 0x9e3779b9u;
                sample = (sample ^ (sample >> 16)) * 0x7feb352du;
                sample = (sample ^ (sample >> 15)) * 0x846ca68bu;
                sample ^= sample >> 16;
            }
            return sample / 4294967296.0 < chance;
        }
        private bool OpticalSensorReady => _monitorChannelPowered && _view.OximeterConnected && _oxGood && !FaultAffectsOptics;
        internal bool ProbeAcquiring => OpticalSensorReady && !MechanicalCpr &&
            _time < _probeAcquireUntil && _lastOpticalSampleAt < 0 && !OpticalSignalSettled;
        private bool CompressionOpticalFlow => MechanicalCpr && (_hasPulse || _linkedStrokes >= 3);
        private bool OpticalSignalSettled => OpticalSensorReady && _pulseSignalSince >= 0 &&
            _time - _pulseSignalSince >= _opticalSettleSeconds;
        private bool OpticalReliable => OpticalSignalSettled && _hasPulse && !MechanicalCpr && !_opticalFromCompressions;
        internal bool CompressionOximetry => OpticalSignalSettled && CompressionOpticalFlow;
        internal bool HeldOximetry => OpticalSensorReady && !OpticalReliable && !CompressionOximetry &&
            _lastOpticalSampleAt >= 0 && _time - _lastOpticalSampleAt <= OpticalHoldSeconds;

        private void ResetOpticalSignal()
        {
            _pulseSignalSince = -1;
            _pulsePhase = 0;
            _smoothedSpo2 = double.NaN;
            _lastOpticalSampleAt = -1;
            _opticalFromCompressions = false;
        }
        private string HandoverIssue()
        {
            if (_view.Stage == ClinicStage.AwaitingAdmission) return "Admit the patient before bedside actions.";
            if (IsTerminal) return "This encounter has ended.";
            if (BleedInProgress && !_hasPulse) return NoPulseTransfer;
            if (BleedInProgress && !HandsOccupied && !_view.CprActive) return BleedCue;
            if (PumpFailureVisit && EcmoRunning)
            {
                if (AdverseMedicationUnsettled) return "Recheck the patient after the medicine reaction.";
                if (NeedsPressureInjuryExam) return "Repeat the body exam after the new speech or facial changes.";
                if (HandsOccupied || _view.CprActive) return "Your hands are busy. Finish the current task first.";
                return CardiacDispositionIssue();
            }
            if (EcmoRunning)
                return EcmoChestReferral ? EcmoChestCrewIssue() ?? EcmoCrewCaption :
                    NativeEcmoWeanIssue() ?? "Open the ECMO console to disconnect before handover.";
            if (_ecmoStoppedWhileDependent && NativeEcmoWeanIssue() is string dependency) return dependency;
            if (AdverseMedicationUnsettled) return "Recheck the patient after the medicine reaction.";
            if (NeedsPressureInjuryExam) return "Repeat the body exam after the new speech or facial changes.";
            if (_silva == SilvaEncounter.Farewell) return "Stay with Silva.";
            if (ChaseDispatch) return ChaseDispositionIssue();
            if (DreamDustDeterioration) return DreamDustHandoverIssue;
            if (InfarctNeedsCardiacCrew)
            {
                if (_view.CprActive && _hasPulse) return "Stop CPR";
                if (HandsOccupied) return "Your hands are busy. Finish the current task first.";
                return InfarctComplicationDispositionIssue();
            }
            string localCare = LocalCareBeforeTransferIssue();
            if (localCare.Length != 0) return localCare;
            if (RedTagVisit) return HandoverAfterObservation(RedTagTransferIssue());
            if (OneRideVisit) return HandoverAfterObservation(OneRideTransferIssue());
            if (OneNameMissingVisit) return HandoverAfterObservation(OneNameTransferIssue());
            string care = StabilizationIssue();
            if (care.Length > 0) return care;
            string observation = ObservationDispositionIssue();
            if (observation.Length > 0) return observation;
            return NeedsWorkingDiagnosis && WorkingDiagnosis == null ? "Select a working diagnosis for handover." : "";
        }

        private string StabilizationIssue()
        {
            if (_view.CprActive && _hasPulse && !Manikin) return "Stop CPR";
            if (HandsOccupied) return "Your hands are busy. Finish the current task first.";
            if (IsCriticalReferral) return CriticalHandoverIssue();
            if (StoryLimb) return StoryHandoverIssue();
            if (IsMedicalReferral) return MedicalHandoverIssue();
            if (UsesLimbHandover) return LimbHandoverReason();
            if (DressingsRemaining > 0) return "Control the bleeding before handover.";
            if (SplintsRemaining > 0) return "Splint the injured limbs before handover.";
            if (_jointNeedsReduction) return "Reduce the dislocated joint before handover.";
            if (_view.Stage != ClinicStage.Recovery || !_hasPulse)
                return "Assess, treat, then recheck the response.";
            if (Manikin && _pulseMeasuredAt <= _recoveryStarted && MonitorPulse!=true)
                return "Check the pulse. Read the finding in the intake notes.";
            if (!_view.AirwaySupported && !_ventRunning && !BreathingUnaided) return "Pulse felt. Support breathing.";
            if (Manikin && _cuffWork > 0) return "Measuring blood pressure.";
            if (Manikin && (_cuffMeasuredAt <= _recoveryStarted || !FreshHandoverCuff))
                return "Repeat the cuff pressure before handover.";
            if (Manikin && (!OpticalReliable || _view.OxygenSaturation.Validity != MeasurementValidity.Reliable))
                return "Fit the finger probe and wait for a steady reading.";
            if ((Manikin && _view.Systolic.Value < 90) || _oxygen < 85)
                return "Oxygen saturation or blood pressure is critically low. Recheck the patient.";
            if (_time - _recoveryStarted < (Manikin ? 8 : 35)) return "Observe the patient a little longer.";
            return "";
        }

        internal const int HandoverCuffLifetime = 40;
        internal bool FreshHandoverCuff
        {
            get { return _view.CuffLastAttemptSucceeded && _view.Systolic.Validity == MeasurementValidity.Reliable &&
                         (Manikin || _time - _cuffMeasuredAt <= HandoverCuffLifetime); }
        }

        private void Tick()
        {
            AcquirePrintInterval();
            _time = ++_ticks * Step;
            AdvanceEcmo();
            AdvanceWoundPressure();
            UpdateCompression();
            TrackCareIntervals();
            AdvanceTasks();
            if (_silva == SilvaEncounter.Farewell) AdvanceSilvaCondition();
            else AdvancePatient();
            if (!IsEquipmentEligible && !IsTerminal) SoundStoryBreath();
            StandDownCrewAfterPack();
            TrackCrewArrival();
            TrackBagMaskSupport();
            UpdateNativeMedicine();
            AdvanceEpinephrineCare();
            AdvancePostShockPumpSupport();
            AdvanceCirculationRecovery();
            AdvanceTemperature();
            AdvanceOrganPhysiology();
            if (_failedSyncJoules > 0 && (_rhythm != _failedSyncRhythm || !_hasPulse))
                _failedSyncJoules = 0;
            UpdateSignals();
            AdvanceStabilityObservation();
            if (_time + 1e-9 >= _nextReadout || IsTerminal)
            { RefreshMeasurements(); _nextReadout = _time + .5; }
            UpdateMeasurementAges();
            UpdateMonitorAlarms();
            ObserveMonitorCirculation();
            TrackPulseReviewWindow();
        }

        private bool AirwayDeliveryUninterrupted => _airwayWork <= 0 && _analysisWork <= 0 &&
            (!ShockAvailable || _view.PoweredCprActive);

        private void AdvancePatient()
        {
            if (_recoveryMonitor) { _oxygen=Clamp(_oxygen+(_view.AirwaySupported ? 1.4 : -.65)*Step,79,98); return; }
            if (IsCriticalReferral) { AdvanceCriticalPatient(); return; }
            if (_machineEnd > 0 || _repairEnd > 0 || _waitingForR) AdvanceCriticalDevices();
            AdvanceBreathing();
            if (IsMedicalReferral)
            {
                AdvanceMedicalPatient();
                return;
            }
            bool transportBreaths = !_initialHypoxicCause && _time <= TransportAirSeconds;
            bool ventilated = BreathingUnaided || (_view.AirwaySupported || _ventRunning || transportBreaths) &&
                AirwayDeliveryUninterrupted;
            _oxygen = Manikin ? (_hasPulse ? 96 : 75) : Clamp(_oxygen + (ventilated ? 3 : -.65) * Step,0,98);
            AdvanceNonShockableResuscitation(_view.AirwaySupported || _ventRunning);
            if (_hasPulse && DressingsRemaining > 0)
                _bleedingSeconds += Step * ExternalBleedRateMultiplier;
            else if (_hasPulse && _freightInjury && _recoveryStarted < 0 && _view.AirwaySupported && _oxygen >= 85)
                ReturnCirculation();
            if (_hasPulse && CirculatingOxygen < 35)
                LosePulse();

            // Small limb cuts and a dislocated joint need care, but do not cause
            // systemic bleeding or poor oxygenation in these presentations.
            double majorBleed = NeedsNativeDressing && _seed != RevolutionWoundSeed ? .75 :
                _minorWound || DressingsRemaining == 0 ? 0 : .54 + .14 * DressingsRemaining;
            PatientPressure(out double systolic, out _);
            AdvanceBodyCondition(BodyPerfusion(systolic), BodyOxygenation(_oxygen), majorBleed);
        }

        private void GenericPressure(out double systolic, out double diastolic)
        {
            double progress = _circulationRestoredAt >= 0 ? RecoveryPressureProgress :
                Clamp((_time - _recoveryStarted) / (Manikin ? 6 : 20), 0, 1);
            systolic = 72 + progress * 32;
            diastolic = 44 + progress * 22;
            if (_isolatedDislocation)
            {
                systolic = _jointNeedsReduction ? 128 : 119;
                diastolic = _jointNeedsReduction ? 82 : 77;
            }
            else if ((_partInjuries != null || _freightInjury) && _recoveryStarted >= 0)
            {
                systolic = (113 - .54 * _burdenAtRecovery) * (1 - progress) + 110 * progress;
                diastolic = (74 - .36 * _burdenAtRecovery) * (1 - progress) + 70 * progress;
            }
            else if ((_freightInjury || _minorWound) && _recoveryStarted < 0)
            {
                systolic = 113 - .54 * _deathProgress;
                diastolic = 74 - .36 * _deathProgress;
            }
        }

        private void ChangeBurden(double change)
        {
            if (change > 0 && _rapidDeterioration) change *= 1.35;
            _deathProgress = Clamp(_deathProgress + change,0,100);
            StoryCrewTakeover();
        }

        private void LosePulse(bool keepUnsynchronizedCharge = false)
        {
            if (_hasPulse) _circulatoryBillingEpisode++;
            // A new arrest interrupts hands-on wound care so the doctor can reassess immediately.
            RecordProcedureInterruption(CareBlocker.CirculationChanged);
            CloseWoundPressure();
            ActiveProcedure = null;
            _commitToolsetCleanup = null;
            _completeProcedure = null;
            _hasPulse = false;
            _cprSeconds = 0;
            _postShockPumpFailure = false;
            _circulationRestoredAt = _synchronizedAt = -1;
            _rhythm = ElectricalRhythm.Organized;
            _view.Stage = ClinicStage.Active;
            _pulseMeasuredAt = _pulseSignalSince = -1;
            ClearEpinephrineCirculationEvidence();
            if (_view.PulseFinding != "Not assessed") _view.PulseFinding = "Earlier finding is stale - reassess circulation";
            if (!keepUnsynchronizedCharge || _sync || _waitingForR)
                ResetDefibrillator(syncReason:CareBlocker.CirculationChanged);
            if (_silva == SilvaEncounter.Farewell) _view.SilvaPulseLost = true;
            Emit(ClinicEventKind.ClinicalAlert,"Patient deteriorating. Recheck breathing and pulse.");
        }

        private void AdvanceFinalDecline()
        {
            double elapsed = (_time - _declineStarted) * (_terminalFlat ? .5 : 1);
            bool farewell = _silva == SilvaEncounter.Farewell;
            if (!_hasPulse && _rhythm == ElectricalRhythm.Organized && elapsed >= 10)
                _rhythm = ElectricalRhythm.Escape;
            if (elapsed < (farewell ? 35 : 24)) return;
            if (_hasPulse) LosePulse();
            _rhythm = ElectricalRhythm.Asystole;
            RecordCaseSymptoms();
            _view.Stage = farewell ? ClinicStage.DiedPeacefully : ClinicStage.Failed;
            if (!farewell) SetReviewedSatisfaction(0,SatisfactionReason.UnsuccessfulResuscitation);
            CommitDisposition(VisitDisposition.Death);
            _view.CprActive = false;
            ActiveProcedure = null;
            _completeProcedure = null;
            ResetDefibrillator();
            if (!farewell)
            {
                _view.FeeCredits = 0;
                Emit(ClinicEventKind.Disposition,"Resuscitation unsuccessful.");
            }
        }

        private bool RhythmNeedsPumpSupport => _rhythm == ElectricalRhythm.Organized ||
            _rhythm == ElectricalRhythm.Asystole || _rhythm == ElectricalRhythm.Escape;
        private bool NonShockableArrest => !_hasPulse && !_postShockPumpFailure && RhythmNeedsPumpSupport;

        private void AdvanceTasks()
        {
            if (!Manikin && _shockAdvised && _time - _lastAnalysisAt > 25)
            {
                _shockAdvised = false;
                if (!_view.ManualDefibrillator) Disarm();
                _view.AedAdvice = "Analysis expired. Check the rhythm again.";
            }
            if (!Manikin && _view.ChargedJoules > 0 && _time - _readySince > 15)
            {
                Disarm();
                _view.ActionFeedback = "Stored charge timed out.";
            }
            if (_chargeWork > 0)
            {
                _chargeWork = Math.Max(0, _chargeWork - Step);
                if (_chargeWork < 1e-8)
                {
                    _chargeWork = 0;
                    _view.ChargedJoules = _view.SelectedJoules;
                    _readySince = _time;
                    _view.ActionFeedback = _view.PoweredCprActive ? "Charged. The compressor can keep running. Stand clear." :
                        ManualCprActive ? "Charged. Stop compressions and stand clear." :
                            "Charge ready. Stand clear and select Deliver.";
                    Emit(ClinicEventKind.Treatment, _view.ActionFeedback);
                    Emit(ClinicEventKind.CapacitorReady,"");
                }
            }
            if (_airwayWork > 0)
            {
                _airwayWork = Math.Max(0, _airwayWork - Step);
                if (_airwayWork < 1e-8)
                {
                    _airwayWork = 0;
                    RecordEquipmentUseIf(ClinicEquipmentUse.BagMask,BreathingSupportIndicated);
                    _view.AirwaySupported = true;
                    if (!_view.PoweredCprActive)
                        _view.CprActive = _resumeCprAfterAirway && !_hasPulse && ManualCompressionsAvailable;
                    _resumeCprAfterAirway = false;
                    _view.ActionFeedback = ManualCprActive ? "Chest rising. Return to manual compressions." : "The chest rises with each assisted breath.";
                    Emit(ClinicEventKind.Treatment, _view.ActionFeedback);
                }
            }
            if (_pulseWork > 0)
            {
                _pulseWork = Math.Max(0, _pulseWork - Step);
                if (_pulseWork < 1e-8)
                {
                    _pulseWork = 0; _pulseMeasuredAt = _time;
                    if (_firstPulseCheck < 0) _firstPulseCheck = _time;
                    if (_silva == SilvaEncounter.Farewell && _silvaWristAt < 0 && _examSite == BodyPart.None && !_view.SilvaPulseLost)
                        _silvaWristAt = _time;
                    _view.PulseFinding = _examSite != BodyPart.None ? CompleteLimbCheck() :
                        !_hasPulse ? "No definite pulse felt" : BreathingUnaided ? "Pulse felt. Breathing unaided." : "Pulse felt. Support breathing.";
                    if (!_view.PoweredCprActive)
                        _view.CprActive = !_hasPulse && _resumeCprAfterPulse && ManualCompressionsAvailable;
                    _resumeCprAfterPulse = false;
                    if (_examSite == BodyPart.None)
                    {
                        if (_hasPulse) _complicationPulseAssessed = true;
                        _adequateWristPulseAt = HasAdequateSpontaneousCirculation ? _time : -1;
                        _epinephrinePulseAt = _time;
                        _epinephrinePulseFelt = _hasPulse;
                        CareJournal.Add(CareRecordKind.PulseCheck,_time,_pulseMeasurementSite,MeasurementValidity.Reliable,_hasPulse ? 1 : 0);
                        RecordBillableMeasurement(ClinicEquipmentUse.Pulse,NeedsPressureWorkup,_hasPulse ? 1 : 0,1);
                    }
                    Emit(ClinicEventKind.Treatment, _view.PulseFinding, finding:true);
                }
            }
            if (_cuffWork > 0)
            {
                _cuffWork = Math.Max(0, _cuffWork - Step);
                if (_cuffWork < 1e-8)
                {
                    _cuffWork = 0; _cuffMeasuredAt = _time;
                    bool reliable = _hasPulse && !MechanicalCpr;
                    double bridgePressure = 0, bufferPressure = 0;
                    _view.CuffLastAttemptSucceeded = reliable;
                    if (reliable)
                    {
                        _hasSuccessfulCuff = true;
                        _view.SuccessfulCuffReadings++;
                        double systolic, diastolic;
                        PatientPressure(out systolic,out diastolic,out bridgePressure,out bufferPressure);
                        if (!_recoveryMonitor)
                        {
                            if (PressureLesson && _firstWorkshopPressureAt < 0) _firstWorkshopPressureAt = _time;
                        }
                        _view.Systolic.Set(Math.Round(systolic), MeasurementValidity.Reliable, _time);
                        _view.Diastolic.Set(Math.Round(diastolic), MeasurementValidity.Reliable, _time);
                        _view.CuffStatus = "Measurement complete";
                    }
                    else if (_hasSuccessfulCuff)
                    {
                        _view.Systolic.Validity = MeasurementValidity.Uncertain;
                        _view.Diastolic.Validity = MeasurementValidity.Uncertain;
                        _view.CuffStatus = "Could not measure - previous result shown";
                    }
                    else
                    {
                        _view.Systolic.Set(double.NaN, MeasurementValidity.Unavailable, _time);
                        _view.Diastolic.Set(double.NaN, MeasurementValidity.Unavailable, _time);
                        _view.CuffStatus = "Could not measure";
                    }
                    _latestCuffRecord = CareJournal.Add(CareRecordKind.CuffReading,_time,_cuffMeasurementSite,reliable ? MeasurementValidity.Reliable : MeasurementValidity.Unavailable,
                        value:reliable ? _view.Systolic.Value : double.NaN,secondaryValue:reliable ? _view.Diastolic.Value : double.NaN);
                    if (reliable)
                    {
                        RecordBillableMeasurement(ClinicEquipmentUse.Cuff,NeedsPressureWorkup,_view.Systolic.Value,12);
                        RecordCompoundPressure(_cuffMeasurementSite,bridgePressure,bufferPressure);
                        if (OneNameMissingVisit) RecordOneNameCuff(_cuffMeasurementSite);
                        if (RedTagVisit) RecordRedTagCuff(_cuffMeasurementSite);
                    }
                    Emit(ClinicEventKind.Treatment, reliable ? "Cuff measurement complete." : "Cuff could not measure. Assess the patient.", finding:true);
                    Emit(ClinicEventKind.CuffReleased,"");
                }
            }
            if (_analysisWork > 0)
            {
                _analysisWork = Math.Max(0, _analysisWork - Step);
                if (_analysisWork < 1e-8)
                {
                    _analysisWork = 0; _lastAnalysisAt = _time;
                    _shockAdvised = CriticalShockable;
                    RecordBillableMeasurement(ClinicEquipmentUse.AedAnalysis,!_hasPulse || _shockAdvised,(int)_rhythm,1);
                    if (!_view.PoweredCprActive)
                        _view.CprActive = !_shockAdvised && !_hasPulse && _resumeCprAfterAnalysis && ManualCompressionsAvailable;
                    _resumeCprAfterAnalysis = false;
                    _view.AedAdvice = _shockAdvised ?
                        (_view.PoweredCprActive ? "Shock advised. Charge with the compressor running." : "Shock advised. Charge the defibrillator.") :
                        _view.PoweredCprActive ? "No shock advised. The compressor is still running." :
                        ManualCompressionsAvailable ? "No shock advised - continue CPR if no pulse" :
                        _hasPulse ? "No shock advised." : CompressorCarePrompt;
                    Emit(ClinicEventKind.Treatment, _view.AedAdvice, finding:true);
                }
            }
        }

        private void ReturnCirculation()
        {
            bool restoringPulse = !_hasPulse && !Manikin;
            bool fromAsystole = restoringPulse && _rhythm == ElectricalRhythm.Asystole;
            StopPoweredCompressions();
            if (ChaseDispatch) _view.CprActive = false;
            _compressorFitUntil = 0;
            _compressorNeedsPower = false;
            _hasPulse = true;
            _postShockPumpFailure = false;
            _rhythm = fromAsystole ? ElectricalRhythm.Escape : ElectricalRhythm.Sinus;
            if (restoringPulse) StartCirculationRecovery(fromAsystole);
            if (CoronaryArrest) _coronaryPulseRestored = _time;
            ResetDefibrillator();
            _burdenAtRecovery = _deathProgress;
            _view.Stage = ClinicStage.Recovery; _recoveryStarted = _time;
            _pulseSignalSince = -1; _pulsePhase = 0; _shockAdvised = false;
            _view.PulseFinding = "Earlier finding is stale - reassess circulation";
            _pulseMeasuredAt = -1;
            ClearEpinephrineCirculationEvidence();
            Emit(ClinicEventKind.ClinicalAlert, _freightInjury ? "He is breathing easier with the bag. Recheck pulse and pressure." :
                "The patient’s response has changed. Recheck the pulse and support breathing.");
        }

        private double ElectricalRate
        {
            get
            {
                if (_declineStarted >= 0 && !_hasPulse)
                {
                    double elapsed = _time - _declineStarted;
                    if (_rhythm == ElectricalRhythm.Escape)
                        return Math.Max(12,26 - .9 * elapsed);
                    return Math.Max(28,_rateAtDecline - .85 * elapsed);
                }
                if (_silva == SilvaEncounter.Farewell) return 61 - 2.2 * (_deathProgress - 90);
                if (_rhythm == ElectricalRhythm.Escape && _hasPulse)
                    return 36 + 4 * _ventricularShape + .75 * _escapeSupportedTime;
                if (IsCriticalReferral) return CriticalRate();
                if (_rhythm == ElectricalRhythm.VT) return 178;
                if (IsMedicalReferral) return MedicalHeartRate;
                if (_partInjuries != null && _hasPulse)
                {
                    if (_recoveryStarted < 0) return 85 + .5 * _deathProgress;
                    double progress = Clamp((_time - _recoveryStarted) / 30,0,1);
                    return (85 + .5 * _burdenAtRecovery) * (1 - progress) + 78 * progress;
                }
                if (_freightInjury && _recoveryStarted < 0) return 84 - .42 * _deathProgress;
                return _hasPulse ? 88 - Clamp((_time - _recoveryStarted)/30,0,1)*10 : 52;
            }
        }

        private void UpdateSignals()
        {
            bool block = InfarctAvBlockActive;
            double phaseAdvance = Step * (block ? AvBlockAtrialRate : ElectricalRate) / 60;
            double previousPhase = block ? BeatPhase(AvVentricularPhase - Step *
                (_infarctHighGradeAvBlock ? AvBlockEscapeRate : AvBlockAtrialRate) / 60) : _electricalPhase;
            _electricalPhase = BeatPhase(block ? AvAtrialCycles : _electricalPhase + phaseAdvance);
            bool compressionFlow = CompressionOpticalFlow;
            if (OpticalSensorReady && (_hasPulse || compressionFlow))
            {
                // Reacquire the spontaneous pulse separately after CPR. A CPR trace
                // reflects blood moved by compressions, not recovery of the heart.
                if (_pulseSignalSince < 0 || _opticalFromCompressions && !compressionFlow)
                    _pulseSignalSince = _time;
                _opticalFromCompressions = compressionFlow;
                if (!compressionFlow)
                {
                    double lastPulsePhase = _pulsePhase;
                    _pulsePhase = BeatPhase(block ? AvMechanicalCycles : _pulsePhase + Step * PeripheralRate / 60);
                    if (_pulsePhase < lastPulsePhase && OpticalReliable && (!block || AvMechanicalBeat))
                        Emit(ClinicEventKind.OpticalBeat, "PLETH");
                }
            }
            else if (OpticalSensorReady)
            {
                _pulseSignalSince = -1;
                _pulsePhase = 0;
                _opticalFromCompressions = false;
            }
            else ResetOpticalSignal();

            AdvanceOpticalSaturation();

            double ecg = double.NaN;
            if (MonitorReadable)
            {
                ecg = SampleElectricalSignal(_time,_electricalPhase,phaseAdvance,block);
                if (_rhythm is not (ElectricalRhythm.VentricularFibrillation or ElectricalRhythm.Asystole) &&
                    !ShockArtifact && previousPhase < RPeakPhase &&
                    (block ? AvVentricularBeat && AvVentricularPhase >= RPeakPhase : _electricalPhase >= RPeakPhase))
                {
                    Emit(ClinicEventKind.EcgQrs, "ECG QRS");
                    if (RMarkers)
                    {
                        RememberR();
                        if (_waitingForR && CanSync) DeliverSynchronized();
                    }
                }
                ecg = ConditionEcg(ecg,_time,ShockArtifact);
            }
            double pulseStrength = (_freightInjury && _recoveryStarted < 0 || _silva == SilvaEncounter.Farewell) ?
                1 - .65 * _deathProgress/100 : 1;
            if (_circulationRestoredAt >= 0) pulseStrength *= .58 + .42 * RecoveryPressureProgress;
            if (ChaseDispatch && _hasPulse)
            {
                PatientPressure(out double pressure,out _);
                pulseStrength *= Clamp((pressure-45)/63,.12,1);
            }
            if (SilvaSupportResponded) pulseStrength += .2 * Clamp(1 - (_time - _silvaSupportAt) / 30,0,1);
            double pleth = CompressionOximetry ? .55 * Pleth(SecondsSinceCompression / .75) :
                OpticalReliable ? block && !AvMechanicalBeat ? 0 : pulseStrength * Pleth(_pulsePhase) : double.NaN;
            RecordCriticalChannels();
            _ecgHistory[_historyHead] = ecg; _plethHistory[_historyHead] = pleth;
            if (_monitorEcgHistory != null)
            {
                var diagnostic = _leftBundleMorphology ? AcquireEcgSample(ecg,_time,_electricalPhase,phaseAdvance,block,ShockArtifact) : default;
                var change = _leftBundleMorphology ? default : CoronaryLeadChanges(ecg,_time,
                    block ? AvVentricularPhase : _electricalPhase,block,ShockArtifact);
                _monitorEcgHistory[_historyHead] = ProjectMonitorLead(ecg,diagnostic,change.Inferior);
            }
            _historyHead = (_historyHead + 1) % HistoryCapacity;
            _historyCount = Math.Min(HistoryCapacity, _historyCount + 1);
        }

        private void AdvanceOpticalSaturation()
        {
            bool compressionEstimate = CompressionOximetry;
            if (!OpticalReliable && !compressionEstimate)
            {
                // After the last reading expires, the unobserved peripheral sample
                // continues to desaturate during absent flow. The screen stays blank.
                if (!_hasPulse && !MechanicalCpr && !EcmoCirculationSupported && !HeldOximetry && _smoothedSpo2 > 45)
                    _smoothedSpo2 = Math.Max(45,_smoothedSpo2 - .8 * Step);
                return;
            }

            double target = CirculatingOxygen;
            if (compressionEstimate && !_hasPulse && !EcmoCirculationSupported && !Manikin)
                target = Math.Min(target,60 + 19 * _view.CompressionDepth);
            if (double.IsNaN(_smoothedSpo2)) _smoothedSpo2 = target;
            else
            {
                bool recovering = _smoothedSpo2 < 85 || _circulationRestoredAt >= 0 && _time - _circulationRestoredAt < 36;
                double averaging = recovering && target > _smoothedSpo2 ? 12 : 8;
                _smoothedSpo2 += (target - _smoothedSpo2) * Step / averaging;
            }
            _lastOpticalSampleAt = _time;
        }

        private double SampleElectricalSignal(double time,double phase,double phaseAdvance,bool block)
        {
            if (_rhythm == ElectricalRhythm.VentricularFibrillation)
            {
                double fine = _declineStarted < 0 ? 0 : Clamp((time - _declineStarted - 3)/9,0,1);
                return (1 - .84 * fine) * (.35 * Math.Sin(time*43.1) + .20 * Math.Sin(time*61.7) + .12 * Math.Sin(time*91.3));
            }
            if (_rhythm == ElectricalRhythm.Asystole) return .012 * Math.Sin(time * 6.1);
            double signal = block ? SampleInfarctAvBlock(time,phaseAdvance) : _rhythm switch
            {
                ElectricalRhythm.VT => ChaseDispatch ? ChaseVentricularWave(time,phase) : VentricularTachycardiaComplex(phase),
                ElectricalRhythm.Escape => EscapeComplex(phase),
                _ => SampleNarrowComplex(phase,phaseAdvance)
            };
            if (ChaseDispatch) signal += ChaseEctopySignal(time,phase);
            if (_rhythm is ElectricalRhythm.SVT or ElectricalRhythm.AF) signal -= .12 * Gaussian(phase,.12,.025);
            if (_rhythm == ElectricalRhythm.AF) signal += .037 * Math.Sin(time * 41);
            return signal;
        }

        private double ConditionEcg(double signal,double time,bool shockArtifact)
        {
            if (shockArtifact) return Clamp(ShockTraceSample(time),-1,1);
            if (MechanicalCpr) signal += _view.CompressionDepth * (.20 + .08 * Math.Sin(time * 37));
            return Clamp(signal,-1,1);
        }

        private void RefreshMeasurements()
        {
            if (!_view.EcgConnected)
                _view.HeartRate.Set(double.NaN, MeasurementValidity.NotMeasured, _time);
            else if (!_ecgGood || ShockArtifact)
                _view.HeartRate.Set(double.NaN, MeasurementValidity.Unavailable, _time);
            else if (_rhythm == ElectricalRhythm.VentricularFibrillation)
                _view.HeartRate.Set(double.NaN, MeasurementValidity.Uncertain, _time);
            else _view.HeartRate.Set(_rhythm == ElectricalRhythm.Asystole ? 0 :
                Math.Round(InfarctAvBlockActive ? InfarctVentricularRate : ElectricalRate),
                MechanicalCpr ? MeasurementValidity.Uncertain : MeasurementValidity.Reliable, _time);

            RefreshOpticalMeasurements();
            if (!_ecgBilledForRhythm && MonitorReadable && !MechanicalCpr && !ShockArtifact && NeedsRhythmWorkup)
            {
                _ecgBilledForRhythm = true;
                RecordEquipmentUse(ClinicEquipmentUse.Ecg);
            }
            if (!_pulseOximeterRead && OpticalReliable && NeedsOxygenWorkup)
            {
                _pulseOximeterRead = true;
                RecordEquipmentUse(ClinicEquipmentUse.Oximeter);
            }
        }

        private void RefreshOpticalMeasurements()
        {
            bool reliablePulse = OpticalReliable;
            MeasurementValidity optical = !_view.OximeterConnected ? MeasurementValidity.NotMeasured :
                reliablePulse ? MeasurementValidity.Reliable : MeasurementValidity.Unavailable;
            _view.PulseRate.Set(reliablePulse ? Math.Round(PeripheralRate) : double.NaN, optical, _time);
            bool compressionOximetry = CompressionOximetry && !double.IsNaN(_smoothedSpo2);
            bool held = HeldOximetry;
            _view.OxygenSaturation.Set(reliablePulse || compressionOximetry || held ? Math.Round(_smoothedSpo2) : double.NaN,
                compressionOximetry || held ? MeasurementValidity.Uncertain : optical, held ? _lastOpticalSampleAt : _time);
        }

        private double ChestMotionStrength => _recoveryMonitor ? (_view.AirwaySupported ? 1 : .12) :
                IsCriticalReferral ? (BreathReachesPatient ? 1 : ChaseDispatch ? 0 : .16) :
                (_view.AirwaySupported || _ventRunning || BreathingUnaided || _view.Stage==ClinicStage.Recovery ||
                 _silva==SilvaEncounter.Farewell && !_view.SilvaPulseLost) ? 1 : 0;

        private void RefreshView()
        {
            RecordCaseSymptoms();
            if (!_view.CprActive || IsTerminal) StopPoweredCompressions();
            _view.ChestRise = ChestExcursion(ChestMotionStrength);
            _view.Time = _time;
            _view.HandsBusy = HandsOccupied;
            _view.CuffMeasuring = _cuffWork > 0;
            _view.AedAnalyzing = _analysisWork > 0;
            _view.DefibCharging = _chargeWork > 0;
            _view.ChargeProgress = _view.ChargedJoules > 0 ? 1 :
                _chargeDuration > 0 ? 1 - _chargeWork / _chargeDuration : 0;
            _view.ChargeSecondsRemaining = _chargeWork;
            _view.AnalysisSecondsRemaining = _analysisWork;
            _view.CanCharge = ChargeAvailable;
            _view.ShockAdvised = _shockAdvised;
            _view.CanShock = ShockAvailable && (!_sync || CanSync);
            _view.HandoverReason = HandoverIssue();
            _view.CanHandover = _view.HandoverReason.Length == 0;
            _view.TransportAirSecondsRemaining = Math.Max(0, (int)Math.Ceiling(TransportAirSeconds - _time - 1e-8));
            if (IsTerminal || _view.Stage == ClinicStage.AwaitingAdmission) _view.DoctorTask = "";
            else if (_analysisWork > 0 || ShockAvailable) _view.DoctorTask = "Doctor standing clear.";
            else if (_pulseWork > 0) _view.DoctorTask = "Doctor checking pulse.";
            else if (_airwayWork > 0) _view.DoctorTask = "Doctor adjusting mask.";
            else if (ActiveProcedure != null) _view.DoctorTask = ProcedureTask;
            else if (_view.CprActive) _view.DoctorTask = _view.CompressionFeedback;
            else _view.DoctorTask = "Doctor ready.";
            if (IsTerminal) _view.AttendantStatus = "";
            else if (BreathingUnaided && !_view.AirwaySupported && _hasPulse) _view.AttendantStatus = "The patient is breathing on their own.";
            else if (_analysisWork > 0 || ShockAvailable) _view.AttendantStatus = "Stand clear for the AED.";
            else if (_airwayWork > 0) _view.AttendantStatus = "Fitting the mask.";
            else if (_view.AirwaySupported) _view.AttendantStatus = "Assisted breaths. Chest rising.";
            else if (ChaseDispatch && _ventRunning) _view.AttendantStatus = "The ventilator is moving Luo's chest.";
            else if (ChaseDispatch && !ChaseBreathes) _view.AttendantStatus = "Luo is unresponsive. His chest isn't rising.";
            else if (_view.TransportAirSecondsRemaining == 0) _view.AttendantStatus = TransportAirEmpty;
            else if (_initialHypoxicCause) _view.AttendantStatus = TransportAirWeak;
            else _view.AttendantStatus = "Chest rising with the bag. Transport air: {0}s.";
            string clinical = "", technical = "";
            if (_view.Stage == ClinicStage.AwaitingAdmission)
                _view.Summary = "Bed ready. Admit the patient to begin.";
            else if (_view.Stage == ClinicStage.Failed)
            {
                _view.Summary = "Resuscitation unsuccessful. Review the bedside record.";
                clinical = "The patient died. This case is closed.";
            }
            else if (_view.Stage == ClinicStage.HandedOver)
                _view.Summary = Manikin ? "Silva has your handover. Drill complete." :
                    DischargeInShop ? "Discharged from the clinic." : "Handover complete. Medbay has the patient.";
            else if (IsCriticalReferral || IsMedicalReferral)
            {
                if (IsCriticalReferral && _ventRunning) _view.AttendantStatus = "Ventilator cycling.";
                _view.Summary = _view.CanHandover ?
                    DischargeInShop ? "Ready for discharge." : "Ready for handover to Medbay." : _view.HandoverReason;
                if (CoronaryArrest && !_hasPulse)
                    clinical = "Patient deteriorating. Recheck breathing and pulse.";
                else if (PlatformPressureWarningVisible)
                    clinical = PlatformPressureWarning;
                else
                    clinical = RedTagBreathingAlert ?? WorkOrderRebleedAlert ?? OneNamePressureAlert ?? ServiceWardAlert ??
                        WardCotBreathingAlert ?? PotassiumRhythmAlert ?? PulmonaryArrhythmiaAlert ?? "";
            }
            else if (_view.Stage == ClinicStage.Recovery)
            {
                _view.Summary = _view.CanHandover ? (DischargeInShop ? "Ready for discharge." : "Ready for handover to Medbay.") :
                    SplintsRemaining > 0 ? "Splint the injured limbs before handover." :
                    !Manikin ? _view.HandoverReason : "Support breathing. Recheck pulse, pressure and oxygen. Watch the trend.";
                clinical = UsesLimbHandover ? "" : "Continue support and observation.";
            }
            else if (StableJointCare)
            {
                _view.Summary = "Assess, treat, then recheck the response.";
                _view.AttendantStatus = "The patient is guarding one shoulder.";
            }
            else if (UsesLimbHandover)
            {
                _view.Summary = _view.HandoverReason;
            }
            else
            {
                _view.Summary = "Assess, treat, then recheck the response.";
                clinical = DressingsRemaining > 0 && _hasPulse ? "Blood is soaking through. Check the injured limbs." :
                    _freightInjury && _hasPulse && PulseAssessed ? "His pulse is weak. Watch his breathing." :
                    PulseAssessed && !_hasPulse ? "No pulse felt. Continue CPR." :
                    "Unresponsive. Check breathing and pulse now.";
            }
            if (!IsTerminal)
            {
                if (_view.EcgConnected && !_ecgGood) technical = "ECG signal lost - check leads.";
                else if (_view.OximeterConnected && !_oxGood) technical = "Oximeter contact problem - check probe.";
                else if (_view.EcgConnected && MechanicalCpr) technical = "ECG contains compression artifact.";
                else if (_view.OximeterConnected && !OpticalReliable && !CompressionOximetry && !ProbeAcquiring)
                    technical = "Pulse signal unreliable. Check the patient and sensor.";
            }
            if (_silva == SilvaEncounter.Farewell)
            {
                clinical = _view.Stage == ClinicStage.DiedPeacefully ? "" :
                    _view.SilvaPulseLost ? "Silva has stopped responding. Check for a pulse." : "";
                _view.AttendantStatus = _view.AirwaySupported ? "The bag lifts his chest." : "";
            }
            _view.ClinicalAlert = clinical; _view.TechnicalAlert = technical;
            if (clinical != _previousClinical && clinical.Length > 0) Emit(ClinicEventKind.ClinicalAlert, clinical);
            if (technical != _previousTechnical && technical.Length > 0) Emit(ClinicEventKind.TechnicalAlert, technical);
            _previousClinical = clinical; _previousTechnical = technical;
            UpdateMeasurementAges();
            UpdateMonitorAlarms();
        }

        private void UpdateMeasurementAges()
        {
            _view.HeartRate.UpdateAge(_time); _view.PulseRate.UpdateAge(_time);
            _view.OxygenSaturation.UpdateAge(_time); _view.Systolic.UpdateAge(_time); _view.Diastolic.UpdateAge(_time);
        }
        private bool Accept(string message,bool finding = false)
        {
            if (_doseAwaitingOutcome)
            {
                FindingAfterDose = message;
                _doseAwaitingOutcome = false;
            }
            _view.ActionFeedback = message;
            Emit(ClinicEventKind.Treatment, message, finding:finding);
            RefreshMeasurements();
            RefreshView();
            return true;
        }
        private bool Reject(string message)
        { _doseAwaitingOutcome = false; _view.ActionFeedback = message; RefreshView(); return false; }
        internal void Emit(ClinicEventKind kind, string message, BodyPart site = BodyPart.None, bool finding = false)
        {
            if (kind == ClinicEventKind.ClinicalAlert) FindingAfterDose = null;
            else if (FindingAfterDose != null && finding) FindingAfterDose = message;
            if (_events.Count >= 256) _events.Dequeue();
            _events.Enqueue(new ClinicEvent(kind, _time, message) { Site = site });
        }
        private void FillHistory(double[] output, double[] history, double seconds)
        {
            // A one-sample display delay permits a smooth fractional scroll
            // between fixed acquisition ticks. Interpolate only adjacent valid
            // observations; disconnected leads leave a gap in recorded history.
            double offset = 1 - Clamp(_accumulator / Step, 0, 1);
            for (int i = 0; i < output.Length; i++)
            {
                double age = seconds * WaveformSampleRate * ((output.Length - 1 - i) / (double)output.Length) + offset;
                if (age > _historyCount - 1 + 1e-9) { output[i] = double.NaN; continue; }
                int back = (int)Math.Floor(age + 1e-10);
                int recent = (_historyHead - 1 - back + HistoryCapacity) % HistoryCapacity;
                double fraction = age - back;
                output[i] = fraction <= 1e-9 ? history[recent] :
                    history[recent] + (history[(recent - 1 + HistoryCapacity) % HistoryCapacity] - history[recent]) * fraction;
            }
        }
        // A narrow deflection can peak between adjacent 120 Hz ticks. Give the nearest
        // sample the modeled deflection at that instant, before adding ectopy or artifact.
        private static double SampleNarrowComplex(double phase,double advance) => Qrs(SampleNarrowPhase(phase,advance));

        private static double SampleNarrowPhase(double phase,double advance)
        {
            double half = advance*.5;
            if (RPeakPhase > phase-half && RPeakPhase <= phase+half) return RPeakPhase;
            if (.275 > phase-half && .275 <= phase+half) return .275;
            if (.328 > phase-half && .328 <= phase+half) return .328;
            return phase;
        }

        private static double Qrs(double phase)
        {
            return 0.12 * Gaussian(phase, 0.12, 0.025) - 0.16 * Gaussian(phase, 0.275, 0.009) +
                0.98 * Gaussian(phase, RPeakPhase, 0.008) - 0.28 * Gaussian(phase, 0.328, 0.012) +
                0.26 * Gaussian(phase, 0.54, 0.06);
        }
        private double VentricularComplex(double phase)
        {
            // Keep one contour for this patient. Each uses the same ventricular
            // activation point for the recorder, QRS sound, and SYNC marker.
            switch (_ventricularShape)
            {
                case 0: // Broad upright complex with downward recovery.
                    return .95 * Gaussian(phase,RPeakPhase,.084) - .43 * Gaussian(phase,.56,.075);
                case 1: // Small initial rise followed by a deep, slurred downstroke.
                    return .27 * Gaussian(phase,.15,.036) - .90 * Gaussian(phase,RPeakPhase,.086) +
                        .36 * Gaussian(phase,.57,.082);
                default: // Two joined peaks and a visible notch inside the broad complex.
                    return .85 * Gaussian(phase,RPeakPhase,.072) + .55 * Gaussian(phase,.42,.045) -
                        .31 * Gaussian(phase,.359,.020) - .42 * Gaussian(phase,.61,.068);
            }
        }
        private double VentricularTachycardiaComplex(double phase)
        {
            if (!_roundedVentricularTachycardia) return VentricularComplex(phase);
            // A continuous wide excursion with a rounded trough and a slightly sharper crest.
            // Center the crest on the same ventricular activation marker as the other contours.
            double fundamental = Math.Cos(2 * Math.PI * (phase - RPeakPhase));
            return .86 * fundamental + .12 * (2 * fundamental * fundamental - 1);
        }
        private double EscapeComplex(double phase)
        {
            if (_circulationRestoredAt < 0 || _ventricularShape == 0)
                return .56 * Gaussian(phase,RPeakPhase,.028) - .22 * Gaussian(phase,.36,.04);
            return .68 * VentricularComplex(phase);
        }
        private static double Pleth(double phase)
        {
            double main = phase < 0.04 ? 0 : (phase - 0.04) * 23 * Math.Exp(-(phase - 0.04) * 8.5);
            return Clamp(main + 0.12 * Gaussian(phase, 0.48, 0.055), 0, 1);
        }
        private static double Gaussian(double x, double center, double width)
        { double z = (x - center) / width; return Math.Exp(-0.5 * z * z); }
        private static double Clamp(double value, double low, double high)
        { return Math.Max(low, Math.Min(high, value)); }
    }
}
