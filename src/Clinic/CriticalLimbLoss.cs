namespace ProbablyStolenDoctor.Clinic
{
    internal enum LimbLoss { None, RightForearm, LeftLowerLeg }
    internal enum SegmentCustody { NotRecovered, SealedAtBedside, WithCrew, Unconfirmed }

    public sealed partial class ClinicSession
    {
        internal const string AmputationDiagnosis = "Traumatic limb loss";
        internal const string MissingSiteIssue = "That part of the limb is missing.";
        internal const string UseLeftArmIssue = "Use the uninjured left arm.";
        internal const string LimbPressureCue = "Recheck pressure after securing the dressings.";
        internal const string LimbBloodCue = "Pressure is still low. Give screened blood at an intact forearm.";
        private double _limbBloodLoss, _limbControlAt = -1;
        private SegmentCustody _segmentCustody;

        internal LimbLoss VisibleLimbLoss => _view.Stage == ClinicStage.AwaitingAdmission ? LimbLoss.None :
            _criticalIndex == CriticalCatalog.SpareStamp ? LimbLoss.RightForearm :
            _criticalIndex == CriticalCatalog.ServiceStepsBoot ? LimbLoss.LeftLowerLeg : LimbLoss.None;
        internal bool VisibleStumpDressed => VisibleLimbLoss != LimbLoss.None &&
            (VisibleInjury(_critical.Site) & PartInjury.Dressed) != 0;
        private bool MajorLimbLoss => CriticalCatalog.IsLimbLoss(_criticalIndex);
        private bool LegLoss => _criticalIndex == CriticalCatalog.ServiceStepsBoot;
        internal bool LimbDressingStockRequired { get; private set; }
        internal void RequireLimbDressingStock() { LimbDressingStockRequired = MajorLimbLoss || FingerReplantVisit || RevolutionCompanionVisit; }
        internal BodyPart PreferredFinger => VisibleLimbLoss == LimbLoss.RightForearm ? BodyPart.LeftHand : BodyPart.RightHand;
        internal BodyPart PreferredUpperArm => VisibleLimbLoss == LimbLoss.RightForearm ? BodyPart.LeftUpperArm : BodyPart.RightUpperArm;
        internal BodyPart PreferredAccess => VisibleLimbLoss == LimbLoss.RightForearm ? BodyPart.LeftForearm : BodyPart.RightForearm;
        internal BodyPart LimbBleedingSite => !MajorLimbLoss || DressingsRemaining == 0 ? BodyPart.None :
            (InjuryAt(_critical.Site) & PartInjury.Dressed) == 0 ? _critical.Site : BodyPart.LeftThigh;
        internal bool LimbCuffNeeded => MajorLimbLoss && DressingsRemaining == 0 &&
            (!RecentPressure || !_arterialConnected && _cuffMeasuredAt <= _limbControlAt);
        private BodyPart _cuffMeasurementSite = BodyPart.RightUpperArm, _pulseMeasurementSite = BodyPart.RightHand;

        internal bool SiteAbsent(BodyPart part) => VisibleLimbLoss == LimbLoss.RightForearm && part == BodyPart.RightHand ||
            VisibleLimbLoss == LimbLoss.LeftLowerLeg && part == BodyPart.LeftFoot;
        internal string ForearmAccessIssue(BodyPart part) =>
            VisibleLimbLoss == LimbLoss.RightForearm && part == BodyPart.RightForearm ? UseLeftArmIssue : null;

        internal string ClinicalSiteIssue(ClinicalAction action, BodyPart part)
        {
            if (part == BodyPart.None) return null;
            if (action != ClinicalAction.AttachOximeter && action != ClinicalAction.AssessPulse && action != ClinicalAction.MeasureCuff)
                return null;
            if (SiteAbsent(part)) return MissingSiteIssue;
            return VisibleLimbLoss == LimbLoss.RightForearm && part == BodyPart.RightUpperArm ? UseLeftArmIssue : null;
        }

        internal string LimbCustodyNote => !MajorLimbLoss ? "" : CustodyCaption(_segmentCustody);
        internal static string CustodyCaption(SegmentCustody state)
        {
            switch (state)
            {
                case SegmentCustody.NotRecovered: return "The porter says the detached segment hasn't been found.";
                case SegmentCustody.SealedAtBedside: return "The print-room crew brought a sealed tissue cassette.";
                case SegmentCustody.WithCrew: return "The sealed tissue cassette went with the Medbay crew.";
                default: return "Recovery of the detached segment is unconfirmed.";
            }
        }

        private void InitializeLimbLoss()
        {
            if (FingerReplantVisit) _segmentCustody = SegmentCustody.SealedAtBedside;
            if (!MajorLimbLoss) return;
            CareJournal.Name(_critical.Title);
            _limbBloodLoss = LegLoss ? .26 : .11;
            _segmentCustody = LegLoss ? SegmentCustody.NotRecovered :
                CriticalCatalog.SpareCassetteWithPatient(_seed) ? SegmentCustody.SealedAtBedside : SegmentCustody.Unconfirmed;
        }

        private void RecordLimbCustody()
        {
            if (!MajorLimbLoss && !FingerReplantVisit) return;
            CareJournal.Add(CareRecordKind.TissueCustody,_time,_critical.Site,value:(int)_segmentCustody);
        }

        private void HandOverTissueCassette()
        {
            if (_segmentCustody != SegmentCustody.SealedAtBedside || FingerReplantVisit && _fingerSeated) return;
            _segmentCustody = SegmentCustody.WithCrew;
            RecordLimbCustody();
        }

        private string LimbLossFinding(BodyPart site)
        {
            if (!MajorLimbLoss) return "";
            if (SiteAbsent(site)) return site == BodyPart.RightHand ? "Right hand absent below the stump." : "Left foot absent below the stump.";
            if (site == _critical.Site)
            {
                if ((InjuryAt(site) & PartInjury.Dressed) == 0) return _critical.Finding;
                return LegLoss ? "The dressing on the left lower leg is holding." : "The dressing on the right forearm is holding.";
            }
            return LegLoss && site == BodyPart.LeftThigh ?
                ((InjuryAt(site) & PartInjury.Dressed) == 0 ?
                    "A separate cut above the left knee is still bleeding." : "The separate cut above the left knee is covered.") : "";
        }

        private void AdvanceLimbLoss()
        {
            if (MajorLimbLoss && DressingsRemaining > 0)
                _limbBloodLoss = Clamp(_limbBloodLoss + Step * (LegLoss ? .008 : .005) * ExternalBleedRateMultiplier,0,1);
        }

        private void ApplyLimbPressure(ref double systolic, ref double diastolic)
        {
            double loss = _limbBloodLoss;
            double replacement = TransfusionProgress;
            systolic = 112 - 69 * loss + 29 * replacement;
            diastolic = 72 - 43 * loss + 18 * replacement;
        }

        private double LimbLossInsult => .54 * _limbBloodLoss * (1 - .65 * TransfusionProgress) +
            (DressingsRemaining > 0 ? .15 * ExternalBleedRateMultiplier : 0);

        internal bool LimbBloodAvailable => LegLoss && !_transfused && _bloodEnd <= 0 && _hasPulse;

        private string LimbBloodIssue()
        {
            if (_bloodEnd > 0) return BloodRunningCue;
            if (_transfused) return "Replacement blood is already recorded.";
            if (!_hasPulse) return "Reassess circulation before giving blood.";
            if (!RecentPressure) return BloodPressureCue;
            if (!LowPressureObserved) return "Pressure is not low. Recheck before giving blood.";
            return null;
        }

        private string LimbLossHandoverIssue()
        {
            if (LimbCuffNeeded) return LimbPressureCue;
            if (LegLoss && PressureFromObservation < 90 && !_transfused) return LimbBloodIssue() ?? LimbBloodCue;
            return "";
        }

        private double PressureFromObservation => _arterialConnected ? ArtSystolic : _view.Systolic.Value;
    }
}
