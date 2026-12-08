using System;

namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        // Free band between chest-wall and legacy critical encounters. The low
        // bit distinguishes presentations with the same complaint and origin.
        private const int ComplaintSeedBase = 5700000;
        private const int ComplaintFamilySize = 150000;
        private const int ExpandedComplaintSeedBase = 73000000;
        private const int ExpandedComplaintFamilySize = 200000;

        internal static int NewComplaintSeed(int seed, MedicalCase complaint, bool urgent)
        {
            if (complaint == MedicalCase.ChestDiscomfort)
                return ExpandedComplaintSeedBase + 2 * (int)((uint)seed % (ExpandedComplaintFamilySize / 2)) + (urgent ? 1 : 0);
            int family = complaint == MedicalCase.AbdominalPain ? 0 : complaint == MedicalCase.Headache ? 1 :
                throw new ArgumentOutOfRangeException(nameof(complaint));
            int roll = (int)((uint)seed % (ComplaintFamilySize / 2));
            return ComplaintSeedBase + family * ComplaintFamilySize + 2 * roll + (urgent ? 1 : 0);
        }

        private static MedicalCase ComplaintForSeed(int seed)
        {
            if (IsPulmonaryTransferSeed(seed) || IsEsophagealRuptureSeed(seed) || CardiovascularIndex(seed)>=0) return MedicalCase.ChestDiscomfort;
            if (seed >= ExpandedComplaintSeedBase && seed < ExpandedComplaintSeedBase + ExpandedComplaintFamilySize)
                return MedicalCase.ChestDiscomfort;
            if (IsKidneyComplaintSeed(seed)) return MedicalCase.AbdominalPain;
            if (seed < ComplaintSeedBase || seed >= ComplaintSeedBase + 2 * ComplaintFamilySize) return MedicalCase.None;
            return seed < ComplaintSeedBase + ComplaintFamilySize ? MedicalCase.AbdominalPain : MedicalCase.Headache;
        }

        internal static bool IsComplaintSeed(int seed) => ComplaintForSeed(seed) != MedicalCase.None;
        internal static bool IsUrgentComplaintSeed(int seed) => CardiovascularIndex(seed)>=0 ? CardiovascularIndex(seed)>=2 :
            IsKidneyComplaintSeed(seed) || IsEsophagealRuptureSeed(seed) || IsComplaintSeed(seed) && (seed & 1) != 0;
        internal bool IsComplaintVisit => _medicalCase == MedicalCase.AbdominalPain ||
            _medicalCase == MedicalCase.Headache || ChestComplaintVisit;
        internal bool UrgentComplaintVisit => IsUrgentComplaintSeed(_seed);
        internal bool ComplaintMayTransfer => CardiovascularVisit ? CardiacObservationsReady : EsophagealRuptureVisit ? EsophagealSurgicalReferralReady :
            UrgentComplaintVisit && (_medicalCase == MedicalCase.AbdominalPain ? _examAt >= 0 :
            ChestComplaintVisit ? ChestComplaintTransferClue : HeadacheTransferClue);
        internal bool ComplaintDispositionKnown => ComplaintMayTransfer || ComplaintRestOffered || _recoveryStarted >= 0;
        internal BodyPart ComplaintSite => _medicalCase == MedicalCase.AbdominalPain ? BodyPart.Abdomen : ChestComplaintVisit ? BodyPart.Chest : BodyPart.Head;
        internal string ComplaintHistoryFinding => _medicalCase == MedicalCase.AbdominalPain ? AbdominalHistoryFinding :
            ChestComplaintVisit ? ChestComplaintHistoryFinding : HeadacheHistoryFinding;
        internal bool ComplaintRestOffered => _medicalCase == MedicalCase.AbdominalPain ? AbdominalRestOffered :
            ChestComplaintVisit ? RefluxRestOffered : HeadacheRestOffered;

        internal bool AskComplaintHistory() => IsComplaintVisit &&
            (_medicalCase == MedicalCase.AbdominalPain ? AskAbdominalHistory() :
            ChestComplaintVisit ? AskChestComplaintHistory() : AskHeadacheHistory());

        internal bool OfferComplaintRest() => IsComplaintVisit &&
            (_medicalCase == MedicalCase.AbdominalPain ? OfferAbdominalRest() :
            ChestComplaintVisit ? OfferRefluxRest() : OfferHeadacheRest());

        internal static int NewKidneyComplaintSeed(int seed) =>
            ExpandedComplaintSeedBase + ExpandedComplaintFamilySize + (int)((uint)seed % ExpandedComplaintFamilySize);

        private static bool IsKidneyComplaintSeed(int seed) =>
            seed >= ExpandedComplaintSeedBase + ExpandedComplaintFamilySize && seed < ExpandedComplaintSeedBase + 2 * ExpandedComplaintFamilySize;
    }
}
