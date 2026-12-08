using System;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorLicenseProgress
    {
        internal const string TierKey = "clinic.license", CasesKey = "clinic.handovers";
        private static readonly int[] RequiredCases = { 0, 6, 18, 40 };

        internal static int CurrentGrade =>
            Math.Max(1, Math.Min(RequiredCases.Length, ModHelper.GetModDataInt(DoctorMod.ModId, TierKey, 1)));

        internal static int CompletedCases => ModHelper.GetModDataInt(DoctorMod.ModId, CasesKey, 0);

        internal static int TargetForNextGrade(int grade) =>
            grade < RequiredCases.Length ? RequiredCases[grade] : 0;
    }
}
