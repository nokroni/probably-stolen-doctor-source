using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    // The native medical grid is only 7 by 5. Bulk drugs and chemical packages can
    // fill it completely. Reserve winning clinic rolls before the native fill.
    [HarmonyPatch(typeof(PreBuiltItemHelper), "FillMedical")]
    internal static class DoctorCratePatch
    {
        internal static void Prefix(GameItem __0, float __1)
        {
            if (DoctorCrateLoot.MedicalGrid(__0) == null) return;
            string equipment = DoctorCrateLoot.Fill(__0, __1);
            string supply = DoctorCrateSupplies.Fill(__0, __1);
            UnityEngine.Debug.Log("[Doctor] Medical crate " + __0.GetUniqueID() +
                " generated, equipment=" + (equipment ?? "none") + ", supply=" + (supply ?? "none"));
        }
    }
}
