namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        private readonly string _localCareReason;
        private double _coronaryObservationAt = -1;
        internal string TransferContext => _localCareReason;
        private bool UsesLocalTransferObservation => RedTagVisit || OneNameMissingVisit || OneRideVisit;
        private bool NeedsLocalCoronaryObservation => CoronaryCase && _localCareReason != null;
        private bool CoronaryAssessmentCurrent => _coronaryObservationAt >= 0 &&
            _coronaryObservationAt >= _rideFlareAt && _coronaryObservationAt >= _coronaryPulseRestored;
        private double CoronaryObservationProgress => _hasPulse && CoronaryAssessmentCurrent ?
            Clamp((_time - _coronaryObservationAt)/6,0,1) : 0;
        private bool CoronarySettled => CoronaryObservationProgress >= 1;
        private bool CoronaryCareBeforeTransfer => CoronarySettled || _heparinGiven || _coronaryBlueBloodAt >= 0 ||
            CoronaryReperfused || _coronaryPulseRestored >= 0;
        private string CoronaryObservationCue => CoronaryAssessmentCurrent ?
            "Observe the patient a little longer." : "Reassess the chest before transfer.";

        internal static string LocalCareReason(int seed,int licenseTier) => LocalCareReason(seed, licenseTier, false);

        internal static string CounterLocalCareReason(int seed,int licenseTier) =>
            seed == CourierWoundSeed ? null : LocalCareReason(seed, licenseTier, true);

        internal static bool CounterHasTimeToTalk(int seed,int tier) =>
            CriticalCatalog.IndexForSeed(seed) < 0 && !IsUrgentComplaintSeed(seed) &&
            StandardAdmissionAcuity(tier, AdmissionSample(OriginalReferralSeed(seed))) < CaseAcuity.VeryHard;

        private static string LocalCareReason(int seed, int licenseTier, bool atCounter)
        {
            int index = CriticalCatalog.IndexForSeed(seed);
            int original = OriginalReferralSeed(seed);
            uint draw = AdmissionSample(original);
            if (CriticalCatalog.IsChase(index)) return null; // CHASE already has its own reason in the interview.
            if (!atCounter && index >= 0)
            {
                if (CriticalCatalog.Acuity(index,CriticalCatalog.Variant(seed,index),licenseTier,draw) < CaseAcuity.Hard)
                    return null;
            }
            else if (!atCounter)
            {
                CaseAcuity acuity = StandardAdmissionAcuity(licenseTier,draw);
                if (MedicalCaseForSeed(seed) != MedicalCase.None || seed >= 92 && seed <= GratePalmSeed ||
                    acuity < CaseAcuity.Hard) return null;
                InjuryPattern pattern = ReferralInjuries(original,BurdenFor(acuity,draw),seed >= 0);
                if (pattern != InjuryPattern.LeftShoulder && pattern != InjuryPattern.RightShoulder && DistalSite(pattern) != BodyPart.None)
                    return null;
            }

            if (CriticalCatalog.IsEastFreight(index)) return "Freight dispatch has shut the lift. They said to bring the patient here until the service crew gets through.";
            if (CriticalCatalog.IsWardLift(index)) return "The stretcher lift just lost power. Can we use your bed? The ward crew will have to come by the service stairs.";
            switch (index)
            {
                case CriticalCatalog.GateCrossfire:
                    return "They’re checking IDs at Medbay. If the patrol sees us, we’re done. Please stop the bleeding here first.";
                case CriticalCatalog.NightDialysis:
                    return "The filtration ward sent us away. Dispatch knows we’re here. Please do what you can while we wait.";
                case CriticalCatalog.RedTag:
                    return "Intake told me they still don’t have a free stretcher. Can you start here? I’ll leave the radio on.";
                case CriticalCatalog.SecondWorkOrder:
                    return "The freight lift's stopped. They're still clearing the track. Can you patch her up here, Doc? I'll tell the Medbay crew where to meet us.";
                case CriticalCatalog.OneNameMissing:
                    return "They’ve sealed the stairs from the alarm deck. The clean crew can meet us here once he can travel.";
                case CriticalCatalog.OneRideApproved:
                    return "The building sent a driver. There’s no medic in that car. I’d feel better if you checked me over and got me settled here first.";
                case CriticalCatalog.SpareStamp:
                case CriticalCatalog.GloveLeftBehind:
                    return "Dispatch said this is the nearest place that can stop the bleeding. Can you see me now?";
                case CriticalCatalog.ServiceStepsBoot:
                    return "They won’t get a stretcher down those steps in time. This was the closest door with a doctor behind it.";
            }
            if (atCounter && draw % 3 != 0) return null;
            if (IsSelfPresenting(seed)) return "Dispatch told me to come here first. They’ll send someone once you know what I need for the ride.";
            return ((atCounter ? draw / 3 : draw) % 3) switch
            {
                0 => "Dispatch says the only crew is tied up at the docks. This is the closest clinic with a bed.",
                1 => "They can send a crew once they know what to bring. Can you get started while I call them back?",
                _ => "The ward wants us to get them seen here. If they need to go upstairs, the crew can pick them up at your door."
            };
        }

        private string LocalCareBeforeTransferIssue()
        {
            if (!UsesLocalTransferObservation) return "";
            if (!_hasPulse) return "Restore circulation before transport.";
            if (_view.CprActive) return "Stop CPR";
            if (HandsOccupied) return "Your hands are busy. Finish the current task first.";
            if (RedTagVisit) return RedTagLocalCareIssue();
            if (OneNameMissingVisit) return OneNameLocalCareIssue();
            return OneRideLocalCareIssue();
        }
    }
}
