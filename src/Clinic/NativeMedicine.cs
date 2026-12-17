using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum NativeMedicineProduct { Unknown, Private, Wound, Procurement, Diagnostic, Relief, Exposure }

    internal static class NativeMedicine
    {
        internal const string BirthControlPill = "birth_control_pill";
        internal const string Oxymore = "pink_injector", Nomore = "pink_alt_injector", Naloxgone = "pure_white_injector",
            Synaprest = "black_injector", Immunivax = "large_purple_injector", Phagimycin = "phagimycin_pill",
            Salve = "salve", Alcohol = "rubbing_alcohol", FishRoe = "graft_tilapia_roe",
            UnlicensedPhagimycin = "unlicensed_phagimycin_pill";
        internal const string SmellingSalts = "smelling_salt";
        internal static readonly string[] BedsideItems = { Salve, Alcohol, Oxymore, Nomore, Phagimycin, Synaprest, FishRoe };
        internal const string FertilizedRoeTag = "FISH_FERTILIZED_TAG";
        internal const string SurgeryToolset = "surgery_tool", CleanupKit = "native-toolset-kit";
        private const string CarePrefix = "native-care.";
        internal const string SalveCareKey = CarePrefix + Salve;
        internal const string SalveRecheck = "They say the scrape stings less.";

        internal static NativeMedicineProduct Categorize(string id) => id switch
        {
            BirthControlPill => NativeMedicineProduct.Private,
            "bandage_item" or "hemostatic_bandage_item" or "topical_bandage_item" or "tilapia_skin_graft" or
                FishRoe or Salve or Alcohol => NativeMedicineProduct.Wound,
            "blood_bag" or "blue_blood_bag" or "common_medical" or "restricted_medical" => NativeMedicineProduct.Procurement,
            "chem_scanner" or SurgeryToolset => NativeMedicineProduct.Diagnostic,
            Oxymore or Nomore or Naloxgone or Synaprest or Immunivax or Phagimycin or UnlicensedPhagimycin or
                "caffeine_pill" or "zerochew" or SmellingSalts => NativeMedicineProduct.Relief,
            "dream_dust" or "fanta_pill" or "nightmare_cap" or "nightmare_dust" or "zyanide_pill" => NativeMedicineProduct.Exposure,
            _ => NativeMedicineProduct.Unknown
        };

        internal static string MedicalName(string id) => id switch
        {
            Oxymore => "Oxymore Injector", Nomore => "Nomore Injector", Phagimycin => "Phagimycin Pill",
            Synaprest => "Synaprest Injector",
            Salve => "Nightingale's Salve", Alcohol => "Rubbing Alcohol", FishRoe => "Unfertilized graft roe", _ => "Medicines"
        };

        internal static bool UsesForearmAccess(string id) => id is Oxymore or Nomore or Synaprest;
        internal static string CareKey(string id) => CarePrefix + id;
        internal static string CareItem(string key) => key == CleanupKit ? "doctor_sterile_kit" : key != null && key.StartsWith(CarePrefix,StringComparison.Ordinal) &&
            Array.IndexOf(BedsideItems,key.Substring(CarePrefix.Length)) >= 0 ? key.Substring(CarePrefix.Length) : null;
    }

    public sealed partial class ClinicSession
    {
        private string _nativePainRelief;
        private double _nativePainAt = -1, _nativePainStartOxygen;
        private bool _nativeSalve, _nativePrep, _nativeRoe;
        private BodyPart _nativeSalveSite;

        private bool ExamReportsSurfaceInjury(BodyPart site)
        {
            var injury = VisibleInjury(site);
            return !PenetratingWound && (injury & (PartInjury.Burn | PartInjury.Bleeding)) != 0 && !HeavyBleeding(site) &&
                (injury & PartInjury.Dressed) == 0;
        }

        private bool InjurySupported()
        {
            if (_partInjuries!=null)
                for (int i=1;i<_partInjuries.Length;i++)
                    if ((VisibleInjury((BodyPart)i)&(PartInjury.Splinted|PartInjury.Reduced))!=0) return true;
            return false;
        }
        internal string NativeMedicineIssue(string id,BodyPart site)
        {
            if (IsTerminal || _silva != SilvaEncounter.None || _view.Stage == ClinicStage.AwaitingAdmission || !_hasPulse)
                return "This action is unavailable now.";
            if (PowerNeedsIsolation || HandsOccupied || _view.CprActive) return "Finish the current task first.";
            if (BodyExamAt < 0) return "Use Body exam to check all sites.";
            if (id == NativeMedicine.Salve || id == NativeMedicine.Alcohol || id == NativeMedicine.FishRoe)
            {
                if (!ExamReportsSurfaceInjury(site)) return "Use this only on an examined shallow wound.";
                if (id == NativeMedicine.Salve && (_nativeSalve || (VisibleInjury(site) & PartInjury.Burn) != 0))
                    return "This site needs a clean dressing.";
                if (id == NativeMedicine.Alcohol && (_nativePrep || (VisibleInjury(site) & PartInjury.Burn) != 0))
                    return "This site does not need cleaning with alcohol.";
                if (id == NativeMedicine.FishRoe)
                {
                    if (_licenseTier < 3) return "Grade III license required.";
                    if (_nativeRoe || !_minorWound || (VisibleInjury(site) & PartInjury.Burn) != 0)
                        return "Graft roe helps only with an examined scrape.";
                }
                return null;
            }
            if (_licenseTier < 2) return "Grade II license required.";
            if (id == NativeMedicine.Phagimycin)
            {
                return BurnReferral && !IsCriticalReferral && BurnExamined && BurnDressed && _packAt < 0 ? null :
                    "Use this only after confirming an eligible stable infection.";
            }
            if (!NativeMedicine.UsesForearmAccess(id)) return "This action is unavailable now.";
            bool recovery = id == NativeMedicine.Synaprest;
            if (recovery && _synaprestGiven) return "Synaprest already given.";
            if (recovery && _restOnly) return "The patient chose to rest without a shot.";
            if (recovery && (!DependenceFollowup || _licenseTier < 3 || !_nativeConsent || _synaprestGiven))
                return "Discuss the patient's recovery plan before using Synaprest.";
            if (!recovery && _nativePainRelief != null) return "The patient already had pain relief here.";
            if (site != BodyPart.RightForearm && site != BodyPart.LeftForearm) return "Choose a forearm access port.";
            if (SiteAbsent(site)) return MissingSiteIssue;
            string accessIssue = ForearmAccessIssue(site);
            if (recovery || accessIssue != null) return accessIssue;
            if (QuietPurchaseVisit)
            {
                if (_nativeHistoryAt < 0) return "Ask about symptoms before choosing pain relief.";
                if (id == NativeMedicine.Oxymore && CriticalCatalog.HasQuietPurchaseHistory(_seed))
                    return "They said the last injector left them drowsy. Choose another option.";
            }
            if (!(InjurySupported() || QuietPurchaseVisit || ChestWallVisit || _isolatedDislocation || StoryLimb && !StoryVascular && !ReliefArmRecheck ||
                (VisibleInjury(BodyPart.RightHand) & PartInjury.Fracture) != 0 ||
                (VisibleInjury(BodyPart.LeftThigh) & PartInjury.Fracture) != 0))
                return "Use this for assessed injury pain.";
            if (InjurySupported() || ChestWallVisit)
            {
                PatientPressure(out double pressure,out _,out _,out _);
                if (pressure<90 || !BreathingUnaided || _oxygen<90)
                    return "Wait for breathing and circulation to settle before pain relief.";
            }
            if (!MonitorReadable || !_view.OximeterConnected || _view.OxygenSaturation.Validity != MeasurementValidity.Reliable)
                return "Connect the ECG and finger probe for monitored pain relief.";
            return null;
        }

        internal bool GiveNativeMedicine(string id,BodyPart site,Func<string,DoseResult> administer)
        {
            string issue = NativeMedicineIssue(id,site);
            if (issue != null) return Reject(issue);
            var dose = administer == null ? DoseResult.Unavailable : administer(NativeMedicine.CareKey(id));
            RecordDose(NativeMedicine.CareKey(id),site,dose);
            if (dose == DoseResult.Unavailable) return Reject("No eligible stock is reserved.");
            if (dose == DoseResult.NoResponse) return Accept("This dose didn't help. Recheck the patient.");
            switch (id)
            {
                case NativeMedicine.Salve:
                    _nativeSalve = true;
                    _nativeSalveSite = site;
                    return Accept("Salve applied. Check the scrape again on the next body exam.");
                case NativeMedicine.Alcohol:
                    _nativePrep = true;
                    Emit(ClinicEventKind.SkinPrepared,"",site);
                    return Accept("The skin around the wound is clean. Choose a dressing.");
                case NativeMedicine.FishRoe:
                    _nativeRoe = true;
                    return Accept("The graft roe settled over the scrape. Cover it with a clean dressing.");
                case NativeMedicine.Phagimycin:
                    _packAt = _time;
                    BeginMedicalObservation();
                    return Accept("Phagimycin given. Watch how the patient responds.");
                case NativeMedicine.Synaprest:
                    _synaprestGiven = true;
                    _synaprestAt = _time;
                    return Accept("Synaprest given. Sit with them and recheck the shaking.");
                default:
                    _nativePainRelief = id;
                    _nativePainAt = _time;
                    _nativePainStartOxygen = _oxygen;
                    return Accept(id==NativeMedicine.Oxymore ?
                        "It hurts less. They look sleepy. Keep an eye on breathing." :
                        "They relax their grip. Moving still hurts a little.");
            }
        }

        private double OxymoreRespiratorySuppression
        {
            get
            {
                if (_nativePainRelief != NativeMedicine.Oxymore || _nativePainAt < 0 || _nativePainStartOxygen > 94) return 0;
                double elapsed = _time - _nativePainAt;
                return Math.Min(Clamp(elapsed / 9,0,1),Clamp((32-elapsed)/12,0,1));
            }
        }

        private void UpdateNativeMedicine()
        {
            AdvanceExtraMedicineEffects();
            if (_ventRunning || _view.AirwaySupported) return;
            double suppression = OxymoreRespiratorySuppression;
            if (suppression > 0) _oxygen = Math.Min(_oxygen,_nativePainStartOxygen - 7*suppression);
        }

        internal void RestoreNativeMedicine(Func<string,DoseResult> saved,BodyPart salveSite = BodyPart.None)
        {
            if (saved == null) return;
            if (_seed == GratePalmSeed && saved(NativeMedicine.CleanupKit) == DoseResult.Responded)
            {
                _toolsetCleanupComplete = true;
                _grateDebrisRemoved = ProcedureGesture.AllDebris;
            }
            _nativeSalveSite = (InjuryAt(salveSite) & PartInjury.Bleeding) != 0 ? salveSite : BodyPart.None;
            _nativeSalve = _nativeSalveSite != BodyPart.None || saved(NativeMedicine.SalveCareKey) == DoseResult.Responded;
            _nativePrep = saved(NativeMedicine.CareKey(NativeMedicine.Alcohol)) == DoseResult.Responded;
            _nativeRoe = saved(NativeMedicine.CareKey(NativeMedicine.FishRoe)) == DoseResult.Responded;
            _synaprestGiven = saved(NativeMedicine.CareKey(NativeMedicine.Synaprest)) == DoseResult.Responded;
            if (saved(NativeMedicine.CareKey(NativeMedicine.Oxymore)) == DoseResult.Responded) _nativePainRelief = NativeMedicine.Oxymore;
            else if (saved(NativeMedicine.CareKey(NativeMedicine.Nomore)) == DoseResult.Responded) _nativePainRelief = NativeMedicine.Nomore;
            if (BurnReferral && !IsCriticalReferral && _packAt < 0 &&
                saved(NativeMedicine.CareKey(NativeMedicine.Phagimycin)) == DoseResult.Responded)
            {
                _packAt = _time;
                BeginMedicalObservation();
            }
        }
    }
}
