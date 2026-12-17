using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorCalendarPrep
    {
        internal enum Readiness { Mounted, InStock, NoPower, Missing, Monitor }
        internal readonly struct DeviceCheck
        {
            internal readonly string Id, Name, Detail;
            internal readonly Readiness Status;
            internal DeviceCheck(string id,string name,Readiness status,string detail)
            {
                Id=id;
                Name=Texts.T(name);
                Status=status;
                Detail=Format(detail,name);
            }
        }

        // Both the condensed checklist and the plain text notice use this one inventory snapshot.
        internal sealed class Forecast
        {
            internal readonly string Outlook, Supplies, Notice;
            internal readonly DeviceCheck[] Devices;
            internal Forecast(string outlook,DeviceCheck[] devices=null,string supplies="",string separator="\n")
            {
                Outlook=outlook;
                Devices=devices ?? Array.Empty<DeviceCheck>();
                Supplies=supplies;
                Notice=devices==null ? outlook : outlook + separator +
                    string.Format(Texts.T("Devices · {0}"),string.Join(" · ",devices.Select(d=>d.Detail))) + supplies;
            }
        }

        internal static string Notice(string separator = "\n") => Current(separator)?.Notice;

        internal static Forecast Current(string separator = "\n")
        {
            var events = DoctorCalendar.Current(visibleOnly: true);
            var forecast = events.Where(entry => entry.Strength > 0)
                .OrderByDescending(entry => entry.Signature && entry.Remaining == 1)
                .ThenByDescending(entry => entry.Strength)
                .ThenBy(entry => entry.Id, StringComparer.Ordinal)
                .GroupBy(entry => entry.Group).Take(2).Select(group => Recommendations(group.First())).ToArray();
            if (forecast.Length == 0) return null;

            string outlook = string.Join(" · ", forecast.Select(entry => Texts.T(entry.Outlook)));
            var devices = Priorities(forecast.Select(entry => entry.Devices)).Take(5).Select(Device).ToArray();
            string stock = string.Join(" · ", Priorities(forecast.Select(entry => entry.Supplies)).Take(4).Select(Supply));
            string supplies = stock.Length == 0 ? "" : separator + string.Format(Texts.T("Supplies · {0}"), stock);
            string electrical = events.Any(entry => entry.Group == DoctorCalendar.Cohort.Blackout)
                ? separator + Texts.T(CurrentConverterHelper.IsBlackedOut()
                    ? "Grid down. Check your Energy Cells."
                    : "Grid power is available at the shop.")
                : "";
            return new Forecast(outlook,devices,supplies+electrical,separator);
        }

        private static IEnumerable<string> Priorities(IEnumerable<string[]> recommendations) =>
            recommendations.SelectMany(items => items.Select((id, rank) => (Id: id, Rank: rank)))
                .OrderBy(entry => entry.Rank).Select(entry => entry.Id).Distinct();

        private static (string Outlook, string[] Devices, string[] Supplies) Recommendations(DoctorCalendar.Event active)
        {
            int grade = DoctorRack.Tier;
            string thermometer = DoctorRack.Mounted(DoctorKit.DigitalThermometer)
                ? DoctorKit.DigitalThermometer : DoctorKit.Thermometer;
            string monitor = DoctorRack.MonitorId ?? DoctorKit.Monitor;
            string diagnostic = DoctorRack.Model >= 3 ? monitor : DoctorKit.Monitor3;
            string pump = DoctorCriticalEquipment.Item(CriticalGear.Pump);
            string ventilator = DoctorCriticalEquipment.Item(CriticalGear.Ventilator);
            string recorder = DoctorCriticalEquipment.Item(CriticalGear.TwelveLead);
            string ultrasound = DoctorCriticalEquipment.Item(CriticalGear.Ultrasound);
            string bloodStation = DoctorCriticalEquipment.Item(CriticalGear.BloodStation);
            string[] noSupplies = Array.Empty<string>();
            string[] fluids = { "doctor_clearflow", DoctorSupplies.Syringe };
            string[] bronchodilator = { "doctor_pulselift", DoctorSupplies.Syringe };
            return active.Group switch
            {
                DoctorCalendar.Cohort.Food => ("Missed meals and fainting", grade >= 2
                    ? new[]{DoctorSupplies.Meter, DoctorSupplies.Tray, diagnostic, pump, DoctorKit.Cuff}
                    : new[]{DoctorSupplies.Meter, DoctorSupplies.Tray, DoctorKit.Cuff},
                    grade >= 2 ? new[]{"doctor_glucorescue", DoctorSupplies.Syringe, "doctor_clearflow"}
                        : new[]{"doctor_glucorescue", DoctorSupplies.Syringe}),
                DoctorCalendar.Cohort.Water => ("Stomach complaints and fainting", grade < 2
                    ? new[]{DoctorSupplies.Meter, DoctorKit.Cuff, monitor}
                    : grade >= 3 && active.Signature
                        ? new[]{pump, diagnostic, DoctorSupplies.Tray, DoctorCriticalEquipment.Item(CriticalGear.Laboratory), DoctorSupplies.Meter}
                        : new[]{pump, diagnostic, DoctorSupplies.Tray, DoctorSupplies.Meter},
                    grade < 2 ? noSupplies : fluids),
                DoctorCalendar.Cohort.Ice => ("Cold exposure and sore hands", new[]{thermometer, DoctorKit.Cuff, monitor},
                    new[]{Dressing()}),
                DoctorCalendar.Cohort.Mining => ("Breathing complaints and strains", grade >= 2
                    ? new[]{DoctorKit.BagMask, DoctorKit.Probe, DoctorSupplies.Tray, DoctorKit.Cuff} : new[]{DoctorKit.Cuff},
                    grade >= 2 ? bronchodilator : noSupplies),
                DoctorCalendar.Cohort.Medical => ("Delayed care and breathing complaints", grade < 2
                    ? new[]{DoctorSupplies.Tray, DoctorKit.Probe} : grade >= 3
                        ? new[]{DoctorSupplies.Tray, DoctorKit.Probe, DoctorKit.BagMask, DoctorKit.Monitor4, ventilator}
                        : new[]{DoctorSupplies.Tray, DoctorKit.Probe, DoctorKit.BagMask},
                    grade >= 2 ? new[]{"doctor_broadguard", DoctorSupplies.Syringe, "doctor_pulselift"}
                        : new[]{"doctor_broadguard", DoctorSupplies.Syringe}),
                DoctorCalendar.Cohort.Construction => ("Dust exposure, heat and work injuries", grade < 2
                    ? new[]{thermometer, DoctorKit.Cuff, monitor}
                    : new[]{thermometer, DoctorKit.BagMask, DoctorSupplies.Tray, diagnostic, pump},
                    grade >= 2 ? new[]{"doctor_pulselift", DoctorSupplies.Syringe, Dressing(), "doctor_clearflow"} : new[]{Dressing()}),
                DoctorCalendar.Cohort.Power => ("Heat exposure and faintness", grade >= 2
                    ? new[]{thermometer, DoctorSupplies.Meter, pump, diagnostic, DoctorSupplies.Tray}
                    : new[]{thermometer, DoctorSupplies.Meter, DoctorKit.Cuff},
                    grade >= 2 ? fluids : noSupplies),
                DoctorCalendar.Cohort.Blackout => ("Breathing and temperature complaints", grade >= 3
                    ? new[]{thermometer, DoctorSupplies.Meter, DoctorKit.BagMask, DoctorKit.Monitor4, ventilator}
                    : new[]{thermometer, DoctorSupplies.Meter, DoctorKit.BagMask, monitor}, noSupplies),
                DoctorCalendar.Cohort.Tourist => (grade >= 2 ? "After travel: nausea, fainting, rashes and palpitations"
                    : "Travel-related stomach complaints and fainting", grade >= 2
                    ? new[]{DoctorSupplies.Meter, DoctorKit.Cuff, recorder, DoctorSupplies.Tray, monitor}
                    : new[]{DoctorSupplies.Meter, DoctorKit.Cuff, monitor}, grade switch
                    {
                        >= 4 => new[]{"doctor_pulselift", DoctorSupplies.Syringe, DoctorSupplies.Heparin},
                        >= 2 => bronchodilator,
                        _ => noSupplies
                    }),
                DoctorCalendar.Cohort.Oxymore => ("Breathing complaints and drowsiness", new[]{DoctorKit.BagMask, DoctorKit.Probe},
                    new[]{"pure_white_injector"}),
                DoctorCalendar.Cohort.Violence => ("Cuts, bruises and breathing complaints", grade >= 2 && active.Id == "ll_riot"
                    ? new[]{DoctorKit.Cuff, DoctorKit.BagMask, DoctorKit.Probe, DoctorSupplies.Tray}
                    : grade >= 3 ? new[]{DoctorKit.Cuff, DoctorKit.BagMask, ultrasound, bloodStation}
                        : new[]{DoctorKit.Cuff, DoctorKit.BagMask},
                    grade >= 2 && active.Id == "ll_riot" ? new[]{Dressing(), "doctor_pulselift", DoctorSupplies.Syringe}
                        : grade >= 3 ? new[]{Dressing(), "blood_bag"} : new[]{Dressing()}),
                _ => ("Wound and breathing rechecks", new[]{DoctorKit.Probe, thermometer, DoctorSupplies.Tray},
                    new[]{"doctor_broadguard", DoctorSupplies.Syringe})
            };
        }

        private static string Dressing() => DoctorSupplies.NightShelfUnits(DoctorKit.Dressing) > 0 ? DoctorKit.Dressing :
            DoctorSupplies.NightShelfUnits(DoctorKit.Hemostatic) > 0 ? DoctorKit.Hemostatic :
            DoctorSupplies.NightShelfUnits("topical_bandage_item") > 0 ? "topical_bandage_item" : DoctorKit.Dressing;

        private static DeviceCheck Device(string id)
        {
            string name = id == DoctorSupplies.Meter ? "Glucose sampler" : id == DoctorSupplies.Tray ? "Syringe tray" :
                Array.Find(DoctorRack.Instruments, item => item.Id == id)?.Name;
            if (!DoctorRack.Mounted(id))
                return DoctorRack.InStock(id) ? new DeviceCheck(id,name,Readiness.InStock,"Fit {0}")
                    : new DeviceCheck(id,name,Readiness.Missing,"Get {0}");

            var channel = DoctorCriticalEquipment.Channels.FirstOrDefault(gear => DoctorCriticalEquipment.Item(gear) == id);
            if (channel != CriticalGear.None && !DoctorCriticalEquipment.Available(channel))
                return new DeviceCheck(id,name,Readiness.NoPower,"Check power for {0}.");

            string monitor = id == DoctorKit.Probe ? DoctorRack.MonitorId ?? DoctorKit.Monitor : id;
            if ((monitor == DoctorKit.Monitor || monitor == DoctorKit.Monitor3 || monitor == DoctorKit.Monitor4) &&
                !DoctorPower.MonitorReady(DoctorRack.ActiveStore, monitor))
            {
                return id == DoctorKit.Probe ? new DeviceCheck(id,name,Readiness.Monitor,"{0} needs a powered monitor")
                    : new DeviceCheck(id,name,Readiness.NoPower,"Check power for {0}.");
            }
            return new DeviceCheck(id,name,Readiness.Mounted,"{0} ready");
        }

        private static string Supply(string id)
        {
            string name = id switch
            {
                DoctorSupplies.Syringe => "Sterile syringe",
                DoctorKit.Dressing => "Basic Bandage",
                DoctorKit.Hemostatic => "Hemostatic Bandage",
                "topical_bandage_item" => "Topical Medication Bandage",
                "doctor_glucorescue" => "GlucoRescue",
                "doctor_clearflow" => "ClearFlow",
                "doctor_pulselift" => "PulseLift",
                "doctor_broadguard" => "BroadGuard",
                DoctorSupplies.Heparin => "Heparin",
                "blood_bag" => "Blood Bag",
                _ => "Naloxgone"
            };
            return Format(DoctorSupplies.NightShelfUnits(id) > 0 ? "{0} ready" : "Restock {0}", name);
        }

        private static string Format(string pattern, string name) => string.Format(Texts.T(pattern), Texts.T(name));
    }
}
