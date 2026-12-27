using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public enum CriticalAction
    {
        Examine, TwelveLead, Arterial, Pump, Ventilate, StopVentilator, Scan, Blood, Biogel, Repair,
        SampleGlucose, SampleChemistry, GiveAntimicrobial, GiveGlucose, GiveSupport, GiveElectrolyte,
        Warm, Cool, ServiceCircuit, ReviewPort, BookCrew, ToggleSync, IsolateExposure, InspectExposure, GiveAntidote, SecureFragment, IsolatePower, AskConsent, MarkScar, DeferRevision,
        AskWitness, FileFirst, FileSecond, ReseatProbe, MoveToCot, GiveHeparin, Reperfuse, DrainChest,
        GivePressorBridge, GiveRhythmBuffer, CoreCapture, CoreSeal, CoreReplant, ConfirmFingerConsent, CheckDigitFlow,
        WorkOrderJacket, WorkOrderWitness, WorkOrderCompare, WorkOrderFacts, WorkOrderSign, GiveEpinephrine
    }

    public sealed partial class ClinicSession
    {
        private CriticalTemplate _critical;
        private int _criticalIndex = -1;
        private const double CrewWait = 28, ObservationTime = 14;
        private double _criticalExam = -1, _criticalCrew = -1, _criticalStable = -1;
        private bool _exposureChecked, _fragmentSecured, _powerIsolated, _antidoteGiven;
        private bool ElectricInjury { get { return IsCriticalReferral && _critical.Title == "Breaker cabinet"; } }
        internal bool PowerNeedsIsolation { get { return ElectricInjury && !_powerIsolated; } }
        internal bool NeedsBedsideBag => ElectricInjury && IsCriticalAlive && _powerIsolated &&
            !_view.AirwaySupported && !_ventRunning;
        internal string BreakerCarePrompt
        {
            get
            {
                if (!ElectricInjury || !IsCriticalAlive || !_powerIsolated || _hasPulse) return null;
                if (_view.AedAnalyzing) return "Stand clear for the AED.";
                if (_view.DefibCharging) return "Charging. Watch the capacitor and the patient.";
                if (_view.CanShock) return "Charge ready. Stand clear and select Deliver.";
                if (_view.ChargedJoules > 0 && ManualCprActive) return "Charged. Stop compressions and stand clear.";
                if (_airwayWork > 0) return "Watch for chest rise while fitting the mask.";
                if (NeedsBedsideBag) return "Fit the bedside bag and mask at the head.";
                if (!ManualCompressionsAvailable && !_view.PoweredCprActive) return CompressorCarePrompt;
                if (ManualCompressionsAvailable)
                {
                    if (_pulseWork > 0) return "Give the wrist check a moment.";
                    if (!PulseAssessed) return "Check the wrist for a pulse.";
                    if (!_view.CprActive) return "No pulse felt. Start CPR at the chest.";
                }
                if (!_view.EcgConnected) return "Attach the ECG at the chest.";
                if (!_view.ManualDefibrillator) return _shockAdvised ?
                    "Shock advised. Charge the defibrillator." : "Use the AED to check the rhythm.";
                return "Compare the ECG with the wrist before choosing a shock.";
            }
        }
        internal bool NeedsBroadGuard => CriticalHas(Care.Infect) && !_packGiven;
        internal bool CriticalAntimicrobialPending => _criticalExam >= 0 && NeedsBroadGuard;
        internal const string BroadGuardReferralCue = "No usable BroadGuard dose. Call Medbay for infection care.";
        private bool _broadGuardUnavailable;
        internal bool BroadGuardNeedsMedbay => CriticalAntimicrobialPending && _broadGuardUnavailable;

        internal void SetBroadGuardAvailability(bool available)
        {
            if (_broadGuardUnavailable == !available) return;
            _broadGuardUnavailable = !available;
            RefreshView();
        }

        internal BodyPart ExaminedFragmentSite => IsCriticalAlive && _criticalExam >= 0 && FragmentNeedsBrace &&
            (!SecondWorkOrderVisit || WorkOrderThighObserved) ? FragmentSite : BodyPart.None;

        internal BodyPart ExaminedSource => IsCriticalAlive && _criticalExam>=0 && _critical!=null ?
            _critical.Site : BodyPart.None;

        internal CriticalAction? LocalProcedure(BodyPart site)
        {
            if (!IsCriticalAlive || PowerNeedsIsolation || _criticalExam < 0) return null;
            if (HasMovingProbe && site == BodyPart.RightHand && FaultAffectsOptics) return CriticalAction.ReseatProbe;
            if (site != BodyPart.None && site == ExaminedFragmentSite) return CriticalAction.SecureFragment;
            if (site != _critical.Site) return null;
            // A damaged airway insert may need both actions. The order is the same
            // as CriticalCauseIssue so that the highlighted site has the stated control.
            if (CriticalHas(Care.Circuit) && !_circuitServiced) return CriticalAction.ServiceCircuit;
            if (CriticalHas(Care.Implant) && !_portReviewed) return CriticalAction.ReviewPort;
            if (Overdose && !_exposureChecked) return CriticalAction.InspectExposure;
            if (CriticalHas(Care.Radiation) && !_thermalCare) return CriticalAction.IsolateExposure;
            return null;
        }
        private bool PenetratingWound { get { return Ramp || RodTrauma || IsCriticalReferral && _critical.Title == "Split loading pallet"; } }
        private bool FentanylVisit => _criticalIndex == CriticalCatalog.FentanylExposure;
        private bool Overdose => _criticalIndex == 24 || FentanylVisit || GateLockers || StockRoomExposure;
        internal bool HasExposureClue => Overdose || OneNameMissingVisit;
        internal bool ExposureExamined => _exposureChecked;
        internal bool HasReportedExposure => HasExposureClue || ElectricInjury || BreakerRoom ||
            CriticalHas(Care.Radiation | Care.Heat | Care.Cold) ||
            IsCriticalReferral && (_critical.Title is "Galley relief" or "Filter dust" or "Vent smoke" or "Air-line bell");
        internal string RecordedExposureFinding { get; private set; }
        private bool HasReversibleOpioidExposure => FentanylVisit ||
            _criticalIndex == 24 && _critical.Title == "Borrowed injector" ||
            _criticalIndex == CriticalCatalog.LockerOwned && _recordedProperty;
        private const string FentanylLabel = "The packet says fentanyl.";
        private bool _consents, _scarMarked;
        internal bool NarrowOutline { get; private set; }
        public bool IsElective { get { return _criticalIndex == CriticalCatalog.CosmeticIndex; } }
        internal bool MayUseToolsetRevision => IsElective && _licenseTier >= 4;
        private bool _criticalArrested, _criticalConverted, _portReviewed, _circuitServiced, _thermalCare;
        private bool _infused, _transfused, _biogel, _repaired, _packGiven, _saltsGiven, _primaryPackMissed;
        private readonly HashSet<string> _missedPrimaryPacks = new HashSet<string>(StringComparer.Ordinal);
        private bool _monitorChannelPowered = true;
        public void SetCriticalSensorPower(bool powered)
        {
            if (_monitorChannelPowered == powered) return;
            _monitorChannelPowered = powered;
            if (!powered)
            {
                ClearBreathReadings();
                DisconnectArterial();
                ResetOpticalSignal();
                RefreshOpticalMeasurements();
            }
            UpdateMonitorAlarms();
        }
        private bool _ventRunning, _arterialConnected, _scanAtSource, _chemSampled, _glucoseRechecked;
        private double _responseAt = -1, _lastPrint = -1, _scanTime = -1, _glucoseTime = -1;
        private double _machineEnd, _pumpEnd, _bloodEnd, _repairEnd;
        internal BodyPart PumpSite { get; private set; }
        internal BodyPart BloodSite { get; private set; }
        private double _printChangedAt = -1;
        private CriticalAction _machine;
        private BodyPart _scanSite;
        private CriticalGear _available;
        private double _nextAfRate = 146, _nextAfInterval;
        private int _afBeat;
        private bool _sync, _waitingForR;
        private const double SyncWaitSeconds = 6;
        private double _syncDeadline;
        private readonly double[] _rMarkers = new double[32];
        private int _rMarkerNext, _rMarkerCount;
        public int MarkerCount { get { return RMarkers ? _rMarkerCount : 0; } }
        public double MarkerTime(int ordinal) { return ordinal < 0 || ordinal >= MarkerCount ? -1 : _rMarkers[(_rMarkerNext - 1 - ordinal + _rMarkers.Length) % _rMarkers.Length]; }
        private void RememberR()
        {
            if (!RMarkers) return;
            _rMarkers[_rMarkerNext] = _time;
            _rMarkerNext = (_rMarkerNext + 1) % _rMarkers.Length;
            _rMarkerCount = Math.Min(_rMarkers.Length,_rMarkerCount+1);
        }
        private int _syncEnergy;
        public string CriticalTitle { get { return IsCriticalReferral ? _critical.Title : ""; } }
        public bool IsCriticalReferral { get { return _critical != null; } }
        internal bool IsEquipmentEligible => !Manikin && !_recoveryMonitor && _silva != SilvaEncounter.Farewell &&
            !IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission;
        public bool SyncEnabled { get { return _sync; } }
        public bool WaitingForR { get { return _waitingForR; } }
        public bool VentilatorRunning => _ventRunning && !IsTerminal;
        public bool ArtConnected { get { return _arterialConnected; } }
        public bool CrewBooked { get { return _criticalCrew >= 0; } }
        public int CriticalCrewSeconds { get { return CrewBooked ? Math.Max(0,(int)Math.Ceiling((OneRideVisit ? RideWait : PriorityBleedCall ? 10 : CrewWait) - (_time - _criticalCrew))) : 0; } }
        internal bool StaffedTakeoverOffered => !_view.CanHandover && (BleedInProgress ? BleedCanTransfer : ComplicationCrewReady || InfarctStaffedTakeoverReady ||
            PneumothoraxTakeoverReady ||
            IsCriticalAlive && !ElectricInjury && CrewBooked && CriticalCrewSeconds == 0 &&
            (CriticalCatalog.AllowsStaffedTakeover(_criticalIndex) || OneRideStaffedTakeoverReady || EcmoChestTakeoverReady ||
                BackupAirTakeoverReady || PlatformCrewTakeoverReady || PotassiumCrewTakeoverReady));

        internal bool TryStaffedTakeover()
        {
            if (!StaffedTakeoverOffered || HandsOccupied) return false;
            bool assessed = BodyExamAt >= 0 || _firstPulseCheck >= 0;
            // Give the player time to reach the takeover button after providing a steady run.
            // This records work for billing. Physiology still uses the actual compression timing.
            const double takeoverCompressionGrace = 3;
            bool supported = ComplicationSupportReady || _time - _lastEstablishedCompression <= takeoverCompressionGrace ||
                BagMaskDelivering || _ventRunning && BreathReachesPatient || EcmoCirculationSupported || EcmoRunning && _hasPulse;
            bool ecmoChest = EcmoChestTakeoverReady;
            bool qualify = BleedCanTransfer || OneRideStaffedTakeoverReady || ecmoChest || PneumothoraxTakeoverReady ||
                PlatformCrewTakeoverReady || PotassiumCrewTakeoverReady || assessed && supported;
            SetReviewedSatisfaction(qualify ? 100 : 0,
                !qualify && !assessed ? SatisfactionReason.AssessmentMissingAtTakeover : SatisfactionReason.None,
                !qualify && !supported ? SatisfactionReason.SupportMissingAtTakeover : SatisfactionReason.None);
            _view.FeeCredits = qualify ? 100 : 0;
            _view.SettlementNote = BleedCanTransfer ? "Bleeding flagged. The team continued care during transfer." : ecmoChest ? EcmoCrewNote : "The crew took over at the bedside.";
            CancelBodyExam();
            CommitDisposition(VisitDisposition.CrewTakeover);
            _view.Stage = ClinicStage.HandedOver;
            StopPoweredCompressions();
            _view.CprActive = false;
            ResetDefibrillator();
            Emit(ClinicEventKind.Disposition,_view.SettlementNote);
            return Accept(_view.SettlementNote);
        }
        public string PrintFinding { get; private set; } = "";
        public string ScanFinding { get; private set; } = "";
        public int PrintAge { get { return _lastPrint < 0 ? -1 : (int)(_time - _lastPrint); } }
        internal double LastScanAt => _scanTime;
        public int ScanAge { get { return _scanTime < 0 ? -1 : (int)(_time - _scanTime); } }
        internal double LastChemistryAt { get; private set; } = -1;
        public string SampleFinding { get; private set; } = "";
        public string SourceFinding(BodyPart site)
        {
            if (DreamDustFinding(site) is string deterioration) return deterioration;
            if (site == BodyPart.LeftUpperArm && QuietPurchaseVisit && _shoulderRechecked)
                return ShoulderResponse;
            string loss = LimbLossFinding(site);
            if (loss.Length > 0) return loss;
            string oneName = OneNameExam(site);
            if (oneName.Length > 0) return oneName;
            string finger = FingerAtSite(site);
            if (finger.Length > 0) return finger;
            string workOrder = WorkOrderFinding(site);
            if (workOrder.Length > 0) return workOrder;
            string revolution = RevolutionCompanionFinding(site);
            if (revolution.Length > 0) return revolution;
            string laundry = LaundryFinding(site);
            if (laundry != null) return laundry;
            string patrol = PatrolFinding(site);
            if (patrol != null) return patrol;
            string kettle = KettleFinding(site);
            if (kettle != null) return kettle;
            if (RodCaptured && site == CoreSourceSite) return NeedsRodSeal ? RodCapturedCue : RodSealedCue;
            string sealant = SealantFinding(site);
            if (sealant.Length > 0) return sealant;
            if (StrokeImproving && site == BodyPart.Head && _criticalExam >= 0) return StrokeImprovedFinding;
            if (site == BodyPart.Chest && ChestDrainReassessment() is string chest) return chest;
            if (site == BodyPart.Chest && ChestTrauma && !_repaired && _criticalExam >= 0) return CargoChestFinding;
            if (FentanylVisit && _exposureChecked && site == BodyPart.Head)
                return _antidoteGiven ? "The packet says fentanyl. Breathing is picking up after Naloxgone." :
                    "The packet says fentanyl. Breathing is still slow and shallow.";
            string repeat = LocalReassessment(site);
            if (ChaseDispatch && site == BodyPart.Chest && _criticalExam >= 0 && BreathReachesPatient)
                return ChaseBreathes ? "Luo's chest rises on its own." : "His chest rises with assisted breaths.";
            return repeat.Length > 0 ? repeat : IsCriticalReferral && site == _critical.Site && _criticalExam >= 0 ? _critical.Finding : "";
        }
        public double PreviousPrintTime { get { return _printChangedAt; } }
        public string PreviousPrintFinding { get; private set; } = "";
        public bool PrintRaised { get; private set; }
        public double[] PrintSamples { get; private set; }
        public double PrintedAt { get { return _lastPrint; } }
        public double RemainingObservation => _criticalStable < 0 || ObservationInterrupted ? double.NaN :
            Math.Max(0, RequiredObservation - StableObservationElapsed(_criticalStable));
        private double RequiredObservation { get { return (_criticalArrested ? CoronaryCase ? 10 : 35 :
            ObservationTime - _dressingObservationReduction) - (_biogel ? 5 : 0); } }
        private bool CriticalHas(Care any) { return IsCriticalReferral && _critical.Has(any); }
        private bool CriticalBreathes { get { return ChaseDispatch ? ChaseBreathes : IsCriticalReferral && _hasPulse && (!CriticalHas(Care.Air | Care.Vent | Care.Arrest | Care.VF) || OneNameMissingVisit && !OneNameChestInjury ||
            _antidoteGiven || PleuralDrainRecovery >= .65) && (!_criticalArrested || RecoveredBreathingReserve); } }
        private bool CriticalSupported { get { return _ventRunning || _view.AirwaySupported || CriticalBreathes; } }
        private bool CriticalDevice(CriticalGear gear) { return (_available & gear) == gear; }
        private bool UnsynchronizedRhythm => _rhythm == ElectricalRhythm.VentricularFibrillation || _rhythm == ElectricalRhythm.VT;
        private bool SyncRhythm => _rhythm == ElectricalRhythm.AF || _rhythm == ElectricalRhythm.SVT;
        private bool CriticalShockable => UnsynchronizedRhythm && (!_hasPulse || _view.ManualDefibrillator);
        private bool IsCriticalAlive { get { return IsCriticalReferral && !IsTerminal && _view.Stage != ClinicStage.AwaitingAdmission; } }
        internal const string SyncPressureNeeded = "Measure upper-arm BP.";
        internal const string UnsynchronizedRhythmCue = "Use unsynchronized shock for this rhythm.";
        private bool CanSync => SyncBlocker == CareBlocker.None;
        internal bool ShowsUnsynchronizedRhythmCue => MonitorReadable && UnsynchronizedRhythm;
        private CareBlocker SyncSignalBlocker
        {
            get
            {
                if (!IsEquipmentEligible || !_defibAvailable || !_view.ManualDefibrillator) return CareBlocker.DefibUnavailable;
                if (!_view.EcgConnected) return CareBlocker.LeadsOff;
                if (!_monitorChannelPowered || !MonitorReadable) return CareBlocker.LeadsUnreadable;
                if (ShockArtifact) return CareBlocker.SyncMarkers;
                return CareBlocker.None;
            }
        }
        private CareBlocker SyncBlocker => ManualCprActive ? CareBlocker.Compressions :
            HandsOccupied ? CareBlocker.HandsBusy : SyncSignalBlocker;
        internal string ManualEcgIssue { get { return MonitorReadable ? null :
            _view.EcgConnected ? "ECG signal lost - check leads." : "Attach the ECG at the chest."; } }

        private void InitializeCritical()
        {
            PrepareCriticalTrauma();
            InitializeLimbLoss();
            PrepareWorkOrder();
            PrepareRevolutionCompanion();
            if (FingerReplantVisit) CareJournal.Name(CriticalCatalog.GloveLeftBehindTitle);
            _hasPulse = !_critical.Has(Care.Arrest | Care.VF);
            _criticalArrested = !_hasPulse;
            _rhythm = _critical.Has(Care.VF) ? ElectricalRhythm.VentricularFibrillation :
                _critical.Has(Care.SVT) ? ElectricalRhythm.SVT : _critical.Has(Care.VT) ? ElectricalRhythm.VT :
                _critical.Has(Care.AF) ? ElectricalRhythm.AF :
                _critical.Has(Care.Flat) ? ElectricalRhythm.Asystole : _hasPulse ? ElectricalRhythm.Sinus : ElectricalRhythm.Organized;
            _oxygen = SmokeReferral ? 94 : _critical.Has(Care.Air | Care.Vent) ? 79 : 96;
            if (LaundryVisit && LaundryNeedsWard) _oxygen = 93;
            if (CriticalCatalog.SmokeMaskSlips(_seed)) _maskFit = MaskFit.WorkingLoose;
            if (ChaseDispatch) InitializeChase();
            if (RedTagVisit) CareJournal.Name(CriticalCatalog.RedTagTitle);
            if (OneRideVisit) CareJournal.Name(CriticalCatalog.OneRideApprovedTitle);
            if (LaundryVisit) CareJournal.Name(CriticalCatalog.LaundryQueueTitle);
            if (PatrolVisit) CareJournal.Name(CriticalCatalog.PatrolTitle);
            if (OneNameMissingVisit) InitializeOneNameMissing();
            _view.Complaint = _critical.History;
        }

        public void ConfigureCriticalGear(CriticalGear gear)
        {
            _available = gear;
            if (!CriticalDevice(CriticalGear.Ecmo)) LoseEcmoPower();
            if (!CriticalDevice(CriticalGear.Arterial | CriticalGear.Monitor3)) DisconnectArterial();
            if (!CriticalDevice(NeedsFor(CriticalAction.Ventilate)))
            {
                SetVentilation(false);
                RemoveCapnographyLine();
            }
            if (!CriticalDevice(CriticalGear.Manual) || !MonitorReadable)
            {
                var reason = !CriticalDevice(CriticalGear.Manual) ? CareBlocker.DefibUnavailable :
                    _view.EcgConnected ? CareBlocker.LeadsUnreadable : CareBlocker.LeadsOff;
                InterruptSync(reason);
                _sync = false;
            }
        }

        public static CriticalGear DeviceFor(CriticalAction a)
        {
            switch (a)
            {
                case CriticalAction.TwelveLead: return CriticalGear.TwelveLead;
                case CriticalAction.SampleChemistry: return CriticalGear.Laboratory;
                case CriticalAction.Arterial: return CriticalGear.Arterial;
                case CriticalAction.Pump: return CriticalGear.Pump;
                case CriticalAction.Ventilate: return CriticalGear.Ventilator;
                case CriticalAction.Scan: return CriticalGear.Ultrasound;
                case CriticalAction.Blood: case CriticalAction.Biogel: return CriticalGear.BloodStation;
                case CriticalAction.Repair: case CriticalAction.Reperfuse:
                case CriticalAction.CoreCapture: case CriticalAction.CoreSeal: case CriticalAction.CoreReplant: return CriticalGear.Surgery;
                case CriticalAction.ToggleSync: return CriticalGear.Manual;
                default: return CriticalGear.None;
            }
        }
        internal static CriticalGear NeedsFor(CriticalAction a)
        {
            var gear = DeviceFor(a);
            if (a == CriticalAction.TwelveLead || a == CriticalAction.Arterial || a == CriticalAction.Pump ||
                a == CriticalAction.ToggleSync) gear |= CriticalGear.Monitor3;
            if (a == CriticalAction.Ventilate) gear |= CriticalGear.Monitor4;
            if (a == CriticalAction.Reperfuse) gear |= CriticalGear.Monitor4 | CriticalGear.TwelveLead;
            if (a == CriticalAction.CoreReplant) gear |= CriticalGear.Microsurgery;
            return gear;
        }
        public static int DeviceCost(CriticalAction a)
        {
            switch (a)
            {
                case CriticalAction.TwelveLead: case CriticalAction.Arterial: case CriticalAction.Scan: case CriticalAction.SampleChemistry: return 1;
                case CriticalAction.Pump: case CriticalAction.Blood: case CriticalAction.Biogel: return 2;
                case CriticalAction.Ventilate: return 3;
                case CriticalAction.Repair: case CriticalAction.Reperfuse:
                case CriticalAction.CoreCapture: case CriticalAction.CoreSeal: case CriticalAction.CoreReplant: return 4;
                default: return 0;
            }
        }
        public static string StockFor(CriticalAction a)
        {
            switch (a)
            {
                case CriticalAction.CoreCapture: return CaptureKey;
                case CriticalAction.CoreSeal: return "sterile";
                case CriticalAction.CoreReplant: return CouplerKey;
                case CriticalAction.Pump: case CriticalAction.GiveElectrolyte: return "clearflow";
                case CriticalAction.Blood: return "redblood";
                case CriticalAction.Biogel: return "blueblood";
                case CriticalAction.DrainChest: return "pleuraldrain";
                case CriticalAction.GiveAntidote: return "naloxgone";
                case CriticalAction.Repair: return "sterile";
                case CriticalAction.GiveAntimicrobial: return "broadguard";
                case CriticalAction.GiveGlucose: return "glucorescue";
                case CriticalAction.GiveSupport: return "pulselift";
                case CriticalAction.GiveHeparin: return "heparin";
                case CriticalAction.GivePressorBridge: return PressorBridgeKey;
                case CriticalAction.GiveRhythmBuffer: return RhythmBufferKey;
                case CriticalAction.GiveEpinephrine: return EpinephrineKey;
                default: return null;
            }
        }
        private bool RecentPressure => _arterialConnected && _hasPulse ||
            _view.Systolic.Validity == MeasurementValidity.Reliable && _time - _view.Systolic.LastUpdated <= 60;
        private bool LowPressureObserved { get { return _arterialConnected && _hasPulse ? ArtSystolic < 100 :
            RecentPressure && _view.Systolic.Value < 100; } }
        internal CriticalAction ClearFlowTreatmentAction => CriticalHas(Care.Flow) ? CriticalAction.Pump : CriticalAction.GiveElectrolyte;

        private string InfusionIssue(bool examined)
        {
            if (_pumpEnd > 0) return "ClearFlow infusion is running.";
            if (_infused || !CriticalHas(Care.Flow)) return "The findings don't support another dose of this pack.";
            if (!examined) return "Use Body exam to check all sites.";
            if (CriticalHas(Care.Salts) && !_chemSampled) return "Collect a bedside chemistry sample.";
            // Pump-room arrest needs correction before a measurable pressure can return.
            if (PumpRoomPotassiumVisit && !_hasPulse && !_saltsGiven) return null;
            if (!RecentPressure) return "Check blood pressure with the cuff or arterial line.";
            return LowPressureObserved ? null : "Current blood pressure does not call for an infusion.";
        }

        private string ElectrolyteDoseIssue()
        {
            if (!_chemSampled) return "Collect a bedside chemistry sample.";
            if (_saltsGiven) return "ClearFlow already given. Recheck the patient.";
            if (!NeedsElectrolyteCorrection) return "The chemistry result does not call for electrolyte correction.";
            return ClearFlowTreatmentAction == CriticalAction.Pump ? "Give ClearFlow through the infusion pump." : null;
        }
        public static bool NeedsAccess(CriticalAction a)
        {
            return a == CriticalAction.Pump || a == CriticalAction.Blood || a == CriticalAction.Biogel ||
                a == CriticalAction.GiveAntimicrobial || a == CriticalAction.GiveGlucose || a == CriticalAction.GiveSupport ||
                a == CriticalAction.GiveElectrolyte || a == CriticalAction.GiveAntidote || a == CriticalAction.GiveHeparin ||
                a == CriticalAction.GivePressorBridge || a == CriticalAction.GiveRhythmBuffer || a == CriticalAction.GiveEpinephrine;
        }
        private bool CanOperateDuringCpr(CriticalAction action)
        {
            // Bedside controls operate the instruments while the player keeps time on the chest.
            // Starting surgery and procedures performed directly on the patient still need clear hands.
            return NeedsAccess(action) || (DeviceFor(action) != CriticalGear.None && action != CriticalAction.Repair && action != CriticalAction.Reperfuse) ||
                action == CriticalAction.StopVentilator || action == CriticalAction.SampleGlucose ||
                action == CriticalAction.ServiceCircuit && _view.PoweredCprActive;
        }
        private bool CheckSite(BodyPart site, CriticalAction a)
        {
            if (NeedsAccess(a)) return site == BodyPart.RightForearm || site == BodyPart.LeftForearm;
            switch (a)
            {
                case CriticalAction.Examine: return site != BodyPart.None;
                case CriticalAction.Scan: return site == BodyPart.Chest || site == BodyPart.Abdomen || site == BodyPart.LeftForearm ||
                    FeedStore && site == BodyPart.RightForearm || SecondWorkOrderVisit && site == BodyPart.LeftThigh;
                case CriticalAction.Repair: return TamponadePending ? site == BodyPart.Chest : _critical != null && site == _critical.Site;
                case CriticalAction.DrainChest: return site == BodyPart.Chest;
                case CriticalAction.SampleGlucose: return site == BodyPart.LeftHand || site == BodyPart.RightHand;
                default: return true;
            }
        }
        public string CriticalActionIssue(CriticalAction a, BodyPart site)
        {
            bool commonEquipment = a == CriticalAction.TwelveLead || a == CriticalAction.Arterial ||
                a == CriticalAction.Scan || a == CriticalAction.SampleGlucose || a == CriticalAction.SampleChemistry ||
                a == CriticalAction.Ventilate || a == CriticalAction.StopVentilator || a == CriticalAction.ToggleSync ||
                a == CriticalAction.Warm || a == CriticalAction.Cool || a == CriticalAction.DrainChest ||
                a == CriticalAction.Repair && TamponadePending;
            bool standardCoronaryAction = IsCoronaryReferral &&
                (a == CriticalAction.GiveHeparin || a == CriticalAction.Reperfuse || a == CriticalAction.Biogel);
            bool pulmonaryAnticoagulation = PulmonaryTransferVisit && a == CriticalAction.GiveHeparin;
            bool strokeSupportAction = StrokeWorkup && a == CriticalAction.Biogel;
            if (!IsCriticalAlive && !(IsEquipmentEligible && (commonEquipment || standardCoronaryAction || pulmonaryAnticoagulation || strokeSupportAction ||
                a == CriticalAction.GiveEpinephrine)) &&
                !(PressureLesson && a == CriticalAction.Arterial && _view.Stage == ClinicStage.Recovery))
                return "Action is unavailable.";
            if (ElectricInjury && !_powerIsolated && a != CriticalAction.IsolatePower && a != CriticalAction.BookCrew)
                return "Isolate the damaged power connection before touching the patient.";
            if (SiteAbsent(site)) return MissingSiteIssue;
            if (a == CriticalAction.Examine && site == BodyPart.Chest && CompressorAttached)
                return CompressorClearChest;
            if ((a == CriticalAction.Arterial || a == CriticalAction.SampleChemistry || NeedsAccess(a)) &&
                ForearmAccessIssue(site) is string accessIssue) return accessIssue;
            bool reviewDialysisCard = DialysisArrest && a == CriticalAction.Examine && site == BodyPart.LeftForearm;
            if (a != CriticalAction.BookCrew && (HandsOccupied || (_view.CprActive && !CanOperateDuringCpr(a) && !reviewDialysisCard)))
                return "Your hands are busy. Finish the current task first.";
            if ((!_monitorChannelPowered && (NeedsFor(a) & (CriticalGear.Monitor3 | CriticalGear.Monitor4)) != 0) || !CriticalDevice(NeedsFor(a))) return "Fit and power the licensed equipment.";
            if (!CheckSite(site,a) && NeedsAccess(a)) return "Choose a forearm access port.";
            if (!CheckSite(site,a)) return a == CriticalAction.Scan || a == CriticalAction.Repair ?
                "Select the affected area on the patient." : "Select a site on the patient.";
            bool examined = _criticalExam >= 0;
            string fieldIssue = FieldActionIssue(a,site);
            if (fieldIssue != null) return fieldIssue;
            switch (a)
            {
                case CriticalAction.DrainChest: return ChestDrainIssue();
                case CriticalAction.GiveHeparin: return PulmonaryTransferVisit ? PulmonaryHeparinIssue() : CoronaryActionIssue(a,site);
                case CriticalAction.Reperfuse: return CoronaryActionIssue(a,site);
                case CriticalAction.GivePressorBridge: case CriticalAction.GiveRhythmBuffer: return CompoundIssue(a);
                case CriticalAction.GiveEpinephrine: return EpinephrineIssue();
                case CriticalAction.AskWitness: case CriticalAction.FileFirst: case CriticalAction.FileSecond: case CriticalAction.ReseatProbe:
                case CriticalAction.MoveToCot: return null;
                case CriticalAction.AskConsent: return IsElective && examined && !_consents ? null : "Discuss the examined scar with the patient.";
                case CriticalAction.MarkScar: return IsElective && site == _critical.Site && _consents && !_scarMarked ? null : "Confirm consent and select the left forearm.";
                case CriticalAction.DeferRevision: return IsElective && !_repaired && _repairEnd <= 0 ? null : "The procedure is already underway.";
                case CriticalAction.IsolatePower: return ElectricInjury && !_powerIsolated ? null : "No energized contact reported.";
                case CriticalAction.SecureFragment:
                    if (ExaminedFragmentSite == BodyPart.None) return "Examine the wound before choosing fragment care.";
                    return site != ExaminedFragmentSite || (SecondWorkOrderVisit ? !RecentPressure : !_hasSuccessfulCuff) ?
                        "Check the wound and take a baseline pressure." : null;
                case CriticalAction.InspectExposure:
                    if (OneNameMissingVisit) return _exposureChecked ? "The dose badge is in the chart." : null;
                    if (!Overdose) return "Action is unavailable.";
                    if (_exposureChecked) return "The exposure finding is in the chart.";
                    if (!examined) return "Examine the patient first.";
                    return StockRoomExposure && _nativeHistoryAt < 0 ? "Ask what the coworker saw" : null;
                case CriticalAction.GiveAntidote:
                    if (_antidoteGiven) return "Naloxgone is already recorded. Recheck breathing.";
                    return _exposureChecked && HasReversibleOpioidExposure && _hasPulse ? null :
                        "Confirm opioid exposure and check circulation.";
                case CriticalAction.Examine:
                    return SecondWorkOrderVisit && site == BodyPart.Chest && !_workOrderJacket ? WorkOrderJacketCue : null;
                case CriticalAction.BookCrew: return BleedAlert && BleedKind!=ReturnBleed.Loose ? CrewBooked ? "Crew called" : null :
                    ChaseDispatch ? ChaseNoTransfer :
                    ComplicationCrewAvailable ? CrewBooked ? "Crew called" : null :
                    OneRideVisit ? CurrentRide == RideRoute.StaffedWard ? "Crew called" : null : CanRequestCoronaryWard ? null :
                    DischargeInShop && !UndosedPrimaryPackDue ? "This case can be treated here." : CrewBooked ? "Crew called" : null;
                case CriticalAction.TwelveLead: return !MonitorReadable ? "Connect ECG first." :
                    _machineEnd > 0 ? "A diagnostic capture is running." :
                    MechanicalCpr ? "ECG contains compression artifact." : ShockArtifact ? "Wait for the ECG to clear after the shock." : null;
                case CriticalAction.Arterial: return _arterialConnected ? "Arterial line zeroed." :
                    _machineEnd > 0 ? "A diagnostic capture is running." : null;
                case CriticalAction.Ventilate: return _ventRunning ? "Ventilator is cycling." :
                    CriticalHas(Care.Circuit) && !_circuitServiced ? "Check the airway connection first." : null;
                case CriticalAction.StopVentilator: return _ventRunning ? null : "Ventilator is stopped.";
                case CriticalAction.Scan:
                    if (SecondWorkOrderVisit && site == BodyPart.Chest && !_workOrderJacket) return WorkOrderJacketCue;
                    if (SecondWorkOrderVisit && site == BodyPart.LeftThigh && !WorkOrderThighObserved) return WorkOrderThighCue;
                    return _machineEnd > 0 ? "A diagnostic capture is running." : null;
                case CriticalAction.ToggleSync: return _waitingForR ? "Waiting for an R wave." :
                    _sync ? null : CareDecisions.BlockerText(SyncSignalBlocker);
                case CriticalAction.SampleGlucose: return null;
                case CriticalAction.SampleChemistry: return ClotSampleCurrent ? ClotUnchanged :
                    NonElevationAcsVisit ? CardiacMarkerIssue() : null;
                case CriticalAction.ReviewPort: return examined && CriticalHas(Care.Implant) && !_portReviewed ? null : "No port fault recorded here.";
                case CriticalAction.ServiceCircuit:
                    if (WardCotBreathing) return MaskLeaks && _ventRunning && site == BodyPart.Head &&
                        _wardMaskLeakExamined ? null : "Check the mask at the head.";
                    if (SmokeReferral) return MaskLeaks && _ventRunning && site == BodyPart.Head ? null : "Check the mask at the head.";
                    return examined && CriticalHas(Care.Circuit) && !_circuitServiced ? null : "No circuit fault recorded here.";
                case CriticalAction.IsolateExposure: return examined && CriticalHas(Care.Radiation) && !_thermalCare ? null : "Check the badge and the exposure history.";
                case CriticalAction.Warm: case CriticalAction.Cool:
                    return _thermalCare ? "Temperature returning toward baseline." : null;
                case CriticalAction.Blood:
                    if (RevolutionCompanionVisit) return RevolutionBloodIssue();
                    if (SecondWorkOrderVisit) return WorkOrderBloodIssue();
                    if (LegLoss) return LimbBloodIssue();
                    if (GuidingAbdominalBlood) return AbdominalBloodIssue();
                    return _scanAtSource && CriticalHas(Care.Blood) && LowPressureObserved && !_transfused && _bloodEnd <= 0 ?
                        null : "Confirm a bleeding source and low pressure before blood replacement.";
                case CriticalAction.Biogel:
                    if (StrokeWorkup) return StrokeBloodIssue();
                    if (CoronaryCase) return CoronaryBlueBloodIssue();
                    return CriticalHas(Care.Blood | Care.Flow | Care.Implant) && (!CriticalHas(Care.Blood) || _repaired) &&
                        _criticalStable >= 0 && _hasPulse && RecentPressure && !_biogel && _bloodEnd <= 0 ?
                        null : "Blue Blood is for monitored vascular recovery.";
                case CriticalAction.Repair:
                    if (TamponadePending) return TamponadeOperationIssue();
                    if (IsElective) return _consents && _scarMarked && !_repaired && _repairEnd <= 0 && RecentPressure ? null :
                    "Confirm consent, record pressure and mark the scar.";
                    if (RodTrauma) return _rodCaptured ? RodCapturedCue : "Use the capture cassette at the abdomen or brace the rod for transfer.";
                    if (ChestTrauma && !PleuralBlood) return "Use the chest drain for pleural air.";
                    if (FreightScanBeforeRepair) return FreightRepeatScanCue;
                    return _scanAtSource && CriticalHas(Care.Repair | Care.ChestRepair) && !_repaired && _repairEnd <= 0 &&
                    (!CriticalHas(Care.Blood) || _transfused) && CriticalSupported && RecentPressure ? null :
                    "Confirm the source and establish breathing and pressure support.";
                case CriticalAction.CoreCapture: case CriticalAction.CoreSeal: case CriticalAction.CoreReplant:
                    return CoreProcedureIssue(a,site);
                case CriticalAction.ConfirmFingerConsent: return FingerReplantVisit && !_fingerConsent &&
                    examined && site == BodyPart.LeftHand && _hasPulse ? _time < 190 ? null :
                    "The cassette's viability indicator expired. Dress and arrange transfer." : "Examine the hand first.";
                case CriticalAction.CheckDigitFlow: return DigitFlowIssue(site);
                case CriticalAction.WorkOrderJacket: case CriticalAction.WorkOrderWitness: case CriticalAction.WorkOrderCompare:
                case CriticalAction.WorkOrderFacts: case CriticalAction.WorkOrderSign:
                    return WorkOrderActionIssue(a,site);
                case CriticalAction.Pump: return InfusionIssue(examined);
                case CriticalAction.GiveAntimicrobial: return examined && CriticalHas(Care.Infect) && !_packGiven ? null : "The findings don't support another dose of this pack.";
                case CriticalAction.GiveGlucose: return _glucoseTime >= 0 && MeasuredGlucose < 3 && !_packGiven ? null : "The findings don't support another dose of this pack.";
                case CriticalAction.GiveSupport:
                    if (CirculationPackAdjunct) return PulseLiftBridgeIssue();
                    if (examined && CriticalHas(Care.Slow) && !_packGiven)
                    {
                        if (!MonitorReadable) return "Connect ECG first.";
                        if (!RecentPressure) return CirculationPackPressureNeeded;
                        if (!LowPressureObserved) return CirculationPackPressureAdequate;
                    }
                    return examined && !_packGiven && (CriticalHas(Care.Allergy | Care.Bronch) ||
                        CriticalHas(Care.Slow) && LowPressureObserved && MonitorReadable) ? null : "The findings don't support another dose of this pack.";
                case CriticalAction.GiveElectrolyte: return ElectrolyteDoseIssue();
                default: return "Action is unavailable.";
            }
        }
        public bool TryCritical(CriticalAction action, BodyPart site, Func<string,bool> hasStock,
            Func<string,DoseResult> administer, Func<CriticalGear,double,bool> spend)
            => TryCritical(action,site,hasStock,administer,spend,false);

        internal bool TryCritical(CriticalAction action, BodyPart site, Func<string,bool> hasStock,
            Func<string,DoseResult> administer, Func<CriticalGear,double,bool> spend, bool toolsetAssist,
            Func<CriticalGear,double,Func<bool>,bool> runPoweredOperation = null)
        {
            string issue = CriticalActionIssue(action,site);
            if (issue != null) return Reject(issue);
            if (toolsetAssist && (!MayUseToolsetRevision || action != CriticalAction.Repair ||
                hasStock?.Invoke(NativeMedicine.SurgeryToolset) != true))
                return Reject("Place a Surgery Toolset in shop stock.");
            string key = StockFor(action);
            if (action == CriticalAction.SampleGlucose && (hasStock == null || !hasStock("glucose"))) return Reject("Fit the glucose sampler.");
            if (key != null && (hasStock == null || !hasStock(key)))
            {
                RecordDose(key,site,DoseResult.Unavailable);
                return Reject("No eligible stock is reserved.");
            }
            if (action == CriticalAction.DrainChest) return StartChestDrain(hasStock,administer);
            if (action == CriticalAction.Repair && TamponadePending)
                return StartTamponadeRepair(administer,spend,runPoweredOperation);
            if (action == CriticalAction.CoreCapture || action == CriticalAction.CoreSeal || action == CriticalAction.CoreReplant)
                return StartCoreProcedure(action,site,hasStock,administer,spend,runPoweredOperation);
            if (action == CriticalAction.GiveEpinephrine) return TryEpinephrine(site,administer);
            if (IsCompoundKey(key)) return TryCompound(action,site,administer);
            int cost = DeviceCost(action);
            if (cost > 0 && (spend == null || !spend(DeviceFor(action),cost))) return Reject("Not enough battery power.");
            int doseRecord = 0;
            if (key != null)
            {
                var dose = administer == null ? DoseResult.Unavailable : administer(key);
                var delivery = action == CriticalAction.Pump ? DoseDelivery.InfusionPump :
                    NeedsAccess(action) ? DoseDelivery.OpenPack : DoseDelivery.Bedside;
                doseRecord = RecordDose(key,site,dose,delivery);
                if (dose == DoseResult.Unavailable) return Reject("No eligible stock is reserved.");
                if (dose == DoseResult.NoResponse)
                {
                    if (key != "blueblood" && key != "heparin" && !(action == CriticalAction.GiveSupport && CirculationPackAdjunct))
                        MarkPrimaryPackMissed(key);
                    if (PendingReferralRetry == key) return Accept(DoseMissFinding);
                    return Accept(ChaseDispatch || DialysisArrest ? "No response. Use another pack from clinic stock." :
                        RetryPackCue);
                }
            }
            switch (action)
            {
                case CriticalAction.WorkOrderJacket: case CriticalAction.WorkOrderWitness: case CriticalAction.WorkOrderCompare:
                case CriticalAction.WorkOrderFacts: case CriticalAction.WorkOrderSign: return DoWorkOrderAction(action);
                case CriticalAction.ConfirmFingerConsent:
                    _fingerConsent = true;
                    CareJournal.Add(CareRecordKind.FingerConsent,_time,BodyPart.LeftHand);
                    return Accept("The cassette's indicator is good. They ask you to try the cradle if the ward can check it afterward.");
                case CriticalAction.CheckDigitFlow:
                    _fingerFlowEnd = _time+2.5;
                    return Accept("Checking fingertip flow.");
                case CriticalAction.GiveHeparin:
                    _heparinGiven = true;
                    if (PulmonaryTransferVisit) _pulmonaryHeparinAt=_time;
                    return Accept("Heparin recorded.");
                case CriticalAction.Reperfuse:
                    _reperfusionWork = 10;
                    Emit(ClinicEventKind.CoreDriveEngaged,"");
                    return Accept("Reperfusion underway. Keep the ECG connected.");
                case CriticalAction.AskWitness: case CriticalAction.FileFirst: case CriticalAction.FileSecond: case CriticalAction.ReseatProbe:
                case CriticalAction.MoveToCot:
                    return DoFieldAction(action);
                case CriticalAction.AskConsent:
                    if (CriticalCatalog.ScarPreference(_seed)==2) return EndConsultation("I'd like to leave it alone today. Please put the kit away.");
                    RecordHistory(ref _consents);
                    return Accept(CriticalCatalog.ScarPreference(_seed)==1 ? "Show me the outline first. It's just the bit my cuff rubs against." :
                        "I understand. Just the raised line on my left forearm, please.");
                case CriticalAction.MarkScar:
                    ActiveProcedure = new ProcedureGesture(_critical.Site,PartTreatment.MarkScar,NarrowOutline);
                    return Accept("Mark the patient's agreed outline.");
                case CriticalAction.DeferRevision:
                    return EndConsultation("Revision deferred with the patient. No charge.");
                case CriticalAction.IsolatePower: _powerIsolated = true; return Accept("Power isolated. The patient can be approached.");
                case CriticalAction.SecureFragment:
                    ActiveProcedure = new ProcedureGesture(FragmentSite,PartTreatment.SecureFragment);
                    return Accept("Secure the projecting fragment for transport.");
                case CriticalAction.InspectExposure:
                    _exposureChecked = true;
                    RecordedExposureFinding = OneNameMissingVisit ? ReadOneNameBadge() : StockRoomExposure ? NativeExposureEvidence :
                        GateLockers ? "One label reads Oxymore. The other reads Dream Dust. Check what the witness saw." :
                        FentanylVisit ? FentanylLabel :
                        HasReversibleOpioidExposure ? "Labeled Oxymore confirmed. Maintain breathing; Naloxgone is eligible." :
                        UnlabeledDreamDust ? "Dream Dust exposure recorded. Continue breathing support and send the vial with the crew." :
                        "Unmarked pack. Continue breathing support; send the pack with the crew.";
                    if (!OneNameMissingVisit) CareJournal.Filings.Add(ChartFilingKind.Exposure);
                    return Accept(RecordedExposureFinding,finding:true);
                case CriticalAction.GiveAntidote: _antidoteGiven = true; return Accept("Naloxgone given. Breathing is improving; continue observation.");
                case CriticalAction.Examine:
                    if (DialysisArrest && site == BodyPart.LeftForearm) return ReadDialysisCard();
                    RecordComplicationBreathingCheck(site);
                    if (CanObserve(site) && DreamDustFinding(site) is string deterioration)
                    {
                        RecordDreamDustFinding(site);
                        ObserveBedsideExam(site,VisibleInjury(site));
                        return Accept(deterioration,finding:true);
                    }
                    if (site == _critical.Site && _criticalExam < 0) _criticalExam = _time;
                    if (RevealBleed(site) is string changed) return Accept(changed,finding:true);
                    string sealant = SealantFinding(site,true);
                    if (sealant.Length == 0) RecordFieldExamSite(site);
                    if (CanObserve(site)) ObserveBedsideExam(site,VisibleInjury(site));
                    if (sealant.Length > 0) return Accept(sealant,finding:true);
                    string field = LocalReassessment(site);
                    if (field.Length > 0) return Accept(field,finding:true);
                    if (site != _critical.Site) return Accept("Nothing new at this site.",finding:true);
                    return Accept(SourceFinding(site),finding:true);
                case CriticalAction.BookCrew:
                    if (ComplicationCrewAvailable) return TryBookComplicationCrew();
                    if (OneRideVisit) return BookOneRide(RideRoute.StaffedWard);
                    if (!CrewBooked) NoteCrewInsteadOfPack();
                    if (CoronaryReperfused || InfarctNeedsCardiacCrew) _coronaryWardRequested = true;
                    RecordMedbayBooking(ref _criticalCrew);
                    return Accept("Medbay is sending a crew.");
                case CriticalAction.ToggleSync:
                    Disarm();
                    _sync = !_sync;
                    _rMarkerCount = 0;
                    return Accept(_sync ? "SYNC selected. Verify pulse and R markers." : "Unsynchronized mode selected.");
                case CriticalAction.TwelveLead: case CriticalAction.Scan: case CriticalAction.Arterial:
                    _machine = action; _machineEnd = _time + (action == CriticalAction.TwelveLead ? 5 : 3);
                    _scanSite = site;
                    if (action == CriticalAction.Scan) Emit(ClinicEventKind.TransducerContact,"");
                    return Accept(action == CriticalAction.TwelveLead ? "Acquiring twelve leads. Keep the tracing clear." :
                        action == CriticalAction.Scan ? "Capturing the selected region." : "Connecting and zeroing the arterial line.");
                case CriticalAction.Pump:
                    PumpSite = site;
                    _pumpEnd = _time + 8;
                    if (RedTagVisit) StartRedTagInfusion(doseRecord);
                    Emit(ClinicEventKind.InfusionConnected,"");
                    return Accept(PumpRoomNoPulse ? "ClearFlow infusion is running." : "Pump running. Recheck the pressure after infusion.");
                case CriticalAction.Blood:
                    BloodSite = site;
                    _bloodEnd = _time + TransfusionSeconds;
                    Emit(ClinicEventKind.InfusionConnected,"");
                    return Accept("Screened replacement connected. Watch pressure.");
                case CriticalAction.Biogel:
                    if (StrokeWorkup) return GiveStrokeSupport();
                    if (CoronaryCase)
                    {
                        _coronaryBlueBloodAt = _time;
                        return Accept(CoronaryBlueBloodNote);
                    }
                    _biogel = true;
                    return Accept("Blue Blood recorded. The recovery interval is shorter.");
                case CriticalAction.Repair:
                    _repairEnd = _time + (toolsetAssist ? 8 : 12);
                    Emit(ClinicEventKind.CoreDriveEngaged,"");
                    return Accept("Surgery carriage running. Maintain support.");
                case CriticalAction.Ventilate:
                    bool supportNeeded = BreathingSupportIndicated;
                    SetVentilation(true);
                    return Accept(supportNeeded ? "Circuit cycling. Check chest rise and exhaled CO₂." :
                        "Circuit running. The patient was already breathing adequately.");
                case CriticalAction.StopVentilator: SetVentilation(false); return Accept("Ventilator is stopped.");
                case CriticalAction.SampleGlucose:
                    if (IsMedicalReferral) return TryMeasureGlucose(site,hasStock);
                    _glucoseReferred = false;
                    _glucoseTime = _time;
                    MeasuredGlucose = CriticalHas(Care.Glucose) ? GlucoseAfterDose(2.5,5.2) : 5.2;
                    _glucoseRechecked = _glucoseDoseAt >= 0 && MeasuredGlucose >= StableGlucose;
                    CareJournal.Filings.Add(ChartFilingKind.BedsideTest);
                    RecordBillableMeasurement(ClinicEquipmentUse.Glucose,NeedsGlucoseWorkup,MeasuredGlucose,.8);
                    return Accept("Glucose result entered in the chart.",finding:true);
                case CriticalAction.SampleChemistry:
                    if (NonElevationAcsVisit) return StartCardiacMarker();
                    LastChemistryAt = _time;
                    _chemSampled = true;
                    if (BleedLab)
                    {
                        ChangeBleed(BleedStep.Support,null);
                        SampleFinding=ClotResult;
                    }
                    else if (ClotFollowUp)
                    {
                        ChangeBleed(BleedStep.Compared,null);
                        SampleFinding=ClotImproved;
                    }
                    else SampleFinding=ChemistryResult();
                    CareJournal.Filings.Add(ChartFilingKind.Laboratory);
                    return Accept(SampleFinding,finding:true);
                case CriticalAction.ServiceCircuit:
                    if (MaskLeaks) { RefitMask(); return Accept("The mask sits flat against the cheek."); }
                    _circuitServiced = true;
                    return Accept("Airway connection reseated.");
                case CriticalAction.ReviewPort: _portReviewed = true; return Accept("Port isolated. Implant service notified.");
                case CriticalAction.IsolateExposure: _thermalCare = true; return Accept("Exposure kit sealed. The badge accompanies the patient.");
                case CriticalAction.Warm: case CriticalAction.Cool:
                    return ApplyThermalCare(action);
                case CriticalAction.GiveElectrolyte:
                    _saltsGiven = true;
                    if (ChaseElectrolyteDriver) _chaseSaltsAt = _time;
                    if (!DialysisArrest) return Accept("Correction pack given. Recheck the rhythm.");
                    _dialysisCorrectionAt = _time;
                    return Accept("ClearFlow given. Keep compressing and recheck the rhythm.");
                case CriticalAction.GiveSupport when CirculationPackAdjunct:
                    return GiveCirculationPack();
                default:
                    if (action == CriticalAction.GiveGlucose) _glucoseDoseAt = _time;
                    _responseAt = _time;
                    _packGiven = true;
                    return Accept(SealantReferral ? SealantResponseCue : "Pack given. Recheck the patient's response.");
            }
        }
        private bool EndConsultation(string note)
        {
            _view.Stage=ClinicStage.HandedOver; _view.FeeCredits=0;
            SetReviewedSatisfaction(0,SatisfactionReason.DeferredConsultation);
            CommitDisposition(VisitDisposition.ElectiveDeferred);
            _view.SettlementNote=note;
            return Accept(note);
        }
    }
}

