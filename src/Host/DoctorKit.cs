using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorKit
    {
        public const string Rack = "doctor_bedside_rack";
        public const string LicensePlate = "doctor_license_plate";
        internal const string WalkInSign = "doctor_neon_walkins";
        internal const string WalkInSignName = "Walk-in clinic neon sign";
        internal const string WalkInSignDescription = "Place this sign beside your license plate in the front display. It attracts up to one additional patient per day.";
        internal const string ResearchKey = "silva.cure-investigation", SilvaNoteId = "silva_case_note";
        // R1 of the second reading: the examiner's visit after the farewell hands Silva's note over and sets this day,
        // whether or not the Grade IV fee is paid. ResearchKey keeps the supplier's question and still waits for Grade IV.
        internal const string NoteDeliveredKey = "silva.note-delivered";
        // The day Grade IV was stamped (D-027). Saves stamped before 1.0.47 fall back to the last promotion day.
        internal const string GradeFourDayKey = "clinic.license-day.4";
        private const string SilvaFarewellState = "silva.farewell", LastPromotionDay = "clinic.supplier-promotion-day";
        // Saves that held the research assignment before the delivery flag existed already held the note.
        internal static bool SilvaNoteDelivered =>
            ModHelper.GetModDataInt(DoctorMod.ModId, NoteDeliveredKey, 0) > 0 || ModHelper.GetModDataBool(DoctorMod.ModId, ResearchKey, false);
        public const string Monitor = "doctor_monitor_m2";
        public const string Monitor3 = "doctor_monitor_m3";
        public const string Monitor4 = "doctor_monitor_m4";
        public const string Probe = "doctor_oximeter";
        public const string Cuff = "doctor_cuff";
        public const string Thermometer = "doctor_thermometer";
        public const string DigitalThermometer = "doctor_thermometer_digital";
        public const string ThermalMonitor = "doctor_thermal_monitor";
        public const string BagMask = "doctor_bag_mask";
        public const string Aed = "doctor_aed";
        public const string ManualDefib = "doctor_manual_defib";
        public const string Station = "doctor_station_control";
        public const string PowerHub = "doctor_rack_power_hub";
        public const string Compressor = "doctor_chest_compressor";
        public const string Dressing = "bandage_item";
        public const string Hemostatic = "hemostatic_bandage_item";
        public const string Antibiotic = "phagimycin_pill";
        public const string Blood = "blood_bag";
        public const string BlueBlood = "blue_blood_bag";
        private const string GrantKey = "starter-kit-issued-v1";
        private const string ThermometerGrant = "starter-thermometer-issued-v1";
        private const string CabinetGrant = "starter-medicine-cabinet-issued-v1";
        private const string RackMigration = "starter-rack-checked-v1";
        internal const string SpacedRackTag = "DOCTOR_RACK_SPACED_V1";
        private const string LicenseSerial = "clinic.license-plate-serial";
        private const int MainRackWidth = 18, MainRackHeight = 12;
        internal const int RackWidth = MainRackWidth + 10, RackHeight = 18;
        private const int LegacyRackWidth = 8, LegacyRackHeight = 6;
        private const int FirstStarterConsumable = 6;
        private static readonly string[] Starter = { Rack, Monitor, Probe, Cuff, BagMask, Aed, Dressing, Dressing, Hemostatic, Antibiotic };
        private static readonly List<string> InstrumentIds = new List<string> {
            Monitor, Monitor3, Monitor4, Probe, Cuff, BagMask, Aed, Station, ManualDefib,
            DoctorSupplies.Meter, DoctorSupplies.Tray, Thermometer, DigitalThermometer, ThermalMonitor
        };
        private static readonly List<string> NoAllowedTags = new List<string>();
        static DoctorKit()
        {
            foreach (var device in CriticalDevice.All) InstrumentIds.Add(device.Id);
        }

        public static void Enable()
        {
            ModHook.OnModItemDirectoryInit += Register;
            ModHook.OnCreateTooltipLate += WriteLicenseGrade;
        }
        public static void Disable()
        {
            ModHook.OnModItemDirectoryInit -= Register;
            ModHook.OnCreateTooltipLate -= WriteLicenseGrade;
        }

        internal static void WriteLicenseGrade(RichTextBuilder tooltip, GameItem item)
        {
            if (item == null) return;
            if (DoctorManufacturers.IsClinicMade(item)) tooltip.AddLine(Texts.T("Made at the clinic's sterile bench."));
            string extractFeedback = DoctorSupplies.ExtractFeedback(item);
            if (extractFeedback != null) tooltip.AddLine(extractFeedback);
            string compoundInputs = DoctorSupplies.CompoundInputFeedback(item);
            if (compoundInputs != null) tooltip.AddLine(compoundInputs);
            if (item.IsTag("DOCTOR_CLINIC_LOAN")) tooltip.AddLine(Texts.T("Clinic loan · Not for resale"));
            bool instrument = IsMachine(item.identifier);
            if (item.identifier != Rack && item.identifier != LicensePlate && !instrument || !GeneralHelper.IsItemOwned(item)) return;
            if (item.identifier == Rack)
            {
                tooltip.AddLine(RackCaption(item));
                tooltip.AddLine(IntakeKitIssue(item));
                return;
            }
            if (instrument)
            {
                bool fitted = StaysFitted(item);
                tooltip.AddLine(Texts.T(fitted ? "On the bed" : "In shop inventory"));
                if (fitted && DoctorPower.Supports(item.identifier))
                {
                    var power = new DoctorPower.Supply(PlayerStore.Instance,item);
                    string issue = power.Issue(item.identifier == ManualDefib || item.identifier == Aed ? 4 : 1);
                    tooltip.AddLine(Texts.T(issue ?? (power.IsShared ? "Powered by the rack hub" : "Local power ready")));
                    if (power.RatedOutput>=0)
                        tooltip.AddLine(string.Format(Texts.T("Hypertech output: {0} kJ per cycle. No stored charge."),power.RatedOutput));
                }
            }
            if (item.identifier != LicensePlate) return;
            if (ModHelper.GetModDataInt(DoctorMod.ModId, LicenseSerial, 0) != item.GetUniqueID())
            {
                tooltip.AddLine(Texts.T("This plate has been superseded."));
                return;
            }
            int grade = DoctorLicenseProgress.CurrentGrade;
            int completed = Math.Max(0, DoctorLicenseProgress.CompletedCases);
            int target = DoctorLicenseProgress.TargetForNextGrade(grade);
            // R3 (D-023): on the held farewell day the plate brings no one, displayed or not.
            tooltip.AddLine(Texts.T(FarewellDayHeld ? "No clinic today." : LicenseOnDisplay
                ? "On display for walk-ins."
                : "For walk-ins, put this plate directly in the display case left of the shutter."));
            tooltip.AddLine(string.Format(Texts.T("Doctor license · Grade {0} of 4"), grade));
            // D-027: Grades I to III practise under Silva and Grade IV signs for itself. After his death and
            // before Grade IV the line stays blank. On the crew route the death is stated by the ward report, so
            // the plate keeps his name until that report has been heard.
            if (grade < 4 && (ModHelper.GetModData(DoctorMod.ModId, SilvaFarewellState, "") != "complete" || WardReportUnheard))
                tooltip.AddLine(Texts.T("Supervising: Dr. Silva"));
            else if (grade == 4 && IndependentSince > 0)
                tooltip.AddLine(string.Format(Texts.T("Independent practice · since day {0}"), IndependentSince));
            // R6: after beat two (the newcomer and Silva's manikin) the plate dates the closed S-17 file.
            int closed = ModHelper.GetModDataInt(DoctorMod.ModId, S17ClosedKey, 0);
            if (closed > 0)
                tooltip.AddLine(string.Format(Texts.T("S-17 closed · day {0}"), closed));
            if (target == 0)
                tooltip.AddLine(string.Format(Texts.T("Highest grade · {0} qualifying cases completed"), completed));
            else
            {
                tooltip.AddLine(string.Format(Texts.T("Grade {0} progress · {1}/{2} qualifying cases"), grade + 1, completed, target));
                tooltip.AddLine(completed >= target ? Texts.T("Case requirement met.") :
                    string.Format(Texts.T("Qualifying cases remaining · {0}"), target - completed));
            }
            if (SilvaNoteDelivered)
                tooltip.AddLine(Texts.T("Open this plate to read Silva's case note."));
        }

        // DoctorHost keeps these keys; the plate reads them directly so it needs no host.
        private const string HeldDayKey = "silva.farewell-held-day", FarewellRouteKey = "silva.farewell-route",
            WardReportKey = "clinic.recall.silva", WardConfirmedKey = "silva.farewell-ward-confirmed", S17ClosedKey = "silva.ending.closed";
        private static bool FarewellDayHeld
        {
            get
            {
                int held = ModHelper.GetModDataInt(DoctorMod.ModId, HeldDayKey, 0);
                return held > 0 && StoreStation.Instance != null && held == StoreStation.Instance.dayCounter;
            }
        }
        // The crew took him upstairs and the ward's report is still to come (or was dismissed unheard). Saves from
        // before the route was saved still hold the pending report day.
        private static bool WardReportUnheard =>
            !ModHelper.GetModDataBool(DoctorMod.ModId, WardConfirmedKey, false) &&
            (ModHelper.GetModData(DoctorMod.ModId, FarewellRouteKey, "") == "crew" || ModHelper.GetModDataInt(DoctorMod.ModId, WardReportKey, 0) > 0);

        private static int IndependentSince
        {
            get
            {
                int stamped = ModHelper.GetModDataInt(DoctorMod.ModId, GradeFourDayKey, 0);
                return stamped > 0 ? stamped : ModHelper.GetModDataInt(DoctorMod.ModId, LastPromotionDay, 0);
            }
        }

        // The plate opens the note as soon as the examiner has handed it over, before any fee is paid.
        private static bool CanReadSilvaNote(GameItem plate, GameInventory inventory, SlotMarker slot)
        {
            return GeneralHelper.IsItemOwned(plate) && SilvaNoteDelivered &&
                   ModHelper.GetModDataInt(DoctorMod.ModId, LicenseSerial, 0) == plate.GetUniqueID();
        }

        private static void Register(ModItemDirectory directory)
        {
            DoctorSupplies.Register(directory);
            DoctorMedicineCabinet.Register(directory);
            Define(directory,WalkInSign,WalkInSignName,
                WalkInSignDescription,0);
            Define(directory, LicensePlate, "Doctor license plate", DoctorItemDefinitions.LicensePlateDescriptionLookup, 20);
            Define(directory, Rack, "Bedside equipment rack", "A steel case for fitted clinic instruments. Open it to inspect the equipment.", 20);
            Define(directory, Monitor, "M2 bedside monitor", "A used monitor with an ECG socket and two inputs for bedside measurements.", 120);
            Define(directory, Probe, "Finger pulse probe", "Connect it to a finger to look for a pulse and an oxygen reading.", 28);
            Define(directory, Cuff, "Pressure cuff", "Wrap it around the upper arm for a cuff pressure reading.", 25);
            Define(directory, Thermometer, "Mercury thermometer", "A glass thermometer for manual temperature checks.", 28);
            Define(directory, DigitalThermometer, "Digital thermometer", "A handheld thermometer that gives a quick reading.", 85);
            Define(directory, ThermalMonitor, "Thermal monitor", "Tracks temperature continuously when connected to a powered M4.", 240);
            Define(directory, BagMask, "Bag and mask", "A breathing bag, mask and connector for the bedside air supply.", 48);
            Define(directory, Aed, "Portable AED", "A defibrillator with two pads. Follow its rhythm analysis.", 135);
            Define(directory, ManualDefib, "Manual defibrillator", "Select the energy, charge the unit and clear the patient before discharge.", 235);
            Define(directory, Monitor3, "M3 diagnostic monitor", "A medical monitor with room for extra measurement channels.", 245);
            Define(directory, Monitor4, "M4 critical care monitor", "A reinforced monitor for the critical care station.", 385);
            Define(directory, Station, "Station control module", "Connects the bedside equipment to the procedure station.", 215);
            foreach (var device in CriticalDevice.All) Define(directory, device.Id, device.Name, device.Description, device.Price);
            Define(directory, "doctor_sterile_kit", "Sterile procedure kit", "One sealed set of supplies for a machine-assisted repair.", 32);
        }

        private static void Define(ModItemDirectory directory, string key, string name, string description, int tradeValue)
        {
            DoctorItemDefinitions.Register(key,name,description);
            directory.Add(key, () =>
            {
                GameItem item = ItemDirectory.CreateEmptyItem(key);
                FitEquipmentHousing(item, key);
                if (key == LicensePlate)
                {
                    item.SetGameItemType("DOCUMENT");
                    item.EnableTag("IMPORTANT_TAG");
                    AudioHelper.InitPaperSheet(item);
                    item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc = CanReadSilvaNote;
                    item.onActivateSlotItemFunc = (plate, grid, slot) =>
                    {
                        if (CanReadSilvaNote(plate, grid, slot)) ModHelper.OpenPaper(DoctorMod.ModId, SilvaNoteId);
                    };
                }
                if (key == Rack)
                {
                    // Keep the same storage node index and origin. The save reader
                    // restores the original children and positions onto the larger grid.
                    var window = DirectoryUtils.CreateInventoryWindow(RackWidth, RackHeight, true);
                    item.SetContentWindow(window.Item1);
                    ContainerHelper.InitContainerItem(window.Item2, item, NoAllowedTags, InstrumentIds);
                    window.Item1.openCallback += () => window.Item1.SetTitle(RackCaption(item));
                    window.Item2.onSlotAddItemEndFunc += (device,inventory,slot) => ShowFittedDevice(item,device);
                    window.Item2.onSlotRemoveItemEndFunc += (device,inventory,slot) =>
                    {
                        if (window.Item1.IsVisible()) window.Item1.SetTitle(RackCaption(item));
                    };
                    var mayFit = window.Item2.mayInventoryAddItemFunc;
                    window.Item2.mayInventoryAddItemFunc = (candidate,inventory) =>
                    {
                        if (mayFit != null && !mayFit(candidate,inventory)) return false;
                        GameItem hub = candidate.identifier == PowerHub ? FindFitted(item,PowerHub) : null;
                        return hub == null || hub == candidate;
                    };
                    DoctorEquipmentTags.Apply(item, "STORAGE");
                    item.EnableTag(SpacedRackTag);
                }
                if (key == WalkInSign)
                {
                    item.SetGameItemType("DOCUMENT");
                    item.EnableTag("NOT_FOR_RESALE");
                    item.EnableTag("IMPORTANT_TAG");
                }
                bool usesPowerSocket = DoctorPower.Supports(key);
                if (IsMachine(key))
                    DoctorEquipmentTags.Apply(item, usesPowerSocket ? "MACHINE" : "MEDICAL_TOOL");
                if (key == "doctor_sterile_kit")
                {
                    item.SetGameItemType("MEDICAL");
                    DoctorManufacturers.StampFactoryItem(item, DoctorManufacturers.Carmicheal);
                }
                if (usesPowerSocket) DoctorPower.BuildSockets(item);
                item.SetValue(tradeValue);
                item.name = Texts.T(name);
                item.shortDescription = Texts.T(description);
                return item;
            });
        }

        public static bool GrantStarter(PlayerStore store)
        {
            if (!Ready(store)) return false;
            if (store.currentClientInstance == null) SpaceLegacyRacks();
            int issued;
            if (!int.TryParse(ModHelper.GetModData(DoctorMod.ModId, GrantKey, "0"), out issued) ||
                issued < 0 || issued > Starter.Length) return false;
            if (issued < Starter.Length)
                ModHelper.SetModDataInt(DoctorMod.ModId, RackMigration, 1);
            else
                FitPreviouslyLooseKit(store);
            for (; issued < Starter.Length; issued++)
            {
                if (issued == FirstStarterConsumable) IssueStarterCabinet(store);
                string key = Starter[issued];
                bool machine = IsMachine(key);
                bool equipment = machine || key == Rack;
                bool intern = ModHelper.GetModDataInt(DoctorMod.ModId, "clinic.intern-first-day", 0) > 0;
                if (intern && equipment && Owns(store, key))
                {
                    if (machine) Mount(store, key);
                }
                else if (!Give(store, key, machine, clinicLoan: intern && equipment, starterEquipment: equipment)) return false;
                ModHelper.SetModData(DoctorMod.ModId, GrantKey, (issued + 1).ToString(CultureInfo.InvariantCulture));
            }
            IssueStarterCabinet(store);
            return DoctorPower.GrantStarterCells(store) && IssueStarterLicense() && DoctorSupplies.GrantStarter(store) &&
                IssueStarterThermometer(store);
        }

        private static void IssueStarterCabinet(PlayerStore store)
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId, CabinetGrant, 0) != 0) return;
            if (Owns(store, DoctorMedicineCabinet.Id) || Give(store, DoctorMedicineCabinet.Id, false, starterEquipment: true))
                ModHelper.SetModDataInt(DoctorMod.ModId, CabinetGrant, 1);
        }

        private static bool IssueStarterThermometer(PlayerStore store)
        {
            // Keep the existing starter parcel's offsets intact in old saves.
            if (ModHelper.GetModDataInt(DoctorMod.ModId, ThermometerGrant, 0) != 0) return true;
            // An untouched loose kit gets its original migration before adding
            // another instrument. Joe's fresh issue has already passed that step.
            if (store.currentClientInstance != null && ModHelper.GetModDataInt(DoctorMod.ModId, RackMigration, 0) == 0)
                return true;
            bool alreadyOwned = EmporiumEntry.Instance.GetAllItems().Exists(item =>
                item.identifier == Thermometer && GeneralHelper.IsItemOwned(item));
            bool intern = ModHelper.GetModDataInt(DoctorMod.ModId, "clinic.intern-first-day", 0) > 0;
            if (!alreadyOwned && !Give(store,Thermometer,true,clinicLoan: intern,starterEquipment: true)) return false;
            ModHelper.SetModDataInt(DoctorMod.ModId,ThermometerGrant,1);
            return true;
        }

        private static void SpaceLegacyRacks()
        {
            foreach (GameItem rack in StockItems())
            {
                if (rack.identifier != Rack || rack.IsTag(SpacedRackTag) || GeneralHelper.IsItemLocked(rack) ||
                    rack.contentWindow == null || rack.contentWindow.IsVisible() ||
                    !(RackGrid(rack) is GameGridInventory grid) || grid.inventoryShape.width < MainRackWidth ||
                    grid.inventoryShape.height < MainRackHeight) continue;
                SpaceLegacyRack(rack, grid);
            }
        }

        private static void SpaceLegacyRack(GameItem rack, GameGridInventory grid)
        {
            var items = new List<GameItem>(grid.childItems);
            if (items.Exists(item => item == null || item.parentInventory != grid || !AccessibleStock(item) ||
                GeneralHelper.IsItemLocked(item) || !IsMachine(item.identifier) || !grid.MayHaveValidInventorySlot(item) ||
                item.modifiedShape.minX < 0 || item.modifiedShape.minY < 0 ||
                item.modifiedShape.minX + item.modifiedShape.globalWidth > LegacyRackWidth ||
                item.modifiedShape.minY + item.modifiedShape.globalHeight > LegacyRackHeight)) return;
            // Respect the old reading order and retain every device's orientation.
            items.Sort((left, right) =>
            {
                int row = left.modifiedShape.minY.CompareTo(right.modifiedShape.minY);
                return row == 0 ? left.modifiedShape.minX.CompareTo(right.modifiedShape.minX) : row;
            });
            var original = new GridShape[items.Count];
            var spaced = new List<GridShape>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                original[i] = items[i].modifiedShape;
                var next = FindSpacedSlot(grid, items[i], items, spaced);
                if (next == null) return;
                spaced.Add(next);
            }

            // A normal drag expels then accepts a unit. In-place transforms keep the
            // whole socket graph attached and leave no possibility of dropping a unit.
            try
            {
                for (int i = 0; i < items.Count; i++) items[i].modifiedShape = spaced[i];
                for (int i = 0; i < items.Count; i++) items[i].ValidateShapeState();
                for (int i = 0; i < items.Count; i++)
                {
                    var actual = items[i].modifiedShape;
                    var goal = spaced[i];
                    if (items[i].parentInventory != grid || actual.minX != goal.minX || actual.minY != goal.minY ||
                        actual.globalWidth != goal.globalWidth || actual.globalHeight != goal.globalHeight ||
                        actual.orientation != goal.orientation || actual.flipped != goal.flipped)
                        throw new InvalidOperationException("Native validation changed a planned equipment position.");
                }
                rack.EnableTag(SpacedRackTag);
            }
            catch (Exception error)
            {
                for (int i = 0; i < items.Count; i++) items[i].modifiedShape = original[i];
                foreach (GameItem item in items)
                {
                    try { item.ValidateShapeState(); }
                    catch (Exception refreshError) { Debug.LogWarning("[Doctor] Could not redraw the restored rack item: " + refreshError.Message); }
                }
                Debug.LogWarning("[Doctor] Kept the existing rack layout: " + error.Message);
            }
        }

        private static GridShape FindSpacedSlot(GameGridInventory grid, GameItem item, List<GameItem> originals, List<GridShape> placed)
        {
            var current = item.modifiedShape;
            var candidate = new GridShapeBuilder(current);
            for (int y = 1; y + current.globalHeight < MainRackHeight; y++)
                for (int x = 1; x + current.globalWidth < MainRackWidth; x++)
                {
                    if (placed.Exists(other => x <= other.minX + other.globalWidth &&
                        other.minX <= x + current.globalWidth && y <= other.minY + other.globalHeight &&
                        other.minY <= y + current.globalHeight)) continue;
                    var shape = candidate.SetTransform(x, y, current.flipped, current.orientation).Build();
                    if (grid.CheckShapePlacement(item, shape, originals)) return shape;
                }
            return null;
        }

        private static bool IssueStarterLicense()
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId, LicenseSerial, 0) != 0) return true;
            GameItem existing = OwnedLicense(0);
            if (existing != null) { RegisterLicense(existing); return true; }
            return PlaceNewLicense();
        }

        internal static bool ReplaceLostLicense()
        {
            return NeedsLicenseReplacement && PlaceNewLicense();
        }

        private static bool PlaceNewLicense()
        {
            GameItem plate = ModHelper.SpawnItem(LicensePlate);
            if (plate == null) return false;
            ModHelper.SetItemOwnerShip(plate, true);
            if (!PlaceInStock(plate))
            {
                GraphUtils.DestroyIfUnplaced(plate, null);
                return false;
            }
            RegisterLicense(plate);
            return true;
        }

        internal static void RegisterLicense(GameItem item)
        {
            if (item != null && item.identifier == LicensePlate)
                ModHelper.SetModDataInt(DoctorMod.ModId, LicenseSerial, item.GetUniqueID());
        }

        private static GameItem OwnedLicense(int serial)
        {
            // Like the native appraisal certificate, search the display, bags,
            // storage and the assistant before offering a replacement.
            var shop = EmporiumEntry.Instance;
            if (shop == null) return null;
            bool Match(GameItem item) => item.identifier == LicensePlate && GeneralHelper.IsItemOwned(item)
                && (serial == 0 || item.GetUniqueID() == serial);
            foreach (GameItem item in shop.GetAllItems()) if (Match(item)) return item;
            foreach (GameInventory area in new GameInventory[] {shop.hirelingInv, shop.backInvinvElementCounter})
                if (area != null)
                    foreach (GameItem item in GraphUtils.FindAllChildrenType<GameItem>(area))
                        if (Match(item)) return item;
            return null;
        }

        internal static bool NeedsLicenseReplacement
        {
            get
            {
                int serial = ModHelper.GetModDataInt(DoctorMod.ModId, LicenseSerial, 0);
                return serial != 0 && OwnedLicense(serial) == null;
            }
        }

        internal static bool LicenseOnDisplay
        {
            get
            {
                var shop = EmporiumEntry.Instance;
                if (shop == null || shop.showcaseElement == null) return false;
                int serial = ModHelper.GetModDataInt(DoctorMod.ModId, LicenseSerial, 0);
                foreach (GameItem item in shop.showcaseElement.childItems)
                    if (item.identifier == LicensePlate && GeneralHelper.IsItemOwned(item) &&
                        serial != 0 && item.GetUniqueID() == serial) return true;
                return false;
            }
        }

        private static void FitPreviouslyLooseKit(PlayerStore store)
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId, RackMigration, 0) != 0 || store.currentClientInstance != null) return;
            // Only take this snapshot once. Subsequent deliberate unmounting must
            // survive a reload, even if the player later empties the entire rack.
            ModHelper.SetModDataInt(DoctorMod.ModId, RackMigration, 1);
            var original = new GameItem[6]; // rack followed by its five starter instruments
            var shop = EmporiumEntry.Instance;
            foreach (GameItem item in StockItems())
            {
                if (IsMachine(item.identifier) && Array.IndexOf(Starter, item.identifier, 1, 5) < 0) return;
                int slot = Array.IndexOf(Starter, item.identifier, 0, original.Length);
                if (slot < 0) continue;
                if (original[slot] != null || GeneralHelper.IsItemLocked(item) ||
                    (item.parentInventory != shop.invElement && item.parentInventory != shop.backInvinvElement)) return;
                original[slot] = item;
            }
            foreach (GameItem item in original) if (item == null) return;
            GameInventory grid = RackGrid(original[0]);
            if (grid == null || grid.childItems.Count != 0) return;
            // Host placement moves each original object including its socket
            // contents. If placement is refused, leave remaining items in stock.
            for (int i = 1; i < original.Length; i++) if (!FitInstrument(grid, original[i], true)) return;
        }

        public static bool Give(PlayerStore store, string key)
        {
            return Give(store, key, false);
        }

        private static bool Give(PlayerStore store, string key, bool fitToRack, bool clinicLoan = false, bool starterEquipment = false)
        {
            if (!Ready(store) || !KnownStock(key) || key == DoctorPower.Battery) return false;
            GameItem item = ModHelper.SpawnItem(key);
            if (item == null) return false;
            if (item.identifier != key)
            {
                GraphUtils.DestroyIfUnplaced(item, null);
                return false;
            }
            ModHelper.SetItemOwnerShip(item, true);
            if (starterEquipment) ItemFeatureHelper.SetShabby(item);
            if (clinicLoan)
            {
                item.EnableTag("NOT_FOR_RESALE");
                item.EnableTag("DOCTOR_CLINIC_LOAN");
            }
            if (fitToRack)
            {
                foreach (GameItem candidate in StockItems())
                    if (candidate.identifier == Rack && FitInstrument(RackGrid(candidate), item, true)) return true;
            }
            if (key == Dressing || key == Hemostatic || key == Antibiotic)
            {
                if (PlaceStarterSupply(item)) return true;
            }
            else if (PlaceInStock(item)) return true;
            GraphUtils.DestroyIfUnplaced(item, null);
            return false;
        }

        public static int Count(PlayerStore store, string key)
        {
            if (!Ready(store) || !KnownStock(key)) return 0;
            int count = 0;
            foreach (GameItem item in StockItems())
                if (item.identifier == key) count += item.unitCount;
            return count;
        }

        public static bool Owns(PlayerStore store, string key)
        {
            return Ready(store) && KnownStock(key) &&
                FindStockItem(item => item.identifier == key && item.unitCount > 0 && AccessibleStock(item)) != null;
        }

        public static bool IsMounted(PlayerStore store, string key)
        {
            return MountedItem(store, key) != null;
        }

        internal static GameItem MountedItem(PlayerStore store, string key)
        {
            if (!Ready(store) || !IsMachine(key)) return null;
            GameItem fitted = null, spare = null;
            // One traversal. Rack placement wins even if the bay is encountered first.
            FindStockItem(item =>
            {
                if (item.identifier != Rack && item.identifier != "hypertech_bay" || !AccessibleStock(item)) return false;
                if (item.identifier == Rack) fitted = FindFitted(item,key);
                else if (spare == null) spare = FindFitted(item,key);
                return fitted != null;
            });
            return fitted ?? spare;
        }

        public static bool Mount(PlayerStore store, string key)
        {
            if (!Ready(store) || !IsMachine(key)) return false;
            GameItem machine = null;
            var racks = new List<GameItem>();
            foreach (GameItem item in StockItems())
            {
                if (item.identifier == Rack)
                {
                    if (FindFitted(item, key) != null) return true;
                    racks.Add(item);
                }
                else if (item.identifier == key && machine == null) machine = item;
            }
            if (machine == null) return false;
            foreach (GameItem rack in racks)
            {
                GameInventory slots = RackGrid(rack);
                if (FitInstrument(slots, machine) && machine.parentInventory == slots) return true;
            }
            return false;
        }

        public static bool Unmount(PlayerStore store, string key)
        {
            if (!Ready(store) || !IsMachine(key)) return false;
            foreach (GameItem rack in StockItems())
            {
                if (rack.identifier != Rack) continue;
                GameItem machine = FindFitted(rack, key);
                if (machine != null) return PlaceInStock(machine);
            }
            return false;
        }

        private static bool IsMachine(string key)
        {
            return InstrumentIds.Contains(key);
        }

        private static bool KnownStock(string key)
        {
            return IsMachine(key) || key == DoctorPower.Battery || DoctorPower.IsModule(key) || key == Rack ||
                key == DoctorMedicineCabinet.Id || key == Dressing || key == Hemostatic ||
                key == Antibiotic || key == Blood || key == BlueBlood || key == WalkInSign;
        }

        private static bool Ready(PlayerStore store)
        {
            return store != null && EmporiumEntry.Instance != null && EmporiumEntry.Instance.invElement != null;
        }

        private static GameInventory RackGrid(GameItem rack)
        {
            if (rack.contentWindow == null) return null;
            foreach (GraphNodeStorage child in rack.contentWindow.children)
            {
                GameInventory inventory = child as GameInventory;
                if (inventory != null) return inventory;
            }
            return null;
        }

        private static string RackCaption(GameItem rack)
        {
            var slots = RackGrid(rack);
            int count = 0;
            if (slots != null)
                foreach (GameItem device in slots.childItems)
                    if (device != null && device.parentInventory == slots && IsMachine(device.identifier)) count++;
            return String.Format(Texts.T("Rack · {0} fitted"),count);
        }

        internal static void ShowFittedDevice(GameItem rack,GameItem device)
        {
            if (rack?.identifier != Rack || rack.contentWindow?.IsVisible() != true ||
                device?.parentInventory != RackGrid(rack) || !IsMachine(device.identifier)) return;
            string name = DoctorItemDefinitions.TryGet(device.identifier,out var definition) ? Texts.T(definition.name) : device.name;
            string title = RackCaption(rack) + " · " + name;
            if (DoctorPower.Supports(device.identifier))
            {
                var power = new DoctorPower.Supply(PlayerStore.Instance,device);
                string state = power.Issue(1) != null ? "Needs power" : power.IsShared ? "Hub power" : "Local power";
                title += " · " + Texts.T(state);
            }
            rack.contentWindow.SetTitle(title);
        }

        private static string IntakeKitIssue(GameItem rack)
        {
            var monitor = FindFitted(rack,Monitor4) ?? FindFitted(rack,Monitor3) ?? FindFitted(rack,Monitor);
            if (monitor == null) return Texts.T("Fit a bedside monitor.");
            if (FindFitted(rack,Probe) == null) return Texts.T("Fit a finger probe.");
            if (FindFitted(rack,Cuff) == null) return Texts.T("Fit a pressure cuff.");
            if (FindFitted(rack,BagMask) == null) return Texts.T("Fit a bag and mask.");
            var manual = FindFitted(rack,ManualDefib);
            var aed = FindFitted(rack,Aed);
            if (manual == null && aed == null) return Texts.T("Fit a defibrillator.");
            var shop = PlayerStore.Instance;
            string issue = new DoctorPower.Supply(shop,monitor).Issue(1);
            if (issue != null) return Texts.T(issue);
            string manualIssue = manual == null ? DoctorPower.NeedCell : new DoctorPower.Supply(shop,manual).Issue(4);
            string aedIssue = aed == null ? DoctorPower.NeedCell : new DoctorPower.Supply(shop,aed).Issue(4);
            return Texts.T(manualIssue == null || aedIssue == null ? "Starter instruments fitted and powered." :
                manual != null ? manualIssue : aedIssue);
        }

        internal static bool StaysFitted(GameItem device)
        {
            GameInventory slots = device?.parentInventory;
            GameItem rack = slots?.GetParentItem();
            if (rack == null || !AccessibleStock(rack) || !AccessibleStock(device)) return false;
            foreach (var grid in EquipmentGrids(rack))
                if (grid == slots) return true;
            return false;
        }

        internal static GameItem FittedAlongside(GameItem device, string key)
        {
            return StaysFitted(device) ? FindFitted(device.parentInventory.GetParentItem(),key) : null;
        }

        private static IEnumerable<GameInventory> EquipmentGrids(GameItem rack)
        {
            if (rack?.identifier == Rack && RackGrid(rack) is GameInventory main) yield return main;
            if (rack?.identifier != "hypertech_bay" ||
                !(rack.contentWindow?.childElement is MachineryPanelRow panels) ||
                !(panels.GetPanel("storage")?.content is MachineryTabs tabs)) yield break;
            // Only the bay's native storage pages, never a nested bag or a machine socket.
            for (int i=0; tabs.GetTabInventory(i) is GameInventory grid; i++) yield return grid;
        }

        private static GameItem FindFitted(GameItem rack, string key)
        {
            foreach (var slots in EquipmentGrids(rack))
                foreach (GameItem item in slots.childItems)
                    if (item.parentInventory == slots && item.identifier == key && AccessibleStock(item)) return item;
            return null;
        }

        private static GameItem FindStockItem(Func<GameItem,bool> matches)
        {
            var shop = EmporiumEntry.Instance;
            return GraphUtils.FindChildType(shop.invElement, matches, AccessibleStock) ??
                GraphUtils.FindChildType(shop.backInvinvElement, matches, AccessibleStock) ??
                GraphUtils.FindChildType(shop.backInvinvElementCounter, matches, AccessibleStock);
        }

        internal static IEnumerable<GameItem> StockItems()
        {
            // The counter, trash and customer inventories cannot supply the clinic.
            // Root scans also find items inside a player's bag or the rack itself.
            var shop = EmporiumEntry.Instance;
            var stock = new HashSet<GameItem>();
            foreach (GameInventory grid in new GameInventory[] { shop.invElement, shop.backInvinvElement, shop.backInvinvElementCounter })
            {
                if (grid == null) continue;
                foreach (GameItem item in GraphUtils.FindAllChildrenType<GameItem>(grid, AccessibleStock, AccessibleStock))
                    if (stock.Add(item)) yield return item;
            }
        }

        private static bool AccessibleStock(GameItem item)
        {
            return GeneralHelper.IsItemOwned(item) && !item.IsTag("ITEM_BEHIND_LOCK_TAG");
        }

        internal static bool PlaceInStock(GameItem item)
        {
            var shop = EmporiumEntry.Instance;
            return TryPlace(shop.invElement, item) || TryPlace(shop.backInvinvElement, item) ||
                TryPlace(shop.backInvinvElementCounter, item);
        }

        internal static bool PlaceStarterSupply(GameItem item)
        {
            foreach (GameItem cabinet in StockItems())
                if (cabinet.identifier == DoctorMedicineCabinet.Id && DoctorMedicineCabinet.TryStore(cabinet,item))
                    return true;
            return PlaceInStock(item);
        }

        private static bool FitInstrument(GameInventory destination, GameItem item, bool starterLayout = false)
        {
            if (!EquipmentHousing.TryGetValue(item.identifier, out var housing)) return TryPlace(destination, item);
            int x = housing.X, y = housing.Y;
            if (starterLayout) switch (item.identifier)
            {
                case Monitor: x = 1; y = 1; break;
                case Aed: x = 6; y = 1; break;
                case Probe: x = 10; y = 2; break;
                case Cuff: x = 13; y = 2; break;
                case Thermometer: x = 14; y = 5; break;
                case BagMask: x = 10; y = 5; break;
            }
            if (destination is GameGridInventory grid)
            {
                var shape = new GridShapeBuilder(item.modifiedShape).SetTransform(x, y, false, 0);
                var slot = grid.TryInventorySlot(item, 1, shape, null);
                if (slot != null && slot.inventory == grid && slot.numTransfer > 0 && slot.TryAcceptOnce(1) == 1) return true;
            }
            return TryPlace(destination, item);
        }

        internal static bool TryPlace(GameInventory destination, GameItem item)
        {
            // One issued unit at a time. Native placement first checks a legal slot,
            // then moves the original unit (or stacks an ordinary consumable).
            if (destination == null) return false;
            SlotMarker slot = destination.TryFindOneValidInventorySlot(item);
            if (slot == null) return false;
            if (slot.inventory == destination) return slot.TryAcceptOnce(1) == 1;

            // Other mods or shop upgrades may route the first suggested slot
            // into a container. Unfitting must put the unit on the shelf itself.
            var grid = destination as GameGridInventory;
            if (grid == null) return false;
            var shape = new GridShapeBuilder(item.modifiedShape);
            for (int rotation = 0; rotation < 4; rotation++)
                for (int y = 0; y < grid.inventoryShape.height; y++)
                    for (int x = 0; x < grid.inventoryShape.width; x++)
                    {
                        shape.SetTransform(x, y, false, rotation);
                        slot = grid.TryInventorySlot(item, 1, shape, null);
                        if (slot != null && slot.inventory == grid && slot.numTransfer > 0 && slot.TryAcceptOnce(1) == 1) return true;
                    }
            return false;
        }
    }
}
