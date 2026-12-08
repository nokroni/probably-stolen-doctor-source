using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string ChestComplaintHistory = "My chest started hurting on the way here. Can you take a look?";
        internal const string ChestComplaintPracticeTitle = "Walk from the lift";
        internal const string RefluxDiagnosis = "Acid reflux (GERD)";
        internal const string EmbolismDiagnosis = "Suspected pulmonary embolism";
        internal const string ConfirmedEmbolismDiagnosis = "Pulmonary embolism (CT confirmed)";
        internal const string ChestPainUnclear = "Chest pain, cause unclear";
        private const double ChestComplaintObservation = 9;
        internal static readonly IReadOnlyList<string> ChestComplaintDiagnoses = ChestDifferential(EmbolismDiagnosis);
        private static readonly IReadOnlyList<string> PulmonaryConfirmedDiagnoses = ChestDifferential(ConfirmedEmbolismDiagnosis);
        private static IReadOnlyList<string> ChestDifferential(string pulmonary) => Array.AsReadOnly(new[]
        {
            ChestPainUnclear, RefluxDiagnosis, "Chest wall strain", "Coronary syndrome",
            "Myocardial infarction", pulmonary, "Asthma exacerbation", "Pneumonia"
        });

        private bool _chestComplaintHistoryTaken, _refluxRechecked;
        // Unused space between the kidney complaint band and the first trauma seed.
        private const int PulmonarySeedBase = 73400000;
        internal const string PulmonaryPracticeTitle = "After the long ride";
        internal const string PulmonaryArrival = "It hurts to breathe. The transfer crew left my scan with the chart.";
        internal static int NewPulmonaryEmbolismSeed(int draw) => PulmonarySeedBase+2*(int)((uint)draw%100000)+1;
        internal static bool IsPulmonaryTransferSeed(int seed) => seed>=PulmonarySeedBase && seed<PulmonarySeedBase+200000 && (seed&1)!=0;
        internal bool PulmonaryTransferVisit => EmbolismVisit && _licenseTier>=4 && IsPulmonaryTransferSeed(_seed);
        private int PulmonaryPresentation => ((_seed-PulmonarySeedBase)/2)%4;
        private bool _pulmonaryScanRead, _pulmonaryBleedingChecked, _pulmonaryRechecked, _pulmonaryShockRecorded;
        private double _pulmonaryHeparinAt=-1, _pulmonaryTeamAt=-1, _pulmonaryStockReferralAt=-1;
        private double _pulmonaryFailureAt=-1;
        private bool _pulmonaryFailureSeen;
        private double _pulmonaryAfStartedAt = -1;
        private bool _pulmonaryAfRelapsed;
        private uint PulmonaryRhythmDraw => AdmissionSample(_seed ^ 0x193bdad3);
        private bool PulmonaryAfRisk => PulmonaryPresentation is 1 or 2 &&
            DiseaseComplicationDraw(PulmonaryRhythmDraw,20);
        private bool PulmonaryAfActive => _pulmonaryAfStartedAt >= 0 && _rhythm == ElectricalRhythm.AF;
        private double PulmonaryHeartRate => PulmonaryAfActive ? _nextAfRate : 101 + 19 * PulmonaryStrain - 14 * PulmonaryRecovery;
        private const string PulmonaryAfOnset = "The rhythm has become fast and irregular.";
        private const string PulmonaryAfRelapse = "The fast irregular rhythm is back.";
        private string PulmonaryArrhythmiaAlert => PulmonaryAfActive && !PulmonaryFlowRestored && MonitorReadable ?
            (_pulmonaryAfRelapsed ? PulmonaryAfRelapse : PulmonaryAfOnset) : null;
        internal bool PulmonaryRightHeartFailure => _pulmonaryFailureAt>=0;
        internal bool PulmonaryCatheterTeamNeeded => PulmonaryEmbolismShock ||
            PulmonaryRightHeartFailure && _pulmonaryFailureSeen && !PulmonaryFlowRestored;
        internal string PulmonaryScanFinding => _pulmonaryScanRead ? PulmonaryRecordText((int)PulmonaryStep.Scan) : null;
        internal bool PulmonaryScanRead => _pulmonaryScanRead;
        internal bool CanReadPulmonaryScan => PulmonaryTransferVisit && _examAt >= 0 &&
            (_chestComplaintHistoryTaken || !PatientCanAnswerHistory);
        internal bool PulmonaryBleedingChecked => _pulmonaryBleedingChecked;
        internal bool PulmonaryBleeding => PulmonaryTransferVisit && PulmonaryPresentation==2;
        internal bool PulmonaryTeamRequested => _pulmonaryTeamAt>=0;
        internal bool PulmonaryFlowRestored => PulmonaryTeamRequested && _time>=_pulmonaryTeamAt+12;
        internal bool PulmonaryEmbolismShock => PulmonaryTransferVisit && _pulmonaryShockRecorded && !PulmonaryFlowRestored;
        private double PulmonaryRecovery => !PulmonaryFlowRestored ? 0 : Clamp((_time-_pulmonaryTeamAt-12)/10,0,1);
        private bool PulmonaryEvolvingRisk => PulmonaryPresentation==3 && DiseaseComplicationDraw(AdmissionSample(_seed),22);
        private double PulmonaryStrain => !PulmonaryTransferVisit ? 1 : (PulmonaryEmbolismShock ? 1.8 : .78)*(1-.85*PulmonaryRecovery);
        internal const string PulmonaryFailureExam = "Their neck veins stand out and the wrist pulse is weaker. Air still enters both lungs.";
        internal const string PulmonaryFailureEcho = "The right ventricle is enlarged and barely contracts.";
        internal const string PulmonaryFailureAfterFlow = "The clot is gone, but the right ventricle is still contracting weakly.";
        private string ReadPulmonaryEcho()
        {
            _pulmonaryFailureSeen |= PulmonaryRightHeartFailure;
            return PulmonaryEchoFinding;
        }
        internal string PulmonaryEchoFinding => PulmonaryRightHeartFailure ?
            (PulmonaryFlowRestored ? PulmonaryFailureAfterFlow : PulmonaryFailureEcho) : PulmonaryEmbolismShock ? "The right ventricle is dilated; the septum flattens toward the left." :
            PulmonaryFlowRestored ? "The right ventricle is less distended on this view." : "The right ventricle is mildly enlarged.";
        private enum PulmonaryStep { Scan, NoBleeding, Bleeding, Shock, Team, Restored, Reassessed, StockReferral, RightHeartFailure }
        internal static string PulmonaryRecordText(int value) => (PulmonaryStep)value switch
        {
            PulmonaryStep.Scan => "The transfer CT shows a filling defect in a pulmonary artery.",
            PulmonaryStep.NoBleeding => "The transfer notes report no active bleeding or recent major bleed.",
            PulmonaryStep.Bleeding => "The transfer notes report blood in the stool today. Withhold heparin and alert the pulmonary team.",
            PulmonaryStep.Shock => "Their pressure falls. They are clammy and still breathing fast.",
            PulmonaryStep.Team => "The pulmonary team is preparing catheter clot removal.",
            PulmonaryStep.Restored => "The pulmonary team removed the clot. Recheck circulation and breathing.",
            PulmonaryStep.StockReferral => "Heparin unavailable here. Medbay will take over anticoagulation.",
            PulmonaryStep.RightHeartFailure => "The patient's wrist pulse is getting weaker. Recheck their chest and circulation.",
            _ => "Breathing and circulation reassessed for monitored transfer."
        };
        private string RecordPulmonaryStep(PulmonaryStep phase)
        {
            CareJournal.Add(CareRecordKind.PulmonaryCare,_time,BodyPart.Chest,value:(int)phase);
            return PulmonaryRecordText((int)phase);
        }
        internal bool ReadPulmonaryTransferScan()
        {
            if (!CanReadPulmonaryScan || !MedicalHandsFree || _pulmonaryScanRead) return false;
            _pulmonaryScanRead=true;
            string result=RecordPulmonaryStep(PulmonaryStep.Scan);
            if (WorkingDiagnosis==EmbolismDiagnosis) SelectWorkingDiagnosis(ConfirmedEmbolismDiagnosis);
            return Accept(result,finding:true);
        }
        internal bool CheckPulmonaryBleedingHistory()
        {
            if (!_pulmonaryScanRead || !MedicalHandsFree || _pulmonaryBleedingChecked) return false;
            _pulmonaryBleedingChecked=true;
            return Accept(RecordPulmonaryStep(PulmonaryBleeding ? PulmonaryStep.Bleeding : PulmonaryStep.NoBleeding),finding:true);
        }
        private string PulmonaryHeparinIssue()
        {
            if (!_pulmonaryScanRead || WorkingDiagnosis!=ConfirmedEmbolismDiagnosis) return "Review the transfer CT and record the working diagnosis.";
            if (!_pulmonaryBleedingChecked) return "Check for active bleeding before heparin.";
            if (PulmonaryBleeding) return PulmonaryRecordText((int)PulmonaryStep.Bleeding);
            return _heparinGiven ? "Heparin recorded." : null;
        }
        internal bool PulmonaryStockReferralOffered => PulmonaryTransferVisit && _pulmonaryBleedingChecked &&
            !PulmonaryBleeding && WorkingDiagnosis==ConfirmedEmbolismDiagnosis && !_heparinGiven && _pulmonaryStockReferralAt<0;
        internal bool ReferPulmonaryStockShortage(bool heparinAvailable)
        {
            if (!MedicalHandsFree || !PulmonaryStockReferralOffered || heparinAvailable) return false;
            _pulmonaryStockReferralAt=_time;
            if (!TransferBooked) TryBookTransport();
            return Accept(RecordPulmonaryStep(PulmonaryStep.StockReferral));
        }
        internal bool RequestPulmonaryCatheterTeam()
        {
            if (!MedicalHandsFree || !_pulmonaryScanRead || WorkingDiagnosis!=ConfirmedEmbolismDiagnosis ||
                !PulmonaryCatheterTeamNeeded || !_pulmonaryBleedingChecked || PulmonaryTeamRequested) return false;
            _pulmonaryTeamAt=_time;
            return Accept(RecordPulmonaryStep(PulmonaryStep.Team));
        }
        private bool PulmonaryRecheckDue => PulmonaryTransferVisit && !_pulmonaryRechecked &&
            (_pulmonaryShockRecorded || PulmonaryRightHeartFailure ? PulmonaryRecovery>=1 : Math.Max(_pulmonaryHeparinAt,_pulmonaryStockReferralAt)>=0 &&
                _time>=Math.Max(_pulmonaryHeparinAt,_pulmonaryStockReferralAt)+10);
        private void AdvancePulmonaryPatient()
        {
            if (!PulmonaryRightHeartFailure && !_pulmonaryShockRecorded && _hasPulse && _rightHeartStrainMorphology &&
                PulmonaryPresentation is 0 or 3 && ChestComplaintTransferClue &&
                _time >= Math.Max(24,_examAt+5) && DiseaseComplicationDraw(AdmissionSample(_seed ^ 0x276bee29),8))
            {
                _pulmonaryFailureAt=_time;
                _pulmonaryRechecked=false;
                CriticalFeedback(RecordPulmonaryStep(PulmonaryStep.RightHeartFailure),finding:true);
            }
            if (!_pulmonaryShockRecorded && ((PulmonaryPresentation is 1 or 2) && _time>=8 ||
                PulmonaryEvolvingRisk && !_heparinGiven && _time>=40))
            {
                _pulmonaryShockRecorded=true;
                _pulmonaryRechecked=false;
                CriticalFeedback(RecordPulmonaryStep(PulmonaryStep.Shock),finding:true);
            }
            if (PulmonaryFlowRestored && _time-Step<_pulmonaryTeamAt+12)
                CriticalFeedback(RecordPulmonaryStep(PulmonaryStep.Restored),finding:true);
            AdvancePulmonaryArrhythmia();
            double target=PulmonaryEmbolismShock ? 83 : PulmonaryRightHeartFailure ? 87+7*PulmonaryRecovery : 92+5*PulmonaryRecovery;
            if (_view.AirwaySupported || _ventRunning) target+=3;
            _oxygen+=Step*(Math.Min(98,target)-_oxygen)/5;
        }

        private void AdvancePulmonaryArrhythmia()
        {
            if (!_hasPulse) return;
            if (_pulmonaryAfStartedAt < 0)
            {
                if (!PulmonaryEmbolismShock || !PulmonaryAfRisk || _time < 10 + (PulmonaryRhythmDraw >> 8) % 6) return;
                StartPulmonaryAf();
            }
            else if (!_pulmonaryAfRelapsed && PulmonaryEmbolismShock && _rhythm == ElectricalRhythm.Sinus &&
                _synchronizedAt > _pulmonaryAfStartedAt && _time - _synchronizedAt >= 9 + (PulmonaryRhythmDraw >> 16) % 6)
            {
                _pulmonaryAfRelapsed = true;
                StartPulmonaryAf();
            }

            if (!PulmonaryAfActive || _time < _nextAfInterval) return;
            uint beat = unchecked((uint)(_seed + 911 * ++_afBeat) * 2654435761u);
            _nextAfRate = 143 + (beat >> 23) % 29 - 49 * PulmonaryRecovery;
            _nextAfInterval = _time + 60 / _nextAfRate;
        }

        private void StartPulmonaryAf()
        {
            _pulmonaryAfStartedAt = _time;
            _rhythm = ElectricalRhythm.AF;
            _nextAfInterval = _time;
            _pulseMeasuredAt = -1;
            if (_view.PulseFinding != "Not assessed")
                _view.PulseFinding = "Earlier finding is stale - reassess circulation";
            ClearEpinephrineCirculationEvidence();
            ResetDefibrillator();
        }

        private void ApplyPulmonaryArrhythmiaPressure(ref double systolic,ref double diastolic)
        {
            if (!PulmonaryAfActive) return;
            double effect = Clamp((_time - _pulmonaryAfStartedAt) / 3,0,1) * (1 - .8 * PulmonaryRecovery);
            systolic -= 18 * effect;
            diastolic -= 11 * effect;
        }

        private string PulmonaryHandoverIssue()
        {
            if (!_pulmonaryScanRead || WorkingDiagnosis!=ConfirmedEmbolismDiagnosis) return "Review the transfer CT and record the working diagnosis.";
            if (PulmonaryEmbolismShock) return PulmonaryTeamRequested ? PulmonaryRecordText((int)PulmonaryStep.Team) :
                "Obstructive shock persists. Call the pulmonary catheter team.";
            if (!_pulmonaryBleedingChecked) return "Check for active bleeding before heparin.";
            if (PulmonaryRightHeartFailure && !PulmonaryFlowRestored)
            {
                if (!_pulmonaryFailureSeen) return PulmonaryRecordText((int)PulmonaryStep.RightHeartFailure);
                return PulmonaryTeamRequested ? PulmonaryRecordText((int)PulmonaryStep.Team) : "The right heart is failing. Call the pulmonary catheter team.";
            }
            if (!_heparinGiven && !PulmonaryBleeding && _pulmonaryStockReferralAt<0 && !PulmonaryFlowRestored)
                return "Anticoagulation has not been given.";
            if (PulmonaryRightHeartFailure && _oxygen < 84 && !BreathReachesPatient)
                return "Support breathing before monitored transfer.";
            if (!_pulmonaryRechecked) return "Recheck breathing and circulation before monitored transfer.";
            return !TransferBooked ? "Request monitored transfer to Medbay." : TransferSeconds>0 ? "The Medbay crew is on its way." : "";
        }
        internal bool ChestComplaintVisit => _medicalCase == MedicalCase.ChestDiscomfort;
        private bool EmbolismVisit => ChestComplaintVisit && !CardiovascularVisit && !EsophagealRuptureVisit && UrgentComplaintVisit;
        private bool RefluxSettled => _recoveryStarted >= 0 && _time - _recoveryStarted >= ChestComplaintObservation;
        private bool ChestComplaintTransferClue => EmbolismVisit && _examAt >= 0 &&
            (_chestComplaintHistoryTaken || _pulmonaryScanRead);
        private bool RefluxRestOffered => ChestComplaintVisit && !CardiovascularVisit && !UrgentComplaintVisit &&
            _examAt >= 0 && _chestComplaintHistoryTaken && _recoveryStarted < 0;
        private string ChestComplaintHistoryFinding => !_chestComplaintHistoryTaken ? "" :
            CardiovascularVisit ? CardiacHistory : EsophagealRuptureVisit ? EsophagealHistory :
            PulmonaryTransferVisit ? "I spent the whole shuttle ride in this leg brace. As I got off, I took a breath and felt a sharp pain." : EmbolismVisit ?
            "I've been stuck in a leg brace for days. The pain came on all at once and it's sharp when I breathe in." :
            "It burns after meals and when I lie down. There's a sour taste. Walking doesn't bring it on.";

        private string ChestComplaintFinding => _examAt < 0 ? "" :
            CardiovascularVisit ? CardiacExam : EsophagealRuptureVisit ? EsophagealExam :
            PulmonaryEmbolismShock && PulmonaryAfActive ? "Air enters both lungs. The pulse is fast, weak and uneven." :
            PulmonaryEmbolismShock ? "Their hands are cool and the radial pulse is faint. Air enters both lungs." :
            PulmonaryRightHeartFailure ? PulmonaryFailureExam :
            PulmonaryFlowRestored && _pulmonaryRechecked && PulmonaryAfActive ? "Breathing has eased. The pulse is stronger, but still irregular." :
            PulmonaryFlowRestored && _pulmonaryRechecked ? "Their breathing has eased and the radial pulse is stronger." :
            PulmonaryTransferVisit && _pulmonaryRechecked ? "Air enters both lungs. They are alert and their radial pulse is steady." : EmbolismVisit ?
            "They breathe quickly even at rest. Air moves on both sides, with no wheeze." :
            _refluxRechecked ? "The burning has eased while sitting. Breathing is still easy." :
            "Breathing is easy and even. Pressing the chest doesn't reproduce the burning.";

        private bool AskChestComplaintHistory()
        {
            if (!ChestComplaintVisit || !MedicalHandsFree || _view.CprActive) return false;
            RecordHistory(ref _chestComplaintHistoryTaken);
            return Accept(ChestComplaintHistoryFinding);
        }

        private void RecordChestComplaintExam()
        {
            if (_examAt < 0) _examAt = _time;
            else if (CardiovascularVisit) RecheckCardiovascular();
            else if (PulmonaryRecheckDue)
            {
                _pulmonaryRechecked=true;
                RecordPulmonaryStep(PulmonaryStep.Reassessed);
            }
            else if (!EmbolismVisit && RefluxSettled) _refluxRechecked = true;
            if (PulmonaryRightHeartFailure) _pulmonaryFailureSeen = true;
        }

        private bool OfferRefluxRest()
        {
            if (!MedicalHandsFree || _view.CprActive || !RefluxRestOffered) return false;
            BeginMedicalObservation();
            CareJournal.Add(CareRecordKind.Rest,_time);
            return Accept("They sit upright and let the burning settle.");
        }

        private string ChestComplaintDispositionIssue()
        {
            if (CardiovascularVisit) return CardiacDispositionIssue();
            if (EsophagealRuptureVisit) return EsophagealDispositionIssue();
            if (!_chestComplaintHistoryTaken && !_pulmonaryScanRead) return "Ask when the chest pain started.";
            if (_examAt < 0) return "Examine the chest.";
            if (PulmonaryTransferVisit) return PulmonaryHandoverIssue();
            if (EmbolismVisit)
            {
                if (!TransferBooked) return "Sudden pain on breathing with recent immobility. Call Medbay.";
                if (TransferSeconds > 0) return "The Medbay crew is on its way.";
                return WorkingDiagnosis is null or EmbolismDiagnosis or ChestPainUnclear
                    ? "" : "Record the sudden chest pain and fast breathing for Medbay.";
            }
            if (_recoveryStarted < 0) return "Let the patient rest upright.";
            if (!RefluxSettled) return "Observe the patient a little longer.";
            if (!_refluxRechecked) return "Recheck the chest before discharge.";
            return WorkingDiagnosis == null || WorkingDiagnosis == RefluxDiagnosis || WorkingDiagnosis == ChestPainUnclear ?
                "" : "Update the working diagnosis after reassessment.";
        }

        private void ScoreChestComplaintDisposition()
        {
            if (CardiovascularVisit) { ScoreCardiovascular(); return; }
            if (EmbolismVisit || EsophagealRuptureVisit)
            {
                int score = 70 + (int)Math.Round(25 * Clamp((85 - _medbayCalledAt) / 65,0,1));
                SetReviewedSatisfaction(score,SatisfactionReason.UrgentReferralMaximum,
                    score < 95 ? SatisfactionReason.TransferRequestDelayed : SatisfactionReason.None);
            }
            else SetReviewedSatisfaction(90,SatisfactionReason.FixedDischarge);
            _view.SettlementNote = EsophagealRuptureVisit ? "Medbay received the chest findings and is taking the patient for surgical review." :
                PulmonaryTransferVisit ? "Medbay received the pulmonary embolism record for monitored care." :
                EmbolismVisit ? "Medbay received the findings and is checking for a lung clot." :
                "The burning settled after observation. The patient went home with follow-up advice.";
        }
    }
}
