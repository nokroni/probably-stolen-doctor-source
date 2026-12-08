using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string RevolutionOffers = "clinic.revolution.eligible-offers";
        private const string LastRevolutionOffer = "clinic.revolution.last-offer";
        private const string LastRevolutionWasCompanion = "clinic.revolution.last-was-companion";

        private bool EligibleRevolutionOffer => !FirstClinicShift && !dispatchVisit && !lateVisit &&
            DoctorNightDesk.BookedCommunityReferral(visitDay) == 0 && DoctorKit.LicenseOnDisplay &&
            !StoreReputation.IsPerkUnlocked("REV_BLACKLISTED") && DoctorRack.ReadyForReferral(ClinicSession.RevolutionWoundSeed,referralTier);

        private int RevolutionCandidate(int ordinarySeed)
        {
            if (!EligibleRevolutionOffer) return ordinarySeed;
            int offers=ModHelper.GetModDataInt(DoctorMod.ModId,RevolutionOffers,0);
            int last=ModHelper.GetModDataInt(DoctorMod.ModId,LastRevolutionOffer,0);
            bool due = last==0 ? offers>=5 : offers-last>=4;
            if (!due) return ordinarySeed;
            if (last > 0 && referralTier >= 3 && !ModHelper.GetModDataBool(DoctorMod.ModId,LastRevolutionWasCompanion,false))
            {
                int companion = CriticalCatalog.Seed(ordinarySeed,CriticalCatalog.RevolutionCompanion);
                if (DoctorRack.ReadyForReferral(companion,referralTier)) return companion;
            }
            return ClinicSession.RevolutionWoundSeed;
        }

        private void MarkRevolutionOpportunity()
        {
            // The native game selects the queue before it sets OPEN. Count an opportunity
            // only when that queued visitor actually reaches an open counter.
            if (doctorStore.storeState != PlayerStore.StoreState.OPEN || !EligibleRevolutionOffer ||
                ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".revolution-opportunity",0)!=0) return;
            int offers=ModHelper.GetModDataInt(DoctorMod.ModId,RevolutionOffers,0)+1;
            ModHelper.SetModDataInt(DoctorMod.ModId,RevolutionOffers,offers);
            ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".revolution-opportunity",offers);
            if (CriticalCatalog.IsRevolutionSeed(caseSeed))
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,LastRevolutionOffer,offers);
                ModHelper.SetModDataBool(DoctorMod.ModId,LastRevolutionWasCompanion,
                    CriticalCatalog.IndexForSeed(caseSeed)==CriticalCatalog.RevolutionCompanion);
            }
        }
    }
}
