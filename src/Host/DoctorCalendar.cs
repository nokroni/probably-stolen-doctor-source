using System.Collections.Generic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorCalendar
    {
        internal enum Cohort { Food, Water, Ice, Mining, Medical, Construction, Power, Blackout, Tourist, Oxymore, Violence, Relief, Household }

        internal readonly struct Event
        {
            internal readonly string Id;
            internal readonly Cohort Group;
            internal readonly int StartDay, Remaining, Strength;
            internal readonly bool Signature;

            internal Event(string id,Cohort group,int startDay,int remaining,int strength,bool signature)
            {
                Id=id; Group=group; StartDay=startDay; Remaining=remaining; Strength=strength; Signature=signature;
            }
        }

        private static readonly (string Id,Cohort Group,int Strength,bool Signature)[] Rules =
        {
            ("badNutrifruitHarvest",Cohort.Food,40,false), ("seedShortage",Cohort.Food,20,false),
            ("medicalSuppliesShortage",Cohort.Medical,40,false),
            ("water_treatment_breakdown",Cohort.Water,40,true), ("scheduled_treatment_maintenance",Cohort.Water,20,false),
            ("miner_return_ice_asteroid",Cohort.Ice,20,false), ("miningExpeditionReturn",Cohort.Mining,20,false),
            ("storeroom_excavated",Cohort.Household,0,false), ("construction_project",Cohort.Construction,40,false),
            ("powerShortage",Cohort.Power,20,false), ("powerPlantMaintenance",Cohort.Power,20,false),
            ("stationWideBlackout",Cohort.Blackout,40,false), ("cruiseShipDocked",Cohort.Tourist,40,false),
            ("oxymoreWave",Cohort.Oxymore,40,true), ("lower_level_mob_justice",Cohort.Violence,40,false),
            ("meteorShower",Cohort.Construction,40,false), ("nutrifruitHarvest",Cohort.Food,0,false),
            ("ll_riot",Cohort.Violence,20,false), ("ll_worker_strike",Cohort.Food,20,false),
            ("ul_medical_aid",Cohort.Relief,20,false), ("ul_household_relief",Cohort.Household,0,false)
        };

        internal static IReadOnlyList<Event> Current(bool visibleOnly = false)
        {
            var station=StoreStation.Instance;
            var calendar=station?.storeEventManager;
            if (calendar == null) return System.Array.Empty<Event>();
            // The native Calendar uses the same visibility flags, including Unsubscribed.
            var visible=visibleOnly ? calendar.GetActiveEventOnDay(station.dayCounter,true,true) : null;
            var result=new List<Event>();
            foreach (var rule in Rules)
            {
                var active=calendar.GetActiveEvent(rule.Id);
                if (active == null || active.duration <= 0 || active.startDay > station.dayCounter) continue;
                if (visibleOnly && (visible == null || !visible.Exists(shown => shown?.identifier == rule.Id &&
                    shown.startDay == active.startDay))) continue;
                result.Add(new Event(rule.Id,rule.Group,active.startDay,active.duration,rule.Strength,rule.Signature));
            }
            return result;
        }

        internal static string Witness(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var rule in Rules)
            {
                if (rule.Id != id || rule.Strength == 0) continue;
                return rule.Group switch
                {
                    Cohort.Food => "Food's been harder to get this week.",
                    Cohort.Water => "I've been in line for water since the start of the shift.",
                    Cohort.Ice => "I just got back with the ice crew.",
                    Cohort.Mining => "The dig crew got back this morning.",
                    Cohort.Medical => "The usual clinic was short of supplies.",
                    Cohort.Construction => "The site's been running extra shifts.",
                    Cohort.Power => "We were on the maintenance shift.",
                    Cohort.Blackout => "The lights went out on our deck.",
                    Cohort.Tourist => "We got off the ship this morning.",
                    Cohort.Oxymore => "People on our shift have been sharing injectors.",
                    Cohort.Violence => "It happened near the crowd downstairs.",
                    Cohort.Relief => "The relief team sent us to get checked.",
                    _ => null
                };
            }
            return null;
        }
    }
}
