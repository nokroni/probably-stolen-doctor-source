using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum StoryVisit { None, WoundedLun, Aftercare, Serpico, Eleanor, LunWorker, ReliefOne, ReliefTwo, Vascular, Supplies, Contract, Water, Fish, Ranch, Charity, SickScavenger, SickLowerCitizen, WoundedMan, CharityFollowup, InjuredSpacer }
    public enum VisitDisposition { Unknown, Transfer, CrewTakeover, Death, ElectiveDeferred, Practice, Discharged }

    public sealed partial class ClinicSession
    {
        internal const string TakeHomePainEase = "take-home-painease", TakeHomePhagimycin = "take-home-phagimycin";
        internal static bool IsPrescriptionKey(string key) => key == TakeHomePainEase || key == TakeHomePhagimycin;
        internal string IssuedPrescription { get; private set; }
        internal string DischargePrescription
        {
            get
            {
                if (!DischargeInShop || _silva != SilvaEncounter.None || ReliefArmRecheck) return null;
                if (_medicalCase == MedicalCase.Infection && BurnDressed && InfectionResponding)
                    return TakeHomePhagimycin;
                if (ChestWallVisit && _chestWallRechecked || _medicalCase == MedicalCase.Headache && _headacheRechecked ||
                    BurnReferral && BurnDressed || _minorWound || _isolatedDislocation || _story == StoryVisit.WoundedMan || PatrolVisit || LaundryVisit)
                    return TakeHomePainEase;
                return null;
            }
        }
        internal bool CanPrescribe => !IsTerminal && _view.CanHandover && _hasPulse && !HandsOccupied &&
            !_view.CprActive && IssuedPrescription == null && DischargePrescription != null;

        internal bool TryPrescribe(string key,Func<string,DoseResult> dispense)
        {
            if (!CanPrescribe || key != DischargePrescription || dispense == null || dispense(key) != DoseResult.Responded)
                return false;
            IssuedPrescription = key;
            return Accept("Packed for the patient to take home.");
        }
        internal void RestorePrescription(Func<string,DoseResult> saved)
        {
            if (saved == null) return;
            if (saved(TakeHomePainEase) == DoseResult.Responded) IssuedPrescription = TakeHomePainEase;
            else if (saved(TakeHomePhagimycin) == DoseResult.Responded) IssuedPrescription = TakeHomePhagimycin;
        }

        private StoryVisit _story;
        private bool _storyExamined, _storyBooked, _storyAdjunct, _comfort;
        internal bool ComfortOffered { get { return _story==StoryVisit.WoundedLun && _storyExamined && !_comfort && DressingsRemaining==0 && _hasPulse && !IsTerminal; } }
        internal bool GiveComfort()
        {
            if (!ComfortOffered || _storyUse==null || !_storyUse("painease")) return Reject("No sealed PainEase tablet is available.");
            _comfort=true;
            CareJournal.Filings.Add(ChartFilingKind.Treatment);
            return Accept("Lun relaxes his hand. The dressing still needs a circulation check.");
        }
        private Func<string,bool> _storyUse;
        internal bool WaterSampleFiled { get; private set; }
        internal bool MayTestWaterSample { get { return _story==StoryVisit.Water && !WaterSampleFiled &&
            _view.Stage==ClinicStage.Recovery && _hasPulse && !HandsOccupied && !_view.CprActive && DressingsRemaining==0; } }
        internal bool TestWaterSample()
        {
            if (!MayTestWaterSample || _storyUse==null || !_storyUse("water-strip")) return false;
            WaterSampleFiled=true;
            CareJournal.Filings.Add(ChartFilingKind.BedsideTest);
            return Accept("Tap water tested. The used strip is clipped to the chart.");
        }
        private bool ReliefArmRecheck => _story == StoryVisit.CharityFollowup;
        internal bool StoryLimb { get { return _story == StoryVisit.WoundedLun || _story == StoryVisit.WoundedMan || _story == StoryVisit.Aftercare || ReliefArmRecheck ||
            _story == StoryVisit.Vascular || (!IsMedicalReferral && (_story == StoryVisit.Serpico || _story == StoryVisit.Eleanor)); } }
        internal bool NeedsNativeDressing { get { return (_story==StoryVisit.WoundedLun || _story==StoryVisit.WoundedMan ||
            _seed==RevolutionWoundSeed) && DressingsRemaining>0; } }
        internal bool StoryExamined { get { return _storyExamined; } }
        internal bool StoryBooked { get { return _storyBooked; } }
        internal bool StoryVascular { get { return _story == StoryVisit.Vascular; } }
        private bool RecheckOnly { get { return StoryVascular || _story == StoryVisit.Aftercare || _story == StoryVisit.Serpico || ReliefArmRecheck; } }
        internal BodyPart StorySite { get { return _story == StoryVisit.Serpico ? BodyPart.Head : BodyPart.RightForearm; } }
        internal int StoryWatch => Math.Max(0, (int)Math.Ceiling((_storyAdjunct ? 45 : 75) - StableObservationElapsed(_recoveryStarted)));
        internal bool MayUseAdjunct { get { return StoryVascular && !_storyAdjunct && _storyExamined && _distalCheckedAt >= 0 && StoryWatch > 0; } }

        internal void ConfigureStory(StoryVisit story, Func<string,bool> use, bool dressed, bool adjunct,bool comfort=false,bool waterSample=false)
        {
            _story = story;
            _storyUse = use;
            _storyAdjunct = adjunct;
            _comfort=comfort;
            WaterSampleFiled=story==StoryVisit.Water && waterSample;
            if ((!StoryLimb && !WaterSampleFiled) || _partInjuries == null) return;
            if (RecheckOnly || dressed || WaterSampleFiled)
            {
                _partInjuries[(int)BodyPart.RightForearm] = RecheckOnly ? PartInjury.None : PartInjury.Bleeding | PartInjury.Dressed;
                DressingsRemaining = 0;
                if (!RecheckOnly) { _storyExamined = true; BeginLimbObservation(); }
            }
            RefreshView();
        }
        internal string StoryFinding
        {
            get
            {
                if (!_storyExamined) return "Examine the patient here.";
                if (_story == StoryVisit.Serpico) return _time - _recoveryStarted < 10 ? "Lips dry. Answers slowly, but knows where he is." :
                    "He answers without pausing. Says his head still swims when he sits up.";
                if (ReliefArmRecheck) return "The forearm has healed. The patient can close their hand without pain.";
                if (_story == StoryVisit.Aftercare || StoryVascular) return "The incision is closed. Check warmth and pulse at the right hand.";
                if (_story == StoryVisit.WoundedMan) return DressingsRemaining == 0 ? "The dressing stayed dry." :
                    "A shallow wound along the right forearm. The hand is warm and moves freely.";
                if (DressingsRemaining == 0) return "The dressing is dry. Check the right hand again.";
                return _story == StoryVisit.Eleanor ? "A hot red rim surrounds the cut. Fresh blood seeps through the sleeve." :
                    "The sleeve is soaked. Blood wells up when the cloth is lifted.";
            }
        }
        internal bool ExamineStory(BodyPart site)
        {
            if (!StoryLimb || site != StorySite || !UsesLimbHandover || HandsOccupied || IsTerminal) return false;
            if (!_storyExamined) CareJournal.Filings.Add(ChartFilingKind.Exam);
            RecordStoryExam();
            return Accept(StoryFinding);
        }
        private void RecordStoryExam()
        {
            if (!_storyExamined && RecheckOnly) BeginLimbObservation();
            _storyExamined = true;
        }
        internal bool BookStoryCrew()
        {
            if (!StoryLimb || IsTerminal || _storyBooked || DischargeInShop) return false;
            _storyBooked = true;
            CareJournal.Filings.Add(ChartFilingKind.Handover);
            return Accept("Medbay is sending a crew.");
        }
        internal bool UseStoryAdjunct(bool clinicGel=false)
        {
            if (!MayUseAdjunct || _storyUse == null || !_storyUse(clinicGel ? "gel" : "blue")) return false;
            _storyAdjunct = true;
            CareJournal.Filings.Add(ChartFilingKind.Treatment);
            return Accept(clinicGel ? "Clinic Biogel recorded. The scheduled observation is now 45 seconds." : "Blue Blood recorded. The scheduled observation is now 45 seconds.");
        }
        private string StoryHandoverIssue()
        {
            if (ReliefArmRecheck) return BodyExamAt >= 0 ? "" : "Use Body exam to check all sites.";
            if (!_storyExamined) return _story == StoryVisit.Serpico ? "Check the face and mouth." : "Examine the right forearm.";
            if (!DischargeInShop && !_storyBooked) return "Call the Medbay crew.";
            if (StoryVascular && StoryWatch > 0) return "Continue the scheduled vascular observation.";
            return LimbHandoverReason();
        }
        private bool StoryCrewTakeover()
        {
            if (_story != StoryVisit.WoundedLun || _deathProgress < 95) return false;
            _view.Stage = ClinicStage.HandedOver;
            _view.CprActive = false;
            ActiveProcedure = null;
            ResetDefibrillator();
            _view.FeeCredits = 0;
            SetReviewedSatisfaction(0,SatisfactionReason.BleedingNotControlled);
            _view.SettlementNote = "Medbay took over before the bleeding was controlled.";
            CommitDisposition(VisitDisposition.CrewTakeover);
            Emit(ClinicEventKind.Disposition, _view.SettlementNote);
            return true;
        }
    }
}
