using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static class DoctorStory
    {
        internal const string Prefix = "clinic.story.";
        internal static int Get(string key) { return ModHelper.GetModDataInt(DoctorMod.ModId, Prefix + key, 0); }
        internal static void Set(string key, int value) { ModHelper.SetModDataInt(DoctorMod.ModId, Prefix + key, value); }
        internal static string Outcome(StoryVisit visit) { return visit.ToString() + ".outcome"; }
        private const int AwaitingWard = 4;
        internal static bool Recovered(StoryVisit visit) { return Get(Outcome(visit)) == 1; }
        internal static bool HasPersonalFollowup(StoryVisit visit) => visit == StoryVisit.Eleanor || visit == StoryVisit.Serpico;
        internal static bool AwaitingWardReply(StoryVisit visit) => HasPersonalFollowup(visit) && Get(Outcome(visit)) == AwaitingWard;
        internal static int CareOutcome(StoryVisit visit, VisitDisposition result) => result switch
        {
            VisitDisposition.Discharged => 1,
            VisitDisposition.Transfer when HasPersonalFollowup(visit) => AwaitingWard,
            VisitDisposition.Transfer => 1,
            VisitDisposition.Death => 3,
            _ => 2
        };
        internal static string NativeBuyerNameKey(StoryVisit visit)
        {
            switch (visit)
            {
                case StoryVisit.SickScavenger: return "name_sick_scav";
                case StoryVisit.SickLowerCitizen: return "name_sick_lower_levels_citizen";
                case StoryVisit.WoundedMan: return "name_wounded_man";
                case StoryVisit.InjuredSpacer: return "name_injured_spacer";
                default: return null;
            }
        }
        internal static bool Seen(PlayerStore store,string id)
        { return store.storeClientManager.permanentClientTracker != null && store.storeClientManager.permanentClientTracker.TryGetValue(id,out int n) && n > 0; }
        internal static bool ChengMemorial(PlayerStore store, int day)
        {
            if (store?.storeClientManager == null || !Seen(store, "wild_grandpa_cheng")) return false;
            int goodbye = Get("cheng-goodbye-seen");
            if (goodbye > 0) return day > goodbye;
            Set("cheng-goodbye-seen", day);
            return false;
        }
        private static bool Captured(PlayerStore store, string id)
        {
            // OnCriminalVisit adds every wanted arrival to arrestedClients, including people who leave free.
            // GrantWantedCaptureReward writes 1 to the poster only when the capture actually happens.
            return store.wantedStatus != null && store.wantedStatus.TryGetValue(id,out int state) && state == 1;
        }
        internal static bool Available(PlayerStore store, StoryVisit visit)
        {
            var data = store?.storeClientData;
            if (data == null || store.storeClientManager == null) return false;
            if (NativeBuyerNameKey(visit) != null) return true;
            if (visit == StoryVisit.Charity) return Get("public-care") > 0 && Recovered(StoryVisit.Eleanor) &&
                Available(store,StoryVisit.Eleanor);
            if (visit == StoryVisit.CharityFollowup) return Recovered(StoryVisit.Charity) &&
                Get("charity-return-due") > 0 && Get(Outcome(visit)) == 0 &&
                ModHelper.GetModData(DoctorMod.ModId,Prefix+"charity-patient","").Length > 0;
            if (visit == StoryVisit.Water || visit == StoryVisit.Fish || visit == StoryVisit.Ranch)
                return StoryTrade(store,visit);
            bool lun = !data.officerLunArrested && !Captured(store,"officerLunShot") &&
                !Captured(store,"officerLunBackOnDuty") && !Captured(store,"officerLunInspection");
            if (visit == StoryVisit.WoundedLun) return lun;
            if (visit == StoryVisit.Aftercare || visit == StoryVisit.LunWorker)
                return lun && Seen(store,"officerLunBackOnDuty");
            bool serpico = data.serpicoDocumentChoice == 1 && data.serpicoLetterDelivered && data.serpicoFoodKcal >= 2000 &&
                !data.serpicoReported && !Captured(store,"serpico6") && !Captured(store,"serpico7") &&
                !Captured(store,"serpicoConclusion") && Seen(store,"serpicoConclusion");
            bool eleanor = data.eleanorDriveChoice == StoreClientData.ELEANOR_CHOICE_LEAKED && data.eleanorConclusionDay > 0 &&
                !data.eleanorArrested && !data.isEleanorDead && !Captured(store,"eleanor9");
            switch (visit)
            {
                case StoryVisit.Serpico: case StoryVisit.Contract: return serpico;
                case StoryVisit.Eleanor: case StoryVisit.Vascular: case StoryVisit.Supplies: return eleanor;
                case StoryVisit.ReliefOne: case StoryVisit.ReliefTwo: return eleanor && serpico;
                default: return false;
            }
        }
        internal static bool StoryTrade(PlayerStore store, Clinic.StoryVisit visit)
        {
            if (store == null) return false;
            switch (visit)
            {
                case Clinic.StoryVisit.Water: return store.startType == NewGameData.StartType.WATER_MERCHANT || DoctorSupplies.Unlocked(store,"WATER_TRADER");
                case Clinic.StoryVisit.Fish: return store.startType == NewGameData.StartType.AQUAFARMER || DoctorSupplies.Unlocked(store,"AQUACULTURE");
                case Clinic.StoryVisit.Ranch: return store.startType == NewGameData.StartType.RANCHER || DoctorSupplies.Unlocked(store,"RETIRED_RANCHER");
                default: return false;
            }
        }
        internal static int Opening(int day)
        {
            if (Get("last-opening") != day)
            {
                Set("openings", Get("openings")+1);
                Set("last-opening", day);
            }
            return Get("openings");
        }
        private static bool Due(StoryVisit visit, int opening, int delay)
        {
            if (Get(Outcome(visit)) != 0) return false;
            string key = visit + ".due";
            int due = Get(key);
            if (due == 0) { due = opening + delay; Set(key,due); }
            return opening >= due;
        }
        internal static StoryVisit Appointment(PlayerStore store, int day, int tier, bool traumaReady)
        {
            int opening = Opening(day);
            bool serpico = Available(store,StoryVisit.Serpico), eleanor = Available(store,StoryVisit.Eleanor);
            // Start each eligible character's clock even when another appointment has priority.
            bool s = serpico && Due(StoryVisit.Serpico,opening,1);
            bool e = eleanor && Due(StoryVisit.Eleanor,opening,2);
            bool both = serpico && eleanor && Recovered(StoryVisit.Serpico) && Recovered(StoryVisit.Eleanor);
            bool joint = both && Due(StoryVisit.ReliefOne,opening,3);
            if (Get("served-day") == day) return StoryVisit.None;
            if (serpico && (Recovered(StoryVisit.Serpico) && Get("sponsored") == 0 ||
                AwaitingWardReply(StoryVisit.Serpico) && opening >= Get("Serpico.ward-due"))) return StoryVisit.Serpico;
            if (eleanor && (Recovered(StoryVisit.Eleanor) && Get("public-care") == 0 ||
                AwaitingWardReply(StoryVisit.Eleanor) && opening >= Get("Eleanor.ward-due"))) return StoryVisit.Eleanor;
            if (s) return StoryVisit.Serpico;
            if (e) return StoryVisit.Eleanor;
            if (joint) return StoryVisit.ReliefOne;
            if (both && Get(Outcome(StoryVisit.ReliefOne)) != 0 && Get(Outcome(StoryVisit.ReliefTwo)) == 0) return StoryVisit.ReliefTwo;
            if (Available(store,StoryVisit.CharityFollowup) && opening >= Get("charity-return-due")) return StoryVisit.CharityFollowup;
            if (Available(store,StoryVisit.Aftercare))
            {
                if (Get(Outcome(StoryVisit.WoundedLun)) == 0 && Due(StoryVisit.Aftercare,opening,1)) return StoryVisit.Aftercare;
                if (Recovered(StoryVisit.WoundedLun) && traumaReady && Due(StoryVisit.LunWorker,opening,1)) return StoryVisit.LunWorker;
            }
            if (eleanor && Recovered(StoryVisit.Eleanor))
            {
                if (tier >= 4 && Due(StoryVisit.Vascular,opening,3)) return StoryVisit.Vascular;
                if (opening >= Get("order-next") && opening % 2 == 0) return StoryVisit.Supplies;
            }
            if (Available(store,StoryVisit.Charity) && Due(StoryVisit.Charity,opening,2)) return StoryVisit.Charity;
            if (serpico && Recovered(StoryVisit.Serpico) && opening >= Get("contract-next")) return StoryVisit.Contract;
            foreach (var trade in new[] {StoryVisit.Water, StoryVisit.Fish, StoryVisit.Ranch})
                if (Available(store,trade) && Due(trade,opening,2)) return trade;
            return StoryVisit.None;
        }
        internal static string History(StoryVisit visit, bool advanced)
        {
            switch (visit)
            {
                case StoryVisit.SickScavenger: return ClinicSession.MedicalHistory(MedicalCase.SickScavenger);
                case StoryVisit.SickLowerCitizen: return ClinicSession.SickLowerCitizenHistory;
                case StoryVisit.WoundedMan: return "The shot caught my right forearm. I held my sleeve against it all the way here.";
                case StoryVisit.InjuredSpacer: return "A crate caught me across the ribs on the loading deck. When I reach up with my right arm, the ribs on that side hurt.";
                case StoryVisit.Charity: return Get("public-care") == 2 ?
                    "Eleanor said to bring the full fee. This is what I've got. Look at his arm first?" :
                    "Eleanor said you’d see an uninsured worker. The shift fund brought a dressing. Their right sleeve is soaked.";
                case StoryVisit.Water: return "A tap burst on my round. I cut my right forearm closing the valve. I brought a dressing and some water from the tap, in case the crew wants a sample.";
                case StoryVisit.Fish: return "An aquafarm worker caught their left foot on a torn tank grate. The boot is wet through. Here’s the dressing.";
                case StoryVisit.Ranch: return advanced ? "A rat got the keeper across the right forearm yesterday. Today they couldn't steady the feed scoop. We've had to leave the pens to the next shift." :
                    "The latch on a rat pen cut the keeper’s right forearm. We brought a dressing from the ranch.";
                case StoryVisit.WoundedLun: return "Keep this quiet. My right sleeve hasn’t stopped bleeding since the ambush.";
                case StoryVisit.Aftercare: return "Medbay closed the wound. Can you check the incision before my shift?";
                case StoryVisit.Serpico: return advanced ? "Keep the shutter low. That burn on my right arm got hot while I was hiding. Now I have chills." :
                    "Can we talk behind the shutter? I ran out of water yesterday. My mouth is dry and I feel unsteady.";
                case StoryVisit.Eleanor: return advanced ? "The cut on my right forearm was red yesterday. This morning I couldn't close my hand around the tools. A mate had to carry them back." :
                    "Caught my arm on scrap. I wrapped my right sleeve round it. Look, it's coming through again.";
                case StoryVisit.Vascular: return "Medbay repaired the graft. I brought a sealed Blue Blood bag for this patient. Check the incision and the hand first.";
                case StoryVisit.LunWorker: return "You patched me up after the ambush. I told the dock crew to bring their mate here. A forklift pinned them. Feel how cold their hands are.";
                case StoryVisit.ReliefOne: return "First stretcher from the relief shift. A crate split and cut the worker’s right arm. We brought a dressing.";
                case StoryVisit.ReliefTwo: return advanced ? "The forklift pinned them against a post. They talked all the way to the lift. After that I had to lean in to hear them." :
                    "Second stretcher. A porter scraped their right arm on a hatch. We brought the clean roll.";
                default: return "One of our runners caught their right sleeve on a broken door. You’ll find the cut underneath.";
            }
        }
    }
}
