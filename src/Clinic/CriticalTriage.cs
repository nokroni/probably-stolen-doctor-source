namespace ProbablyStolenDoctor.Clinic
{
    public sealed partial class ClinicSession
    {
        // Leave time to attach leads, record a strip, recheck the wrist and charge in SYNC.
        // The patient still loses their pulse if ineffective flow continues untreated.
        private double BreakerLowFlowTolerance => 12.5 + (uint)_seed % 5 * .35;

        private double CriticalTriageInjuryScale
        {
            get
            {
                if ((DialysisArrest || BackupAirLine) && !_hasPulse) return .42;
                if ((CriticalHas(Care.Infect) && CriticalHas(Care.Flow | Care.Vent)) ||
                    (CriticalHas(Care.Allergy) && CriticalHas(Care.Vent))) return .65;
                if (_hasPulse && CriticalHas(Care.Implant) && CriticalHas(Care.Sync)) return .68;
                return 1;
            }
        }
    }
}
