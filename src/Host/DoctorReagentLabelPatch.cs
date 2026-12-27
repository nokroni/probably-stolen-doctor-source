using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(LabelerHelper), "CreateLabeledItemTooltip")]
    internal static class DoctorReagentLabelPatch
    {
        [HarmonyPrefix]
        private static bool ShowReagent(RichTextBuilder __0, GameItem __1)
        {
            string label = DoctorSupplies.PureReagentLabel(__1);
            if (label == null) return true;
            __0.AddLine(label);
            return false;
        }
    }
}
