using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch]
    internal static class DoctorReferralNetwork
    {
        internal const string Hard = DoctorMod.ModId + ".hard-referrals";
        internal const string Nightmare = DoctorMod.ModId + ".nightmare-referrals";
        internal const string Area = DoctorMod.ModId + ".area-transfers";
        internal const string Group = "Doctor";
        private const int HardPrice = 350, NightmarePrice = 2000;
        private const string SignIssueDay = "clinic.walk-in-sign-issued-day";
        private const string HardAccess = "Display the Walk-in clinic neon sign beside your license plate to attract up to one more patient a day. Wild can send a complex case if you have the gear and supplies. Visit the Night Relief Desk from the transit map after closing.";
        private const string NightmareAccess = "Open Receive referrals at the empty bedside. The ward adds 150 Credits for completed care and covers up to 550 Credits including supplies.";
        private const string AreaAccess = "Regional referrals are free at Grade IV. Open Receive referrals at the empty bedside to see if a patient is available. Keep the required equipment and supplies ready.";
        private static bool registered;

        internal static string GroupLabel() => Texts.T(Group);

        internal static void RegisterForShop(PlayerStore store)
        {
            if (store == null || EmporiumEntry.Instance == null) return;
            DoctorNightDesk.RegisterUpgrades();
            if (registered && ModHelper.GetNetworkUpgrade(Hard) != null &&
                ModHelper.GetNetworkUpgrade(Nightmare) != null &&
                ModHelper.GetNetworkUpgrade(Area) != null)
            {
                IncludeNightDeskForExistingPurchase(store);
                return;
            }
            ModHelper.AddNetworkUpgrade(DoctorMod.ModId, Hard, HardPrice, Group,
                () => Texts.T("Complex care referrals"),
                () => ModHelper.IsNetworkUpgradeUnlocked(Hard) ? Texts.T(HardAccess) : string.Format(Texts.T(
                    "At Grade II, display the Walk-in clinic neon sign to attract another patient. For {0} favor or Credits, Wild can send complex cases when you have the gear and supplies. Includes the Night Relief Desk after closing."),QuotedCost(Hard,HardPrice)),
                () =>
                {
                    DoctorNightDesk.IncludeIntroduction();
                    DeliverWalkInSign(PlayerStore.Instance);
                }, iconKey: DoctorMod.ModId + ":doctor_monitor_m4",
                subtitleLabel: GroupLabel, alreadyBought: () => Texts.T(HardAccess));
            ModHelper.AddNetworkUpgrade(DoctorMod.ModId, Nightmare, NightmarePrice, Group,
                () => Texts.T("Ward overflow referrals"),
                () => ServiceDescription(Nightmare,
                    "Open Receive referrals at the empty bedside to book a patient from a full station ward. The ward adds 150 Credits for completed care and covers up to 550 Credits including supplies. Requires Grade IV, a fully paid shop and Complex care referrals.",NightmareAccess),
                null, iconKey: DoctorMod.ModId + ":doctor_second_bed",
                subtitleLabel: GroupLabel, alreadyBought: () => Texts.T(NightmareAccess));
            ModHelper.AddNetworkUpgrade(DoctorMod.ModId, Area, 0, Group,
                () => Texts.T("Area transfers"), () => Texts.T(AreaAccess),
                null, iconKey: DoctorMod.ModId + ":doctor_station_control",
                subtitleLabel: GroupLabel, alreadyBought: () => Texts.T("Service active"));
            registered = true;
            IncludeNightDeskForExistingPurchase(store);
        }

        private static void IncludeNightDeskForExistingPurchase(PlayerStore store)
        {
            if (HardUnlocked(store)) DoctorNightDesk.IncludeIntroduction();
        }

        internal static void Reset() { registered = false; }

        internal static string ServiceDescription(string id,string offered,string purchased) =>
            Texts.T(ModHelper.IsNetworkUpgradeUnlocked(id) ? purchased : offered);

        internal static int QuotedCost(string id,int basePrice) =>
            ModHelper.GetNetworkUpgrade(id)?.GetCost() ?? basePrice;

        internal static string ServiceStatus(string id,int price)
        {
            PlayerStore store = DoctorRack.ActiveStore;
            if (MissingRequirement(id,store) != null) return Texts.T("Requirements pending");
            if (ModHelper.IsNetworkUpgradeUnlocked(id)) return Texts.T("Service active");
            return (long)store.playerCash + store.wildFavor >= QuotedCost(id,price) ? Texts.T("Available to unlock") : Texts.T("Insufficient funds");
        }

        private static string MissingRequirement(string id, PlayerStore store)
        {
            if (DoctorNightDesk.IsUpgrade(id)) return DoctorNightDesk.MissingRequirement(id,store);
            if (store == null || DoctorRack.ActiveStore != store || !DoctorJoe.IsDoctor(store))
                return "Doctor license";
            if (id == Hard)
                return DoctorRack.Tier >= 2 ? null : "Grade II doctor license";
            if (DoctorRack.Tier < 4) return "Grade IV doctor license";
            if (id == Area) return null;
            if (!store.IsPropertyPaid) return "Fully paid shop";
            return ModHelper.IsNetworkUpgradeUnlocked(Hard) ? null : "Complex care referrals";
        }

        internal static bool HardUnlocked(PlayerStore store)
        { return MissingRequirement(Hard,store) == null && ModHelper.IsNetworkUpgradeUnlocked(Hard); }

        internal static string NextReferralHint(PlayerStore store)
        {
            if (MissingRequirement(Hard,store) != null) return null;
            if (!ModHelper.IsNetworkUpgradeUnlocked(Hard))
                return Texts.T("For complex cases, call Wild’s assistant on the shop phone. Look for Complex care referrals in the Doctor section under Basic.");
            if (MissingRequirement(Nightmare,store) == null && !ModHelper.IsNetworkUpgradeUnlocked(Nightmare))
                return Texts.T("For ward patients, call Wild’s assistant on the shop phone. Look for Ward overflow referrals in the Doctor section under Basic.");
            return null;
        }

        internal static bool WalkInSignOnDisplay(PlayerStore store)
        {
            if (MissingRequirement(Hard,store) != null) return false;
            var display = EmporiumEntry.Instance?.showcaseElement;
            if (display == null) return false;
            foreach (var item in display.childItems)
                if (item.identifier == DoctorKit.WalkInSign && GeneralHelper.IsItemOwned(item)) return true;
            return false;
        }

        internal static void DeliverWalkInSign(PlayerStore store)
        {
            if (MissingRequirement(Hard,store) != null || StoreStation.Instance == null || EmporiumEntry.Instance == null) return;
            int day = StoreStation.Instance.dayCounter;
            if (ModHelper.GetModDataInt(DoctorMod.ModId,SignIssueDay,-1) == day ||
                WalkInSignOnDisplay(store) || DoctorKit.Owns(store,DoctorKit.WalkInSign)) return;
            if (DoctorKit.Give(store,DoctorKit.WalkInSign))
                ModHelper.SetModDataInt(DoctorMod.ModId,SignIssueDay,day);
        }

        internal static bool NightmareUnlocked(PlayerStore store)
        { return MissingRequirement(Nightmare,store) == null && ModHelper.IsNetworkUpgradeUnlocked(Nightmare); }

        private static bool HasClinicRequirement(string id) =>
            id == Hard || id == Nightmare || id == Area || DoctorNightDesk.IsUpgrade(id);

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.IsUnlocked), new System.Type[0])]
        internal static void ShowAreaAccess(NetworkUpgrade __instance, ref bool __result)
        {
            if (__instance.id == Area)
                __result = EmporiumEntry.Instance != null && MissingRequirement(Area,PlayerStore.Instance) == null;
        }

        // Wild shares the subtitle provider between card headings and selected entries.
        [HarmonyPostfix, HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.GetLocalizedSubtitle), new System.Type[0])]
        internal static void ShowServiceStatus(NetworkUpgrade __instance, ref string __result)
        {
            if (__instance.id != Area && HasClinicRequirement(__instance.id))
                __result = ServiceStatus(__instance.id,__instance.cost);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.IsHavePrerequisite))]
        internal static void RequireClinic(NetworkUpgrade __instance, ref bool __result)
        {
            if (!__result || !HasClinicRequirement(__instance.id)) return;
            __result = EmporiumEntry.Instance != null && MissingRequirement(__instance.id,PlayerStore.Instance) == null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NetworkUpgrade), nameof(NetworkUpgrade.GetMissingPrerequisite))]
        internal static void ExplainClinicRequirement(NetworkUpgrade __instance, ref string __result)
        {
            if (!HasClinicRequirement(__instance.id)) return;
            string missing = MissingRequirement(__instance.id,EmporiumEntry.Instance == null ? null : PlayerStore.Instance);
            if (missing != null) __result = Texts.T(missing);
        }
    }
}
