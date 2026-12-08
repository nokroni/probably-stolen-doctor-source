using System;

namespace ProbablyStolenDoctor.Clinic
{
    internal enum RevolutionWardReport { Unverified, Pending, Recovered }

    public sealed partial class ClinicSession
    {
        internal const string RevolutionCompanionDiagnosis = "Left thigh hemorrhage";
        internal const string RevolutionPressureCue = "Take a fresh pressure after treating the left thigh.";
        private double _revolutionBloodLoss = .18, _revolutionThighDressedAt = -1, _revolutionBloodCompleteAt = -1;

        internal bool RevolutionCompanionVisit => _criticalIndex == CriticalCatalog.RevolutionCompanion;
        internal bool RevolutionBloodAvailable => RevolutionCompanionVisit && !_transfused && _bloodEnd <= 0;
        internal bool RevolutionCompanionNeedsPressure => RevolutionCompanionVisit && _criticalExam >= 0 &&
            (!RecentPressure || DressingsRemaining == 0 && !RevolutionPressureAfterTreatment);
        private bool RevolutionPressureAfterTreatment => _arterialConnected || _cuffMeasuredAt >
            Math.Max(_revolutionThighDressedAt,_revolutionBloodCompleteAt);

        internal RevolutionWardReport RevolutionTransferReport =>
            !RevolutionCompanionVisit || Disposition != VisitDisposition.Transfer ? RevolutionWardReport.Unverified :
            DressingsRemaining == 0 && RecentPressure && RevolutionPressureAfterTreatment &&
                (_arterialConnected ? ArtSystolic : _view.Systolic.Value) >= 96 && _oxygen >= 88 ?
                RevolutionWardReport.Recovered : RevolutionWardReport.Pending;

        private void PrepareRevolutionCompanion()
        {
            if (!RevolutionCompanionVisit) return;
            CareJournal.Name(CriticalCatalog.RevolutionCompanionTitle);
            _partInjuries = new PartInjury[(int)BodyPart.LeftFoot + 1];
            DressingsRemaining = 0;
            AddInjury(BodyPart.LeftThigh,PartInjury.Bleeding);
        }

        private string RevolutionCompanionFinding(BodyPart site)
        {
            if (!RevolutionCompanionVisit || _criticalExam < 0) return "";
            if (site == BodyPart.LeftThigh)
                return DressingsRemaining > 0 ? _critical.Finding : "The left thigh dressing is holding. Check pressure again.";
            if (site == BodyPart.RightHand || site == BodyPart.LeftHand)
            {
                RevolutionPressure(out double systolic,out _);
                if (systolic < 92) return "The fingers feel cool.";
            }
            return "";
        }

        private void AdvanceRevolutionCompanion()
        {
            if (!RevolutionCompanionVisit) return;
            if (DressingsRemaining > 0)
                _revolutionBloodLoss = Clamp(_revolutionBloodLoss + Step * .005 * ExternalBleedRateMultiplier,0,1);
        }

        private void RevolutionPressure(out double s,out double d)
        {
            double loss = Math.Max(0,_revolutionBloodLoss - .31*TransfusionProgress);
            s = 112 - 72*loss;
            d = 74 - 44*loss;
        }

        private double RevolutionCompanionInsult =>
            .47 * Math.Max(0,_revolutionBloodLoss - .31*TransfusionProgress) +
            (DressingsRemaining > 0 ? .18*ExternalBleedRateMultiplier : 0);

        private string RevolutionBloodIssue()
        {
            if (_bloodEnd > 0) return BloodRunningCue;
            if (_transfused) return "Replacement blood is already recorded.";
            if (!_hasPulse) return "Reassess circulation before giving blood.";
            if (_criticalExam < 0) return "Examine the bleeding left thigh.";
            if (!RecentPressure) return BloodPressureCue;
            return LowPressureObserved ? null : "Pressure is not low. Recheck before giving blood.";
        }

        private string RevolutionCompanionCauseIssue()
        {
            if (_criticalExam < 0) return "Examine the bleeding left thigh.";
            if (WorkingDiagnosis is not (null or RevolutionCompanionDiagnosis or "External wound"))
                return "Update the diagnosis using the left thigh findings.";
            if (DressingsRemaining > 0) return "Control bleeding at the left thigh.";
            if (!_hasPulse) return "Recheck the wrist and compare it with the rhythm.";
            if (!CriticalSupported || _oxygen < 80) return "Support breathing and recheck the patient.";
            if (RevolutionCompanionNeedsPressure) return RevolutionPressureCue;
            if (_bloodEnd > 0) return BloodRunningCue;
            return "";
        }
    }
}
