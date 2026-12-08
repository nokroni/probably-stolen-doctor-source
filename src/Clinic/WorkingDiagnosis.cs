using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private static readonly IReadOnlyList<string> HeartDiagnoses = Array.AsReadOnly(new[]
        {
            "Cardiac arrest", "Coronary syndrome", "Myocardial infarction", "Chest wall strain", "Rapid arrhythmia", "Slow arrhythmia", "Electrical injury"
        });
        private static readonly IReadOnlyList<string> NeuroDiagnoses = Array.AsReadOnly(new[]
        {
            "Dehydration", "Low blood sugar", "Suspected stroke", "Drug reaction"
        });
        private static readonly IReadOnlyList<string> TraumaDiagnoses = Array.AsReadOnly(new[]
        {
            "Dislocated joint", "External wound", "Fracture", "Internal injury", "Wound aftercare"
        });
        private static readonly IReadOnlyList<string> AbdominalTraumaDiagnoses = Array.AsReadOnly(new[]
        {
            "External wound", "Internal injury", PenetratingAbdominalDiagnosis
        });
        private static readonly IReadOnlyList<string> CartTraumaDiagnoses = Array.AsReadOnly(new[]
        {
            CartTraumaDiagnosis, "Internal injury", "Fracture", "External wound"
        });
        private static readonly IReadOnlyList<string> LimbLossDiagnoses = Array.AsReadOnly(new[]
        {
            AmputationDiagnosis, "External wound", "Fracture"
        });
        private static readonly IReadOnlyList<string> FingerDiagnoses = Array.AsReadOnly(new[]
        {
            FingerDiagnosis, "External wound", "Fracture"
        });
        private static readonly IReadOnlyList<string> RevolutionCompanionDiagnoses = Array.AsReadOnly(new[]
        {
            RevolutionCompanionDiagnosis, "External wound", "Internal injury"
        });
        private static readonly IReadOnlyList<string> PleuralDiagnoses = Array.AsReadOnly(new[]
        {
            "Chest wall injury", PleuralAirDiagnosis, PleuralBloodDiagnosis
        });
        private static readonly IReadOnlyList<string> WorkOrderDiagnoses = Array.AsReadOnly(new[]
        {
            WorkOrderAirDiagnosis, WorkOrderBloodDiagnosis, WorkOrderUndetermined
        });
        private static readonly IReadOnlyList<string> BreathingDiagnoses = Array.AsReadOnly(new[]
        {
            "Breathing failure", "Cardiac arrest", "Drug reaction", "Inhalation injury", "Allergic reaction", "Asthma exacerbation", "Pneumonia"
        });
        private static readonly IReadOnlyList<string> MildBreathingDiagnoses = Array.AsReadOnly(new[]
        {
            "Respiratory illness", "Inhalation injury", "Allergic reaction", "Asthma exacerbation", "Pneumonia"
        });
        internal const string OpioidOverdoseDiagnosis = "Suspected opioid overdose";
        private static readonly IReadOnlyList<string> OpioidExposureDiagnoses = Array.AsReadOnly(new[]
        {
            "Breathing failure", "Drug reaction", OpioidOverdoseDiagnosis, "Inhalation injury"
        });
        private static readonly IReadOnlyList<string> InfectionDiagnoses = Array.AsReadOnly(new[]
        {
            "Burn", "Localized infection", "Systemic infection", "Breathing failure", "Implant complication", "Pneumonia"
        });
        private static readonly IReadOnlyList<string> ExposureDiagnoses = Array.AsReadOnly(new[]
        {
            "Cold exposure", "Heat illness", "Radiation exposure", "Dehydration", "Internal injury"
        });
        private static readonly IReadOnlyList<string> MetabolicDiagnoses = Array.AsReadOnly(new[]
        {
            "Electrolyte imbalance", "Dehydration", "Low blood sugar", "Cardiac arrest"
        });
        private static readonly IReadOnlyList<string> WardDiagnoses = Array.AsReadOnly(new[]
        {
            "Breathing failure", "Probe fault", "Implant complication", "Wound aftercare"
        });
        private static readonly IReadOnlyList<string> ElectiveDiagnoses = Array.AsReadOnly(new[]
        {
            "Healed scar", "Localized infection", "External wound"
        });

        internal bool NeedsWorkingDiagnosis { get { return !Manikin && !_recoveryMonitor && _silva != SilvaEncounter.Farewell; } }
        internal string WorkingDiagnosis { get; private set; }

        // The handover reasons name when an initial or revised diagnosis is due.
        internal bool ChartDiagnosisPending => ChartActionsAvailable && !_view.CprActive && NeedsWorkingDiagnosis && IsChartDiagnosisCue(_view.HandoverReason);

        internal bool IsChartDiagnosisCue(string reason) => reason is
            "Update the working diagnosis after reassessment." or "Reconcile the working diagnosis with the repeat exam." or
            "Use the repeat abdominal exam to update the working diagnosis." or RecordTenderSpotCue or
            "Record the sudden chest pain and fast breathing for Medbay." or "Record the chest pain as a provisional diagnosis." or
            "Record myocardial infarction on the chart." or "Record a coronary diagnosis first." or
            "Compare the right hand and speech findings with the working diagnosis." or
            "Review the breathing and cough findings before choosing a diagnosis." or
            "Compare the packet label and slow breathing with the working diagnosis." or
            "Compare the chest scan with the chest and thigh diagnosis." or "Update the diagnosis using the left thigh findings." or
            SortingStrokeDiagnosisCue or SortingGlucoseDiagnosisCue or BreakerDiagnosisCue or PleuralDiagnosisIssue or
            StimulantDiagnosisCue or WorkOrderDiagnosisCue or "Select a working diagnosis for handover." or
            IschemicDiagnosisTooBroadCue or IschemicDiagnosisMismatchCue or
            "Record the measured rhythm on the chart." or "Record a working diagnosis for monitored transfer." ||
            reason == DetailedTraumaDiagnosisCue ||
            reason == "Review the transfer CT and record the working diagnosis." && PulmonaryScanRead;
        internal IReadOnlyList<string> WorkingDiagnoses
        {
            get
            {
                if (!NeedsWorkingDiagnosis) return Array.Empty<string>();
                if (DreamDustDeterioration && DreamDustFindingsRecorded) return DreamDustDiagnoses;
                if (_medicalCase == MedicalCase.AbdominalPain) return AbdominalDiagnoses;
                if (_medicalCase == MedicalCase.Headache) return HeadacheDiagnoses;
                if (CardiovascularVisit) return CardiovascularDiagnoses;
                if (EsophagealRuptureVisit) return EsophagealDiagnoses;
                if (PulmonaryScanRead) return PulmonaryConfirmedDiagnoses;
                if (ChestComplaintVisit || IsCoronaryReferral || ChestWallVisit) return ChestComplaintDiagnoses;
                if (SickLowerVisit) return MildBreathingDiagnoses;
                if (NativeGlucoseWorkup && _glucoseReferred) return NativeGlucoseReferralDiagnoses;
                if (IsNativeMedicineChart) return FirstAidFainting ? FaintingDiagnoses :
                    QuietPurchaseVisit ? ShoulderDiagnoses : NativeExposureDiagnoses;
                if (IsElective) return ElectiveDiagnoses;
                if (WardLift) return WardDiagnoses;
                if (RedTagVisit) return InfectionDiagnoses;
                if (SecondWorkOrderVisit) return WorkOrderDiagnoses;
                if (ChestTrauma) return PleuralDiagnoses;
                if (RodTrauma) return AbdominalTraumaDiagnoses;
                if (CartTrauma) return CartTraumaDiagnoses;
                if (MajorLimbLoss) return LimbLossDiagnoses;
                if (FingerReplantVisit) return FingerDiagnoses;
                if (RevolutionCompanionVisit) return RevolutionCompanionDiagnoses;
                if (LaundryVisit) return LaundryDiagnoses;
                if (PatrolVisit) return PatrolDiagnoses;
                if (FentanylVisit) return OpioidExposureDiagnoses;
                if (_medicalCase == MedicalCase.Stroke || _medicalCase == MedicalCase.LowGlucose ||
                    (_story == StoryVisit.Serpico && !IsMedicalReferral) || CriticalHas(Care.Glucose | Care.Neuro)) return NeuroDiagnoses;
                if (StoryLimb || _distalSite != BodyPart.None || _freightInjury || Ramp || DetailedTrauma ||
                    CriticalHas(Care.Wound | Care.Blood | Care.ChestRepair) && !EastLock) return TraumaDiagnoses;
                if (_medicalCase == MedicalCase.Infection || CriticalHas(Care.Infect)) return InfectionDiagnoses;
                if (CriticalHas(Care.Heat | Care.Cold | Care.Radiation)) return ExposureDiagnoses;
                if (CriticalHas(Care.Salts | Care.Flow)) return MetabolicDiagnoses;
                if (ScavengerVisit || CriticalHas(Care.Air | Care.Vent | Care.Bronch | Care.Allergy) || _initialHypoxicCause && !IsCriticalReferral && !IsMedicalReferral)
                    return BreathingDiagnoses;
                return HeartDiagnoses;
            }
        }

        internal bool SelectWorkingDiagnosis(string diagnosis)
        {
            if (_view.Stage == ClinicStage.AwaitingAdmission || IsTerminal || !NeedsWorkingDiagnosis) return false;
            foreach (string choice in WorkingDiagnoses)
            {
                if (choice != diagnosis) continue;
                if (WorkingDiagnosis != choice)
                {
                    WorkingDiagnosis = choice;
                    // Save the untranslated choice so changes in menu order or locale cannot change the record.
                    CareJournal.Add(CareRecordKind.WorkingDiagnosis,_time,diagnosis:choice);
                }
                RefreshView();
                return true;
            }
            return false;
        }
    }
}
