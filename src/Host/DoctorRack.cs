namespace ProbablyStolenDoctor.Host
{
    internal sealed class Instrument
    {
        public readonly string Id, Name, Function;
        public readonly int License, MonitorModel;
        public Instrument(string id, string name, string function, int license, int model = 0)
        {
            Id = id; Name = name; Function = function; License = license; MonitorModel = model;
        }
    }

    internal static class DoctorRack
    {
        internal static readonly Instrument[] Instruments =
        {
            new Instrument(DoctorKit.Monitor, "M2 bedside monitor", "Single-lead ECG and sensor inputs", 1, 2),
            new Instrument(DoctorKit.Probe, "Finger pulse probe", "Pulse, oxygen saturation and pleth", 1),
            new Instrument(DoctorKit.Cuff, "Pressure cuff", "On-demand blood pressure", 1),
            new Instrument(DoctorKit.BagMask, "Bag and mask", "Attendant-assisted breathing", 1),
            new Instrument(DoctorKit.Aed, "Portable AED", "Analyze rhythm and deliver an advised shock", 1),
            new Instrument(DoctorKit.Monitor3, "M3 diagnostic monitor", "Save and compare a six-second ECG strip", 2, 3),
            new Instrument(DoctorKit.Monitor4, "M4 critical care monitor", "Strip memory and automatic cuff cycles", 3, 4),
            new Instrument(DoctorKit.Station, "Station control module", "Record and compare two bedside observations", 4),
            new Instrument(DoctorKit.ManualDefib, "Manual defibrillator", "Select shock energy in joules", 2)
        };
        static DoctorRack()
        {
            var devices = new System.Collections.Generic.List<Instrument>(Instruments);
            foreach (var device in CriticalDevice.All)
                devices.Add(new Instrument(device.Id, device.Name, device.Description, device.Tier));
            devices.Add(new Instrument(DoctorKit.Thermometer, "Mercury thermometer",
                "A glass thermometer for manual temperature checks.", 1));
            devices.Add(new Instrument(DoctorKit.DigitalThermometer, "Digital thermometer",
                "A handheld thermometer that gives a quick reading.", 3));
            devices.Add(new Instrument(DoctorKit.ThermalMonitor, "Thermal monitor",
                "Tracks temperature continuously when connected to a powered M4.", 4));
            Instruments = devices.ToArray();
        }
        private static readonly int[] Fees = {0, 125, 150, 175};
        private static PlayerStore store;
        public static PlayerStore ActiveStore { get { return store; } }
        public static void Bind(PlayerStore active) { store = active; }
        public static bool InShop { get { return store != null; } }
        public static int Tier { get { return InShop ? DoctorLicenseProgress.CurrentGrade : 1; } }
        public static int Cases { get { return InShop ? DoctorLicenseProgress.CompletedCases : 0; } }
        public static int Balance { get { return InShop ? store.playerCash : 0; } }
        public static int NextFee { get { return Tier < 4 ? Fees[Tier] : 0; } }
        public static int NextCases => DoctorLicenseProgress.TargetForNextGrade(Tier);
        private static string AppointmentKey { get { return "clinic.license-appointment." + (Tier + 1); } }
        public static bool Qualified { get { return InShop && Tier < 4 && Cases >= NextCases; } }

        public static void RecordHandover()
        {
            if (!InShop) return;
            int cases = Cases + 1;
            string farewell = cases == 40 ? "silva.farewell-due" : null;
            // R2: Silva's counter visits A and B come the first morning after paid handovers 26 and 34.
            string counterVisit = cases == 26 ? "silva.visit-a-due" : cases == 34 ? "silva.visit-b-due" : null;
            string appointment = Tier < 4 && cases == NextCases ? AppointmentKey : null;
            int oldFarewell = farewell == null ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId, farewell, 0);
            int oldVisit = counterVisit == null ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId, counterVisit, 0);
            int oldAppointment = appointment == null ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId, appointment, 0);
            try
            {
                if (farewell != null) ModHelper.SetModDataInt(DoctorMod.ModId, farewell, StoreStation.Instance.dayCounter + 1);
                if (counterVisit != null) ModHelper.SetModDataInt(DoctorMod.ModId, counterVisit, StoreStation.Instance.dayCounter + 1);
                if (appointment != null) ModHelper.SetModDataInt(DoctorMod.ModId, appointment, StoreStation.Instance.dayCounter + 1);
                ModHelper.SetModDataInt(DoctorMod.ModId, DoctorLicenseProgress.CasesKey, cases);
            }
            catch
            {
                if (farewell != null) ModHelper.SetModDataInt(DoctorMod.ModId, farewell, oldFarewell);
                if (counterVisit != null) ModHelper.SetModDataInt(DoctorMod.ModId, counterVisit, oldVisit);
                if (appointment != null) ModHelper.SetModDataInt(DoctorMod.ModId, appointment, oldAppointment);
                throw;
            }
        }
        public static bool OfficerDue(int day)
        {
            // Older saves that already qualify can be served at the next queue generation.
            return Qualified && day >= ModHelper.GetModDataInt(DoctorMod.ModId, AppointmentKey, day);
        }
        public static void DeferOfficer(int day)
        {
            if (Qualified) ModHelper.SetModDataInt(DoctorMod.ModId, AppointmentKey, day + 7);
        }
        public static bool PayOfficer(int expectedTier)
        {
            if (Tier != expectedTier || !OfficerDue(StoreStation.Instance.dayCounter) || Balance < NextFee) return false;
            int before = Balance, fee = NextFee;
            try
            {
                ModHelper.SetModDataInt(DoctorMod.ModId, DoctorLicenseProgress.TierKey, expectedTier + 1);
                ModHelper.AddCredit(-fee, false);
                if (Qualified) ModHelper.SetModDataInt(DoctorMod.ModId, AppointmentKey, StoreStation.Instance.dayCounter + 1);
                if (expectedTier < 3)
                    ModHelper.SetModDataInt(DoctorMod.ModId, "silva.workshop-due." + (expectedTier + 1), StoreStation.Instance.dayCounter + 1);
                return true;
            }
            catch
            {
                store.playerCash = before;
                ModHelper.SetModDataInt(DoctorMod.ModId, DoctorLicenseProgress.TierKey, expectedTier);
                return false;
            }
        }
        public static bool Mounted(string id) { return InShop && DoctorKit.IsMounted(store, id); }
        public static bool InStock(string id) { return InShop && DoctorKit.Owns(store, id); }
        internal static bool Licensed(string id)
        {
            foreach (Instrument device in Instruments)
                if (device.Id == id) return InShop && Tier >= device.License;
            return false;
        }
        public static int Model
        {
            get
            {
                if (Mounted(DoctorKit.Monitor4)) return 4;
                if (Mounted(DoctorKit.Monitor3)) return 3;
                return Mounted(DoctorKit.Monitor) ? 2 : 0;
            }
        }
        private static string MonitorIssue()
        {
            if (MonitorId == null) return "Fit a bedside monitor.";
            return DoctorPower.MonitorReady(store,MonitorId) ? null : "Check power to the bedside monitor.";
        }

        private static string SupportIssue(bool needsDefibrillator)
        {
            string basic = DoctorCriticalEquipment.BasicRackIssue();
            if (basic != null) return basic;
            if (!needsDefibrillator) return MonitorIssue();
            if (DefibId == null) return "Fit a defibrillator.";
            return DoctorPower.CanRunInAnyOrder(store,new[] {
                new DoctorPower.Draw(MonitorId,1,4), new DoctorPower.Draw(DefibId,4,2)
            }) ? null : "The rack needs more power for this call. Check cells and grid credit.";
        }
        public static bool ShopReady => SupportIssue(true) == null;
        internal static string MedicineFor(Clinic.MedicalCase family)
        {
            if (family == Clinic.MedicalCase.LowGlucose) return "glucorescue";
            return family == Clinic.MedicalCase.Infection ? "broadguard" : null;
        }
        internal static bool NeedsSampler(Clinic.MedicalCase family)
        {
            return family == Clinic.MedicalCase.Stroke || family == Clinic.MedicalCase.LowGlucose;
        }
        public static bool ReadyForReferral(int seed, int tier)
        {
            if (!InShop) return false;
            int index = Clinic.CriticalCatalog.IndexForSeed(seed);
            return index >= 0 ? DoctorCriticalEquipment.Ready(index) && DoctorSupplies.CriticalReady(index) :
                ReferralIssue(seed,tier) == null;
        }

        internal static string ReferralIssue(int seed, int tier)
        {
            if (seed == Clinic.ClinicSession.RevolutionWoundSeed)
                return DoctorSupplies.RevolutionDressingReady() ? null : "Stock a bandage or a tilapia skin graft.";
            int cardiovascular=Clinic.ClinicSession.CardiovascularIndex(seed);
            if (cardiovascular>=0)
            {
                if (tier < Clinic.ClinicSession.CardiovascularGrade(cardiovascular)) return "A higher clinic grade is required.";
                if (MonitorIssue() is string monitorIssue) return monitorIssue;
                if (!Mounted(DoctorKit.Cuff)) return "Fit a pressure cuff.";
                bool pump=cardiovascular==(int)Clinic.CardiovascularPresentation.PumpFailure ||
                    cardiovascular==(int)Clinic.CardiovascularPresentation.CardiogenicShock;
                return pump && !Mounted(DoctorKit.BagMask) ? "Fit a bag and mask." : null;
            }
            if (Clinic.ClinicSession.IsBuildingSecondOpinion(seed))
            {
                if (tier < 3) return "Grade III license required.";
                if (Model < 3) return "Fit an M3 or M4 monitor.";
                if (!Mounted(DoctorCriticalEquipment.Item(Clinic.CriticalGear.TwelveLead)))
                    return "Fit a 12-lead recorder.";
                if (!DoctorCriticalEquipment.Available(Clinic.CriticalGear.TwelveLead))
                    return "Check power to the bedside monitor.";
            }
            var family = Clinic.ClinicSession.MedicalCaseForSeed(seed);
            if (family != Clinic.MedicalCase.None)
            {
                if (Clinic.ClinicSession.IsUrgentComplaintSeed(seed) && tier < 2) return "Grade II license required.";
                if (family == Clinic.MedicalCase.SickScavenger)
                    return seed != Clinic.ClinicSession.SickLowerCitizenSeed && !Mounted(DoctorKit.BagMask)
                        ? "Fit a bag and mask." : null;
                if (family == Clinic.MedicalCase.Coronary)
                {
                    string issue = MonitorIssue() ?? (tier >= 3 ? SupportIssue(true) : null);
                    if (issue != null) return issue;
                }
                return DoctorSupplies.ReadinessIssue(MedicineFor(family), NeedsSampler(family));
            }
            if (Clinic.ClinicSession.AllowsUnpoweredCare(seed,tier)) return null;
            return SupportIssue(Clinic.ClinicSession.NeedsDefibrillator(seed,tier));
        }
        public static string MonitorId
        {
            get
            {
                switch (Model)
                {
                    case 4: return DoctorKit.Monitor4;
                    case 3: return DoctorKit.Monitor3;
                    case 2: return DoctorKit.Monitor;
                    default: return null;
                }
            }
        }
        public static string DefibId
        {
            get
            {
                bool manual = Mounted(DoctorKit.ManualDefib);
                if (manual && DoctorPower.Ready(store, DoctorKit.ManualDefib)) return DoctorKit.ManualDefib;
                if (Mounted(DoctorKit.Aed)) return DoctorKit.Aed;
                return manual ? DoctorKit.ManualDefib : null;
            }
        }
        public static string Move(Instrument instrument)
        {
            if (!InShop) return "No matching instrument in shop inventory.";
            if (Mounted(instrument.Id)) return DoctorKit.Unmount(store, instrument.Id)
                ? "Returned to shop inventory." : "Make room in the shop inventory first.";
            if (instrument.MonitorModel > 0 && Model > 0) return "Return the fitted monitor before changing models.";
            if ((instrument.Id == DoctorKit.Aed && Mounted(DoctorKit.ManualDefib)) ||
                (instrument.Id == DoctorKit.ManualDefib && Mounted(DoctorKit.Aed)))
                return "Return the fitted defibrillator before changing models.";
            return DoctorKit.Mount(store, instrument.Id) ? "Fitted to the resuscitation bed." : "No matching instrument in shop inventory.";
        }
    }
}
