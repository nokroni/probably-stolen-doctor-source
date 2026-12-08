using System;
using System.Collections.Generic;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        internal const string HeadacheHistory = "Doc, my head's pounding. I had to leave my shift.";
        internal const string HeadachePracticeTitle = "Interrupted shift";
        private const string RecurrentHeadache = "Recurrent headache";
        private const string HeadacheUnderAssessment = "Headache under assessment";
        internal static readonly IReadOnlyList<string> HeadacheDiagnoses = Array.AsReadOnly(new[]
        {
            HeadacheUnderAssessment, RecurrentHeadache, "Low blood sugar", "Suspected stroke", "Suspected intracranial bleeding"
        });

        private const double HeadacheObservationSeconds = 8;
        private const string HeadacheNormalExam = "Speech is clear. The smile is even and both arms hold steady.";
        private const string HeadacheFocalExam = "Their left arm drifts. They pause halfway through an answer.";
        private bool _headacheHistoryTaken, _headacheRechecked;
        private string _headacheFinding = "";

        internal string HeadacheHistoryFinding => !_headacheHistoryTaken ? "" : UrgentComplaintVisit ?
            "It hit all at once on the archive steps. By the next step it was already at its worst." :
            "It came on gradually as the shift wore on. I've had the same pain before. The lights make it worse.";
        internal string HeadacheFinding => _headacheFinding;
        internal bool HeadacheTransferClue => _headacheHistoryTaken || _headacheFinding == HeadacheFocalExam;
        internal bool HeadacheRestOffered => MedicalHandsFree && _medicalCase == MedicalCase.Headache &&
            !UrgentComplaintVisit && _headacheHistoryTaken && _examAt >= 0 && _recoveryStarted < 0;
        private bool HeadacheRestComplete => _recoveryStarted >= 0 && _time - _recoveryStarted >= HeadacheObservationSeconds;
        private bool HeadacheHasFocalClues => UrgentComplaintVisit && ((_seed & 2) != 0 || _deathProgress >= 55);
        internal double HeadacheInsult => UrgentComplaintVisit ? ((_seed & 2) != 0 ? .58 : .43) : 0;

        internal bool AskHeadacheHistory()
        {
            if (!MedicalHandsFree || _view.CprActive || _medicalCase != MedicalCase.Headache) return false;
            RecordHistory(ref _headacheHistoryTaken);
            return Accept(HeadacheHistoryFinding);
        }

        internal bool HeadacheExam()
        {
            if (!MedicalHandsFree || _view.CprActive || _medicalCase != MedicalCase.Headache) return false;
            FileMedicalSiteExam();
            return Accept(_headacheFinding);
        }

        private void RecordHeadacheExam()
        {
            if (_examAt < 0) _examAt = _time;
            if (HeadacheRestComplete)
            {
                _headacheRechecked = true;
                _headacheFinding = "Both arms hold steady. The patient says the pounding has eased.";
            }
            else
                _headacheFinding = HeadacheHasFocalClues ? HeadacheFocalExam : HeadacheNormalExam;
        }

        internal bool OfferHeadacheRest()
        {
            if (!HeadacheRestOffered || _view.CprActive) return false;
            BeginMedicalObservation();
            CareJournal.Add(CareRecordKind.Rest,_time);
            return Accept("The patient closes their eyes and settles on the cot.");
        }

        internal string HeadacheDispositionIssue()
        {
            if (UrgentComplaintVisit)
            {
                if (!HeadacheTransferClue)
                    return "Ask when the headache started.";
                if (!TransferBooked) return "Call the Medbay crew.";
                return TransferSeconds > 0 ? "The Medbay crew is on its way." : "";
            }

            if (!_headacheHistoryTaken) return "Ask when the headache started.";
            if (_examAt < 0) return "Check the patient's speech and movement.";
            if (_recoveryStarted < 0) return "Offer a quiet place to rest.";
            if (!HeadacheRestComplete) return "Observe the patient a little longer.";
            if (!_headacheRechecked) return "Recheck speech, movement and the headache.";
            if (WorkingDiagnosis != null && WorkingDiagnosis != RecurrentHeadache && WorkingDiagnosis != HeadacheUnderAssessment)
                return "Reconcile the working diagnosis with the repeat exam.";
            return "";
        }

        internal void ScoreHeadacheDisposition()
        {
            if (UrgentComplaintVisit)
            {
                double callScore = 25 * Clamp((85 - _medbayCalledAt) / 65, 0, 1);
                int score = 70 + (int)Math.Round(callScore);
                SetReviewedSatisfaction(score,SatisfactionReason.UrgentReferralMaximum,
                    score < 95 ? SatisfactionReason.TransferRequestDelayed : SatisfactionReason.None);
                _view.SettlementNote = _headacheHistoryTaken ?
                    "Medbay received the report of sudden severe headache." :
                    "Medbay received the speech and arm findings.";
                return;
            }
            SetReviewedSatisfaction(90,SatisfactionReason.FixedDischarge);
            _view.SettlementNote = "The headache eased after rest and reassessment.";
        }
    }
}
