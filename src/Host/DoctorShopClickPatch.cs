using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    // The native single-click shortcut can bypass Unity canvas raycasting.
    // The intentional rack shortcut releases the shield before opening the inventory.
    [HarmonyPatch(typeof(ItemMouseDoubleClickHandler))]
    internal static class DoctorShopClickPatch
    {
        [HarmonyPrefix, HarmonyPatch("ClickAction")]
        private static bool BeforeClick() => !DoctorHost.BlocksShopClicks;

        [HarmonyPrefix, HarmonyPatch("OpenContentAction")]
        private static bool BeforeOpen() => !DoctorHost.BlocksShopClicks;
    }
}
