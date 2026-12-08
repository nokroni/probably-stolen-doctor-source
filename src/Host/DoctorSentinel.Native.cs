namespace ProbablyStolenDoctor.Host
{
    internal static class SentinelNative
    {
        // Unity's per-build GUID, read directly inside the isolated checkpoint-tested player.
        internal static bool Supported { get { return UnityEngine.Application.buildGUID == "d54aef7af550cb045aa582e4c1aab9ab"; } }
        internal static bool Active { get { return HealthData.IsSentinel(); } }
        internal static int Age { get { return DoctorRack.ActiveStore.healthData.daysSinceSentinelInjection; } }
        internal static int Damage { get { return DoctorRack.ActiveStore.healthData.sentinelPool; } }
        internal static bool Cure()
        {
            if (!Supported || !Active) return false;
            StartingPerk.RemovePerk("sentinel");
            return !HealthData.IsSentinel();
        }

        private static bool Genuine(GameItem item)
        {
            return item != null && item.identifier == "large_purple_injector" &&
                item.FindItemFeatureByID("CATEGORY_GENUINE_INJECTOR")?.realCondition?.identifier == "genuineInjector";
        }
        internal static GameItem Unit(bool injector)
        {
            foreach (var item in DoctorSupplies.TreatmentStock(identifier: injector ? "large_purple_injector" : "doctor_sterile_kit"))
                if (!injector || Genuine(item)) return item;
            return null;
        }
        internal static void Spend(GameItem item)
        {
            if (item.unitCount == 1) item.Destroy(); else item.SetAmount(item.unitCount - 1);
        }
        internal static int ReplacementPrice(GameItem item) { return DoctorSupplies.UnitMarketPrice(item); }
        internal static bool ApplyDose(GameItem item, bool self)
        {
            if (!Genuine(item) || (self && !Active)) return false;
            if (self)
            {
                // Native activation performs both the health effect and the physical item disposal.
                if (!item.CanActivateSlotItem()) return false;
                item.ActivateSlotItem();
                return Age == 0;
            }
            Spend(item);
            return true;
        }
        internal static bool ApplyWardDose()
        {
            var item = PreBuiltItemHelper.CreateRealGenuineInjector();
            if (item == null) return false;
            bool verified = Genuine(item);
            GraphUtils.DestroyIfUnplaced(item,null);
            return verified;
        }
        internal static bool Deliver()
        {
            var item = PreBuiltItemHelper.CreateRealGenuineInjector();
            if (Genuine(item))
            {
                ModHelper.SetItemOwnerShip(item, true);
                if (DoctorKit.PlaceInStock(item)) return true;
            }
            if (item != null) GraphUtils.DestroyIfUnplaced(item,null);
            return false;
        }
        internal static int Quote()
        {
            // Use the same factory and native market calculation as the protected delivery.
            var sample = PreBuiltItemHelper.CreateRealGenuineInjector();
            if (sample == null) return -1;
            try
            {
                // The factory sets base tags. Native placement normally copies them
                // into the modified state used by GetCurrentValue's event match.
                sample.SyncModifiedState();
                return Genuine(sample) ? DoctorSupplies.UnitMarketPrice(sample) : -1;
            }
            finally { GraphUtils.DestroyIfUnplaced(sample,null); }
        }
    }
}
