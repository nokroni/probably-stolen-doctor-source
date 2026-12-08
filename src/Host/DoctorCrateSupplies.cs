using System;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorCrateSupplies
    {
        private const string IssuedLuck = "DOCTOR_CRATE_SUPPLY_LUCK";
        private const string IssuedSerial = "DOCTOR_CRATE_SUPPLY_ID";
        private static readonly string[] Equipment = {
            DoctorSupplies.Syringe, DoctorSupplies.Meter, DoctorSupplies.Tray,
            DoctorKit.BagMask, DoctorKit.Probe, DoctorKit.Cuff
        };

        private static int SupplySeed(int id)
        {
            // MurmurHash3 finalizer mixes adjacent crate IDs before seeding the
            // supply stream. Its first roll is independent of the machine stream.
            unchecked
            {
                uint value = (uint)id ^ 0x53555050u;
                value = (value ^ (value >> 16)) * 0x85ebca6bu;
                value = (value ^ (value >> 13)) * 0xc2b2ae35u;
                return (int)(value ^ (value >> 16));
            }
        }

        internal static bool IsSpareCuff(GameItem crate, GameItem item)
        {
            return item.identifier == DoctorKit.Cuff && crate.GetTagReadonly(IssuedLuck).GetInt() > 0 &&
                item.GetUniqueID() == crate.GetTagReadonly(IssuedSerial).GetInt();
        }

        internal static string Fill(GameItem crate, float luck)
        {
            var grid = DoctorCrateLoot.MedicalGrid(crate);
            if (grid == null || !(luck > 0f)) return null;
            // Native luck is 1 + an integer stat / 100. A genuine improved-luck
            // refill clears the grid and carries the increased value into this call.
            int luckStep = DoctorCrateLoot.LuckStep(luck);
            if (crate.GetTagReadonly(IssuedLuck).GetInt() >= luckStep) return null;
            int issuedId = crate.GetTagReadonly(IssuedSerial).GetInt();
            if (issuedId != 0 && grid.childItems.Exists(item => item.GetUniqueID() == issuedId)) return null;
            var random = new Random(SupplySeed(crate.GetUniqueID()));
            if (random.NextDouble() >= Math.Min(luck, 2f) / 4f) return null;
            int choice = random.Next(DoctorSupplies.Packs.Length + Equipment.Length);
            string id = choice < DoctorSupplies.Packs.Length ? DoctorSupplies.Packs[choice] : Equipment[choice - DoctorSupplies.Packs.Length];
            // The pressure kit already provides a cuff; use a spare probe instead.
            if (id == DoctorKit.Cuff && grid.childItems.Exists(item => item.identifier == DoctorKit.Cuff)) id = DoctorKit.Probe;
            if (grid.childItems.Exists(item => item.identifier == id)) return null;
            var supply = ModHelper.SpawnItem(id);
            if (supply == null) return null;
            if (supply.identifier == id) DoctorManufacturers.StampRetailLot(supply);
            if (supply.identifier != id || !DoctorKit.TryPlace(grid, supply))
            {
                GraphUtils.DestroyIfUnplaced(supply, null);
                return null;
            }
            crate.ModifyTag(IssuedSerial, tag => tag.SetInt(supply.GetUniqueID()).SetEnabled(true));
            crate.ModifyTag(IssuedLuck, tag => tag.SetInt(luckStep).SetEnabled(true));
            return id;
        }
    }
}
