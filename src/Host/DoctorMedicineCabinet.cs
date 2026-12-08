namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorMedicineCabinet
    {
        internal const string Id = "doctor_medicine_cabinet";
        internal const int Width = 18, Height = 12;

        internal static void Register(ModItemDirectory directory)
        {
            const string name = "Medicine cabinet";
            const string description = "Stores medicine, blood bags and treatment supplies. The bedside can draw from it wherever you keep it in the shop.";
            DoctorItemDefinitions.Register(Id,name,description);
            directory.Add(Id, () =>
            {
                var cabinet = ItemDirectory.CreateEmptyItem(Id);
                DoctorKit.FitEquipmentHousing(cabinet, Id);
                DoctorEquipmentTags.Apply(cabinet, "STORAGE");
                cabinet.SetValue(35);
                cabinet.name = Texts.T(name);
                cabinet.shortDescription = Texts.T(description);

                // Save decoding restores items into this same grid node at their saved coordinates.
                var window = DirectoryUtils.CreateInventoryWindow(Width, Height, true);
                cabinet.SetContentWindow(window.Item1);
                var grid = window.Item2;
                ContainerHelper.InitContainerItem(grid, cabinet, null, null);
                var nativeMayAdd = grid.mayInventoryAddItemFunc;
                grid.mayInventoryAddItemFunc = (item, inventory) =>
                    IsTreatmentSupply(item) && nativeMayAdd(item, inventory);
                return cabinet;
            });
        }

        internal static bool TryStore(GameItem cabinet, GameItem item)
        {
            if (cabinet?.identifier != Id || cabinet.contentWindow == null || !GeneralHelper.IsItemOwned(cabinet) ||
                !IsTreatmentSupply(item) || GeneralHelper.IsItemLocked(item)) return false;
            foreach (var child in cabinet.contentWindow.children)
                if (child is GameGridInventory grid && grid.GetParentItem() == cabinet)
                    return item.parentInventory == grid || DoctorKit.TryPlace(grid, item);
            return false;
        }

        private static bool IsTreatmentSupply(GameItem item)
        {
            if (item == null || item.contentWindow != null || item.IsGameItemType("MACHINE") ||
                DoctorEquipmentTags.IsDoctorEquipment(item)) return false;
            return item.IsGameItemType("MEDICAL") || item.identifier == "tilapia_skin_graft" ||
                item.identifier == "water_test_strip";
        }
    }
}
