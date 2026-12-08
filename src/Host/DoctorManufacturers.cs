using System;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorManufacturers
    {
        // These identifiers select the original game's localized, styled manufacturer lines.
        internal const string Carmicheal = "carmicheal";
        private const string Manufacturer = "manufacturer", ClinicMade = "PS_DOCTOR_CLINIC_MADE";

        internal static string EquipmentMaker(string id) => id switch
        {
            "doctor_rack_power_hub" => "eminence",
            "doctor_blood_station" or "doctor_ecmo" or "doctor_second_bed" or "doctor_bedside_rack" or "doctor_medicine_cabinet" => "ashvins",
            _ => Carmicheal
        };

        internal static void StampFactoryItem(GameItem item, string maker)
        {
            void Stamp(GameItem saved)
            {
                if (!saved.IsTag(Manufacturer)) saved.EnableManufacturer(maker);
            }
            Stamp(item);
            item.onLoaded += Stamp;
        }

        internal static string RetailLotMaker(string id) => id switch
        {
            "doctor_syringe" => "vision",
            "doctor_broadguard" or "doctor_glucorescue" or "doctor_clearflow" or "doctor_pulselift" or "doctor_heparin" => Carmicheal,
            _ => null
        };

        internal static void StampRetailLot(GameItem item)
        {
            string maker = RetailLotMaker(item.identifier);
            if (maker != null && !item.IsTag(Manufacturer) && !item.IsTag(ClinicMade)) item.EnableManufacturer(maker);
        }

        internal static void StampClinicLot(GameItem item) => item.EnableTag(ClinicMade, false);
        internal static bool IsClinicMade(GameItem item) => item.IsTag(ClinicMade);

        private static string NativeMaker(GameItem item) =>
            item.IsTag(Manufacturer) ? item.GetTagReadonly(Manufacturer).GetString() : null;

        internal static bool SameOrigin(GameItem a, GameItem b) =>
            IsClinicMade(a) == IsClinicMade(b) && string.Equals(NativeMaker(a), NativeMaker(b), StringComparison.Ordinal);

        internal static void CopyOrigin(GameItem source, GameItem split)
        {
            string maker = NativeMaker(source);
            if (!string.IsNullOrEmpty(maker)) split.EnableManufacturer(maker);
            if (IsClinicMade(source)) StampClinicLot(split);
        }
    }
}
