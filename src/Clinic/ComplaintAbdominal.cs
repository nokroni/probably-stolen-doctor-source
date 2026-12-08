using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string AbdominalHistory = "My stomach's been hurting since lunch. I couldn't finish the shift.";
        internal const string AbdominalPracticeTitle = "Galley shift";
        private const string StomachUpset = "Stomach upset", Gastroenteritis = "Gastroenteritis", Dehydration = "Dehydration";
        private const string SuspectedAppendicitis = "Suspected appendicitis", AbdominalPainUnclear = "Abdominal pain, cause unclear";
        internal const string SuspectedKidneyInfection = "Suspected kidney infection";
        internal const string LeftFlankCue = "Tender left flank. Ask about symptoms or call Medbay.";
        internal const string RightFlankCue = "Tender right flank. Ask about symptoms or call Medbay.";
        internal const string FlankHistoryCue = "Report the flank and urinary findings to Medbay.";
        internal const string LowerRightCue = "Pain low on the right. Call Medbay.";
        internal const string RepeatLowerRightCue = "The pain is still low on the right. Call Medbay.";
        internal const string RecordTenderSpotCue = "Record the tender spot for Medbay.";
        private const double AbdominalObservation = 9, DehydrationObservation = 18;

        internal static readonly IReadOnlyList<string> AbdominalDiagnoses = Array.AsReadOnly(new[]
        {
            StomachUpset, Gastroenteritis, Dehydration, SuspectedAppendicitis, SuspectedKidneyInfection, AbdominalPainUnclear
        });

        private bool _abdominalHistoryTaken, _abdominalRechecked;
        private double _kidneyFluidsAt = -1;
        internal bool AbdominalVisit => _medicalCase == MedicalCase.AbdominalPain;
        internal bool KidneyVisit => AbdominalVisit && IsKidneyComplaintSeed(_seed);
        private bool KidneyInfectionOnRight => ((uint)_seed >> 4 & 1) != 0;
        internal bool KidneyAntimicrobialOffered => KidneyVisit && _abdominalHistoryTaken && _examAt >= 0 && _packAt < 0;
        private bool AbdominalRecovered => _recoveryStarted >= 0 &&
            _time - _recoveryStarted >= (_routineComplicationStarted ? DehydrationObservation : AbdominalObservation);
        private double DehydrationRecovery => _recoveryStarted < 0 ? 0 :
            Clamp((_time - _recoveryStarted) / DehydrationObservation,0,1);
        internal bool AbdominalRestOffered => AbdominalVisit && !UrgentComplaintVisit && _examAt >= 0 && _recoveryStarted < 0;
        internal string AbdominalHistoryFinding => !_abdominalHistoryTaken ? "" : KidneyVisit ? KidneyHistoryFinding : UrgentComplaintVisit ?
            "It started near my belly button. Now it hurts down on the right, especially when I walk." :
            "The cramps come and go. I threw up twice, and I've had loose stools since lunch.";
        private string KidneyHistoryFinding => KidneyInfectionOnRight ?
            "I started shaking on shift. It burns when I pee, and my right side aches under the ribs. I can't keep water down." :
            "I started shaking on shift. It burns when I pee, and my left side aches under the ribs. I can't keep water down.";
        private string KidneyExamFinding => KidneyInfectionOnRight ?
            "Tender below the right ribs. The lower belly is soft." :
            "Tender below the left ribs. The lower belly is soft.";
        private string AbdominalFinding => _examAt < 0 ? "" : KidneyVisit ? KidneyExamFinding : UrgentComplaintVisit ?
            (_abdominalRechecked ? "The lower right side is still tender. They tense up when you press there." :
            "The pain is focused low on the right. Moving on the cot makes it worse.") :
            (_abdominalRechecked ? "The cramps have eased. Their belly is soft and they kept the water down." :
            _routineComplicationStarted && !AbdominalRecovered ? "Their mouth is dry, and they feel dizzy even lying down." :
            "Mild soreness across the belly. There is no single tender spot, and their mouth is dry.");
        internal string AbdominalScanFinding => KidneyVisit ?
            "No obvious obstruction on this view. The scan cannot confirm an infection." : UrgentComplaintVisit ?
            "The view of the lower right abdomen is limited. It doesn't explain the pain." :
            "No free fluid is visible on this view.";

        internal bool AskAbdominalHistory()
        {
            if (!AbdominalVisit || !MedicalHandsFree || _view.CprActive) return false;
            RecordHistory(ref _abdominalHistoryTaken);
            return Accept(AbdominalHistoryFinding);
        }

        private void RecordAbdominalExam()
        {
            if (_examAt < 0) _examAt = _time;
            else if (UrgentComplaintVisit ? _time - _examAt >= AbdominalObservation : AbdominalRecovered)
                _abdominalRechecked = true;
        }

        internal bool OfferAbdominalRest()
        {
            if (!MedicalHandsFree || _view.CprActive || !AbdominalRestOffered) return false;
            BeginMedicalObservation();
            CareJournal.Add(CareRecordKind.Rest,_time);
            return Accept("They take a few sips and rest on the cot.");
        }

        private double AbdominalHeartRate =>
            KidneyVisit ? 104 + .12 * _deathProgress - (_packAt >= 0 ? 6 : 0) :
            UrgentComplaintVisit ? 93 + Math.Min(10, _time / 12) : AbdominalRecovered ? 81 :
            _routineComplicationStarted ? 95 + 13 * (1 - DehydrationRecovery) : 95;

        private void AbdominalPressure(out double systolic, out double diastolic)
        {
            systolic = KidneyVisit ? 112 - .16 * _deathProgress : UrgentComplaintVisit ? 116 : AbdominalRecovered ? 115 : 108;
            diastolic = KidneyVisit ? 72 - .09 * _deathProgress : UrgentComplaintVisit ? 74 : AbdominalRecovered ? 73 : 69;
            if (_routineComplicationStarted)
            {
                systolic = 97 + 18 * DehydrationRecovery;
                diastolic = 61 + 12 * DehydrationRecovery;
            }
            if (!KidneyVisit) return;
            double fluid = MedicineBridgeEffect(_kidneyFluidsAt);
            systolic += 10 * fluid;
            diastolic += 6 * fluid;
        }

        private string AbdominalDispositionIssue()
        {
            if (_examAt < 0) return "Examine the abdomen.";
            if (UrgentComplaintVisit)
            {
                if (!TransferBooked)
                {
                    if (!KidneyVisit) return _abdominalRechecked ? RepeatLowerRightCue : LowerRightCue;
                    if (_abdominalHistoryTaken) return FlankHistoryCue;
                    return KidneyInfectionOnRight ? RightFlankCue : LeftFlankCue;
                }
                if (TransferSeconds > 0) return "The Medbay crew is on its way.";
                return WorkingDiagnosis == null || WorkingDiagnosis == AbdominalPainUnclear ||
                    WorkingDiagnosis == (KidneyVisit ? SuspectedKidneyInfection : SuspectedAppendicitis) ?
                    "" : RecordTenderSpotCue;
            }
            if (_recoveryStarted < 0) return "Offer water and let the patient rest.";
            if (!AbdominalRecovered) return "Observe the patient a little longer.";
            if (!_abdominalRechecked) return "Recheck the abdomen before discharge.";
            return WorkingDiagnosis == null || WorkingDiagnosis == StomachUpset || WorkingDiagnosis == Gastroenteritis || WorkingDiagnosis == Dehydration ?
                "" : "Use the repeat abdominal exam to update the working diagnosis.";
        }

        private void ScoreAbdominalDisposition()
        {
            double recognition = 25 * Clamp((80 - _examAt) / 60, 0, 1);
            double careTime = UrgentComplaintVisit ? _medbayCalledAt : _recoveryStarted;
            double care = 25 * Clamp((95 - careTime) / 65, 0, 1);
            int score = 50 + (int)Math.Round(recognition + care);
            SetReviewedSatisfaction(score,
                score < 100 && recognition < 25 ? SatisfactionReason.ExamDelayed : SatisfactionReason.None,
                score < 100 && care < 25 ? (UrgentComplaintVisit ? SatisfactionReason.TransferRequestDelayed :
                    SatisfactionReason.LocalCareDelayed) : SatisfactionReason.None);
            if (KidneyVisit)
                _view.SettlementNote = _packAt >= 0 ? "Medbay received the flank findings and the record of the first pack." :
                    _abdominalHistoryTaken ? "Medbay will check the suspected kidney infection and continue care." :
                    "Medbay received the exam findings about the tender flank.";
            else if (UrgentComplaintVisit)
                _view.SettlementNote = _abdominalRechecked ? "Medbay took over the workup for persistent abdominal pain." :
                    "Medbay took over the assessment of the lower-right abdominal pain.";
            else _view.SettlementNote = "The cramps eased and the patient could drink again. They went home.";
        }
    }
}
