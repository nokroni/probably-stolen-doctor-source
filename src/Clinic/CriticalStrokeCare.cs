using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private const double StrokeReviewSeconds = 5;
        private const double StrokeSupportSeconds = 16;
        private double _strokeReviewAt = -1, _strokeSupportAt = -1;

        internal bool StrokeWorkup => _medicalCase == MedicalCase.Stroke || _medicalCase == MedicalCase.LowGlucose ||
            CriticalHas(Care.Neuro);
        internal bool ShowStrokeWorkup => StrokeWorkup && (!SortingLine || SortingReview && SortingGripCompared);

        private bool EarlyIschemicStroke => _medicalCase == MedicalCase.Stroke ||
            CriticalHas(Care.Neuro) && !CriticalHas(Care.Late | Care.Air | Care.Glucose);

        private bool StrokeExamined => (IsCriticalReferral ? _criticalExam : _examAt) >= 0;
        private bool StrokeGlucoseChecked => !double.IsNaN(MeasuredGlucose) && MeasuredGlucose >= StableGlucose;
        private bool StrokeReviewComplete => _strokeReviewAt >= 0 && _time - _strokeReviewAt >= StrokeReviewSeconds;
        internal bool StrokeSupportRecorded => _strokeSupportAt >= 0;
        internal bool ShowStrokeBloodAccess => ShowStrokeWorkup && !SortingLine;
        private double StrokeSupportProgress => _strokeSupportAt < 0 ? 0 :
            Clamp((_time - _strokeSupportAt) / StrokeSupportSeconds,0,1);
        private double StrokeInsult => .43 * (1 - .7 * StrokeSupportProgress);
        private bool StrokeImproving => StrokeSupportProgress >= .65 && _organs.Brain >= .75;
        private const string StrokeImprovedFinding = "One arm still drifts, but the patient answers more clearly.";

        internal string StrokeReviewIssue => !ShowStrokeWorkup || !IsEquipmentEligible || !_hasPulse
            ? "Action is unavailable." : HandsOccupied || _view.CprActive
            ? "Your hands are busy. Finish the current task first." : !StrokeExamined
            ? "Check the patient's speech and movement." : !StrokeGlucoseChecked
            ? "Medbay needs a current glucose result outside the low range." : null;

        internal string StrokeReviewNote
        {
            get
            {
                if (_strokeReviewAt < 0) return "";
                if (!StrokeReviewComplete) return "Medbay is reviewing the station scan.";
                if (EarlyIschemicStroke) return "Medbay sees a recent blockage.";
                if (CriticalHas(Care.Late)) return "Onset is uncertain. Medbay will assess before treatment.";
                if (CriticalHas(Care.Air)) return "The scan may show bleeding. Send the patient to Medbay.";
                if (SortingLine) return "Medbay needs further imaging. Send the glucose and grip results with the patient.";
                return "Medbay sees no blockage on the scan.";
            }
        }

        internal bool RequestStrokeReview()
        {
            if (_strokeReviewAt >= 0) return false;
            string issue = StrokeReviewIssue;
            if (issue != null) return Reject(issue);

            // The dispatch stays booked while the specialist reviews the fictional station scan.
            if (IsCriticalReferral && !CrewBooked)
                TryCritical(CriticalAction.BookCrew,BodyPart.None,null,null,null);
            else if (IsMedicalReferral && !TransferBooked)
                TryBookTransport();
            _strokeReviewAt = _time;
            return Accept(StrokeReviewNote);
        }

        internal string StrokeBloodIssue()
        {
            if (StrokeSupportRecorded) return "Blue Blood has already been given.";
            if (_licenseTier < 3) return "Blue Blood requires a Grade III license.";
            if (!_hasPulse || _view.CprActive) return "Recheck the wrist and compare it with the rhythm.";
            if (!StrokeExamined) return "Check the patient's speech and movement.";
            if (!StrokeGlucoseChecked) return "Check glucose and rule out low blood sugar.";
            return EarlyIschemicStroke ? null : "These findings do not support Blue Blood.";
        }

        internal const string StrokeSupportNote = "Blue Blood recorded. Repeat the speech and arm exam.";

        private bool GiveStrokeSupport()
        {
            _strokeSupportAt = _time;
            return Accept(StrokeSupportNote);
        }

        private void RestoreStrokeSupport(Func<string,DoseResult> saved)
        {
            if (EarlyIschemicStroke && _strokeSupportAt < 0 && saved("blueblood") == DoseResult.Responded)
                _strokeSupportAt = _time;
        }

        private const string StrokeSupportSummary = "Medbay received the Blue Blood record and neurological findings.";
    }
}
