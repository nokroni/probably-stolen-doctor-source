using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    // R1 and R3 of the second reading (docs/plot-and-immersion-revision.md). Silva's note reaches the player through
    // the examiner the morning after the farewell, whether or not the fee is paid. That delivery opens the S-17 file on
    // the empty bed and the plate shortcut; research (ResearchKey) and the supplier's question still wait for Grade IV.
    public sealed partial class DoctorHost
    {
        internal const string FarewellDay = "silva.farewell-day", HeldDay = "silva.farewell-held-day";
        internal const string RegistrationSigned = "silva.farewell-registration-signed";
        internal const string FarewellComfort = "silva.farewell-comfort";
        internal const string LegacyTabs = "sentinel.legacy-tabs";
        internal const string ResearchDay = "silva.research-day", ResearchOpenings = "silva.research-openings";
        private const string ResearchOpeningDay = "silva.research-opening-day";
        private const string FarewellHandovers = "silva.farewell-handovers";
        private const string NoteRequest = "silva.note-request", FileThought = "silva.s17-file-thought";
        private const string PillowThought = "silva.pillow-thought";
        private const string FirstCaseThought = "silva.first-case-thought";
        private const string SecondReadingSave = "story.second-reading-save";
        internal const string SupplierFarewellLine = "clinic.supplier-farewell-line";

        // The doctor's own words once the page is unfolded. The examiner's visit shows it after "It's Silva's handwriting."
        internal const string SilvaRequestLine =
            "He asks one thing of me. File S-17: what was her pressure when they checked again? The man with the parts cart has the carbon copy.";
        // The same request read alone at the empty bed, when the examiner's visit was cut short or the save predates it.
        // No line before it names him there, so it does.
        internal const string SilvaRequestBedLine =
            "Silva asks one thing of me. File S-17: what was her pressure when they checked again? The man with the parts cart has the carbon copy.";

        internal enum FarewellRoute { None, Bedside, Counter, Crew }
        internal enum S17Access { Hidden, ShopkeeperChart, Clinic }

        // A farewell finished on 1.0.47 saves its route. Older saves read it from the chart and the recorded outcome.
        private const string FarewellRouteKey = "silva.farewell-route";
        internal static FarewellRoute SilvaRoute
        {
            get
            {
                switch (ModHelper.GetModData(DoctorMod.ModId, FarewellRouteKey, ""))
                {
                    case "bedside": return FarewellRoute.Bedside;
                    case "counter": return FarewellRoute.Counter;
                    case "crew": return FarewellRoute.Crew;
                }
                string state = ModHelper.GetModData(DoctorMod.ModId, FarewellKey, "");
                if (state == "crew-words" || ClinicInvoice.ReadRecordedOutcome(FarewellCareRecord) == VisitDisposition.CrewTakeover)
                    return FarewellRoute.Crew;
                if (state == "bedside-words" || ModHelper.GetModDataBool(DoctorMod.ModId, FarewellChartSigned, false))
                    return FarewellRoute.Bedside;
                return state == "complete" || state == "counter-words" ? FarewellRoute.Counter : FarewellRoute.None;
            }
        }

        internal static bool SilvaNoteDelivered =>
            ModHelper.GetModDataInt(DoctorMod.ModId, DoctorKit.NoteDeliveredKey, 0) > 0 ||
            ModHelper.GetModDataBool(DoctorMod.ModId, ResearchKey, false);

        private static bool SilvaFarewellDone => ModHelper.GetModData(DoctorMod.ModId, FarewellKey, "") == "complete";
        private static bool SilvaNoteDue => SilvaFarewellDone && !SilvaNoteDelivered;

        // Each route states the death once: the bed's status plate, the counter's wrist narration, or on the crew route
        // the ward report. Nothing that mourns him may play before it.
        internal static bool DeathStated => SilvaFarewellDone &&
            (SilvaRoute != FarewellRoute.Crew || ModHelper.GetModDataBool(DoctorMod.ModId, SilvaWardConfirmed, false));

        // R1: no S-17 control before the note; an affected shopkeeper keeps the maintenance chart alone.
        internal static S17Access SentinelAccess => SilvaNoteDelivered ? S17Access.Clinic :
            SentinelNative.Active ? S17Access.ShopkeeperChart : S17Access.Hidden;

        // Mara's tab joins when Jackson's practice is signed or she has been booked. Saves that were on a research
        // step before 1.0.47 keep the three tabs they had.
        internal static bool MaraTabShown => ModHelper.GetModDataBool(DoctorMod.ModId, LegacyTabs, false) ||
            DoctorSentinel.Get("practice") > 0 || DoctorSentinel.Get("mara.appointment") > 0 || DoctorSentinel.Get("mara.cured") > 0;

        internal static int ResearchOpeningCount => ModHelper.GetModDataInt(DoctorMod.ModId, ResearchOpenings, 0);

        // R3 (D-023): the rest of the farewell day is held on the bedside and counter routes.
        internal static bool FarewellDayHeld => DoctorRack.InShop &&
            ModHelper.GetModDataInt(DoctorMod.ModId, HeldDay, 0) == StoreStation.Instance.dayCounter;
        private bool ClinicHeldToday => visitDay > 0 && ModHelper.GetModDataInt(DoctorMod.ModId, HeldDay, 0) == visitDay;
        // Every clinic offer reads the plate through this, so a held day closes them all; native customers still come.
        private bool PlateOpen => DoctorKit.LicenseOnDisplay && !ClinicHeldToday;

        private static bool DrillCompleted =>
            ModHelper.GetModData(DoctorMod.ModId, DrillKey, "") == "trained" ||
            ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(2), false) ||
            ModHelper.GetModDataBool(DoctorMod.ModId, WorkshopCompleteKey(3), false);

        private bool CaseAfterFarewell =>
            DoctorRack.Cases > ModHelper.GetModDataInt(DoctorMod.ModId, FarewellHandovers, DoctorRack.Cases);

        private void RecordFarewell(FarewellRoute route)
        {
            if (route != FarewellRoute.None)
                ModHelper.SetModData(DoctorMod.ModId, FarewellRouteKey, route == FarewellRoute.Crew ? "crew" :
                    route == FarewellRoute.Bedside ? "bedside" : "counter");
            ModHelper.SetModDataInt(DoctorMod.ModId, FarewellDay, visitDay);
            ModHelper.SetModDataInt(DoctorMod.ModId, FarewellHandovers, DoctorRack.Cases);
            if (DrillCompleted) ModHelper.SetModDataInt(DoctorMod.ModId, FirstCaseThought, 1);
            // R3: on every route a licensing visit still queued for today is called off. No week's deferral is charged
            // and the next morning's queue brings him back with the page.
            if (licensingOfficer != null && !OfficerAtCounter()) RemoveQueuedOfficer();
        }

        // The crew route keeps intake open: the doctor has just said the clinic stays open and learns of the
        // death tomorrow. Admitted patients, paid replies, bookings and deferrals keep their own days.
        private void HoldFarewellDay(StoreClientManager manager)
        {
            ModHelper.SetModDataInt(DoctorMod.ModId, HeldDay, visitDay);
            if (manager == null || !customersGenerated) return;
            SyncPatientQueue(manager);
            if (lunConsultation != null && doctorStore?.currentClientInstance?.GetClientBlueprint() != lunConsultation)
            {
                manager.clientStack.Remove(lunConsultation);
                lunConsultation = null;
            }
        }

        // The page is handed over in the examiner's scene, not on a successful drop: a full File Box and desk
        // leave the paper to the morning retry.
        private void DeliverSilvaNote()
        {
            if (SilvaNoteDelivered) return;
            ModHelper.SetModDataInt(DoctorMod.ModId, DoctorKit.NoteDeliveredKey, Math.Max(1, visitDay));
            ModHelper.SetModData(DoctorMod.ModId, NoteRequest, "pending");
            IssueSilvaJournal();
        }

        private static void MarkSilvaRequestShown() => ModHelper.SetModData(DoctorMod.ModId, NoteRequest, "shown");

        // One once-only line for the empty bed, taken when the bed is drawn. Silva's request wins over the
        // first-time S-17 line it already names. The pillow line has only the bedside route's next morning, the
        // morning the examiner hands the note over, so it comes before the S-17 line, which waits for the next opening.
        internal static string TakeEmptyBedNotice()
        {
            if (!DoctorRack.InShop) return null;
            string mod = DoctorMod.ModId;
            if (DoctorSentinel.CureMorningThoughtDue)
            {
                DoctorSentinel.MarkCureMorningThought();
                return DoctorSentinel.CureMorningThought;
            }
            if (ModHelper.GetModData(mod, NoteRequest, "") == "pending")
            {
                MarkSilvaRequestShown();
                ModHelper.SetModDataBool(mod, FileThought, true);
                return SilvaRequestBedLine;
            }
            int farewell = ModHelper.GetModDataInt(mod, FarewellDay, 0);
            if (farewell > 0 && StoreStation.Instance.dayCounter == farewell + 1 && SilvaRoute == FarewellRoute.Bedside &&
                ModHelper.GetModDataBool(mod, FarewellComfort, false) && !ModHelper.GetModDataBool(mod, PillowThought, false))
            {
                ModHelper.SetModDataBool(mod, PillowThought, true);
                return "The pillow's still where I set it for him.";
            }
            if (SentinelAccess == S17Access.Clinic && !ModHelper.GetModDataBool(mod, FileThought, false))
            {
                ModHelper.SetModDataBool(mod, FileThought, true);
                return "There's a new file at the empty bed. S-17.";
            }
            // R4 item 3: once Jackson's slip has arrived, its account in the doctor's words, for a player who never opens it.
            if (DoctorSentinel.TakeJacksonThought()) return DoctorSentinel.JacksonThought;
            return null;
        }

        // R3 item 5: the first paid case after the farewell swaps the counter-review thought once, when a drill was
        // done with him; on the crew route only after the ward report.
        private static void NoteFirstPaidCaseAfterFarewell()
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId, FirstCaseThought, 0) == 1 && DeathStated)
                ModHelper.SetModDataInt(DoctorMod.ModId, FirstCaseThought, 2);
        }
        private static void RetireFirstCaseThought()
        {
            if (ModHelper.GetModDataInt(DoctorMod.ModId, FirstCaseThought, 0) == 2)
                ModHelper.SetModDataInt(DoctorMod.ModId, FirstCaseThought, 3);
        }
        internal static bool FirstCaseThoughtShowing => ModHelper.GetModDataInt(DoctorMod.ModId, FirstCaseThought, 0) == 2;

        // R1: the supplier's nudge counts shop openings after research opens, until his question is asked.
        private void CountResearchOpening()
        {
            string mod = DoctorMod.ModId;
            if (!ModHelper.GetModDataBool(mod, ResearchKey, false) || ModHelper.GetModDataInt(mod, DoctorMerchant.ResearchPickup, 0) > 0 ||
                ModHelper.GetModDataBool(mod, DoctorMerchant.ResearchFiled, false)) return;
            int opened = ModHelper.GetModDataInt(mod, ResearchDay, 0);
            if (opened == 0) { ModHelper.SetModDataInt(mod, ResearchDay, visitDay); return; }
            if (visitDay <= opened || ModHelper.GetModDataInt(mod, ResearchOpeningDay, 0) == visitDay) return;
            ModHelper.SetModDataInt(mod, ResearchOpeningDay, visitDay);
            ModHelper.SetModDataInt(mod, ResearchOpenings, ResearchOpeningCount + 1);
        }

        // On the crew route the ward report comes before the examiner who mentions it.
        private void KeepWardReportAheadOfExaminer(StoreClientManager manager)
        {
            if (licensingOfficer == null || dispatchFollowup == null ||
                dispatchFollowup.identifier != DoctorMod.ModId + "." + SilvaWardReport) return;
            var queue = manager.clientStack;
            int officer = queue.IndexOf(licensingOfficer), report = queue.IndexOf(dispatchFollowup);
            if (officer < 0 || report < officer) return;
            queue.RemoveAt(report);
            queue.Insert(officer, dispatchFollowup);
        }

        // Saves from 1.0.46 and earlier. A save past the farewell already had its note promised and an S-17 button on
        // every empty bed: it counts as delivered, keeps the button without the first-time line, and shows Silva's
        // request once if the supplier has not been asked. A save on a research step keeps all three tabs.
        private void MigrateSecondReading()
        {
            string mod = DoctorMod.ModId;
            if (ModHelper.GetModDataBool(mod, SecondReadingSave, false)) return;
            bool farewell = SilvaFarewellDone;
            bool asked = ModHelper.GetModDataInt(mod, DoctorMerchant.ResearchPickup, 0) > 0 ||
                ModHelper.GetModDataBool(mod, DoctorMerchant.ResearchFiled, false);
            bool researching = asked || ModHelper.GetModDataBool(mod, ResearchKey, false) ||
                ModHelper.GetModDataBool(mod, "silva.case-note-issued", false);
            foreach (string step in new[] { "log-due", "log", "marked-slips", "compared", "practice", "award", "mara.appointment", "mara.cured", "player.cured" })
                researching |= DoctorSentinel.Get(step) > 0;
            if (farewell || researching)
            {
                if (ModHelper.GetModDataInt(mod, DoctorKit.NoteDeliveredKey, 0) == 0)
                    ModHelper.SetModDataInt(mod, DoctorKit.NoteDeliveredKey, Math.Max(1, StoreStation.Instance.dayCounter));
                ModHelper.SetModDataBool(mod, FileThought, true);
                ModHelper.SetModDataBool(mod, SupplierFarewellLine, true);
                if (researching) ModHelper.SetModDataBool(mod, LegacyTabs, true);
                if (farewell && !asked) ModHelper.SetModData(mod, NoteRequest, "pending");
            }
            ModHelper.SetModDataBool(mod, SecondReadingSave, true);
        }
    }
}
