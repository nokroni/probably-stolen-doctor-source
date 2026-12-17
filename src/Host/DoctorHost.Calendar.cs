using System;
using ProbablyStolenDoctor.Clinic;
using Cohort = ProbablyStolenDoctor.Host.DoctorCalendar.Cohort;
using static ProbablyStolenDoctor.Clinic.CriticalCatalog;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string CalendarEventSuffix = ".calendar-event", CalendarStartSuffix = ".calendar-start";
        private const int AbdominalSlot = 5, ChestWallSlot = 4, LowGlucoseSlot = 2, InfectionSlot = 3;
        private const int SuspectedEmbolismSlot = 10, SvtSlot = 13, AfSlot = 14;

        private DoctorCalendarPrep.Forecast BedsideCalendarPrepNotice() => !shopLoaded || doctorStore == null || FirstClinicShift || ClinicHeldToday
            ? null : DoctorCalendarPrep.Current();

        private readonly struct CalendarChart
        {
            internal readonly int Index;
            internal readonly bool Medical;
            internal CalendarChart(int index,bool medical = false) { Index=index; Medical=medical; }
        }

        private static readonly CalendarChart[] FoodCases = { new CalendarChart(MissedMeal), new CalendarChart(BriefFaint),
            new CalendarChart(LunchPlain), new CalendarChart(LowGlucoseSlot,true), new CalendarChart(WaterQueue) };
        private static readonly CalendarChart[] WaterCases = { new CalendarChart(AbdominalSlot,true), new CalendarChart(BriefFaint),
            new CalendarChart(WaterQueue), new CalendarChart(PumpRoomCramps) };
        private static readonly CalendarChart[] MinorWaterCases = { new CalendarChart(BriefFaint), new CalendarChart(WaterQueue) };
        private static readonly CalendarChart[] IceCases = { new CalendarChart(ColdLocker), new CalendarChart(BrokenCrate) };
        private static readonly CalendarChart[] MiningCases = { new CalendarChart(FilterDust), new CalendarChart(ChestWallSlot,true) };
        private static readonly CalendarChart[] MedicalCases = { new CalendarChart(LaundryQueue), new CalendarChart(FilterDust),
            new CalendarChart(BunkhousePneumonia), new CalendarChart(InfectionSlot,true), new CalendarChart(BoilerWatch) };
        private static readonly CalendarChart[] ConstructionCases = { new CalendarChart(FilterDust), new CalendarChart(HotDeck),
            new CalendarChart(WaterQueue), new CalendarChart(ChestWallSlot,true), new CalendarChart(BrokenCrate),
            new CalendarChart(ForkliftTurn), new CalendarChart(CargoStrap) };
        private static readonly CalendarChart[] PowerCases = { new CalendarChart(HotDeck), new CalendarChart(BriefFaint),
            new CalendarChart(WaterQueue) };
        private static readonly CalendarChart[] BlackoutCases = { new CalendarChart(HotDeck), new CalendarChart(ColdLocker),
            new CalendarChart(AirLineBell), new CalendarChart(VentSmoke), new CalendarChart(BriefFaint) };
        private static readonly CalendarChart[] TouristCases = { new CalendarChart(BriefFaint), new CalendarChart(AbdominalSlot,true),
            new CalendarChart(CanteenSample), new CalendarChart(SvtSlot,true), new CalendarChart(AfSlot,true),
            new CalendarChart(SuspectedEmbolismSlot,true) };
        private static readonly CalendarChart[] OxymoreCases = { new CalendarChart(GalleyRelief), new CalendarChart(LockerOwned),
            new CalendarChart(LockerMixed), new CalendarChart(QuietPurchase) };
        private static readonly CalendarChart[] ViolenceCases = { new CalendarChart(BrokenCrate), new CalendarChart(ServiceRailFall),
            new CalendarChart(MaintenanceCart), new CalendarChart(ChestWallSlot,true) };
        private static readonly CalendarChart[] RiotCases = { new CalendarChart(BrokenCrate), new CalendarChart(ChestWallSlot,true), new CalendarChart(FilterDust) };
        private static readonly CalendarChart[] ReliefCases = { new CalendarChart(LaundryQueue), new CalendarChart(InfectionSlot,true) };

        private static CalendarChart[] CalendarCharts(DoctorCalendar.Event active) => active.Group switch
        {
            Cohort.Food => FoodCases,
            Cohort.Water => active.Signature ? WaterCases : MinorWaterCases,
            Cohort.Ice => IceCases,
            Cohort.Mining => MiningCases,
            Cohort.Medical => MedicalCases,
            Cohort.Construction => ConstructionCases,
            Cohort.Power => PowerCases,
            Cohort.Blackout => BlackoutCases,
            Cohort.Tourist => TouristCases,
            Cohort.Oxymore => OxymoreCases,
            Cohort.Violence => active.Id == "ll_riot" ? RiotCases : ViolenceCases,
            Cohort.Relief => ReliefCases,
            _ => Array.Empty<CalendarChart>()
        };

        private static string CalendarOccurrence(string id) => "clinic.calendar.last-offer."+id;

        private void SaveCalendarOffer(DoctorCalendar.Event active)
        {
            string mod=DoctorMod.ModId;
            ModHelper.SetModData(mod,VisitKey+CalendarEventSuffix,active.Id);
            ModHelper.SetModDataInt(mod,VisitKey+CalendarStartSuffix,active.StartDay);
            ModHelper.SetModDataInt(mod,CalendarOccurrence(active.Id),active.StartDay);
            if (log != null) log.Log("Doctor: calendar intake "+active.Id+", day "+visitDay+".");
            foreach (var visible in DoctorCalendar.Current(true))
                if (visible.Id == active.Id && visible.StartDay == active.StartDay)
                {
                    ModHelper.SetModDataBool(mod,VisitKey+".calendar-visible",true);
                    break;
                }
        }

        private string CalendarOfferId => ModHelper.GetModData(DoctorMod.ModId,VisitKey+CalendarEventSuffix,"");
        private string CalendarWitness() => ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".calendar-visible",false) ?
            DoctorCalendar.Witness(CalendarOfferId) : null;

        private static string CalendarRouteIssue(int seed)
        {
            int index=IndexForSeed(seed);
            if ((index is GalleyRelief or LockerOwned or LockerMixed) &&
                DoctorSupplies.NightShelfUnits(NativeMedicine.Naloxgone)==0)
                return String.Format(Texts.T("Restock {0}."),Texts.T("Naloxgone"));
            bool pulmonary=ClinicSession.IsPulmonaryTransferSeed(seed);
            int rhythm=ClinicSession.CardiovascularIndex(seed);
            if (pulmonary || rhythm is (int)CardiovascularPresentation.StableSvt or (int)CardiovascularPresentation.StableAf)
                if (!DoctorCriticalEquipment.Available(CriticalGear.TwelveLead)) return Texts.T("Fit a 12-lead recorder.");
            if (pulmonary)
            {
                if (!DoctorRack.Mounted(DoctorKit.Cuff)) return Texts.T("Fit a pressure cuff.");
                if (!DoctorRack.Mounted(DoctorSupplies.Tray)) return Texts.T("Fit the syringe tray.");
                if (DoctorSupplies.NightShelfUnits(DoctorSupplies.Heparin)==0 ||
                    DoctorSupplies.NightShelfUnits(DoctorSupplies.Syringe)==0)
                    return String.Format(Texts.T("Restock {0}."),Texts.T("Heparin")+" · "+Texts.T("Sterile syringe"));
            }
            if (index >= 0 && Get(index).Has(Care.Wound) &&
                !DoctorSupplies.CanFinishBandage(null,Get(index).Site,Get(index).Has(Care.Blood))) return Texts.T("Stock one more bandage.");
            return null;
        }

        private string CalendarAdmissionIssue() => CalendarOfferId.Length == 0 ||
            ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".admitted",false) ? null : CalendarRouteIssue(caseSeed);

        private bool TryDrawCalendar(int seed,int sequence,bool injuryOpportunity,
            out int selectedSeed,out DoctorCalendar.Event selected)
        {
            selectedSeed=0;
            selected=default;
            uint draw=(uint)ClinicSession.ReferralSeed(visitDay,doctorStore.runID+"/calendar-intake/v1");
            bool allowSevere=(draw/100)%100 < 10;
            int bestRank=0, bestFamily=int.MaxValue, bestSeen=int.MaxValue;
            uint bestTie=uint.MaxValue;
            CalendarChart best=default;
            foreach (var active in DoctorCalendar.Current())
            {
                if (active.Strength==0 || ModHelper.GetModDataInt(DoctorMod.ModId,CalendarOccurrence(active.Id),-1)==active.StartDay) continue;
                bool finalChance=active.Signature && active.Remaining==1;
                int rank=finalChance ? 100 : active.Strength;
                if (rank < bestRank || !finalChance && draw%100 >= active.Strength) continue;
                foreach (var chart in CalendarCharts(active))
                {
                    int index=chart.Index;
                    if (!chart.Medical && (Tier(index)>referralTier || IsAppointment(index))) continue;
                    if (chart.Medical && index==SuspectedEmbolismSlot && (referralTier<4 || !allowSevere)) continue;
                    int candidateSeed=ChartSeed(seed,chart);
                    int family=chart.Medical ? MedicalReferralFamilies[index] : Family(index);
                    int lastFamily=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-family."+family,0);
                    if (lastFamily>0 && sequence-lastFamily<=3) continue;
                    bool injury=chart.Medical ? index is ChestWallSlot or InfectionSlot : IsInjuryChart(index);
                    if (injury && (!injuryOpportunity || !CalendarInjurySpaced(chart,sequence))) continue;
                    bool severe=chart.Medical ? index==SuspectedEmbolismSlot : Acuity(index,Get(index),referralTier,draw)>=CaseAcuity.Hard;
                    if (severe && !allowSevere) continue;
                    int seen=ModHelper.GetModDataInt(DoctorMod.ModId,CalendarCaseHistory(chart),0);
                    uint tie=(uint)ClinicSession.ReferralSeed(visitDay,active.Id+"/"+candidateSeed);
                    if (rank==bestRank && (lastFamily>bestFamily || lastFamily==bestFamily &&
                        (seen>bestSeen || seen==bestSeen && tie>=bestTie))) continue;
                    if (!DoctorRack.ReadyForReferral(candidateSeed,referralTier) || CalendarRouteIssue(candidateSeed)!=null) continue;
                    bestRank=rank; bestFamily=lastFamily; bestSeen=seen; bestTie=tie;
                    best=chart; selectedSeed=candidateSeed; selected=active;
                }
            }
            if (bestRank==0) return false;
            if (best.Medical)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.last-family."+MedicalReferralFamilies[best.Index],sequence);
                ModHelper.SetModDataInt(DoctorMod.ModId,CalendarCaseHistory(best),visitDay);
            }
            else AssignCritical(seed,best.Index,sequence);
            return true;
        }

        private static bool CalendarInjurySpaced(CalendarChart chart,int sequence)
        {
            if (chart.Medical) return true;
            string key=NeedsBloodStation(chart.Index) ? LastBloodReferral : LastTraumaReferral;
            int last=ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
            return last==0 || sequence-last>=(NeedsBloodStation(chart.Index) ? BloodReferralInterval : TraumaReferralInterval);
        }

        private static string CalendarCaseHistory(CalendarChart chart) => chart.Medical ?
            RoutineHistory(chart.Index,MedicalReferralFamilies.Length) : "clinic.last-case."+chart.Index;

        private static int ChartSeed(int seed,CalendarChart chart)
        {
            if (!chart.Medical) return Seed(seed,chart.Index);
            // The calendar can offer the clinically stable PE presentation when the rack is ready.
            return chart.Index==SuspectedEmbolismSlot ? ClinicSession.NewPulmonaryEmbolismSeed(seed & ~3) :
                ClinicSession.NewMedicalReferralSeed(seed,chart.Index);
        }
    }
}
