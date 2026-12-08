using System;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorEquipmentTags
    {
        internal static void Apply(GameItem item, string equipmentType)
        {
            void SetTypes(GameItem equipment)
            {
                equipment.SetGameItemType("MEDICAL");
                equipment.SetGameItemType(equipmentType);
            }

            SetTypes(item);
            DoctorManufacturers.StampFactoryItem(item, DoctorManufacturers.EquipmentMaker(item.identifier));
            // Save decoding replaces the factory categories with the saved list.
            item.onLoaded += SetTypes;
        }

        internal static bool IsDoctorEquipment(GameItem item) =>
            item?.identifier?.StartsWith("doctor_", StringComparison.Ordinal) == true &&
            (item.IsGameItemType("MEDICAL_TOOL") || item.IsGameItemType("MACHINE") ||
                item.IsGameItemType("STORAGE"));
    }
}
