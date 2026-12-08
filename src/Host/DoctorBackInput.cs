using HarmonyLib;
using ProbablyStolenDoctor.UI;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch]
    internal static class DoctorBackInput
    {
        internal static BedsideView Active;

        [HarmonyPostfix, HarmonyPatch(typeof(KeyBindHelper), "GetBackDown")]
        internal static void FilterBack(ref bool __result)
        {
            if (__result && Active != null && Active.TryHandleBack(Time.frameCount))
                __result = false;
        }

        // QuickChoose can call the shop resolver directly, bypassing GetBackDown.
        [HarmonyPrefix, HarmonyPatch(typeof(StoreUIManager), "ResolveEscape")]
        internal static bool ResolveBack(ref bool __result)
        {
            if (Active == null || !Active.TryHandleBack(Time.frameCount)) return true;
            __result = true;
            return false;
        }
    }
}
