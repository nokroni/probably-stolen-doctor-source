using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorCriticalEquipment
    {
        internal static readonly CriticalGear[] Channels = {
            CriticalGear.TwelveLead, CriticalGear.Manual, CriticalGear.Arterial, CriticalGear.Pump,
            CriticalGear.Ventilator, CriticalGear.BloodStation, CriticalGear.Ultrasound, CriticalGear.Surgery,
            CriticalGear.Monitor3, CriticalGear.Monitor4, CriticalGear.Laboratory, CriticalGear.Microsurgery, CriticalGear.Ecmo
        };
        internal static string Item(CriticalGear gear)
        {
            switch (gear)
            {
                case CriticalGear.TwelveLead: return "doctor_ecg_cart";
                case CriticalGear.Arterial: return "doctor_art_line";
                case CriticalGear.Manual: return DoctorKit.ManualDefib;
                case CriticalGear.Pump: return "doctor_infusion_pump";
                case CriticalGear.Ventilator: return "doctor_ventilator";
                case CriticalGear.Ecmo: return "doctor_ecmo";
                case CriticalGear.BloodStation: return "doctor_blood_station";
                case CriticalGear.Ultrasound: return "doctor_ultrasound";
                case CriticalGear.Surgery: return "doctor_surgery_core";
                case CriticalGear.Microsurgery: return "doctor_microsurgery_cradle";
                case CriticalGear.Laboratory: return "doctor_bedside_lab";
                case CriticalGear.Monitor3: return DoctorRack.Model >= 3 ? DoctorRack.MonitorId : null;
                case CriticalGear.Monitor4: return DoctorRack.Model >= 4 ? DoctorRack.MonitorId : null;
                default: return null;
            }
        }
        private static string Source(CriticalGear gear,string device)
        {
            if (gear == CriticalGear.Microsurgery) return Item(CriticalGear.Surgery);
            return gear == CriticalGear.Arterial || gear == CriticalGear.TwelveLead ? DoctorRack.MonitorId : device;
        }
        private static double Units(string id)
        {
            foreach (var device in CriticalDevice.All) if (device.Id == id) return device.Cost;
            return 1;
        }
        internal static bool Available(CriticalGear gear)
        {
            return Connected(gear,out bool ready,out _) && ready;
        }
        internal static bool Connected(CriticalGear gear,out bool ready,out string issue)
        {
            string device = Item(gear), power = Source(gear,device);
            bool fitted = device != null && power != null && DoctorRack.Mounted(device);
            if (gear == CriticalGear.Microsurgery) fitted = fitted && DoctorRack.Mounted(power);
            var supply = fitted ? DoctorPower.ReadSupply(DoctorRack.ActiveStore,power) : default;
            issue = supply.Issue();
            bool connected = issue == null;
            if (connected) issue = supply.Issue(Units(device));
            ready = issue == null;
            return connected;
        }
        internal static bool Spend(CriticalGear gear, double units)
        {
            return units > 0 && Available(gear) && DoctorPower.TrySpendEnergy(DoctorRack.ActiveStore, Source(gear,Item(gear)), units);
        }
        internal static bool RunPoweredOperation(CriticalGear gear,double units,System.Func<bool> commit)
        {
            return units > 0 && Available(gear) && DoctorPower.TryRunPoweredOperation(
                DoctorRack.ActiveStore,Source(gear,Item(gear)),units,commit);
        }
        internal static bool Ready(int index) => ReadinessIssue(index,out _) == null;

        internal static string DispatchIssue(int index)
        {
            string issue = ReadinessIssue(index,out string deviceId);
            if (deviceId == null) return Texts.T(issue);
            foreach (var instrument in DoctorRack.Instruments)
                if (instrument.Id == deviceId)
                    return string.Format(Texts.T(issue),Texts.T(instrument.Name));
            return Texts.T(issue);
        }

        internal static string BasicRackIssue()
        {
            if (DoctorRack.MonitorId == null) return "Fit a bedside monitor.";
            if (!DoctorRack.Mounted(DoctorKit.Cuff)) return "Fit a pressure cuff.";
            if (!DoctorRack.Mounted(DoctorKit.Probe)) return "Fit a finger probe.";
            return DoctorRack.Mounted(DoctorKit.BagMask) ? null : "Fit a bag and mask.";
        }

        private static string ReadinessIssue(int index,out string deviceId)
        {
            deviceId = null;
            if (DoctorRack.Tier < CriticalCatalog.Tier(index)) return "A higher clinic grade is required.";
            string basic = BasicRackIssue();
            if (basic != null) return basic;
            var gear = CriticalCatalog.RequiredGear(index);
            bool chase = CriticalCatalog.IsChase(index);
            string monitor = DoctorRack.MonitorId;
            // Forecast each observation separately so a converter is billed at its native rate.
            var draws = new List<DoctorPower.Draw> { new DoctorPower.Draw(monitor,1,6) };
            foreach (var channel in Channels)
            {
                if ((gear & channel) == 0) continue;
                if (!Connected(channel,out bool powered,out _) || !powered)
                {
                    string device = Item(channel);
                    if (device == null)
                        return channel == CriticalGear.Monitor4 ? "Fit an M4 monitor." : "Fit an M3 or M4 monitor.";
                    deviceId = !DoctorRack.Mounted(device) ? device : Source(channel,device);
                    return DoctorRack.Mounted(deviceId) ? "Check power for {0}." : "Fit {0} to the bedside rack.";
                }
                if (chase && channel == CriticalGear.Manual) continue; // All CHASE defibrillator draws are budgeted below.
                string id = Item(channel), source = Source(channel,id);
                draws.Add(new DoctorPower.Draw(source,Units(id),2));
            }
            if (chase)
                draws.Add(new DoctorPower.Draw(DoctorRack.DefibId,360/50.0,
                    ClinicSession.RefractoryFullPowerAttempts * ClinicSession.ChaseReperfusionRuns));
            else if (CriticalCatalog.NeedsShock(index))
                draws.Add(new DoctorPower.Draw(DoctorRack.DefibId,8,index == 7 || index == 41 ? 3 : 2));
            if (DoctorPower.CanRunInAnyOrder(DoctorRack.ActiveStore,draws)) return null;
            if ((chase || CriticalCatalog.NeedsShock(index)) && DoctorRack.DefibId == null) return "Fit a defibrillator.";
            return "The rack needs more power for this call. Check cells and grid credit.";
        }
    }
}
