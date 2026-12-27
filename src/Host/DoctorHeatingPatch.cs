using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(MachineHeatingPlate), "HandleHeating",
        new[] { typeof(GameSlotInventory), typeof(int), typeof(GameItem) })]
    internal static class DoctorHeatingPatch
    {
        [HarmonyPostfix]
        private static void AfterHeating(GameSlotInventory __0, int __1, GameItem __2)
        {
            DoctorSupplies.OnPlateHeated(__0, __1, __2);
        }
    }
}
