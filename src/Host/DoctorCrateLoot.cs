using System;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorCrateLoot
    {
        private const string IssuedLuck = "DOCTOR_CRATE_DEVICE_LUCK";
        private static readonly string[][] Tiers = {
            new[]{DoctorKit.Monitor,DoctorKit.Aed},
            new[]{DoctorKit.Monitor3,DoctorKit.ManualDefib,"doctor_ecg_cart","doctor_art_line","doctor_infusion_pump"},
            new[]{DoctorKit.Monitor4,"doctor_ventilator","doctor_blood_station","doctor_ultrasound",
                "doctor_surgery_core","doctor_bedside_lab","doctor_second_bed"},
            new[]{DoctorKit.Station,"doctor_immune_regulator","doctor_microsurgery_cradle"}
        };
        internal static int CrateTier(string id)
        {
            for(int tier=0;tier<Tiers.Length;tier++)
                if(Array.IndexOf(Tiers[tier],id)>=0) return tier+1;
            return 0;
        }
        internal static GameInventory MedicalGrid(GameItem crate)
        {
            if (crate == null || crate.identifier != "med_box" ||
                !crate.IsTag(PreBuiltItemHelper.LOOT_CRATE_ID_STRING) ||
                crate.GetTagReadonly(PreBuiltItemHelper.LOOT_CRATE_ID_STRING).GetString() != "loot_crate_medical") return null;
            return crate.contentWindow?.child as GameInventory;
        }

        internal static int LuckStep(float luck)
        {
            // The game's luck multiplier advances in increments of 0.01.
            return (int)Math.Round(Math.Min(10000f, luck) * 100f) + 1;
        }

        internal static string Fill(GameItem crate, float luck)
        {
            var grid = MedicalGrid(crate);
            if (grid == null || !(luck > 0f)) return null;
            int step = LuckStep(luck);
            if (crate.GetTagReadonly(IssuedLuck).GetInt() >= step) return null;
            foreach (GameItem item in grid.childItems)
                if ((CrateTier(item.identifier)>0 || item.identifier==DoctorKit.Cuff) && !DoctorCrateSupplies.IsSpareCuff(crate, item)) return null;

            // A native better-luck refill uses the same roll with an improved threshold.
            // Use a local generator so clinic loot never changes vanilla's next roll.
            var random = new Random(crate.GetUniqueID());
            if (random.NextDouble() >= Math.Min(.20, .08 * Math.Max(0.0, luck) + .04 * Math.Max(0.0, luck - 1.0))) return null;
            string device = RollDevice(random);
            GameItem instrument = ModHelper.SpawnItem(device);
            if (instrument == null) return null;
            if (instrument.identifier != device || !DoctorKit.TryPlace(grid, instrument))
            {
                GraphUtils.DestroyIfUnplaced(instrument, null);
                return null;
            }
            if (device == DoctorKit.Monitor)
            {
                GameItem cuff = ModHelper.SpawnItem(DoctorKit.Cuff);
                if (cuff == null || cuff.identifier != DoctorKit.Cuff || !DoctorKit.TryPlace(grid, cuff))
                {
                    if (cuff != null) GraphUtils.DestroyIfUnplaced(cuff, null);
                    instrument.Destroy(); // Only roll back our own half of the pressure kit.
                    return null;
                }
            }
            crate.ModifyTag(IssuedLuck, tag => tag.SetInt(step).SetEnabled(true));
            return device;
        }

        private static string RollDevice(Random random)
        {
            int roll = random.Next(100);
            int tier = roll<70 ? 0 : roll<93 ? 1 : roll<99 ? 2 : 3;
            var pool=Tiers[tier];
            return pool[random.Next(pool.Length)];
        }
    }
}
