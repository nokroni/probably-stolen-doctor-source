using System;

namespace ProbablyStolenDoctor.Clinic
{
    public enum DoseResult { Unavailable, NoResponse, Responded }

    public static class MedicinePotency
    {
        private static readonly int[] Purities = {0,50,60,70,80,90,99};
        private static readonly int[] Chances = {0,10,25,50,75,90,100};
        public static int Chance(int purity)
        {
            if (purity <= 0) return 0;
            for (int i=1; i<Purities.Length; i++)
                if (purity <= Purities[i])
                {
                    int width = Purities[i]-Purities[i-1];
                    return Chances[i-1] + ((purity-Purities[i-1])*(Chances[i]-Chances[i-1])+width/2)/width;
                }
            return 100;
        }

        internal static int NextChance(int purity,int failedChance)
        {
            // A failed dose rules out the part of the original roll it covered.
            int remaining = 100 - Math.Max(0,Math.Min(99,failedChance));
            return Math.Min(100,(Chance(purity)*100 + remaining/2)/remaining);
        }
    }

    public enum MedicalCase { None, Coronary, Stroke, LowGlucose, Infection, SickScavenger, ChestWall, AbdominalPain, Headache, ChestDiscomfort }

    public sealed partial class ClinicSession
    {
        // Existing shop appointments occupy 92..1000099. The saved seed identifies the
        // whole encounter; a future load never has to guess which rule selected it.
        private const int MedicalSeedBase = 1100000, MedicalSeedCount = 4000000;
        internal const int SickScavengerSeed = MedicalSeedBase + MedicalSeedCount;
        internal const int SickLowerCitizenSeed = SickScavengerSeed + 1;
        private const int ChestWallSeedBase = 5200000, ChestWallSeedCount = 500000;
        private const int BuildingSecondOpinionSeedBase = 102000000;
        internal const string BuildingSecondOpinionTitle = "The voucher that sent them downstairs";
        internal const string BuildingSecondOpinionHistory =
            "The building doctor said it was stress. I get this pressure in my chest on the way to the lift. Could you take another look?";
        private bool _buildingHistoryTaken, _buildingTransferRequestedWithoutTrace;
        internal const string BuildingNoTraceCue = "12-lead unavailable. Document the findings and call Medbay.";
        internal bool BuildingCanReferWithoutTrace => BuildingSecondOpinionVisit && _buildingHistoryTaken && _examAt >= 0 &&
            _lastPrint < 0 && (!_monitorChannelPowered || !CriticalDevice(CriticalGear.TwelveLead | CriticalGear.Monitor3));
        private bool BuildingTransferWithoutTrace => BuildingSecondOpinionVisit && _lastPrint < 0 &&
            (_buildingTransferRequestedWithoutTrace || TransferBooked && BuildingCanReferWithoutTrace);
        internal bool BuildingSecondOpinionVisit => IsBuildingSecondOpinion(_seed);
        internal static int BuildingSecondOpinionSeed(int draw) => BuildingSecondOpinionSeedBase + (int)((uint)draw % 1000000);
        internal static bool IsBuildingSecondOpinion(int seed) => seed >= BuildingSecondOpinionSeedBase && seed < BuildingSecondOpinionSeedBase+1000000;

        internal bool AskBuildingSymptoms()
        {
            if (!BuildingSecondOpinionVisit || !MedicalHandsFree || _view.CprActive) return false;
            RecordHistory(ref _buildingHistoryTaken);
            return Accept(ChestWallVisit ?
                "It started after I carried boxes downstairs. It's the same spot left of my breastbone, and I can feel it when I turn or reach." :
                "It used to let up if I stopped to catch my breath. Today it's still pressing here, even sitting down. I was sweating at the lift.");
        }

        internal const string SickLowerCitizenHistory = "I started shivering last night. Now I get out of breath just walking here.";
        public static int NewMedicalReferralSeed(int baseSeed,int caseIndex)
        {
            if (caseIndex == 4) return ChestWallSeedBase + (int)((uint)baseSeed % ChestWallSeedCount);
            if (caseIndex >= 5 && caseIndex <= 8)
                return NewComplaintSeed(baseSeed,caseIndex < 7 ? MedicalCase.AbdominalPain : MedicalCase.Headache,(caseIndex & 1) == 0);
            if (caseIndex == 9 || caseIndex == 10) return NewComplaintSeed(baseSeed,MedicalCase.ChestDiscomfort,caseIndex == 10);
            if (caseIndex == 11) return NewKidneyComplaintSeed(baseSeed);
            if (caseIndex == 12) return BuildingSecondOpinionSeed(baseSeed);
            if (caseIndex>=13 && caseIndex<13+CardiovascularCount) return CardiovascularSeed(baseSeed,caseIndex-13);
            if (caseIndex < 0 || caseIndex > 3) throw new ArgumentOutOfRangeException("caseIndex");
            return MedicalSeedBase + (int)((uint)baseSeed % 1000000) * 4 + caseIndex;
        }
        // Separate from both saved steam burns and named wounds.
        private const int ScrapeBase=SickLowerCitizenSeed+100;
        internal static int ScrapeRecheckSeed(int seed) => ScrapeBase+(int)((uint)seed%90000);
        private static bool ScrapeRecheck(int seed) => seed>=ScrapeBase && seed<ScrapeBase+90000;
        public static MedicalCase MedicalCaseForSeed(int seed)
        {
            if (ScrapeRecheck(seed)) return MedicalCase.Infection;
            if (IsBuildingSecondOpinion(seed)) return (seed & 1) == 0 ? MedicalCase.ChestWall : MedicalCase.Coronary;
            MedicalCase complaint = ComplaintForSeed(seed);
            if (complaint != MedicalCase.None) return complaint;
            if (seed == SickScavengerSeed || seed == SickLowerCitizenSeed) return MedicalCase.SickScavenger;
            if (seed >= ChestWallSeedBase && seed < ChestWallSeedBase + ChestWallSeedCount) return MedicalCase.ChestWall;
            if (seed < MedicalSeedBase || seed >= MedicalSeedBase + MedicalSeedCount) return MedicalCase.None;
            return (MedicalCase)(1 + (seed - MedicalSeedBase) % 4);
        }
        public static string MedicalHistory(MedicalCase kind,int seed=0)
        {
            switch (kind)
            {
                case MedicalCase.Coronary when SelectAnteriorPresentation(seed) == AnteriorCoronaryPresentation.Wellens:
                    return WellensHistory;
                case MedicalCase.Coronary: return "We were unloading the lift. They sat down, sweating, and said the pressure in their chest wouldn't go away.";
                case MedicalCase.ChestWall: return "We were unloading the lift when they grabbed their chest. They haven't wanted to lift another crate since.";
                case MedicalCase.AbdominalPain: return AbdominalHistory;
                case MedicalCase.Headache: return HeadacheHistory;
                case MedicalCase.ChestDiscomfort: return ChestComplaintHistory;
                case MedicalCase.Stroke:
                case MedicalCase.LowGlucose: return "Halfway through our shift they dropped the keys. Their words came out wrong. They were talking normally when the bell rang.";
                case MedicalCase.Infection when ScrapeRecheck(seed): return "I caught my sleeve on a crate yesterday. The scrape on my right arm is hot through the dressing.";
                case MedicalCase.Infection: return "They burned their right arm on a steam pipe yesterday. Today they're shivering so hard they can barely stand.";
                case MedicalCase.SickScavenger: return "It's the cough I'm worried about. It started after I cleared a vent below the loading deck. There was grey dust everywhere.";
                default: return "";
            }
        }
        private readonly MedicalCase _medicalCase;
        private double _examAt = -1, _medbayCalledAt = -1, _packAt = -1, _glucoseAt = -1;
        private double _primaryMissAt = -1;
        private double _burnDressedAt = -1, _burnTransferAt = -1;
        private const double OrdinaryLowGlucose = 2.6, StableGlucose = 4, GlucoseRecoverySeconds = 20;
        private const double RoutineComplicationSeconds = 45, WatchBreathingOxygen = 90;
        private bool _routineComplicationChecked, _routineComplicationStarted;
        private double _glucoseDoseAt = -1;
        private bool UnresolvedDose { get { return _primaryMissAt >= 0 && _packAt < 0; } }
        // The pack a home-discharge chart waits for while none has been given or missed.
        // An arrived crew can take the patient without it, as after a pack with no effect.
        private string MedicalUndosedPack => UnresolvedDose || _glucoseReferred ? null :
            BurnMedicinePending && BurnDressed ? "broadguard" :
            _medicalCase == MedicalCase.LowGlucose && _glucoseAt >= 0 && !_glucoseCorrected && _packAt < 0 ? "glucorescue" : null;
        private bool MedicalCrewTakesUndosed => MedicalUndosedPack != null && TransferBooked && TransferSeconds == 0;
        internal const string RetryPackCue = "No response. Retry with another pack or call Medbay.";
        internal const string NoRetryDoseCue = "No second dose is ready. Call Medbay.";
        internal const string DoseMissFinding = "No response to this dose.";
        internal string PendingReferralRetry => _medicalCase switch
        {
            MedicalCase.Infection when UnresolvedDose => "broadguard",
            MedicalCase.LowGlucose when UnresolvedDose => "glucorescue",
            _ when NativeGlucoseWorkup && !_packGiven && _missedPrimaryPacks.Contains("glucorescue") => "glucorescue",
            _ => null
        };
        private bool _retryDoseAvailable = true;

        internal void SetRetryDoseAvailability(bool available)
        {
            if (_retryDoseAvailable == available) return;
            _retryDoseAvailable = available;
            RefreshView();
        }
        private bool _flowGiven, _liftGiven, _glucoseCorrected, _glucoseReferred, _chestWallRechecked;
        internal bool GlucoseReferred { get { return _glucoseReferred; } }
        private double OrdinaryGlucose => GlucoseAfterDose(_routineComplicationStarted ? 1.8 : OrdinaryLowGlucose, 5.1);
        private double GlucoseDeficit => Clamp((StableGlucose - OrdinaryGlucose) / (StableGlucose - OrdinaryLowGlucose),0,1.6);
        private bool InfectionResponding { get { return _medicalCase == MedicalCase.Infection && _packAt >= 0 && _time - _packAt >= 10; } }
        // The second non-ST group can also present with the slow, hypotensive pulse.
        private bool SlowCoronary => IsCoronaryReferral && ((_seed & 12) == 8 || _doubleDiseaseComplications && (_seed & 12) == 12);
        public bool IsMedicalReferral { get { return _medicalCase != MedicalCase.None; } }
        internal bool ScavengerVisit { get { return _medicalCase == MedicalCase.SickScavenger; } }
        internal bool SickLowerVisit { get { return _seed == SickLowerCitizenSeed; } }
        internal bool ChestWallVisit => _medicalCase == MedicalCase.ChestWall;
        private bool RestHelpsBreathing => SickLowerVisit && _recoveryStarted >= 0;
        internal bool RestOffered => (SickLowerVisit || ChestWallVisit) && _examAt >= 0 && _recoveryStarted < 0 &&
            (!BuildingSecondOpinionVisit || _buildingHistoryTaken && _lastPrint >= 0);
        internal bool BurnReferral { get { return _medicalCase == MedicalCase.Infection || _criticalIndex == CriticalCatalog.BurnDressing ||
            _criticalIndex == CriticalCatalog.BoilerWatch; } }
        // The infection chart may reuse the same treatment and drug timing with a
        // different source injury. The saved named visit establishes the source.
        private bool CutInfection => _medicalCase == MedicalCase.Infection && _story == StoryVisit.Eleanor;
        private bool ScratchInfection => _medicalCase == MedicalCase.Infection && _story == StoryVisit.Ranch;
        internal bool SourceIsBurn => BurnReferral && !CutInfection && !ScratchInfection && !ScrapeRecheck(_seed);
        internal PartTreatment SourceDressingTreatment => SourceIsBurn ? PartTreatment.CoverBurn : PartTreatment.CoverInfectedWound;
        internal string SourceCoverCaption => SourceIsBurn ? "Cover burn" : "Dress infected wound";
        private string SourceCoverHint => SourceIsBurn ? "Cover the burn on the right forearm." :
            "Dress the wound on the right forearm.";
        internal bool BurnExamined { get { return BurnReferral && (IsMedicalReferral ? _examAt : _criticalExam) >= 0; } }
        internal bool BurnDressed { get { return _burnDressedAt >= 0; } }
        internal bool BurnMedicinePending { get { return _medicalCase == MedicalCase.Infection && BurnExamined && _packAt < 0 && _burnTransferAt < 0; } }
        public bool TransferBooked { get { return _medbayCalledAt >= 0; } }
        public int TransferSeconds { get { return TransferBooked ? Math.Max(0,(int)Math.Ceiling(30 - (_time - _medbayCalledAt))) : 0; } }
        public double MeasuredGlucose { get; private set; } = double.NaN;

        private double GlucoseAfterDose(double initial, double baseline)
        {
            if (_glucoseDoseAt < 0) return initial;
            double elapsed = Clamp((_time - _glucoseDoseAt) / GlucoseRecoverySeconds,0,1);
            double response = elapsed * elapsed * (3 - 2 * elapsed);
            return initial + (baseline - initial) * response;
        }

        private BodyPart MedicalExamSite { get { return IsComplaintVisit ? ComplaintSite : IsCoronaryReferral || ScavengerVisit || ChestWallVisit ? BodyPart.Chest :
            _medicalCase == MedicalCase.Infection ? BodyPart.RightForearm : BodyPart.Head; } }
        private bool MedicalHandsFree { get { return IsMedicalReferral && !IsTerminal &&
            _view.Stage != ClinicStage.AwaitingAdmission && !HandsOccupied; } }

        internal bool CanReferWithoutGlucose(Func<string,bool> available)
        {
            if (_glucoseReferred || available == null || !_hasPulse || _view.CprActive || HandsOccupied) return false;
            if (PatrolVisit) return IsCriticalAlive && _criticalExam >= 0 && PatrolFocalSigns && _glucoseTime < 0 && !available("glucose");
            bool missingRequiredTest = IsCriticalAlive && _glucoseTime < 0 &&
                (NativeGlucoseWorkup ? BodyExamAt >= 0 : CriticalHas(Care.Neuro | Care.Glucose) && _criticalExam >= 0) ||
                MedicalHandsFree && (_medicalCase == MedicalCase.Stroke || _medicalCase == MedicalCase.LowGlucose) &&
                _examAt >= 0 && _glucoseAt < 0;
            return missingRequiredTest && !available("glucose");
        }

        internal bool TryReferWithoutGlucose(Func<string,bool> available)
        {
            if (!CanReferWithoutGlucose(available)) return false;
            _glucoseReferred = true;
            if (IsCriticalReferral) RecordMedbayBooking(ref _criticalCrew);
            if (IsMedicalReferral) RecordMedbayBooking(ref _medbayCalledAt);
            return Accept("Medbay will check glucose on arrival. Keep the patient under observation.");
        }

        private const string GlucoseReferralNote = "Stable for transfer. Medbay will check glucose.";

        public string MedicalFinding(BodyPart site)
        {
            if (site == BodyPart.Chest && _medicalCase == MedicalCase.Infection && _routineComplicationStarted &&
                _oxygen < WatchBreathingOxygen)
                return "They pause for breath between words.";
            if (_examAt < 0 || site != MedicalExamSite) return "";
            switch (_medicalCase)
            {
                case MedicalCase.Coronary when BuildingSecondOpinionVisit:
                    return "Pressing over the ribs does not reproduce the pressure. The patient has cool, damp skin.";
                case MedicalCase.Coronary when WellensVisit:
                    return "The pressure came on at rest and eased before arrival.";
                case MedicalCase.Coronary: return "Pressure behind the breastbone. The pain started during the shift.";
                case MedicalCase.AbdominalPain: return AbdominalFinding;
                case MedicalCase.Headache: return HeadacheFinding;
                case MedicalCase.ChestDiscomfort: return ChestComplaintFinding;
                case MedicalCase.ChestWall when BuildingSecondOpinionVisit:
                    return _chestWallRechecked ? "The pain at rest has eased. The same spot is still tender." :
                        "Pressure just left of the breastbone reproduces the pain. Breathing is even.";
                case MedicalCase.ChestWall when _story == StoryVisit.InjuredSpacer:
                    return _recoveryStarted >= 0 && _time - _recoveryStarted >= 8 ?
                        "At rest the pain has eased. One spot under the right ribs is still sore to touch." :
                        "Pressing the right ribs or lifting the right arm brings back the pain. Both sides of the chest rise evenly.";
                case MedicalCase.ChestWall: return _recoveryStarted >= 0 && _time - _recoveryStarted >= 8 ?
                    "At rest the pain has eased. One spot is still sore to touch." :
                    "Pressing one spot or moving the arm brings back the pain. Both sides of the chest rise evenly.";
                case MedicalCase.Infection: return InfectionFinding();
                case MedicalCase.SickScavenger: return (_view.AirwaySupported || RestHelpsBreathing) && _recoveryStarted >= 0 && _time - _recoveryStarted >= 8 ?
                    "The wheeze has eased. They can get through a whole sentence." :
                    _seed == SickLowerCitizenSeed ? "Their breathing is shallow. A wheeze trails each breath." :
                    "Every breath ends with a wheeze. Grey dust clings to their mask filter.";
                case MedicalCase.LowGlucose:
                    if (OrdinaryGlucose >= StableGlucose) return "Speech is clear again. Both arms stay raised.";
                    if (OrdinaryGlucose < 2.1) return "They open their eyes when I call, then drift off again.";
                    return "Speech is slurred. Their hands shake when they try to lift them.";
                default: return StrokeImproving ? StrokeImprovedFinding : "One side of the smile droops. The left arm drifts down.";
            }
        }
        private string InfectionFinding()
        {
            if (CutInfection) return InfectionResponding ?
                "The right forearm cut is still red. Eleanor opens her hand without flinching." :
                "The cut on the right forearm is hot and swollen. Closing her right hand pulls at the wound.";
            if (ScrapeRecheck(_seed)) return InfectionResponding ?
                "The scrape is still red, but the shivering has eased." :
                "The scrape on the right forearm is swollen. The redness has spread past the dressing.";
            if (ScratchInfection) return InfectionResponding ?
                "The scratch remains red. The keeper's shaking has eased." :
                "Parallel scratches cross the right forearm. The skin around them is red and hot.";
            return InfectionResponding ? "The burn is still red. They're shivering less and answering more easily." :
                "The burn is hot and swollen. The shaking chills suggest infection.";
        }

        public bool TryExamineMedical(BodyPart site)
        {
            if (!MedicalHandsFree || _view.CprActive || site == BodyPart.None) return Reject("Finish the current task first.");
            RecordComplicationBreathingCheck(site);
            if (site != MedicalExamSite)
            {
                string finding = MedicalFinding(site);
                if (finding.Length > 0) ObserveBedsideExam(site,VisibleInjury(site));
                return Accept(finding.Length > 0 ? finding : "Nothing new at this site.",finding:true);
            }
            FileMedicalSiteExam();
            if (CanObserve(site)) ObserveBedsideExam(site,VisibleInjury(site));
            return Accept(MedicalFinding(site),finding:true);
        }
        private void FileMedicalSiteExam()
        {
            var previous = CurrentSiteExam();
            RecordMedicalExam();
            if (CurrentSiteExam() != previous) CareJournal.Filings.Add(ChartFilingKind.Exam);

            (double,bool,bool,bool,bool,string) CurrentSiteExam() =>
                (_examAt,_abdominalRechecked,_refluxRechecked,_headacheRechecked,_chestWallRechecked,_headacheFinding);
        }
        private void RecordMedicalExam()
        {
            if (_medicalCase == MedicalCase.AbdominalPain) { RecordAbdominalExam(); return; }
            if (ChestComplaintVisit) { RecordChestComplaintExam(); return; }
            if (_medicalCase == MedicalCase.Headache) { RecordHeadacheExam(); return; }
            if (_examAt < 0) _examAt = _time;
            if (ChestWallVisit && _recoveryStarted >= 0 && _time - _recoveryStarted >= 8) _chestWallRechecked = true;
            if (_medicalCase == MedicalCase.Stroke && _glucoseAt >= 0 || _glucoseCorrected) BeginMedicalObservation();
        }
        public bool TryMeasureGlucose(BodyPart site,Func<string,bool> useSupply)
        {
            if (!MedicalHandsFree || site != BodyPart.LeftHand && site != BodyPart.RightHand) return false;
            if (useSupply == null || !useSupply("glucose")) return Reject("Fit the glucose sampler.");
            _glucoseReferred = false;
            _glucoseAt = _time;
            double currentGlucose = OrdinaryGlucose;
            _glucoseCorrected = _medicalCase == MedicalCase.LowGlucose && currentGlucose >= StableGlucose;
            MeasuredGlucose = _medicalCase == MedicalCase.LowGlucose ? currentGlucose :
                _medicalCase == MedicalCase.Infection ? 7.1 : 5.4;
            CareJournal.Filings.Add(ChartFilingKind.BedsideTest);
            RecordBillableMeasurement(ClinicEquipmentUse.Glucose,NeedsGlucoseWorkup,MeasuredGlucose,.8);
            if (_examAt >= 0 && (_medicalCase == MedicalCase.Stroke || _glucoseCorrected)) BeginMedicalObservation();
            return Accept("Glucose result entered in the chart.",finding:true);
        }
        public bool TryBookTransport()
        {
            if (ComplicationCrewAvailable) return TryBookComplicationCrew();
            if (!MedicalHandsFree || SickLowerVisit || ChestWallVisit && !BuildingCanReferWithoutTrace ||
                TransferBooked && !CanRequestCoronaryWard || IsComplaintVisit && !ComplaintCanBookTransport) return false;
            if (!TransferBooked) NoteCrewInsteadOfPack();
            if (BuildingCanReferWithoutTrace) _buildingTransferRequestedWithoutTrace = true;
            if (CoronaryReperfused || InfarctNeedsCardiacCrew) _coronaryWardRequested = true;
            RecordMedbayBooking(ref _medbayCalledAt);
            return Accept("Medbay is sending a crew.");
        }
        internal bool OfferWarmRest()
        {
            if (!MedicalHandsFree || !RestOffered) return false;
            BeginMedicalObservation();
            CareJournal.Add(CareRecordKind.Rest,_time);
            return Accept(ChestWallVisit ? "They settle on the cot and the pain begins to ease." :
                "They sit down, take some water and catch their breath.");
        }
        internal bool ReferBurnWithoutPack(Func<string,bool> available)
        {
            if (!MedicalHandsFree || !BurnMedicinePending || !BurnDressed || available == null || available("broadguard"))
                return false;
            _burnTransferAt = _time;
            RecordMedbayBooking(ref _medbayCalledAt);
            return Accept("Medbay will take over infection treatment. Check the wrist before transfer.");
        }
        // Compatibility with guaranteed-response supply providers.
        public bool TryGivePack(BodyPart site,string key,Func<string,bool> useSupply)
        {
            return TryGivePack(site,key,k => useSupply != null && useSupply(k) ? DoseResult.Responded : DoseResult.Unavailable);
        }
        public bool TryGivePack(BodyPart site,string key,Func<string,DoseResult> administer)
        {
            if (site != BodyPart.LeftForearm && site != BodyPart.RightForearm) return false;
            if (_silva == SilvaEncounter.Farewell)
            {
                if (HandsOccupied) return Reject("Finish the current task first.");
                if (key != "pulselift" && key != "clearflow") return Reject("The findings don't support another dose of this pack.");
                string issue = SilvaSupportIssue;
                if (issue != null) return Reject(issue);
                var support = administer?.Invoke(key) ?? DoseResult.Unavailable;
                RecordDose(key,site,support);
                if (support == DoseResult.Unavailable) return Reject("A sealed pack and a syringe are needed.");
                RestoreSilvaSupport(support);
                return Accept(support == DoseResult.Responded ? "His wrist pulse strengthens. Take another pressure." :
                    "His wrist pulse is still weak. You can stay beside him.");
            }
            if (!MedicalHandsFree) return false;
            string medicineIssue = OrdinaryDoseIssue(site,key);
            if (medicineIssue != null) return Reject(medicineIssue);
            DoseResult result = administer == null ? DoseResult.Unavailable : administer(key);
            RecordDose(key,site,result);
            if (result == DoseResult.Unavailable) return Reject("A sealed pack and a syringe are needed.");
            if (result == DoseResult.NoResponse)
            {
                if (key == "broadguard" || key == "glucorescue") _primaryMissAt = _time;
                return Accept(PendingReferralRetry == key ? DoseMissFinding : RetryPackCue);
            }
            if (key == "clearflow")
            {
                _flowGiven = true;
                if (KidneyVisit) { _kidneyFluidsAt = _time; return Accept(KidneyFluidNote); }
            }
            else if (key == "pulselift")
            {
                if (CirculationPackAdjunct) return GiveCirculationPack();
                _liftGiven = true;
            }
            else _packAt = _time;
            if (key == "glucorescue") _glucoseDoseAt = _time;
            if (key == "broadguard" && !KidneyVisit) BeginMedicalObservation();
            return Accept("Pack given. Recheck the patient's response.");
        }
        internal string OrdinaryDoseIssue(BodyPart site,string key)
        {
            if (site != BodyPart.LeftForearm && site != BodyPart.RightForearm) return "Choose a forearm access port.";
            if (!MedicalHandsFree) return "Finish the current task first.";
            string issue = MedicalPackIssue(key);
            if (issue != null) return issue;
            bool indicated = key switch
            {
                "broadguard" => BurnMedicinePending || KidneyAntimicrobialOffered,
                "glucorescue" => _medicalCase == MedicalCase.LowGlucose && _glucoseAt >= 0 && MeasuredGlucose < 3 && _packAt < 0,
                "clearflow" => KidneyVisit || _medicalCase == MedicalCase.Infection && CurrentLowPressure && !_flowGiven,
                "pulselift" => CirculationPackAdjunct || SlowCoronary && !_liftGiven && CurrentLowPressure && _examAt >= 0 &&
                    MonitorReadable && _view.HeartRate.Validity == MeasurementValidity.Reliable && _view.HeartRate.Value < 55,
                _ => false
            };
            return indicated ? null : "The findings don't support another dose of this pack.";
        }
        internal bool SilvaSupportResponded => _silvaSupport == DoseResult.Responded;
        internal string SilvaSupportIssue => IsTerminal || !_hasPulse ? "The circulation pack can no longer help him." :
            _silvaSupport != DoseResult.Unavailable ? "You already gave a circulation pack." :
            !PulseAssessed ? "Check his wrist pulse and take a cuff pressure first." :
            !CurrentLowPressure ? "Measure upper-arm BP." : null;
        internal void RestoreSilvaSupport(DoseResult result)
        {
            if (_silva != SilvaEncounter.Farewell || _silvaSupport != DoseResult.Unavailable || result == DoseResult.Unavailable) return;
            _silvaSupport = result;
            _silvaSupportAt = _time;
        }
        internal void RestoreMedicalDoses(Func<string,DoseResult> saved)
        {
            if (!IsMedicalReferral || saved == null) return;
            RestoreStrokeSupport(saved);
            RestoreCirculationPack(saved);
            _flowGiven = (_medicalCase == MedicalCase.Infection || KidneyVisit) && saved("clearflow") == DoseResult.Responded;
            if (KidneyVisit && _flowGiven && _kidneyFluidsAt < 0) _kidneyFluidsAt = _time;
            _liftGiven = SlowCoronary && saved("pulselift") == DoseResult.Responded;
            if (KidneyVisit && saved("broadguard") == DoseResult.Responded) _packAt = _time;
            if (_medicalCase != MedicalCase.Infection && _medicalCase != MedicalCase.LowGlucose) return;
            var primary = saved(_medicalCase == MedicalCase.Infection ? "broadguard" : "glucorescue");
            if (primary == DoseResult.NoResponse) _primaryMissAt = _time;
            if (primary == DoseResult.Responded)
            {
                _packAt = _time;
                if (_medicalCase == MedicalCase.Infection) BeginMedicalObservation();
                else if (_glucoseDoseAt < 0) _glucoseDoseAt = _time;
            }
        }
        private bool CurrentLowPressure { get { return _view.CuffLastAttemptSucceeded && _cuffMeasuredAt >= 0 &&
            _time - _cuffMeasuredAt <= 45 && _view.Systolic.Value < 95; } }
        private void BeginMedicalObservation()
        {
            if (_recoveryStarted >= 0) return;
            _view.Stage = ClinicStage.Recovery;
            _recoveryStarted = _time;
        }

        private void AdvanceRoutineComplication()
        {
            if (!_routineComplicationChecked && _time >= RoutineComplicationSeconds)
            {
                _routineComplicationChecked = true;
                // Named encounters keep their authored course.
                int chance = _story != StoryVisit.None ? 0 : _medicalCase switch
                {
                    MedicalCase.Infection when _packAt < 0 => 15,
                    MedicalCase.LowGlucose when _packAt < 0 => 18,
                    MedicalCase.AbdominalPain when !UrgentComplaintVisit && _recoveryStarted < 0 => 12,
                    _ => 0
                };
                if (chance > 0 && DiseaseComplicationDraw(AdmissionSample(_seed ^ 0x376ae29b),chance))
                {
                    _routineComplicationStarted = true;
                    CriticalFeedback(_medicalCase switch
                    {
                        MedicalCase.Infection => "They pause for breath between words. Check their oxygen.",
                        MedicalCase.LowGlucose => "They drift off between questions. Recheck their blood sugar.",
                        _ => "They feel dizzy even lying down. Check their blood pressure."
                    },finding:true);
                }
            }
            if (_medicalCase != MedicalCase.Infection || !_routineComplicationStarted) return;
            bool supported = _view.AirwaySupported || _ventRunning;
            double target = InfectionResponding ? 95 : supported ? 94 : 85;
            _oxygen += Step * (target - _oxygen) / 6;
        }

        private void AdvanceMedicalPatient()
        {
            if (IsCoronaryReferral)
            {
                AdvanceCoronaryRisk();
                if (CoronaryArrest)
                {
                    bool assisted = _view.AirwaySupported || _ventRunning;
                    _oxygen = Clamp(_oxygen + Step * (assisted ? 1.5 : !_hasPulse ? -.6 : -.2),27,98);
                }
            }
            AdvanceNonShockableResuscitation(_view.AirwaySupported || _ventRunning,!PulmonaryEmbolismShock);
            if (_medicalCase == MedicalCase.Coronary && _examAt >= 0 && MonitorReadable &&
                _view.HeartRate.Validity == MeasurementValidity.Reliable) BeginMedicalObservation();
            if (ScavengerVisit)
            {
                bool supported = _view.AirwaySupported || _ventRunning;
                if (!SickLowerVisit && supported && _examAt >= 0) BeginMedicalObservation();
                _oxygen = Clamp(_oxygen + Step * (RestHelpsBreathing || supported ? 1 : SickLowerVisit ? 0 : -.2),60,97);
            }
            if (CardiovascularVisit) AdvanceCardiovascular();
            else if (PulmonaryTransferVisit) AdvancePulmonaryPatient();
            else if (EsophagealRuptureVisit) AdvanceEsophagealComplaint();
            else if (EmbolismVisit)
                _oxygen = Clamp(94 - .055 * _time + (_view.AirwaySupported || _ventRunning ? 2 : 0),84,96);
            AdvanceRoutineComplication();
            // These cases can injure tissue even with a readable pulse and normal
            // oxygen. Test results and transport arrangements do not treat them.
            double activeInsult = 0;
            switch (_medicalCase)
            {
                case MedicalCase.Coronary: activeInsult = CoronaryInsult; break;
                case MedicalCase.Stroke: activeInsult = StrokeInsult; break;
                case MedicalCase.LowGlucose: activeInsult = .46 * GlucoseDeficit; break;
                case MedicalCase.Infection: activeInsult = InfectionResponding ? 0 : .58; break;
                case MedicalCase.Headache: activeInsult = HeadacheInsult; break;
                case MedicalCase.AbdominalPain: activeInsult = KidneyVisit ? (_packAt >= 0 && _time - _packAt > 8 ? .16 : .45) : 0; break;
                case MedicalCase.ChestDiscomfort: activeInsult = AorticRuptureVisit ? .62 : AorticSurgeryVisit ? .28 :
                    CardiogenicShockVisit && !EcmoCirculationSupported ? .56 : EmbolismVisit ? .42*PulmonaryStrain : 0; break;
            }
            PatientPressure(out double systolic, out _);
            AdvanceBodyCondition(BodyPerfusion(systolic), BodyOxygenation(_oxygen), activeInsult, AcuteCoronaryInjuryScale);
        }
        private double MedicalHeartRate { get { return _medicalCase == MedicalCase.AbdominalPain ? AbdominalHeartRate :
            CardiovascularVisit ? CardiacRate : PulmonaryTransferVisit ? PulmonaryHeartRate : EsophagealRuptureVisit ? EsophagealHeartRate :
            EmbolismVisit ? 108 + .2 * _deathProgress : SlowCoronary && !CoronaryReperfused ? (_liftGiven ? 66 : 46) :
            _medicalCase == MedicalCase.Infection ? (_flowGiven ? 99 : 109) + .12 * _deathProgress - (InfectionResponding ? 7 : 0) :
            ScavengerVisit ? (_view.AirwaySupported ? 90 : 106) :
            _medicalCase == MedicalCase.LowGlucose ? 85 + 16 * GlucoseDeficit : 85; } }
        private void MedicalPressure(out double systolic,out double diastolic)
        {
            if (_medicalCase == MedicalCase.AbdominalPain) AbdominalPressure(out systolic,out diastolic);
            else if (CardiovascularVisit) CardiacPressure(out systolic,out diastolic);
            else if (EsophagealRuptureVisit) EsophagealPressure(out systolic,out diastolic);
            else if (PulmonaryTransferVisit)
            {
                systolic=PulmonaryEmbolismShock ? 78 : PulmonaryRightHeartFailure ? 85+16*PulmonaryRecovery : 105+12*PulmonaryRecovery;
                diastolic=PulmonaryEmbolismShock ? 48 : PulmonaryRightHeartFailure ? 53+11*PulmonaryRecovery : 66+9*PulmonaryRecovery;
                ApplyPulmonaryArrhythmiaPressure(ref systolic,ref diastolic);
            }
            else if (EmbolismVisit) { systolic = 116 - .2 * _deathProgress; diastolic = 76 - .1 * _deathProgress; }
            else if (SlowCoronary && !CoronaryReperfused) { systolic = _liftGiven ? 101 : 87; diastolic = _liftGiven ? 63 : 53; }
            else if (_medicalCase == MedicalCase.Infection)
            { systolic = (_flowGiven ? 103 : 93) - .12 * _deathProgress; diastolic = (_flowGiven ? 65 : 58) - .08 * _deathProgress; }
            else { systolic = _medicalCase == MedicalCase.Stroke ? 146 : 117; diastolic = _medicalCase == MedicalCase.Stroke ? 84 : 74; }
        }
        private string MedicalHandoverIssue()
        {
            if (!_hasPulse) return "Patient deteriorating. Recheck breathing and pulse.";
            if (IsComplaintVisit) return _medicalCase == MedicalCase.AbdominalPain ? AbdominalDispositionIssue() :
                ChestComplaintVisit ? ChestComplaintDispositionIssue() : HeadacheDispositionIssue();
            if (_examAt < 0) return IsCoronaryReferral || ScavengerVisit || ChestWallVisit ? "Examine the chest." :
                _medicalCase == MedicalCase.Infection ? "Examine the right forearm under the sleeve." : "Check the patient's speech and movement.";
            if (BuildingSecondOpinionVisit && !_buildingHistoryTaken) return "Ask about the pressure before deciding.";
            if (BuildingTransferWithoutTrace)
            {
                if (TransferSeconds > 0) return "The Medbay crew is on its way.";
                string circulation = IsCoronaryReferral ? CoronaryDispositionIssue() : "";
                if (circulation.Length > 0) return circulation;
                return WorkingDiagnosis == ChestPainUnclear || WorkingDiagnosis == "Coronary syndrome" ||
                    WorkingDiagnosis == "Myocardial infarction" ? "" : "Record the chest pain as a provisional diagnosis.";
            }
            if (BuildingCanReferWithoutTrace) return BuildingNoTraceCue;
            if (BuildingSecondOpinionVisit && _lastPrint < 0) return "Acquire a 12-lead for the second opinion.";
            if (WellensVisit && _monitorChannelPowered && CriticalDevice(CriticalGear.TwelveLead | CriticalGear.Monitor3) && !PrintedWellens)
                return "Acquire a 12-lead for urgent coronary review.";
            if (_medicalCase == MedicalCase.Coronary && _recoveryStarted < 0) return "Record a readable rhythm before transfer.";
            if (IsCoronaryReferral)
            {
                string coronary = CoronaryDispositionIssue();
                if (coronary.Length != 0) return coronary;
            }
            if (SickLowerVisit && !RestHelpsBreathing) return "Let the patient rest and offer water.";
            if (ScavengerVisit && !SickLowerVisit && !_view.AirwaySupported && !_ventRunning) return "Fit the bag and mask at the head.";
            if (ChestWallVisit && _recoveryStarted < 0) return "Let the patient rest and reassess the chest.";
            if (ChestWallVisit && _time - _recoveryStarted < 8) return "Observe the patient a little longer.";
            if (ChestWallVisit && !_chestWallRechecked) return "Recheck the chest before discharge.";
            if (ChestWallVisit && WorkingDiagnosis != null && WorkingDiagnosis != "Chest wall strain" && WorkingDiagnosis != ChestPainUnclear)
                return "Update the working diagnosis after reassessment.";
            if (!_glucoseReferred && (_medicalCase == MedicalCase.Stroke || _medicalCase == MedicalCase.LowGlucose) && _glucoseAt < 0)
                return "Check glucose at a fingertip.";
            if (_medicalCase == MedicalCase.Infection && !BurnDressed) return SourceCoverHint;
            if (BurnMedicinePending && !UnresolvedDose && !MedicalCrewTakesUndosed) return SourceIsBurn ?
                "Open BroadGuard at the forearm. If you’re out, refer the burn." :
                "Open BroadGuard at the forearm. If you’re out, call Medbay for infection care.";
            if (_medicalCase == MedicalCase.LowGlucose && !_glucoseCorrected && !UnresolvedDose && !_glucoseReferred &&
                !MedicalCrewTakesUndosed)
                return _packAt < 0 ? "The glucose reading is low. Check the tray." : "Give the pack a moment, then recheck glucose.";
            if (!DischargeInShop && !TransferBooked)
            {
                if (PendingReferralRetry != null) return _retryDoseAvailable ? RetryPackCue : NoRetryDoseCue;
                return "Call the Medbay crew.";
            }
            if ((_medicalCase == MedicalCase.Infection && _packAt >= 0 && !InfectionResponding) ||
                (ScavengerVisit && (_recoveryStarted < 0 || _time - _recoveryStarted < 8))) return "Observe the patient a little longer.";
            if (DischargeInShop && _medicalCase == MedicalCase.Infection && _routineComplicationStarted &&
                _oxygen < WatchBreathingOxygen) return "Observe breathing until oxygen recovers.";
            if (!DischargeInShop && TransferSeconds > 0) return "The Medbay crew is on its way.";
            if (_glucoseReferred && _oxygen < 84) return "Observe breathing until oxygen recovers.";
            return "";
        }
        private void ScoreMedicalHandover()
        {
            if (_medicalCase == MedicalCase.AbdominalPain) { ScoreAbdominalDisposition(); return; }
            if (_medicalCase == MedicalCase.Headache) { ScoreHeadacheDisposition(); return; }
            if (ChestComplaintVisit) { ScoreChestComplaintDisposition(); return; }
            if (_glucoseReferred)
            {
                ScoreLimitedService();
                _view.SettlementNote = GlucoseReferralNote;
                return;
            }
            if (_burnTransferAt >= 0 && _packAt < 0 && !UnresolvedDose)
            {
                ScoreLimitedService();
                _view.SettlementNote = SourceIsBurn ? "Burn covered. Medbay has the findings and will treat the infection." :
                    "Wound dressed. Medbay has the findings and will treat the infection.";
                return;
            }
            if (UnresolvedDose)
            {
                ScoreLimitedService();
                _view.SettlementNote = "The crew took over after the pack had no effect.";
                return;
            }
            if (MedicalUndosedPack is string undosed && RecordUndosedPacks(new[] { undosed }))
            {
                ScoreLimitedService();
                _view.SettlementNote = UndosedHandoverNote;
                return;
            }
            double recognize = 25 * Clamp((80 - _examAt) / 60,0,1);
            double refer = 25 * Clamp((95 - _medbayCalledAt) / 65,0,1);
            int score = 50 + (int)Math.Round(recognize + refer);
            SetReviewedSatisfaction(score,
                score < 100 && recognize < 25 ? SatisfactionReason.ExamDelayed : SatisfactionReason.None,
                score < 100 && refer < 25 ? SatisfactionReason.TransferRequestDelayed : SatisfactionReason.None);
            _view.SettlementNote = _strokeSupportAt >= 0 ? StrokeSupportSummary :
                BuildingTransferWithoutTrace ? "The crew has the chest findings. The 12-lead was unavailable." :
                _medicalCase == MedicalCase.Coronary ? "Chest pain and rhythm reported to the crew." :
                _medicalCase == MedicalCase.Stroke ? "Speech, arm weakness and glucose reported to the crew." :
                _medicalCase == MedicalCase.LowGlucose ? "Glucose recovered on the repeat check." :
                ChestWallVisit ? "The chest pain eased with rest. The patient went home." :
                SickLowerVisit ? "Breathing improved with rest. The patient went home." :
                ScavengerVisit ? "Breathing improved. The crew has the note about the dust in the vent." :
                SourceIsBurn ?
                    (DischargeInShop ? "The burn was covered and the chills eased." : "The crew received the burn findings and treatment record.") :
                    (DischargeInShop ? "The wound was dressed and the chills eased." : "The crew received the wound findings and treatment record.");
        }
    }
}
