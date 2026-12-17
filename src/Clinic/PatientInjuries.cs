using System;

namespace ProbablyStolenDoctor.Clinic
{
    // Left and right always refer to the patient.
    public enum BodyPart
    {
        None, Head, Chest, Abdomen, RightUpperArm, RightForearm, RightHand, LeftUpperArm, LeftForearm,
        LeftHand, RightThigh, RightLowerLeg, RightFoot, LeftThigh, LeftLowerLeg, LeftFoot
    }

    [Flags]
    public enum PartInjury { None = 0, Bleeding = 1, Fracture = 2, Dressed = 4, Splinted = 8, Dislocation = 16, Reduced = 32, Water = 64, Burn = 128, InfectedWound = 256 }
    public enum PartTreatment { Dress, Splint, Reduce, MarkScar, SecureFragment, CoverBurn, Graft, ChestDrain, CollectChemistrySample, HoldPressure, ClearDebris,
        CoreCapture, CoreSeal, CoreReplant, CoverInfectedWound, SurfaceRevision }
    internal enum DressingKind { Included, Basic, Hemostatic, Topical }

    public sealed partial class ClinicSession
    {
        private const string CartFallHistory = "A freight cart tipped on the ramp. We got the driver out, but there's blood on the stretcher. They said their hand and leg hurt when we lifted them.";
        private const string ArmWoundHistory = "A sharp edge caught my coworker's arm at the loading dock. We pressed a rag against it, but the blood's coming through.";
        private const string FootWoundHistory = "My coworker stepped on a broken crate at the dock. There's blood on their boot. They can't put their weight on that foot.";
        private const string CourierHistory = "A crate caught my partner's right boot at the loading dock. Their sock's soaked through. Have you got a dressing?";
        private const string DislocationHistory = "My coworker slipped off the loading step. Their shoulder looks out of place. They’re awake and holding the arm still.";
        internal const string GrateHistory = "The grate gave way. I saw a smear on the ladder when I hauled them out. Their left boot is full of water, and they still have their right fist clenched.";
        public const int GrateFootSeed = 97, GratePalmSeed = 98;
        public static bool IsGrateSeed(int seed) { return seed == GrateFootSeed || seed == GratePalmSeed; }
        public static int GrateSeed(int seed) { return (seed & 1) == 0 ? GrateFootSeed : GratePalmSeed; }
        private bool _bootOpened, _palmOpened;
        internal bool GrateVisit { get { return IsGrateSeed(_seed) && _minorWound; } }
        internal void InspectLimb(BodyPart site)
        {
            if (!GrateVisit || IsTerminal || _view.Stage == ClinicStage.AwaitingAdmission) return;
            if (site == BodyPart.LeftFoot) _bootOpened = true;
            if (site == BodyPart.RightHand) _palmOpened = true;
        }
        internal PartInjury VisibleInjury(BodyPart site)
        {
            if (SecondWorkOrderVisit && site == BodyPart.LeftThigh && !WorkOrderThighObserved) return PartInjury.None;
            if (site == BodyPart.RightForearm && BurnExamined)
                return (SourceIsBurn ? PartInjury.Burn : PartInjury.InfectedWound) |
                    (BurnDressed ? PartInjury.Dressed : PartInjury.None);
            if (GrateVisit && (site == BodyPart.LeftFoot && !_bootOpened || site == BodyPart.RightHand && !_palmOpened)) return PartInjury.None;
            if (_isolatedDislocation && BodyExamAt < 0) return PartInjury.None;
            return InjuryAt(site);
        }
        internal string GrateFinding(BodyPart site)
        {
            if (!GrateVisit) return "";
            var injury = VisibleInjury(site);
            if ((injury & PartInjury.Dressed) != 0) return "The dressing is dry.";
            if (site == BodyPart.LeftFoot && _bootOpened) return (injury & PartInjury.Bleeding) != 0 ?
                "Blood wells up again when you dry the heel." : "Clear water runs out. The skin underneath is intact.";
            if (site == BodyPart.RightHand && _palmOpened) return (injury & PartInjury.Bleeding) != 0 ?
                LooseDebrisVisible(site) ? "There are loose chips in the scrape on the right palm." : "They open their fist. A fresh drop forms in the cut." :
                "They open their fist. The palm is scraped but dry.";
            return "";
        }
        private enum InjuryPattern { None, LeftArmCut, RightArmCut, LeftFootCut, RightFootCut, CartFall, ForearmAndShin, UpperArmAndFoot, ForearmAndHand, LeftShoulder, RightShoulder, WetBootPalm, LeftThighCut }

        internal const int RevolutionWoundSeed = 85000000;
        internal const string RevolutionWoundHistory = "A crate cut my brother's left thigh at the end of shift. The other clinic asks for a badge number. He doesn't want his foreman hearing about it. Can you take a look?";

        private readonly bool _minorWound, _isolatedDislocation;
        private readonly BodyPart _distalSite;
        private BodyPart _examSite;
        private double _distalCheckedAt = -1;
        public BodyPart CheckedLimb { get { return UsesLimbHandover && _distalCheckedAt >= 0 ? _distalSite : BodyPart.None; } }
        private bool BreathingUnaided { get { return (_distalSite != BodyPart.None || IsMedicalReferral && !CoronaryArrest || CriticalBreathes) && _hasPulse; } }
        public bool UsesLimbHandover { get { return _distalSite != BodyPart.None && _hasPulse; } }
        internal bool StableJointCare { get { return _isolatedDislocation && _hasPulse &&
            (_view.Stage == ClinicStage.Active || _view.Stage == ClinicStage.Recovery); } }
        private bool _jointNeedsReduction;
        private PartInjury[] _partInjuries;
        public ProcedureGesture ActiveProcedure { get; private set; }
        private Func<bool> _completeProcedure;
        private Func<BodyPart,bool> _spendGraft;
        // A single graft covers the site. It is not a roll and has no billable cloth layers.
        private int _graftedSites;
        internal bool GraftInPlace(BodyPart site) => (_graftedSites & (1 << (int)site)) != 0 &&
            (VisibleInjury(site) & PartInjury.Dressed) != 0;
        private Func<BodyPart,DressingKind,bool> _spendBandage;
        private double _dressingObservationReduction;
        private double _bleedingSeconds, _burdenAtRecovery;
        // The crew supplies exactly one item per corresponding injury. These counts also track outstanding care:
        // supplies are used only on successful completion, once per injury at the selected site.
        public int DressingsRemaining { get; private set; }
        public int SplintsRemaining { get; private set; }
        private bool HandsOccupied { get { return _pulseWork > 0 || _airwayWork > 0 || _analysisWork > 0 ||
            ActiveProcedure != null || CompressorFitting; } }

        public static ClinicSession CreateTraumaPractice() { return new ClinicSession(102,practiceInjury:InjuryPattern.CartFall); }
        public static ClinicSession CreateDislocationPractice() { return new ClinicSession(103,practiceInjury:InjuryPattern.RightShoulder); }

        private static BodyPart DistalSite(InjuryPattern pattern)
        {
            switch (pattern)
            {
                case InjuryPattern.LeftArmCut:
                case InjuryPattern.LeftShoulder: return BodyPart.LeftHand;
                case InjuryPattern.RightArmCut:
                case InjuryPattern.WetBootPalm:
                case InjuryPattern.RightShoulder: return BodyPart.RightHand;
                case InjuryPattern.LeftFootCut: return BodyPart.LeftFoot;
                case InjuryPattern.RightFootCut: return BodyPart.RightFoot;
                case InjuryPattern.LeftThighCut: return BodyPart.LeftFoot;
                default: return BodyPart.None;
            }
        }

        // Paid daily seeds are 100 or greater. The four lower slots supply a deterministic
        // stocked-crew alternative when the shop cannot support a machine-dependent referral.
        public const int CourierWoundSeed = 96;
        public static int BasicWoundSeed(int seed) { return 92 + (seed & 3); }
        public static int LegacyReferralSeed(int seed)
        { return seed < 0 ? seed : ~(seed == CourierWoundSeed ? 100 : seed); }
        public static int OriginalReferralSeed(int seed) { return seed < 0 ? ~seed : seed; }

        private enum ReferralRoute { LimbCare, MonitoredSupport, Defibrillation }
        public static bool AllowsUnpoweredCare(int seed,int licenseTier)
        { return CareRoute(seed,licenseTier) == ReferralRoute.LimbCare; }
        public static bool NeedsDefibrillator(int seed,int licenseTier)
        { return CareRoute(seed,licenseTier) == ReferralRoute.Defibrillation; }

        private static ReferralRoute CareRoute(int seed,int licenseTier)
        {
            int index = CriticalCatalog.IndexForSeed(seed);
            if (index >= 0) return CriticalCatalog.NeedsShock(index) ? ReferralRoute.Defibrillation : ReferralRoute.MonitoredSupport;
            MedicalCase medical = MedicalCaseForSeed(seed);
            if (medical != MedicalCase.None)
                return medical == MedicalCase.Coronary ? ReferralRoute.MonitoredSupport : ReferralRoute.LimbCare;
            bool legacy = seed < 0;
            seed = OriginalReferralSeed(seed);
            int burden = AdmissionBurden(seed,licenseTier);
            if (DistalSite(ReferralInjuries(seed,burden,!legacy)) != BodyPart.None) return ReferralRoute.LimbCare;
            if (IsFreightInjury(seed,burden) || (seed & 1) != 0) return ReferralRoute.MonitoredSupport;
            return ReferralRoute.Defibrillation;
        }

        private static InjuryPattern ReferralInjuries(int seed,int burden,bool includeWalkIns)
        {
            if (includeWalkIns && seed == RevolutionWoundSeed) return InjuryPattern.LeftThighCut;
            if (includeWalkIns && IsGrateSeed(seed)) return seed == GratePalmSeed ? InjuryPattern.WetBootPalm : InjuryPattern.LeftFootCut;
            if (includeWalkIns && seed == CourierWoundSeed) return InjuryPattern.RightFootCut;
            if (includeWalkIns && ((seed >= 92 && seed <= 95) || (burden == 0 && seed >= 104 && (seed & 7) < 4)))
                switch (seed & 3)
                {
                    case 0: return InjuryPattern.LeftArmCut;
                    case 1: return InjuryPattern.RightArmCut;
                    case 2: return InjuryPattern.LeftFootCut;
                    default: return InjuryPattern.RightFootCut;
                }
            if (burden >= 25 && burden <= 40 && (seed & 7) == 5)
                return (seed & 8) == 0 ? InjuryPattern.LeftArmCut : InjuryPattern.RightArmCut;
            if (burden >= 25 && burden <= 40 && (seed & 7) == 2)
                return (seed & 8) == 0 ? InjuryPattern.RightShoulder : InjuryPattern.LeftShoulder;
            if (!IsFreightInjury(seed,burden) || (seed & 4) == 0) return InjuryPattern.None;
            switch ((seed >> 3) & 3)
            {
                case 0: return InjuryPattern.CartFall;
                case 1: return InjuryPattern.ForearmAndShin;
                case 2: return InjuryPattern.UpperArmAndFoot;
                default: return InjuryPattern.ForearmAndHand;
            }
        }

        private void PrepareInjuries(InjuryPattern pattern)
        {
            if (pattern == InjuryPattern.None) return;
            _partInjuries = new PartInjury[(int)BodyPart.LeftFoot + 1];
            switch (pattern)
            {
                case InjuryPattern.WetBootPalm:
                    AddInjury(BodyPart.LeftFoot,PartInjury.Water);
                    AddInjury(BodyPart.RightHand,PartInjury.Bleeding);
                    break;
                case InjuryPattern.LeftArmCut: AddInjury(BodyPart.LeftForearm,PartInjury.Bleeding); break;
                case InjuryPattern.RightArmCut: AddInjury(BodyPart.RightForearm,PartInjury.Bleeding); break;
                case InjuryPattern.LeftFootCut: AddInjury(BodyPart.LeftFoot,PartInjury.Bleeding); break;
                case InjuryPattern.RightFootCut: AddInjury(BodyPart.RightFoot,PartInjury.Bleeding); break;
                case InjuryPattern.LeftThighCut: AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding); break;
                case InjuryPattern.LeftShoulder: AddInjury(BodyPart.LeftUpperArm,PartInjury.Dislocation); break;
                case InjuryPattern.RightShoulder: AddInjury(BodyPart.RightUpperArm,PartInjury.Dislocation); break;
                case InjuryPattern.CartFall:
                    AddInjury(BodyPart.RightHand,PartInjury.Fracture);
                    AddInjury(BodyPart.LeftThigh,PartInjury.Fracture);
                    AddInjury(BodyPart.RightFoot,PartInjury.Bleeding);
                    break;
                case InjuryPattern.ForearmAndShin:
                    AddInjury(BodyPart.LeftForearm,PartInjury.Bleeding | PartInjury.Fracture);
                    AddInjury(BodyPart.RightLowerLeg,PartInjury.Fracture);
                    break;
                case InjuryPattern.UpperArmAndFoot:
                    AddInjury(BodyPart.LeftUpperArm,PartInjury.Bleeding);
                    AddInjury(BodyPart.RightFoot,PartInjury.Fracture);
                    AddInjury(BodyPart.RightThigh,PartInjury.Bleeding);
                    break;
                case InjuryPattern.ForearmAndHand:
                    AddInjury(BodyPart.RightForearm,PartInjury.Bleeding);
                    AddInjury(BodyPart.LeftLowerLeg,PartInjury.Fracture);
                    AddInjury(BodyPart.LeftHand,PartInjury.Bleeding);
                    break;
            }
        }

        private void AddInjury(BodyPart part,PartInjury injury)
        {
            _partInjuries[(int)part] = injury;
            if ((injury & PartInjury.Bleeding) != 0) DressingsRemaining++;
            if ((injury & PartInjury.Fracture) != 0) SplintsRemaining++;
            if ((injury & PartInjury.Dislocation) != 0) _jointNeedsReduction = true;
        }

        public PartInjury InjuryAt(BodyPart part)
        {
            int index = (int)part;
            return _partInjuries != null && index > 0 && index < _partInjuries.Length ? _partInjuries[index] : PartInjury.None;
        }

        public bool CanCheckLimb(BodyPart part)
        {
            return UsesLimbHandover && !SiteAbsent(part) && !HandsOccupied && !_view.CprActive && !ShockAvailable &&
                (_view.Stage == ClinicStage.Active || _view.Stage == ClinicStage.Recovery) &&
                (part == BodyPart.LeftHand || part == BodyPart.RightHand || part == BodyPart.LeftFoot || part == BodyPart.RightFoot);
        }

        public bool TryCheckLimb(BodyPart part)
        {
            if (!CanCheckLimb(part)) return Reject("Action is unavailable.");
            _examSite = part;
            _pulseWork = 2;
            _view.PulseFinding = "Assessing...";
            return Accept("Checking circulation here.");
        }

        private string CompleteLimbCheck()
        {
            BodyPart site = _examSite;
            _examSite = BodyPart.None;
            if (!_hasPulse) return "No definite pulse felt";
            if (site != _distalSite) return "Pulse felt here. Check the injured side.";
            if (_recoveryStarted < 0 || !UsesLimbHandover) return "Pulse felt here. Recheck after treatment.";
            if (_distalCheckedAt < 0) _distalCheckedAt = _time;
            if (StoryLimb && RecheckOnly) return "The hand is warm. Pulse felt.";
            return _minorWound ? "Pulse felt. The dressing is dry." : "The hand is warm. Pulse felt.";
        }

        private double LimbObservationDuration => 10 - _dressingObservationReduction;

        private string LimbHandoverReason()
        {
            if ((_seed == RevolutionWoundSeed || _isolatedDislocation) && BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (GrateVisit && (!_bootOpened || !_palmOpened)) return "Check the wet boot and the clenched hand.";
            if (DressingsRemaining > 0) return "Control the bleeding before handover.";
            if (SplintsRemaining > 0) return "Splint the injured limbs before handover.";
            if (_jointNeedsReduction) return "Reduce the dislocated joint before handover.";
            if (!_hasPulse) return "Patient deteriorating. Recheck breathing and pulse.";
            if (_recoveryStarted < 0 || _time - _recoveryStarted < LimbObservationDuration)
                return _story == StoryVisit.Serpico ? "Give him a moment to rest." :
                    _minorWound ? "Watch for fresh bleeding." : "Let the arm rest a moment.";
            return "";
        }

        internal string PartTreatmentIssue(BodyPart part,PartTreatment treatment)
        {
            if (_view.Stage == ClinicStage.AwaitingAdmission) return "Admit the patient before bedside actions.";
            if (IsTerminal) return "This encounter has ended.";
            if (SiteAbsent(part)) return MissingSiteIssue;
            if (PowerNeedsIsolation) return "Isolate the damaged power connection before touching the patient.";
            if (HandsOccupied || _view.CprActive && !_view.PoweredCprActive || ShockAvailable)
                return "Your hands are busy. Finish the current task first.";
            if (treatment == PartTreatment.Graft)
            {
                if (!GraftSite(part)) return "This site does not need a graft.";
                if (IsCriticalReferral && _criticalExam < 0) return "Examine the skin here first.";
                treatment = BurnReferral ? PartTreatment.CoverBurn : PartTreatment.Dress;
            }
            PartInjury findings = InjuryAt(part);
            switch (treatment)
            {
                case PartTreatment.HoldPressure:
                case PartTreatment.ClearDebris:
                    return WoundCareIssue(part,treatment);
                case PartTreatment.CoverBurn:
                case PartTreatment.CoverInfectedWound:
                    if (treatment != SourceDressingTreatment) return "Choose a dressing for this wound.";
                    if (!BurnExamined || part != BodyPart.RightForearm) return "Examine the right forearm under the sleeve.";
                    return BurnDressed ? "Clean dressing in place." : null;
                case PartTreatment.Dress:
                    if (SecondWorkOrderVisit && part == BodyPart.LeftThigh)
                    {
                        if (!WorkOrderThighObserved) return WorkOrderThighCue;
                        if (FragmentNeedsBrace) return WorkOrderBraceCue;
                    }
                    if (GrateVisit && VisibleInjury(part) == PartInjury.None) return "Examine the skin here first.";
                    if (StoryLimb && !_storyExamined) return "Examine the right forearm.";
                    if ((findings & (PartInjury.Bleeding | PartInjury.Dressed)) != PartInjury.Bleeding)
                        return "No bleeding here needs a dressing.";
                    return NeedsPressureFirst(part) ? PressureFirst : null;
                case PartTreatment.Splint:
                    if ((findings & (PartInjury.Fracture | PartInjury.Splinted)) != PartInjury.Fracture)
                        return "No fracture here needs a splint.";
                    if ((findings & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding)
                        return "Dress the bleeding here first.";
                    return null;
                case PartTreatment.Reduce:
                    if (_isolatedDislocation && BodyExamAt < 0) return "Use Body exam to check all sites.";
                    return (findings & (PartInjury.Dislocation | PartInjury.Reduced)) == PartInjury.Dislocation ? null : "No dislocation here needs reduction.";
                default: return "Action is unavailable.";
            }
        }

        public bool CanTreatPart(BodyPart part,PartTreatment treatment) { return PartTreatmentIssue(part,treatment) == null; }

        internal bool HeavyBleeding(BodyPart part)
        {
            var injury = InjuryAt(part);
            return (injury & PartInjury.Bleeding) != 0 &&
                (_story == StoryVisit.WoundedLun || _freightInjury || (injury & PartInjury.Fracture) != 0 ||
                 _criticalIndex == CriticalCatalog.GateCrossfire || MajorLimbLoss || RevolutionCompanionVisit || CriticalHas(Care.Blood));
        }

        internal string DressingIssue(BodyPart part,PartTreatment treatment,DressingKind kind)
        {
            if (treatment != PartTreatment.Dress && treatment != PartTreatment.CoverBurn &&
                treatment != PartTreatment.CoverInfectedWound) return "Action is unavailable.";
            string issue = PartTreatmentIssue(part,treatment);
            if (issue != null) return issue;
            var coverage=_dressings[(int)part];
            if (coverage.Applied > 0 && coverage.Kind != kind && (kind==DressingKind.Included || coverage.Full))
                return "The selected bandage is no longer available.";
            if (kind == DressingKind.Included && (NeedsNativeDressing || LimbDressingStockRequired))
                return "A bandage from shop stock is needed.";
            if (kind == DressingKind.Hemostatic && treatment != PartTreatment.Dress) return "Use hemostatic bandage on heavy bleeding.";
            if (kind == DressingKind.Topical && treatment != PartTreatment.Dress)
                return SourceIsBurn ? "Use a clean dressing for burns." : "Use a plain clean dressing here.";
            return null;
        }

        private const string BasicDressingPrefix = "dressing.basic.", HemostaticDressingPrefix = "dressing.hemostatic.",
            TopicalDressingPrefix = "dressing.topical.";
        internal static string DressingKey(BodyPart part,DressingKind kind)
        {
            string prefix = kind == DressingKind.Basic ? BasicDressingPrefix : kind == DressingKind.Hemostatic ?
                HemostaticDressingPrefix : kind == DressingKind.Topical ? TopicalDressingPrefix : null;
            return prefix == null ? null : prefix + (int)part;
        }
        internal static DressingKind DressingKindFor(string key)
        {
            if (DressingSite(key,BasicDressingPrefix)) return DressingKind.Basic;
            if (DressingSite(key,HemostaticDressingPrefix)) return DressingKind.Hemostatic;
            return DressingSite(key,TopicalDressingPrefix) ? DressingKind.Topical : DressingKind.Included;
        }
        private static bool DressingSite(string key,string prefix)
        {
            return key != null && key.StartsWith(prefix,StringComparison.Ordinal) &&
                int.TryParse(key.Substring(prefix.Length),out int part) && part > 0 && part <= (int)BodyPart.LeftFoot;
        }
        internal static bool IsDressingKey(string key) => DressingKindFor(key) != DressingKind.Included;

        internal static string GraftKey(BodyPart part) { return "graft."+(int)part; }
        internal static bool IsGraftKey(string key)
        {
            return key!=null && key.StartsWith("graft.",StringComparison.Ordinal) &&
                int.TryParse(key.Substring(6),out int site) && site>0 && site<=(int)BodyPart.LeftFoot;
        }
        private bool GraftSite(BodyPart part,bool legacy=false)
        {
            return BurnReferral ? SourceIsBurn && part == BodyPart.RightForearm : (legacy || !HeavyBleeding(part)) &&
                (_minorWound && !StoryLimb || CriticalHas(Care.Wound) && !CriticalHas(Care.Blood | Care.Repair)) &&
                (InjuryAt(part) & PartInjury.Bleeding) != 0;
        }
        internal void RestoreGraftCare(Func<string,DoseResult> saved)
        {
            if (saved == null) return;
            for (BodyPart part = BodyPart.Head; part <= BodyPart.LeftFoot; part++)
            {
                // A pre-upgrade graft may have been used on a wound that is now
                // classified as heavy. Honor the saved treatment at that site.
                if (!GraftSite(part,legacy:true) || saved(GraftKey(part)) != DoseResult.Responded) continue;
                if (BurnReferral)
                {
                    _burnDressedAt = _time;
                    _graftedSites |= 1 << (int)part;
                }
                else if ((InjuryAt(part) & (PartInjury.Bleeding | PartInjury.Dressed)) == PartInjury.Bleeding)
                    CompleteDressing(part,graft:true,record:false);
            }
            RefreshView();
        }

        internal void RestoreBandageCare(Func<string,DoseResult> saved)
        {
            if (saved == null) return;
            for (BodyPart part = BodyPart.Head; part <= BodyPart.LeftFoot; part++)
            {
                bool burn = BurnReferral && part == BodyPart.RightForearm && !BurnDressed;
                if (!burn && (InjuryAt(part) & (PartInjury.Bleeding | PartInjury.Dressed)) != PartInjury.Bleeding) continue;
                for (DressingKind kind = DressingKind.Basic; kind <= DressingKind.Topical; kind++)
                {
                    if (saved(DressingKey(part,kind)) != DoseResult.Responded) continue;
                    if (burn) _burnDressedAt = _time;
                    else CompleteDressing(part,kind,record:false);
                    break;
                }
            }
            RefreshView();
        }

        public bool TryTreatPart(BodyPart part,PartTreatment treatment)
        { return TryTreatPart(part,treatment,null); }

        internal bool TryTreatPart(BodyPart part,PartTreatment treatment,Func<BodyPart,bool> spendGraft)
        {
            string issue = PartTreatmentIssue(part,treatment);
            if (issue != null) return Reject(issue);
            if (treatment == PartTreatment.Dress && (LimbDressingStockRequired || _postLayer != null && NeedsNativeDressing))
                return Reject("A bandage from shop stock is needed.");
            if (treatment == PartTreatment.Graft && spendGraft == null) return Reject("A tilapia skin graft is needed.");
            _spendGraft = spendGraft;
            _spendBandage = null;
            if (treatment == PartTreatment.Dress && _dressings[(int)part].Applied > 0 && _dressings[(int)part].Kind != DressingKind.Included)
                return Reject("The selected bandage is no longer available.");
            ActiveProcedure = new ProcedureGesture(part,treatment,extendedWrap: treatment == PartTreatment.Dress && HeavyBleeding(part),
                debrisRemoved: treatment == PartTreatment.ClearDebris ? _grateDebrisRemoved : 0);
            AttachWrapLayers(ActiveProcedure);
            return Accept(ProcedureTask);
        }

        internal bool TryTreatPart(BodyPart part,PartTreatment treatment,DressingKind kind,Func<BodyPart,DressingKind,bool> spend)
        {
            string issue = DressingIssue(part,treatment,kind);
            if (issue != null) return Reject(issue);
            if (kind != DressingKind.Included && spend == null) return Reject("The selected bandage is no longer available.");
            _spendGraft = null;
            _spendBandage = spend;
            ActiveProcedure = new ProcedureGesture(part,treatment,dressing:kind,
                extendedWrap: LayerRequirement(part,kind)==4);
            AttachWrapLayers(ActiveProcedure);
            return Accept(ProcedureTask);
        }

        private string ProcedureTask { get { return ActiveProcedure.Treatment == PartTreatment.Graft ? "Applying a skin graft." :
            ActiveProcedure.UsesWrap ? "Applying a dressing." :
            ActiveProcedure.Treatment == PartTreatment.MarkScar ? "Mark the patient's agreed outline." :
            ActiveProcedure.Treatment == PartTreatment.ChestDrain ? "Fit the chest drain to the guide." :
            ActiveProcedure.Treatment == PartTreatment.CollectChemistrySample ? ProcedureGesture.SampleTitle :
            ActiveProcedure.Treatment == PartTreatment.HoldPressure ? HoldPressureCaption :
            ActiveProcedure.Treatment == PartTreatment.ClearDebris ? ClearDebrisCaption :
            ActiveProcedure.Treatment == PartTreatment.Reduce ? "Aligning the joint." : "Fitting a splint."; } }

        public void CancelProcedure()
        {
            if (ActiveProcedure == null) return;
            if (!ActiveProcedure.PressurePrepared) RecordProcedureInterruption(CareBlocker.ProcedureClosed);
            CloseWoundPressure();
            ActiveProcedure = null;
            _commitToolsetCleanup = null;
            _completeProcedure = null;
            _spendGraft = null;
            _spendBandage = null;
            _view.ActionFeedback = "";
            RefreshView();
        }

        public bool HandleProcedurePointer(ProcedureGesture expected,ProcedurePointer input,double x,double y) =>
            HandleProcedurePointer(expected,input,x,y,false,out _);

        internal bool HandleProcedurePointer(ProcedureGesture expected,ProcedurePointer input,double x,double y,
            bool showFastening,out bool wrapReleased)
        {
            wrapReleased = false;
            if (expected == null || expected != ActiveProcedure || IsTerminal) return false;
            int previouslyRemoved = expected.DebrisRemoved;
            bool wasHeld = expected.HoldingPressure;
            bool finished = expected.Handle(input,x,y);
            if (expected.StockInterrupted)
            {
                CancelProcedure();
                return Reject("The selected bandage is no longer available.");
            }
            RecordPressureGesture(expected,wasHeld);
            RecordDebrisDrop(expected,previouslyRemoved);
            if (!finished) return false;
            if (showFastening && expected.UsesWrap)
            {
                wrapReleased = true;
                return false;
            }
            return FinishProcedure(expected);
        }

        internal bool FinishFastening(ProcedureGesture expected) => expected != null && expected.WrapReady &&
            !expected.Dragging && FinishProcedure(expected);

        private bool FinishProcedure(ProcedureGesture expected)
        {
            if (expected != ActiveProcedure || IsTerminal) return false;
            ActiveProcedure = null;
            var complete = _completeProcedure;
            _completeProcedure = null;
            if (complete != null)
            {
                if (!complete()) return false;
                // Surgery core steps write their specific outcomes when they commit.
                if (expected.Treatment is PartTreatment.ChestDrain or PartTreatment.CollectChemistrySample)
                    RecordProcedureCompletion(expected);
                return true;
            }
            var spendGraft = _spendGraft;
            _spendGraft = null;
            var spendBandage = _spendBandage;
            _spendBandage = null;
            bool graft = expected.Treatment == PartTreatment.Graft;
            if (graft && (spendGraft == null || !spendGraft(expected.Part))) return Reject("A tilapia skin graft is needed.");
            if (expected.UsesWrap && !graft && _secureLayers != null &&
                !_secureLayers(expected.Part,expected.Dressing)) return Reject("The selected bandage is no longer available.");
            if (_postLayer == null && expected.Dressing != DressingKind.Included &&
                (spendBandage == null || !spendBandage(expected.Part,expected.Dressing)))
            {
                _dressings[(int)expected.Part] = default;
                return Reject("The selected bandage is no longer available.");
            }
            if (expected.Treatment == PartTreatment.CoverBurn || expected.Treatment == PartTreatment.CoverInfectedWound ||
                graft && BurnReferral)
            {
                _burnDressedAt = _time;
                if (graft) _graftedSites |= 1 << (int)expected.Part;
                CareJournal.Add(CareRecordKind.Dressing,_time,expected.Part,value:(int)expected.Dressing,secondaryValue:graft ? 1 : 0);
                RecordBillableTreatment(ClinicEquipmentUse.Dressing,expected.Part);
                Emit(ClinicEventKind.DressingSecured,"");
                return Accept(graft ? "Skin graft secured." : "Clean dressing in place.");
            }
            if (expected.Treatment == PartTreatment.SecureFragment)
            {
                _fragmentSecured = true; _securedAt = _time;
                RecordProcedureCompletion(expected);
                Emit(ClinicEventKind.BraceLatched,"");
                return Accept(SecondWorkOrderVisit ? "The brace is holding. Cover the bleeding area at the left thigh." :
                    "Fragment stabilized for transport. Reassess the abdomen.");
            }
            if (expected.Treatment == PartTreatment.MarkScar)
            {
                if (CriticalCatalog.ScarPreference(_seed)==1 && !NarrowOutline)
                {
                    NarrowOutline=true;
                    return Accept("Could you stop here? Just the middle, where my sleeve catches. Show me the shorter line.");
                }
                _scarMarked = true;
                RecordProcedureCompletion(expected);
                return Accept("Outline stored on the surgery carriage.");
            }
            if (expected.Treatment == PartTreatment.Dress || graft)
            {
                // A graft uses the same gesture and the default Dressing enum, but
                // its native item was already committed above. Never debit a roll too.
                if (!graft && NeedsNativeDressing && expected.Dressing == DressingKind.Included &&
                    (_storyUse == null || !_storyUse("dressing")))
                    return Reject("A bandage from shop stock is needed.");
                CompleteDressing(expected.Part,expected.Dressing,graft);
                return Accept(graft ? "Skin graft secured." : "Dressing secured. Bleeding controlled here.");
            }
            if (expected.Treatment == PartTreatment.Reduce)
            {
                _partInjuries[(int)expected.Part] |= PartInjury.Reduced;
                _jointNeedsReduction = false;
                RecordProcedureCompletion(expected);
                if (_isolatedDislocation && UsesLimbHandover) BeginLimbObservation();
                return Accept("Joint back in place. Recheck the arm.");
            }
            _partInjuries[(int)expected.Part] |= PartInjury.Splinted;
            SplintsRemaining--;
            RecordProcedureCompletion(expected);
            Emit(ClinicEventKind.BraceLatched,"");
            return Accept("Splint secured. Limb supported.");
        }

        private void RecordProcedureCompletion(ProcedureGesture procedure)
        {
            CareJournal.Add(CareRecordKind.ProcedureCompleted,_time,procedure.Part,value:(int)procedure.Treatment);
            RecordBillableProcedure(procedure);
        }

        private void BeginLimbObservation()
        {
            _burdenAtRecovery = _deathProgress;
            _recoveryStarted = _time;
            _view.Stage = ClinicStage.Recovery;
            _distalCheckedAt = -1;
        }

        private void CompleteDressing(BodyPart part,DressingKind kind=DressingKind.Included,bool graft=false,bool record=true)
        {
            if (graft) _graftedSites |= 1 << (int)part;
            else if (_dressings[(int)part].Applied == 0)
            {
                int required=LayerRequirement(part,kind);
                _dressings[(int)part] = DressingCoverage.Uniform(kind,required,required);
            }
            double reduction = _toolsetCleanupComplete && part == BodyPart.RightHand ? 6 : graft ? 5 :
                _minorWound && _nativeRoe ? 4 : kind == DressingKind.Topical && !HeavyBleeding(part) ? 3 : 0;
            RecordTraumaDressing();
            _partInjuries[(int)part] |= PartInjury.Dressed;
            if (record)
            {
                CareJournal.Add(CareRecordKind.Dressing,_time,part,value:(int)kind,secondaryValue:graft ? 1 : 0);
                RecordBillableTreatment(ClinicEquipmentUse.Dressing,part);
                Emit(ClinicEventKind.DressingSecured,"");
            }
            DressingsRemaining--;
            _dressingObservationReduction = Math.Max(_dressingObservationReduction,reduction);
            if (_minorWound && UsesLimbHandover) BeginLimbObservation();
        }
    }
}
