using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private bool dispatchVisit, areaDispatchVisit;
        private int? encounteredAreaCharts;
        private StoreClient dispatchFollowup;
        private Action leaveDispatchFollowup;
        private const string DispatchOrder="clinic.dispatch-order", DispatchDue="clinic.dispatch-due";
        private const string DispatchActiveDay="clinic.dispatch-active-day", DispatchActiveArea="clinic.dispatch-active-area";
        private const string AreaSeedKey="clinic.area-dispatch-seed", AreaDueKey="clinic.area-dispatch-due";
        internal const int OverflowOrder = 100;
        private const int SponsoredOrder = 101;
        internal const int AreaOrder = 102;
        private static readonly int[] AreaCharts = { 40, 41, 42, CriticalCatalog.EastSurface, CriticalCatalog.EastDeep,
            CriticalCatalog.NightProbe, CriticalCatalog.NightBreathing, CriticalCatalog.CosmeticIndex };
        private static int DispatchCalendarDay => StoreStation.Instance?.dayCounter ?? 0;
        private static readonly int[] OverflowCharts = { CriticalCatalog.EastDeep, CriticalCatalog.NightBreathing, 40, 41, 42,
            CriticalCatalog.ChaseClustered, CriticalCatalog.ChaseIncessant, CriticalCatalog.RedTag,
            CriticalCatalog.SecondWorkOrder, CriticalCatalog.OneNameMissing, CriticalCatalog.OneRideApproved };

        private void BindDispatchControls()
        {
            bedside.DispatchCommand = DispatchCommand;
            bedside.ShiftSummary = ShiftSchedule;
            bedside.AreaInvoice = () => {
                int seed=AreaDispatchSeed;
                if (seed==0 && doctorStore!=null && DispatchCalendarDay>0) seed=AreaOffer(DispatchCalendarDay,out _);
                return seed==0 ? null : string.Format(Texts.T("{0} · limit {1}"),Texts.T(ClinicInvoice.Payer(seed,4)),ClinicInvoice.Budget(seed,4));
            };
            bedside.FollowupDate = NextFollowup;
            bedside.BookSponsor = TryBookSponsoredShift;
            bedside.SponsorIssue = seed => seed==0 ? Texts.T("Check gear and stock for disabled referrals.") : SponsoredChartIssue(seed);
            bedside.BookedSponsor = () => OrderedDispatch==SponsoredOrder ? BookedDispatchSeed(DispatchCalendarDay) : 0;
            bedside.OverflowAvailable = () => DoctorReferralNetwork.NightmareUnlocked(doctorStore);
            bedside.ToggleOverflow = ToggleOverflowBooking;
            bedside.DispatchReadiness = DispatchReadiness;
            bedside.DispatchBooked = channel => channel == AreaOrder ? AreaDispatchSeed != 0 : OrderedDispatch == OverflowOrder;
            bedside.DispatchBookingAvailable = DispatchBookingAvailable;
            bedside.BookingOrigin = BookingOrigin;
            bedside.ReferralOrigin = seed => {
                if (seed != caseSeed || doctorStore == null) return null;
                int chart = CriticalCatalog.IndexForSeed(seed);
                if (SponsoredVisit) return Texts.T(SponsoredOrigin(seed));
                if (OverflowVisit) return chart == CriticalCatalog.RedTag ?
                    Texts.T(WardOrigin) + "\n" + Texts.T(RedTagOrigin) : Texts.T(WardOrigin);
                if (areaDispatchVisit) return Texts.T(AreaOrigin);
                if (ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".night-referral",false)) return Texts.T(CommunityOrigin);
                return dispatchVisit ? Texts.T(DispatchOrigin(chart)) : null;
            };
        }
        // The three keys have different consent and completion rules. Read them without
        // migrating old appointments, and use the same stable tie-break at the counter.
        internal static System.Collections.Generic.List<(int date,int kind)> ReturnQueue()
        {
            var rows=new System.Collections.Generic.List<(int date,int kind)>(3);
            void Add(string key,int kind)
            {
                int date=ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
                if (date>0) rows.Add((date,kind));
            }
            Add(RecoveryDueKey,0);
            Add(QuietRecoveryDue,1);
            if (!ModHelper.GetModDataBool(DoctorMod.ModId,OxymoreFollowupDone,false)) Add(OxymoreFollowupDue,2);
            rows.Sort();
            return rows;
        }
        private static int NextFollowup()
        {
            var rows=ReturnQueue();
            return rows.Count==0 ? 0 : rows[0].date;
        }
        internal static int ReturnSeed(int kind,int draw) => kind==0 ? CriticalCatalog.Seed(draw,CriticalCatalog.HalfShift) :
            kind==1 ? CriticalCatalog.QuietRecoverySeed(draw) : CriticalCatalog.BoughtOxymoreSeed(draw);
        internal static int ReturnDelays(int kind) => ModHelper.GetModDataInt(DoctorMod.ModId,DelayKey(kind),0);
        private static string DelayKey(int kind) => kind==0 ? "clinic.recovery-delays" : "clinic.return-delays."+kind;
        private int SelectReturn(int draw,ref int desk,out int agreed)
        {
            agreed=0;
            foreach (var row in ReturnQueue())
            {
                if (row.date>visitDay) break;
                int seed=row.kind==0 ? PendingRecovery(draw) : row.kind==1 ? DueQuietRecovery(draw) : DueNativeMedicineFollowup(draw);
                if (seed==0) continue;
                int missed=ReturnDelays(row.kind);
                if (desk!=0 && missed<2)
                {
                    ModHelper.SetModDataInt(DoctorMod.ModId,DelayKey(row.kind),missed+1);
                    return 0;
                }
                desk=0;
                ModHelper.SetModDataInt(DoctorMod.ModId,DelayKey(row.kind),0);
                if (row.kind==0) agreed=seed;
                return seed;
            }
            return 0;
        }
        private static string ShiftSchedule()
        {
            int count=0, first=int.MaxValue, today=0;
            int day=DispatchCalendarDay;
            void Include(int due)
            {
                if (due<=0) return;
                count++; first=Math.Min(first,due);
                if (due<=day) today++;
            }
            if (OrderedDispatch!=0) Include(ModHelper.GetModDataInt(DoctorMod.ModId,DispatchDue,0));
            if (AreaDispatchSeed!=0) Include(ModHelper.GetModDataInt(DoctorMod.ModId,AreaDueKey,0));
            if (DoctorNightDesk.CommunityHeld!=0) Include(DoctorNightDesk.CommunityDue);
            foreach (var row in ReturnQueue()) Include(row.date);
            if (DoctorSentinel.Get("mara.cured")==0) Include(DoctorSentinel.Get("mara.appointment"));
            if (today>0) return string.Format(Texts.T("Today {0} · later {1}"),today,count-today);
            return count==0 ? null : string.Format(Texts.T("Next · day {0} ({1})"),first,count);
        }
        internal const string WardOrigin = "Ward overflow · The station ward is full. It pays for care and supplies up to the agreed limit.";
        internal const string AreaOrigin = "Area transfer · Another station area sends a patient when it needs help. Your clinic provides the equipment and supplies.";
        private const string RescueOrigin = "Rescue call · A crew has asked your clinic to take an injured or ill worker. Your clinic supplies the equipment.";
        internal const string SponsoredFreight = "Sponsored rescue · The relief fund pays up to the agreed limit. The crew brings one Blood Bag.";
        internal const string RedTagOrigin = "Red Tag · The tag identifies a kitchen shipment. The patient is its courier.";
        internal const string SponsoredRedTag = "Sponsored Red Tag · The patient is a kitchen courier. The relief fund covers the bill up to its limit and supplies one prefilled BroadGuard.";
        internal const string SponsoredChestPain = "Sponsored chest pain referral · The relief fund pays up to the agreed limit. Your clinic supplies the equipment and consumables.";
        private const string CommunityOrigin = "Community referral · A local clinic booked this visit through the Night Desk.";

        internal static bool IsFieldCall(int chart) =>
            chart >= 40 && chart <= 42 || CriticalCatalog.IsWardLift(chart) || CriticalCatalog.IsEastFreight(chart);

        internal static string DispatchOrigin(int chart) => chart == OverflowOrder ? WardOrigin :
            chart == CriticalCatalog.RedTag ? RedTagOrigin :
            IsFieldCall(chart) ? RescueOrigin : "Scheduled referral · Book a named case for a later shop opening. Check the equipment and supplies before the escort arrives.";

        internal string BookingOrigin(int selected)
        {
            if (selected == AreaOrder) return Texts.T(AreaOrigin);
            int order = OrderedDispatch;
            if (order == SponsoredOrder)
                return Texts.T(SponsoredOrigin(BookedDispatchSeed(DispatchCalendarDay)));
            return Texts.T(DispatchOrigin(order == 0 ? selected : order));
        }

        private static string SponsoredOrigin(int seed) => DoctorNightDesk.PairPatient(seed) ?
            (CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.GateCrossfire ? "One bed · injured at the gate" : "One bed · smoke inhalation") :
            DoctorNightDesk.IsSponsoredChestPain(seed) ? SponsoredChestPain :
            CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag ? SponsoredRedTag : SponsoredFreight;

        private int BookedDispatchSeed(int day)
        {
            int saved=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.dispatch-seed",0);
            return saved!=0 ? saved : CriticalCatalog.Seed(ClinicSession.ReferralSeed(day,doctorStore.runID),OrderedDispatch);
        }
        internal static int OrderedDispatch { get { return ModHelper.GetModDataInt(DoctorMod.ModId,DispatchOrder,0); } }
        private static int AreaDispatchSeed => ModHelper.GetModDataInt(DoctorMod.ModId,AreaSeedKey,0);
        private static string DispatchVisitKey(int day,bool area) => "day"+day+(area ? ".area-dispatch" : ".dispatch");
        private bool SponsoredVisit => dispatchVisit && !areaDispatchVisit &&
            ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".sponsored-supply",false);
        private bool SponsoredReady(int seed) =>
            DoctorNightDesk.SponsoredSeed(visitDay) == seed && CanCareForSponsored(seed);

        internal static bool CanCareForSponsored(int seed)
        {
            return SponsoredChartIssue(seed) == null;
        }

        private static string SponsoredChartIssue(int seed)
        {
            if (DoctorNightDesk.PairPatient(seed) || DoctorNightDesk.IsSponsoredChestPain(seed)) return Texts.T(DoctorRack.ReferralIssue(seed,DoctorRack.Tier));
            string supplied = DoctorNightDesk.SponsoredDrug(seed);
            if (supplied == null) return Texts.T("The Night Desk supply hold has expired.");
            if (supplied == "broadguard" && !DoctorRack.Mounted(DoctorSupplies.Tray)) return Texts.T("Fit the syringe tray.");
            return ChartIssue(CriticalCatalog.IndexForSeed(seed),supplied);
        }

        internal bool TryBookSponsoredShift(PlayerStore store,int day,int chart = CriticalCatalog.FallenSupportRod)
        {
            if (store != doctorStore || day < 1 || day != DispatchCalendarDay || DoctorRack.Tier != 4 || dispatchVisit || OrderedDispatch != 0 ||
                !DoctorReferralNetwork.NightmareUnlocked(store) || !DoctorNightDesk.SponsoredSlotOpen ||
                chart is not (CriticalCatalog.FallenSupportRod or CriticalCatalog.RedTag or DoctorNightDesk.SponsoredChestPainOption or
                    DoctorNightDesk.PairA or DoctorNightDesk.PairB)) return false;
            if (chart is DoctorNightDesk.PairA or DoctorNightDesk.PairB && !DoctorNightDesk.PairAvailable(store,day)) return false;
            int seed=DoctorNightDesk.SponsoredOfferSeed(store,day,chart);
            if (seed==0 || !CanCareForSponsored(seed)) return false;
            DoctorNightDesk.ReserveSponsoredSlot(seed,day);
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.dispatch-seed",seed);
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchDue,day+1);
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,SponsoredOrder);
            return true;
        }
        private void DispatchCommand(int index)
        {
            if (index != AreaOrder || !CanManageDispatch || areaDispatchVisit) return;
            if (AreaDispatchSeed != 0)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,AreaSeedKey,0);
                return;
            }
            int day = DispatchCalendarDay;
            int seed = AreaOffer(day,out _);
            if (seed == 0) return;
            ModHelper.SetModDataInt(DoctorMod.ModId,AreaDueKey,day+1);
            ModHelper.SetModDataInt(DoctorMod.ModId,AreaSeedKey,seed);
        }

        private bool CanManageDispatch => doctorStore != null && DoctorRack.Tier == 4 &&
            DispatchCalendarDay > 0 && !bedside.HasDayOneVisit && !bedside.HasSilvaVisit;

        private bool DispatchBookingAvailable(int channel)
        {
            if (!CanManageDispatch) return false;
            if (channel == AreaOrder)
                return !areaDispatchVisit && (AreaDispatchSeed != 0 || AreaOffer(DispatchCalendarDay,out _) != 0);
            if (channel != OverflowOrder || !DoctorReferralNetwork.NightmareUnlocked(doctorStore) ||
                dispatchVisit && !areaDispatchVisit) return false;
            return OrderedDispatch == OverflowOrder || OrderedDispatch == 0 && NextOverflowSeed(DispatchCalendarDay+1) != 0;
        }

        private int AreaOffer(int day,out string issue)
        {
            foreach (int chart in AreaCharts)
            {
                issue = DoctorCriticalEquipment.DispatchIssue(chart);
                if (issue != null) return 0;
                if (CriticalCatalog.NeedsGlucose(chart) && !DoctorRack.Mounted(DoctorSupplies.Meter))
                {
                    issue = Texts.T("Fit the glucose sampler.");
                    return 0;
                }
                if (CriticalCatalog.NeedsDrugs(chart) && !DoctorRack.Mounted(DoctorSupplies.Tray))
                {
                    issue = Texts.T("Fit the syringe tray.");
                    return 0;
                }
            }
            int draw = ClinicSession.ReferralSeed(day,doctorStore.runID+"/area-transfer");
            if (draw % 100 >= 40)
            {
                issue = Texts.T("No area transfer offer today.");
                return 0;
            }
            int assignedChart = PickAreaChart(draw);
            issue = DoctorSupplies.CriticalStockIssue(assignedChart);
            if (issue != null) return 0;
            return assignedChart == CriticalCatalog.CosmeticIndex ? CriticalCatalog.ScarSeed(draw,draw%3) :
                CriticalCatalog.Seed(draw,assignedChart);
        }

        private static int AreaChartBit(int chart)
        {
            int index = Array.IndexOf(AreaCharts,chart);
            return index < 0 ? 0 : 1 << index;
        }

        private static int ReadEncounteredAreaCharts()
        {
            const string mod = DoctorMod.ModId, admission = ".admitted";
            int encountered = 0;
            foreach (string key in ModHelper.GetModDataKeys(mod))
            {
                if (!key.EndsWith(admission,StringComparison.Ordinal) || !ModHelper.GetModDataBool(mod,key,false)) continue;
                string seedKey = key.Substring(0,key.Length-admission.Length) + ".seed";
                int seed = ModHelper.GetModDataInt(mod,seedKey,0);
                encountered |= AreaChartBit(CriticalCatalog.IndexForSeed(seed));
            }
            return encountered;
        }

        private void RecordAreaEncounter(int chart)
        {
            if (encounteredAreaCharts is int seen) encounteredAreaCharts = seen | AreaChartBit(chart);
        }

        private int PickAreaChart(int draw)
        {
            int seen = encounteredAreaCharts ??= ReadEncounteredAreaCharts();
            int unseen = 0;
            for (int i = 0; i < AreaCharts.Length; i++)
                if ((seen & (1 << i)) == 0) unseen++;
            if (unseen > 0)
            {
                int ordinal = (draw >> 8) % unseen;
                for (int i = 0; i < AreaCharts.Length; i++)
                    if ((seen & (1 << i)) == 0 && ordinal-- == 0) return AreaCharts[i];
            }
            return AreaCharts[(draw >> 8) % AreaCharts.Length];
        }

        private bool ToggleOverflowBooking()
        {
            if (!CanManageDispatch || !DoctorReferralNetwork.NightmareUnlocked(doctorStore) || dispatchVisit && !areaDispatchVisit)
                return false;
            if (OrderedDispatch == OverflowOrder)
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,0);
                return true;
            }
            if (OrderedDispatch != 0) return false;

            int day = DispatchCalendarDay;
            if (day < 1) return false;
            int dueDay = day + 1;
            int chosen = NextOverflowSeed(dueDay);
            if (chosen == 0) return false;

            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.dispatch-seed",chosen);
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchDue,dueDay);
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,OverflowOrder);
            return true;
        }

        private int NextOverflowSeed(int dueDay)
        {
            int draw = ClinicSession.ReferralSeed(dueDay,doctorStore.runID);
            int last = ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.overflow-last",-1);
            int fallback = 0, chosen = 0;
            for (int step = 0; step < OverflowCharts.Length; step++)
            {
                int chart = OverflowCharts[(int)(((uint)draw+(uint)step)%(uint)OverflowCharts.Length)];
                int candidate = CriticalCatalog.Seed(draw,chart);
                if (!DoctorRack.ReadyForReferral(candidate,4)) continue;
                if (chart == last) { fallback = candidate; continue; }
                chosen = candidate;
                break;
            }
            return chosen == 0 ? fallback : chosen;
        }

        private string DispatchReadiness(int selected)
        {
            int day = DispatchCalendarDay;
            if (doctorStore == null || day < 1 || DoctorRack.Tier != 4) return null;
            if (selected == AreaOrder)
            {
                if (areaDispatchVisit) return Texts.T("The area transfer is at your clinic.");
                int area = AreaDispatchSeed;
                if (area == 0) return AreaOffer(day,out string availability) != 0 ?
                    Texts.T("An area transfer is available to book.") : availability;
                string areaStatus = ChartIssue(CriticalCatalog.IndexForSeed(area)) ?? Texts.T(DoctorKit.LicenseOnDisplay ?
                    "Gear and supplies are ready." : "Display your Doctor plate to receive the patient.");
                return string.Format(Texts.T("Booked from day {0}. {1}"),ModHelper.GetModDataInt(DoctorMod.ModId,AreaDueKey,0),areaStatus);
            }
            if (dispatchVisit && !areaDispatchVisit) return null;
            int order = OrderedDispatch;
            if (order == 0 && selected == OverflowOrder)
            {
                if (!DoctorReferralNetwork.NightmareUnlocked(doctorStore)) return null;
                if (NextOverflowSeed(day+1) != 0) return Texts.T("The ward has a call for your current setup.");
                // This actual overflow chart uses the basic rack. Its requirements are one way
                // to qualify, even if another chart could use different supplies.
                return string.Format(Texts.T("A basic ward call needs this. {0}"),ChartIssue(CriticalCatalog.OneNameMissing));
            }
            if (order == 0) return null;
            int seed = BookedDispatchSeed(day);
            int chart = CriticalCatalog.IndexForSeed(seed);
            if (chart < 0 && order != SponsoredOrder) return null;
            string issue;
            if (order == SponsoredOrder)
            {
                if (DoctorNightDesk.SponsoredSeed(day) != seed)
                    return Texts.T("The Night Desk supply hold has expired.");
                issue = SponsoredChartIssue(seed);
            }
            else issue = ChartIssue(chart);
            string status = issue ?? Texts.T(order != 0 && !DoctorKit.LicenseOnDisplay ?
                "Display your Doctor plate to receive the patient." : "Gear and supplies are ready.");
            int due = ModHelper.GetModDataInt(DoctorMod.ModId,DispatchDue,0);
            return due > 0 ? string.Format(Texts.T("Booked from day {0}. {1}"),due,status) : status;
        }

        private static string ChartIssue(int chart,string sponsoredDrug = null)
        {
            return DoctorCriticalEquipment.DispatchIssue(chart) ?? DoctorSupplies.CriticalStockIssue(chart,sponsoredDrug);
        }

        private bool DispatchDueToday()
        {
            int index=OrderedDispatch;
            if (DoctorRack.Tier != 4 || visitDay < ModHelper.GetModDataInt(DoctorMod.ModId,DispatchDue,int.MaxValue))
                return false;
            if (index == OverflowOrder)
            {
                int seed = ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.dispatch-seed",0);
                return DoctorReferralNetwork.NightmareUnlocked(doctorStore) &&
                    Array.IndexOf(OverflowCharts,CriticalCatalog.IndexForSeed(seed)) >= 0 && DoctorRack.ReadyForReferral(seed,4);
            }
            if (index == SponsoredOrder)
            {
                int held = DoctorNightDesk.SponsoredSeed(visitDay);
                if (held == 0)
                {
                    DoctorNightDesk.ReleaseSponsor(BookedDispatchSeed(visitDay));
                    ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,0);
                    return false;
                }
                return DoctorReferralNetwork.NightmareUnlocked(doctorStore) && SponsoredReady(held);
            }
            return CriticalCatalog.IsAppointment(index) && DoctorRack.ReadyForReferral(BookedDispatchSeed(visitDay),4);
        }

        private void TryActivateDispatch()
        {
            bool area = !DispatchDueToday();
            if (area && (DoctorRack.Tier != 4 || AreaDispatchSeed == 0 ||
                visitDay < ModHelper.GetModDataInt(DoctorMod.ModId,AreaDueKey,int.MaxValue) ||
                !DoctorRack.ReadyForReferral(AreaDispatchSeed,4))) return;
            dispatchVisit = true;
            areaDispatchVisit = area;
            ModHelper.SetModDataBool(DoctorMod.ModId,DispatchActiveArea,area);
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchActiveDay,visitDay);
            if (!area)
            {
                int order = OrderedDispatch;
                ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".overflow",order == OverflowOrder || order == SponsoredOrder);
                ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".sponsored-supply",order == SponsoredOrder);
                if (OverflowVisit)
                {
                    int chart = CriticalCatalog.IndexForSeed(BookedDispatchSeed(visitDay));
                    if (chart >= 0) ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.overflow-last",chart);
                }
            }
            ReadVisitStatus();
        }

        private bool RestoreDispatch(int day)
        {
            int active = ModHelper.GetModDataInt(DoctorMod.ModId,DispatchActiveDay,0);
            if (active == 0) return false;
            bool area = ModHelper.GetModDataBool(DoctorMod.ModId,DispatchActiveArea,false);
            string visit = DispatchVisitKey(active,area);
            bool settled = ModHelper.GetModData(DoctorMod.ModId,visit,"").StartsWith("settled/",StringComparison.Ordinal);
            // Older checkpoints kept the original order until the escort left.
            // A booking placed after settlement is due on a later day.
            if (settled && area && ModHelper.GetModDataInt(DoctorMod.ModId,AreaDueKey,int.MaxValue) <= active)
                ModHelper.SetModDataInt(DoctorMod.ModId,AreaSeedKey,0);
            if (settled && !area)
            {
                DoctorNightDesk.ReleaseSponsor(ModHelper.GetModDataInt(DoctorMod.ModId,visit+".seed",0));
                if (OrderedDispatch != 0 && ModHelper.GetModDataInt(DoctorMod.ModId,DispatchDue,int.MaxValue) <= active)
                    ModHelper.SetModDataInt(DoctorMod.ModId,DispatchOrder,0);
            }
            if (active == day && (!settled || ModHelper.GetModDataBool(DoctorMod.ModId,visit+".reply-pending",false)))
            {
                areaDispatchVisit = area;
                return true;
            }
            ModHelper.SetModDataInt(DoctorMod.ModId,DispatchActiveDay,0);
            return false;
        }
        private void ClearDispatchFollowup()
        {
            if (dispatchFollowup!=null)
            {
                dispatchFollowup.OnDismiss=dispatchFollowup.OnArrival=null;
                doctorStore?.storeClientManager.clientStack.Remove(dispatchFollowup);
            }
            dispatchFollowup=null; leaveDispatchFollowup=null;
        }
        private void QueueDispatchFollowup(StoreClientManager manager)
        {
            if (dispatchFollowup!=null || FirstClinicShift) return;
            string key=null, line="";
            int dueDay=int.MaxValue, selectedPriority=int.MaxValue;
            // The examiner follows Silva's ward report. Dated story visits precede ordinary correspondence,
            // which keeps its existing oldest-first order.
            foreach (var candidate in new[]{"silva",MaraSlipCategory,CaseCategory,NewcomerCategory,"freight","scar","ward","chase","print-room","lift-porter",
                "machine-shop","red-tag","missing-name","missing-name-family","work-order","work-order-correction","one-ride",RevolutionWardReply,
                "laundry",LaundryDeclined,ForemanVisit,ForemanSister,SecurityVisit,LuoSister,CaregiverCounterReturn})
            {
                int priority = candidate == "silva" ? 0 :
                    candidate == MaraSlipCategory || candidate == CaseCategory || candidate == NewcomerCategory ? 1 : 2;
                if (priority > selectedPriority) continue;
                string candidateKey="clinic.recall."+candidate;
                int due=ModHelper.GetModDataInt(DoctorMod.ModId,candidateKey,0);
                if (candidate=="missing-name-family") due=DueHouseholdNotice(due);
                while (due>0 && due<=visitDay && (priority<selectedPriority || due<dueDay))
                {
                    string candidateRecord=candidateKey+"."+due;
                    // Earlier versions saved a single line directly on the category.
                    string reply=ModHelper.GetModData(DoctorMod.ModId,candidateRecord+".line",ModHelper.GetModData(DoctorMod.ModId,candidateKey+".line",""));
                    if (!String.IsNullOrWhiteSpace(reply) &&
                        (candidate!="missing-name-family" ||
                        DoctorNightDesk.MayNotifyOneNameHousehold(ModHelper.GetModData(DoctorMod.ModId,candidateRecord+".source",""))))
                    {
                        key=candidateKey; dueDay=due; line=reply; selectedPriority=priority;
                        break;
                    }
                    // A blank head can't block linked or other due replies. Keep the saved head until a reply is heard.
                    int next=ModHelper.GetModDataInt(DoctorMod.ModId,candidateRecord+".next",0);
                    if (next<=due) break;
                    due=next;
                }
            }
            // Native opening builds today's queue in MORNING. A queued reply is only
            // acknowledged by the correct current customer's completed dialogue.
            string laterRide = key == null ? DoctorNightDesk.PendingRideDischarge() : "";
            if (laterRide.Length > 0) key = "clinic.recall.one-ride-discharge";
            string chaseCall = key == null ? DoctorNightDesk.PendingChaseCall() : "";
            if (chaseCall.Length > 0) key = "clinic.recall.chase-ward-call";
            string rideRecheck = key == null ? DoctorNightDesk.PendingRideRecheck(visitDay) : "";
            if (rideRecheck.Length > 0) key = "clinic.recall.one-ride-check-in";
            if (key==null) return;
            string record=key+"."+dueDay;
            line=rideRecheck.Length > 0 ? "Lin said you had a minute today. I took the lift back up this morning, like I wrote." :
                laterRide.Length > 0 ? DoctorNightDesk.RideDischargeLine : chaseCall.Length > 0 ? DoctorNightDesk.ChaseCallReply(chaseCall) : line;
            if (line=="") return;
            string extra=laterRide.Length > 0 || chaseCall.Length > 0 || rideRecheck.Length>0 ? "" : ModHelper.GetModData(DoctorMod.ModId,record+".extra","");
            string category = key.Substring("clinic.recall.".Length);
            string source = ModHelper.GetModData(DoctorMod.ModId,record+".source","");
            if (category == CaregiverCounterReturn && ModHelper.GetModDataBool(DoctorMod.ModId,record+CaregiverPurchaseCompleted,false))
                line = CaregiverPurchasedReturnLine;
            bool limbReply = IsLimbReply(category);
            if (category == "chase" || category == "red-tag" || category == "missing-name" || category == "one-ride")
                line = DoctorNightDesk.WardDaytimeReply(source,category);
            if (limbReply)
            {
                line = LimbFollowupLine(source,category);
                extra = "";
            }
            bool familyNotice = category == "missing-name-family";
            if (category == "missing-name" && DoctorNightDesk.HasVerifiedOneNameHandoff(source) && DoctorNightDesk.WardIntakeSigned(source))
                extra = DoctorNightDesk.MayNotifyOneNameHousehold(source) ?
                    "If his sister comes by, I can tell her which ward took him." : "His name stays off my shift sheet. I haven't contacted his family.";
            if (category == "one-ride" && source.Length == 0) extra = ""; // Earlier replies had no linked billing record.
            string portrait=rideRecheck.Length > 0 ? ModHelper.GetModData(DoctorMod.ModId,rideRecheck+".portrait","") :
                laterRide.Length > 0 ? SpriteDict.GetRandomMedMaleSpriteName() : chaseCall.Length > 0 ?
                ModHelper.GetModData(DoctorMod.ModId,chaseCall+".portrait",SpriteDict.GetRandomScavFemaleSpriteName()) :
                ModHelper.GetModData(DoctorMod.ModId,record+".portrait",ModHelper.GetModData(DoctorMod.ModId,key+".portrait",""));
            if (limbReply && category != "lift-porter")
            {
                portrait = ModHelper.GetModData(DoctorMod.ModId,record+".limb-attendant","");
                if (portrait.Length == 0)
                {
                    portrait = SpriteDict.GetRandomMedMaleSpriteName();
                    ModHelper.SetModData(DoctorMod.ModId,record+".limb-attendant",portrait);
                }
            }
            // Mara brings back her own slip and replies to the ward calls she handled.
            bool maraSlip = category == MaraSlipCategory;
            string wardPorter = ModHelper.GetModData(DoctorMod.ModId,record+".speaker","") == DoctorVisitor.MaraPorter ? DoctorVisitor.MaraPorter : "Night porter";
            if (maraSlip || (key.EndsWith(".ward") && wardPorter == DoctorVisitor.MaraPorter))
            {
                string maraPortrait = MaraPortrait();
                if (maraPortrait != portrait) ModHelper.SetModData(DoctorMod.ModId,record+".portrait",maraPortrait);
                portrait = maraPortrait;
            }
            else if (String.IsNullOrEmpty(portrait))
            {
                portrait=key.EndsWith(".freight") ? SpriteDict.GetClerkSpriteName() :
                    ModHelper.GetModData(DoctorMod.ModId,"day"+(dueDay-1)+".dispatch.portrait","");
                if (String.IsNullOrEmpty(portrait)) portrait=SpriteDict.GetRandomMinerSpriteName();
                ModHelper.SetModData(DoctorMod.ModId,record+".portrait",portrait);
            }
            bool silvaReport = key == SilvaWardReport;
            bool revolutionReport = key.EndsWith("."+RevolutionWardReply);
            bool laundry = category == "laundry" || category == LaundryDeclined;
            // R6: a Medbay attendant brings Silva's manikin and case (beat one); a newcomer sent by Joe asks about it (beat two).
            bool silvaCase = category == CaseCategory, newcomer = category == NewcomerCategory;
            bool workOrder = category == "work-order" && IsSettledWorkOrder(source);
            if (category == "work-order" && !workOrder) line = "I came to ask which report goes with the lift accident.";
            if (category == "work-order-correction")
                line = WorkOrderCorrectionLine(source) ?? "I came to ask which report goes with the lift accident.";
            var client=new StoreClient { identifier=DoctorMod.ModId+"."+key, displayName=Texts.T(silvaReport || silvaCase ? "Medbay attendant" :
                newcomer ? NewcomerName : key.EndsWith(".freight") ? "Freight clerk" :
                key.EndsWith(".ward") ? wardPorter : maraSlip ? "Night porter" : key.EndsWith(".chase") || chaseCall.Length > 0 || category == LuoSister ? "Luo Ming’s sister" :
                limbReply ? (category == "lift-porter" ? "Lift porter" : "Medbay attendant") : key.EndsWith(".red-tag") ? "Kitchen shift lead" :
                key.EndsWith(".missing-name") ? "Decontamination attendant" : familyNotice ? "Sister" : key.EndsWith(".work-order") ? "Freight apprentice" :
                key.EndsWith(".work-order-correction") ? "Freight clerk" :
                key.EndsWith(".one-ride") ? "Ward billing clerk" : laterRide.Length > 0 ? "Cardiac ward doctor" : revolutionReport ? "Sister" :
                laundry ? "Laundry worker" : category == ForemanVisit ? "Shift foreman" :
                category == ForemanSister ? "Sister" : category == SecurityVisit ? "Patrol officer" : category == CaregiverCounterReturn ?
                    LocHelper.GetLocalizedClientName("name_sick_child_caretaker") : "Clinic patient"), spriteName=portrait,
                clientIntent=StoreClient.ClientIntent.DIALOGUE, dismissable=true,nonShootable=true,arrestable=false,CanReturn=false,CanReturnAsBuyer=false };
            if (laundry)
            {
                StoreClientFactionSetup.InitWorker(client);
                client.clientIntent = StoreClient.ClientIntent.BUY;
                client.SetClientBudget(35);
                client.clientBuyingIdList.Add("bandage_item");
                client.AddBasicDialog();
            }
            int generation=visitGeneration;
            bool Current()=>generation==visitGeneration && dispatchFollowup==client && doctorStore?.currentClientInstance?.GetClientBlueprint()==client;
            client.OnArrival=()=> {
                if (!Current()) return;
                string speech = chaseCall.Length > 0 ? DoctorNightDesk.ChaseCallReply(chaseCall) :
                    familyNotice && !DoctorNightDesk.MayNotifyOneNameHousehold(source) ? "I'll ask the intake desk myself. Thanks for your time." : line;
                var reply=new Dialogue().SetText(client.displayName,Texts.T(speech));
                var lastLine = String.IsNullOrEmpty(extra) ? reply : reply.NextDialogue().SetText(client.displayName,Texts.T(extra));
                void Acknowledge()
                {
                    if (silvaReport) ModHelper.SetModDataBool(DoctorMod.ModId,SilvaWardConfirmed,true);
                    if (revolutionReport && source.Length>0)
                        ModHelper.SetModDataBool(DoctorMod.ModId,source+".revolution-ward-heard",true);
                    if (laterRide.Length > 0) DoctorNightDesk.AcknowledgeRideDischarge(laterRide);
                    else if (chaseCall.Length > 0) DoctorNightDesk.AcknowledgeChaseCall(chaseCall);
                    else if (rideRecheck.Length > 0) DoctorNightDesk.AcknowledgeRideRecheck(rideRecheck);
                    else ModHelper.SetModDataInt(DoctorMod.ModId,key,ModHelper.GetModDataInt(DoctorMod.ModId,record+".next",0));
                }
                void Leave()
                {
                    leaveDispatchFollowup=()=> {
                        if (!Current()) return;
                        doctorStore.DismissCurrentClient(false,true,true);
                        QueueDispatchFollowup(manager);
                    };
                }
                void FinishReply()
                {
                    Acknowledge();
                    if (laundry) return; // The native deal or dismissal finishes the visit.
                    Leave();
                }
                // The doctor's narration after the one choice of an R6 beat. The visitor leaves when it ends.
                void ReplyThenLeave(string speaker, string text)
                {
                    if (!Current()) return;
                    var closing=new Dialogue().SetText(speaker,Texts.T(text));
                    closing.SetEndAction(()=> { if (Current() && leaveDispatchFollowup==null) Leave(); });
                    DialogUIManager.Instance.StartDialogue(closing,true);
                }
                if (silvaCase)
                {
                    // R6 beat one (D-019): one choice, and the clasp opens at the first try. Nothing is handed over. The
                    // narration opens on the next Update (pilot finding D13); from then on the manikin is in the clinic.
                    StoryChoice(lastLine,OpenClasp,()=> {
                        if (!Current() || leaveDispatchFollowup!=null) return;
                        Acknowledge();
                        ReceiveSilvaManikin();
                        leaveDispatchFollowup=()=> ReplyThenLeave("PLAYER", CaseContents);
                    });
                }
                else if (newcomer)
                {
                    // R6 beat two: the doctor gives Silva's instruction, then offers the signature. The scene closes on
                    // narration with nothing left to click; it answers his pocket line only if that greeting was read.
                    var instruction=lastLine.NextDialogue().SetText("PLAYER",Texts.T(NewcomerAnswer));
                    StoryChoice(instruction,NewcomerSigns,()=> {
                        if (!Current() || leaveDispatchFollowup!=null) return;
                        Acknowledge();
                        CloseS17File();
                        leaveDispatchFollowup=()=> ReplyThenLeave("PLAYER", PocketGreetingShown ? HandsInPockets : StepBack);
                    });
                }
                else if (maraSlip)
                {
                    // The slip counts as marked when the player picks how. Her reply opens on the next
                    // Update and waits for the player to take the slip.
                    bool marked = false;
                    void Mark(string caption)
                    {
                        StoryChoice(lastLine,caption,()=> {
                            if (marked || !Current() || leaveDispatchFollowup!=null) return;
                            marked = true;
                            Acknowledge();
                            MarkMaraSlipVisit(visitDay);
                            leaveDispatchFollowup=()=> {
                                if (!Current()) return;
                                var answer=new Dialogue().SetText(client.displayName,Texts.T(
                                    "Good. She says Silva's people always put two times on a slip. I'm Mara. I push the beds on nights."));
                                StoryChoice(answer,"Take the slip.",()=> { if (Current() && leaveDispatchFollowup==null) Leave(); });
                                DialogUIManager.Instance.StartDialogue(answer,true);
                            };
                        });
                    }
                    Mark("Write in the time.");
                    Mark("Mark it “taken before the move.”");
                }
                else if (category == ForemanVisit || category == SecurityVisit)
                    AddConsequenceChoices(lastLine, category, source, () => Current() && leaveDispatchFollowup == null,
                        Acknowledge, text => leaveDispatchFollowup = () => ReplyThenLeave(client.displayName, text));
                else if (category == "laundry" && ModHelper.GetModDataInt(DoctorMod.ModId, Consequence + "laundry-address", 0) == 0)
                {
                    var question = lastLine.NextDialogue().SetText(client.displayName, Texts.T(
                        "There's a few in that line who can wait even less than I could. Can I give them your address? They won't have much."));
                    void Answer(string text, int answer)
                    {
                        StoryChoice(question, text, () =>
                        {
                            if (!Current() || leaveDispatchFollowup != null) return;
                            ModHelper.SetModDataInt(DoctorMod.ModId, Consequence + "laundry-address", answer);
                            Acknowledge();
                            leaveDispatchFollowup = () =>
                            {
                                if (!Current()) return;
                                var response = new Dialogue().SetText(client.displayName, Texts.T(answer == 1 ?
                                    "Right. I'll tell them just that." : "Understood. I'll keep it to myself for now."));
                                DialogUIManager.Instance.StartDialogue(response, true);
                            };
                        });
                    }
                    Answer("Give it to them. They pay what they've got.", 1);
                    Answer("Not yet. One or two a day is all I can see.", 2);
                }
                else if (workOrder)
                {
                    void Answer(string caption,int destination)
                    {
                        StoryChoice(lastLine,caption,()=> {
                            if (!Current() || leaveDispatchFollowup!=null) return;
                            FileApprenticeStatement(source,destination);
                            FinishReply();
                        });
                    }
                    Answer("File your account with station safety.",1);
                    Answer("Keep your account sealed for now.",2);
                }
                else if (revolutionReport && source.Length>0)
                {
                    bool recovered = ModHelper.GetModDataInt(DoctorMod.ModId,source+".revolution-ward-outcome",0) ==
                        (int)RevolutionWardReport.Recovered;
                    string caption = recovered ?
                        "I'm glad he's awake." : "Thanks for coming by to tell me.";
                    StoryChoice(lastLine,caption,()=> { if (Current() && leaveDispatchFollowup==null) FinishReply(); });
                }
                else if (rideRecheck.Length > 0)
                {
                    if (DoctorNightDesk.PendingRideRecheck(visitDay) != rideRecheck) return;
                    var question = reply.NextDialogue().SetText("PLAYER",Texts.T("Any chest pressure or sweating on the way up?"));
                    var check = question.NextDialogue().SetText(client.displayName,Texts.T(
                        "None this time. I left myself a few extra minutes, so I wasn't rushing for the lift. I've got the ward's number if it comes back."));
                    check.SetEndAction(()=> { if (Current() && leaveDispatchFollowup==null) FinishReply(); });
                }
                else lastLine.SetEndAction(()=> { if (Current() && leaveDispatchFollowup==null) FinishReply(); });
                client.mainDialogue=reply;
            };
            client.OnDismiss=()=>{ if(dispatchFollowup==client) ClearDispatchFollowup(); };
            ModHelper.SetClientSource(client,DoctorMod.ModId);client.CompleteClientCreation(false);manager.AddClient(client);
            if(manager.clientStack.Contains(client)) dispatchFollowup=client;
        }

        private int DueHouseholdNotice(int due)
        {
            const string key="clinic.recall.missing-name-family";
            int initial=due;
            while (due>0 && due<=visitDay)
            {
                string record=key+"."+due;
                string source=ModHelper.GetModData(DoctorMod.ModId,record+".source","");
                if (DoctorNightDesk.HasOneNameHouseholdConsent(source)) break;
                int next=ModHelper.GetModDataInt(DoctorMod.ModId,record+".next",0);
                due=next>due ? next : 0;
            }
            if (due!=initial) ModHelper.SetModDataInt(DoctorMod.ModId,key,due);
            if (due<=0 || due>visitDay) return 0;
            string waiting=ModHelper.GetModData(DoctorMod.ModId,key+"."+due+".source","");
            return DoctorNightDesk.MayNotifyOneNameHousehold(waiting) ? due : 0;
        }
        private bool EnsureDispatchFollowup()
        {
            int index = CriticalCatalog.IndexForSeed(caseSeed);
            if (!dispatchVisit && !CriticalCatalog.IsLimbLoss(index) && index != CriticalCatalog.GloveLeftBehind &&
                index != CriticalCatalog.RevolutionCompanion && index != CriticalCatalog.LaundryQueue) return true;
            try
            {
                var disposition=(VisitDisposition)ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".disposition",0);
                RecordDispatchFollowup(caseSeed,disposition);
                return true;
            }
            catch (Exception error)
            {
                if (log!=null) log.Warning("Doctor: return visit will be checked again: "+error.Message);
                return false;
            }
        }

        internal static string ShiftNote(string key,int day)
        {
            if (day<1 || ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.note."+key+".day",0)!=day) return null;
            return ModHelper.GetModData(DoctorMod.ModId,"clinic.note."+key,"");
        }

        private void RecordDispatchFollowup(int seed,VisitDisposition disposition)
        {
            int index=CriticalCatalog.IndexForSeed(seed);
            string key, line, extra = "";
            int delay = 1;
            if (index==CriticalCatalog.CosmeticIndex)
            {
                if (disposition!=VisitDisposition.Transfer && disposition!=VisitDisposition.Discharged &&
                    disposition!=VisitDisposition.ElectiveDeferred) return;
                key="scar";
                line=disposition==VisitDisposition.ElectiveDeferred ? "I came back for the consultation slip. Thanks for letting me decide." :
                    CriticalCatalog.ScarPreference(seed)==1 ? "Wore my uniform all day. That short patch was just right." :
                    "My sleeve slides over the scar now. I wanted to tell you myself.";
            }
            else if (disposition==VisitDisposition.Transfer && CriticalCatalog.IsEastFreight(index))
            { key="freight"; line="The badge with the notch is back on the loader's file. Payroll took the hold off their shift."; }
            else if (disposition==VisitDisposition.Transfer && CriticalCatalog.IsWardLift(index))
            { key="ward"; line="The new pressure on your slip came with the patient. The night nurse signed for both."; }
            else if (CriticalCatalog.IsChase(index) && (disposition==VisitDisposition.Transfer || disposition==VisitDisposition.CrewTakeover))
            {
                key="chase";
                line=DoctorNightDesk.WardDaytimeReply(VisitKey,key);
                DoctorNightDesk.RecordWardHandoff(VisitKey,visitDay);
            }
            else if (CriticalCatalog.IsLimbLoss(index) || index == CriticalCatalog.GloveLeftBehind)
            {
                if (!VerifiedLimbHandoff(VisitKey,index)) return;
                key = index == CriticalCatalog.SpareStamp ? "print-room" :
                    index == CriticalCatalog.ServiceStepsBoot ? "lift-porter" : "machine-shop";
                line = LimbFollowupLine(VisitKey,key);
            }
            else if (index == CriticalCatalog.RedTag && (disposition == VisitDisposition.Transfer || disposition == VisitDisposition.CrewTakeover))
            {
                key = "red-tag";
                line=DoctorNightDesk.WardDaytimeReply(VisitKey,key);
                extra=DoctorNightDesk.RedTagShiftReply(VisitKey,SavedDose("broadguard"));
                DoctorNightDesk.RecordWardHandoff(VisitKey,visitDay);
            }
            else if (index == CriticalCatalog.OneNameMissing && (disposition == VisitDisposition.Transfer || disposition == VisitDisposition.CrewTakeover))
            {
                key="missing-name";
                line=DoctorNightDesk.WardDaytimeReply(VisitKey,key);
                DoctorNightDesk.RecordWardHandoff(VisitKey,visitDay);
                if (DoctorNightDesk.HasOneNameHouseholdConsent(VisitKey))
                    ScheduleDispatchReply("missing-name-family",2,
                        "The attendant told me which ward to call. That's enough for now. I'll ask when I can see my brother.",
                        SpriteDict.GetRandomScavFemaleSpriteName(),"",VisitKey);
            }
            else if (index == CriticalCatalog.SecondWorkOrder && (disposition == VisitDisposition.Transfer || disposition == VisitDisposition.CrewTakeover))
            {
                key="work-order";
                int form = ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".work-order-report",0);
                line = form == 2 ?
                    "The foreman's copy says she slipped. I saw the lift move before the all-clear. Can I put that in a separate report?" :
                    form == 1 ? "The crew got the medical notes. I saw the lift move before the all-clear. Do I have to put my name on the foreman's sheet to say that?" :
                    "I saw the lift move before the all-clear. Can I get that down without signing the foreman's account?";
            }
            else if (index == CriticalCatalog.OneRideApproved && (disposition == VisitDisposition.Transfer || disposition == VisitDisposition.CrewTakeover))
            {
                key="one-ride";
                int finance = ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".ride-finance",0);
                line = DoctorNightDesk.WardDaytimeReply(VisitKey,key);
                extra = finance==1 ? ClinicInvoice.ReadBuildingCharge(VisitKey).Day > 0 ?
                    "Building accounts paid the charge on the slip. All they got was the date and the amount." :
                    "There was no charge to send to building accounts." :
                    finance==2 ? "He chose to pay from his own account. I've kept the building off the invoice." :
                    "The ward kept this one on the overflow account.";
                DoctorNightDesk.RecordWardHandoff(VisitKey,visitDay);
            }
            else if (index == CriticalCatalog.RevolutionCompanion)
            {
                var report = SavedRevolutionWardOutcome();
                if (report == RevolutionWardReport.Unverified) return;
                key = RevolutionWardReply;
                delay = report == RevolutionWardReport.Recovered ? 2 : 1;
                line = report == RevolutionWardReport.Recovered ? RevolutionRecoveredLine : RevolutionPendingLine;
            }
            else if (index == CriticalCatalog.LaundryQueue && ClinicInvoice.ReadRecordedOutcome(VisitKey) == disposition &&
                (disposition == VisitDisposition.Discharged || disposition == VisitDisposition.Transfer))
            {
                key = "laundry";
                delay = disposition == VisitDisposition.Discharged ? 2 : 4;
                line = disposition == VisitDisposition.Discharged ?
                    "You got me back before they docked my pay. I traded the wet sheets for sorting. Have you got a plain bandage for the work kit?" :
                    "I missed the shift after they took me upstairs. A friend covered the work. Do you have a plain bandage for the kit? We ran out.";
            }
            else if (CriticalCatalog.IsSponsoredRod(seed) &&
                (disposition==VisitDisposition.Transfer || disposition==VisitDisposition.CrewTakeover))
            {
                key="freight";
                line="The ward signed for him. We put the gate back up, but his crew says the next shift can wait.";
            }
            else return;
            if (key is "scar" or "freight")
            {
                // Passive thank-yous don't interrupt a sale. Leave legacy queue entries intact.
                ModHelper.SetModData(DoctorMod.ModId,"clinic.note."+key,line);
                ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.note."+key+".day",visitDay+delay);
                return;
            }
            string portrait=key=="freight" || key=="one-ride" ? SpriteDict.GetClerkSpriteName() :
                key=="work-order" ? SpriteDict.GetRandomMinerSpriteName() :
                ModHelper.GetModData(DoctorMod.ModId,VisitKey+".portrait","");
            bool sourceLinked = DoctorNightDesk.HasWardCorrespondence(index) || index == CriticalCatalog.RevolutionCompanion ||
                index == CriticalCatalog.LaundryQueue || index == CriticalCatalog.SecondWorkOrder || IsLimbReply(key);
            // R5 step 7: the ward slip returns with whoever pushed the cot, under that call's saved role.
            string speaker = key == "ward" ? ModHelper.GetModData(DoctorMod.ModId,VisitKey+".speaker","") : "";
            ScheduleDispatchReply(key,delay,line,portrait,extra,sourceLinked ? VisitKey : null,DoctorNightDesk.HasWardCorrespondence(index),speaker);
        }

        private static bool IsLimbReply(string category) => category is "print-room" or "lift-porter" or "machine-shop";

        private static bool VerifiedLimbHandoff(string receipt,int chart)
        {
            if (string.IsNullOrEmpty(receipt) || CriticalCatalog.IndexForSeed(ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".seed",0))!=chart ||
                !ModHelper.GetModData(DoctorMod.ModId,receipt,"").StartsWith("settled/",StringComparison.Ordinal)) return false;
            return ClinicInvoice.ReadRecordedOutcome(receipt) is VisitDisposition.Transfer or VisitDisposition.CrewTakeover;
        }

        internal static string LimbFollowupLine(string receipt,string category)
        {
            int chart = category == "print-room" ? CriticalCatalog.SpareStamp :
                category == "lift-porter" ? CriticalCatalog.ServiceStepsBoot : CriticalCatalog.GloveLeftBehind;
            if (!VerifiedLimbHandoff(receipt,chart)) return "There's an old transfer slip here. I don't have a confirmed update.";
            if (chart == CriticalCatalog.ServiceStepsBoot) return "I saw the crew take them. I'm going back to the lift. If I hear anything else, I'll ask the patient first.";
            if (LimbCassetteWentWithCrew(receipt)) return "The crew signed for the chart and the sealed cassette. That's all I can tell you from their slip.";
            return "The crew signed for the chart. I don't have anything from the ward to pass on.";
        }

        internal static bool LimbCassetteWentWithCrew(string receipt)
        {
            if (string.IsNullOrEmpty(receipt)) return false;
            if (ModHelper.GetModDataBool(DoctorMod.ModId,receipt+".limb-cassette-with-crew",false)) return true;
            var journal = ClinicCareArchive.Read(receipt);
            if (journal == null) return false;
            foreach (var record in journal.Records)
                if (record.Kind == CareRecordKind.TissueCustody && record.Value == (int)SegmentCustody.WithCrew) return true;
            return false;
        }

        private void FileApprenticeStatement(string source,int destination)
        {
            string key = source + ".work-order-statement";
            if (!IsSettledWorkOrder(source) || ModHelper.GetModDataInt(DoctorMod.ModId,key,0)!=0) return;
            ModHelper.SetModDataInt(DoctorMod.ModId,key,destination);
            string clerk = ModHelper.GetModData(DoctorMod.ModId,source+".portrait","");
            if (clerk.Length == 0) clerk = SpriteDict.GetClerkSpriteName();
            ScheduleDispatchReply("work-order-correction",2,WorkOrderCorrectionLine(source),clerk,"",source);
        }

        private static bool IsSettledWorkOrder(string source) => source.Length > 0 &&
            ModHelper.GetModData(DoctorMod.ModId,source,"").StartsWith("settled/",StringComparison.Ordinal) &&
            CriticalCatalog.IndexForSeed(ModHelper.GetModDataInt(DoctorMod.ModId,source+".seed",0)) == CriticalCatalog.SecondWorkOrder &&
            ClinicInvoice.ReadRecordedOutcome(source) is VisitDisposition.Transfer or VisitDisposition.CrewTakeover;

        private static string WorkOrderCorrectionLine(string source)
        {
            if (!IsSettledWorkOrder(source)) return null;
            int form = ModHelper.GetModDataInt(DoctorMod.ModId,source+".work-order-report",0);
            return ModHelper.GetModDataInt(DoctorMod.ModId,source+".work-order-statement",0) switch
            {
                2 => "The apprentice kept his statement sealed. He asked me to keep a spare copy of the lift log until he's ready.",
                1 when form == 2 => "Safety took the apprentice's statement. They put a dispute note on the foreman's copy. It still has your signature.",
                1 => "Safety opened a second work order. His account of the lift has its own file now.",
                _ => null
            };
        }

        private void ScheduleDispatchReply(string category,int delay,string line,string portrait,string extra,string source,bool legacyWard=false,string speaker="")
        {
            string key = "clinic.recall."+category;
            bool sourceLinked = source != null;
            string queuedKey = source + (category is "work-order-correction" or "missing-name-family" or
                LaundryDeclined or ForemanVisit or ForemanSister or SecurityVisit or LuoSister ? "."+category+"-due" : ".recall-due");
            if (sourceLinked && ModHelper.GetModDataInt(DoctorMod.ModId,queuedKey,0)>0) return;
            int due=visitDay+delay, first=ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
            int last=ModHelper.GetModDataInt(DoctorMod.ModId,key+".last",first);
            if (last>=due)
            {
                if (!sourceLinked) return;
                string lastSource = ModHelper.GetModData(DoctorMod.ModId,key+"."+last+".source","");
                if (lastSource==source || last==due && lastSource.Length==0 && legacyWard)
                {
                    ModHelper.SetModDataInt(DoctorMod.ModId,queuedKey,last);
                    return;
                }
                due = last+1;
            }
            string record=key+"."+due;
            ModHelper.SetModData(DoctorMod.ModId,record+".line",line);
            if (extra.Length>0) ModHelper.SetModData(DoctorMod.ModId,record+".extra",extra);
            ModHelper.SetModData(DoctorMod.ModId,record+".portrait",portrait);
            if (speaker.Length>0) ModHelper.SetModData(DoctorMod.ModId,record+".speaker",speaker);
            if (sourceLinked) ModHelper.SetModData(DoctorMod.ModId,record+".source",source);
            if (first==0) ModHelper.SetModDataInt(DoctorMod.ModId,key,due);
            else ModHelper.SetModDataInt(DoctorMod.ModId,key+"."+last+".next",due);
            ModHelper.SetModDataInt(DoctorMod.ModId,key+".last",due);
            if (sourceLinked) ModHelper.SetModDataInt(DoctorMod.ModId,queuedKey,due);
        }
    }
}
