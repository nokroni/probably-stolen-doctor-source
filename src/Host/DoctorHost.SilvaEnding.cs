using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    // R6 of the second reading (docs/plot-and-immersion-revision.md): an ending in two beats, with D-018 and D-019.
    // Beat one, closure: the morning after the doctor writes the answer on Silva's note, or ten shop openings after the
    // comparison when no line is ever written, a Medbay attendant brings Silva's manikin and his case. The one choice
    // opens the clasp at the first try: a roll of paper and a spare bulb for the wrist pump, nothing handed over and
    // nothing that names an illness (D-019). From then on his manikin is in the clinic, so his archived lessons open
    // (D-018) and Jackson's practice says whose manikin it is. Beat two, legacy: three shop openings after the later of
    // the first signed cure and beat one, or ten after beat one when no cure has been signed, a newcomer sent by Joe
    // asks about the manikin. The doctor gives Silva's instruction and offers the signature, and the scene closes on
    // narration with nothing left to click. The plate then dates the closed file. Both beats come through the
    // return-visitor queue and play to the end once.
    public sealed partial class DoctorHost
    {
        internal const string CaseCategory = "silva-case", NewcomerCategory = "silva-newcomer";
        // The day each beat played. The plate reads the second directly (DoctorKit).
        internal const string ManikinBack = "silva.ending.manikin", S17Closed = "silva.ending.closed";
        private const string CaseQueued = "silva.ending.case-queued", NewcomerQueued = "silva.ending.newcomer-queued";
        internal const string OpeningsAfterCompare = "silva.ending.openings-compare", OpeningsAfterManikin = "silva.ending.openings-manikin",
            OpeningsAfterCure = "silva.ending.openings-cure";
        // The Grade II greeting holds Silva's pocket line (silva_l2_b); beat two's narration answers it only if it was read.
        internal const string PocketGreeting = "silva.ending.pocket-greeting";
        private const string PumpLine = "silva.ending.pump-line";
        internal const string ArchiveSinceFarewell = "silva.ending.archive-since-farewell";
        internal const string EndingSave = "story.second-reading-ending-save";
        // First guesses from the note.
        internal const int CaseFallbackOpenings = 10, NewcomerAfterCure = 3, NewcomerWithoutCure = 10;

        internal const string CaseArrival = "They cleared out Dr. Silva's place. His manikin's on the trolley outside.";
        internal const string CaseTag = "And this case. The tag on the clasp has your door number on it. We haven't touched the clasp.";
        internal const string OpenClasp = "Open the clasp.";
        internal const string CaseContents =
            "The clasp opens on the first try. Inside are a roll of paper and a spare bulb for the little pump in the manikin's wrist.";
        internal const string NewcomerName = "New intern";
        internal const string NewcomerAsks = "Joe says Dr. Silva's manikin lives here now. Which end do I take, Doc?";
        internal const string NewcomerAnswer = "Take the feet. There's a pump in the wrist. Feel for it twice.";
        internal const string NewcomerSigns = "You sign today's handover.";
        internal const string HandsInPockets = "You put your hands in your pockets and watch.", StepBack = "You step back and watch.";

        internal static bool SilvaManikinBack => ModHelper.GetModDataInt(DoctorMod.ModId, ManikinBack, 0) > 0;
        // D-018: the archived lessons open on his manikin, so they wait for it. A save already past the farewell when this
        // build was installed had them from the farewell and keeps them.
        internal static bool SilvaArchiveOpen =>
            SilvaManikinBack || ModHelper.GetModDataBool(DoctorMod.ModId, ArchiveSinceFarewell, false);
        internal static bool PocketGreetingShown => ModHelper.GetModDataBool(DoctorMod.ModId, PocketGreeting, false);
        internal static int S17ClosedDay => ModHelper.GetModDataInt(DoctorMod.ModId, S17Closed, 0);

        // The first signed cure on either chart, Mara's or the shopkeeper's own.
        private static int FirstSignedCure
        {
            get
            {
                int mara = DoctorSentinel.Get("mara.cured"), own = DoctorSentinel.Get("player.cured");
                return mara > 0 && own > 0 ? Math.Min(mara, own) : Math.Max(mara, own);
            }
        }

        private static int Openings(string counter) => ModHelper.GetModDataInt(DoctorMod.ModId, counter, 0);

        // One count per shop opening on a day after the anchor, kept per anchor, as R1's nudge counts them.
        private void CountOpeningSince(int anchor, string counter)
        {
            string mod = DoctorMod.ModId, counted = counter + "-day";
            if (anchor <= 0 || visitDay <= anchor || ModHelper.GetModDataInt(mod, counted, 0) == visitDay) return;
            ModHelper.SetModDataInt(mod, counted, visitDay);
            ModHelper.SetModDataInt(mod, counter, Openings(counter) + 1);
        }

        // Each shop opening, before the visitors are queued: count the openings, then put a beat that has come due on
        // this morning's return-visitor queue, once. A beat that is dismissed unplayed stays due and comes back.
        private void QueueSilvaEnding()
        {
            string mod = DoctorMod.ModId;
            int compared = DoctorSentinel.Get("compared"), back = ModHelper.GetModDataInt(mod, ManikinBack, 0), cure = FirstSignedCure;
            CountOpeningSince(compared, OpeningsAfterCompare);
            CountOpeningSince(back, OpeningsAfterManikin);
            CountOpeningSince(cure, OpeningsAfterCure);
            if (compared > 0 && back == 0 && ModHelper.GetModDataInt(mod, CaseQueued, 0) == 0)
            {
                int written = DoctorSentinel.NoteWording > 0 ? Math.Max(1, DoctorSentinel.Get("note-line-day")) : 0;
                if (written > 0 ? visitDay > written : Openings(OpeningsAfterCompare) >= CaseFallbackOpenings)
                {
                    ScheduleDispatchReply(CaseCategory, 0, CaseArrival, SpriteDict.GetRandomMedMaleSpriteName(), CaseTag, null);
                    ModHelper.SetModDataInt(mod, CaseQueued, visitDay);
                }
            }
            if (back > 0 && S17ClosedDay == 0 && ModHelper.GetModDataInt(mod, NewcomerQueued, 0) == 0 &&
                (cure == 0 ? Openings(OpeningsAfterManikin) >= NewcomerWithoutCure :
                    Openings(cure > back ? OpeningsAfterCure : OpeningsAfterManikin) >= NewcomerAfterCure))
            {
                // A stock portrait serves the newcomer; the record keeps it.
                ScheduleDispatchReply(NewcomerCategory, 0, NewcomerAsks, SpriteDict.GetRandomMinerSpriteName(), "", null);
                ModHelper.SetModDataInt(mod, NewcomerQueued, visitDay);
            }
        }

        private void ReceiveSilvaManikin()
        {
            if (!SilvaManikinBack) ModHelper.SetModDataInt(DoctorMod.ModId, ManikinBack, Math.Max(1, visitDay));
        }

        private void CloseS17File()
        {
            if (S17ClosedDay == 0) ModHelper.SetModDataInt(DoctorMod.ModId, S17Closed, Math.Max(1, visitDay));
        }

        // The first wrist check of Jackson's practice on Silva's manikin takes this once.
        internal static bool TakeSilvaPumpLine()
        {
            if (!SilvaManikinBack || ModHelper.GetModDataInt(DoctorMod.ModId, PumpLine, 0) != 0) return false;
            ModHelper.SetModDataInt(DoctorMod.ModId, PumpLine, Math.Max(1, StoreStation.Instance.dayCounter));
            return true;
        }

        // On the Doctor start Silva tells the resident on Day 1 that he finally fixed the pump in the manikin's wrist
        // (silva_dummy). That bubble comes before the drill can be taken or turned down.
        internal static bool SilvaFixedThePump
        {
            get
            {
                var store = DoctorRack.ActiveStore;
                string day1 = ModHelper.GetModData(DoctorMod.ModId, DrillKey, "");
                return store != null && store.startScenarioId == DoctorMod.ScenarioId && (day1 == "trained" || day1 == "referred");
            }
        }

        // Saves from before the ending: 1.0.46 and the earlier 1.0.47 builds, so its own flag. One already past the farewell
        // had Silva's archived lessons from the farewell on and keeps them (R1 keeps such a save's tabs the same way). A Grade
        // II workshop completed before the farewell came from the live greeting. After the farewell a legacy
        // completion can also come from archived practice, so require evidence of the live workshop there.
        private static void MigrateSecondReadingEnding()
        {
            string mod = DoctorMod.ModId;
            if (ModHelper.GetModDataBool(mod, EndingSave, false)) return;
            if (SilvaFarewellDone) ModHelper.SetModDataBool(mod, ArchiveSinceFarewell, true);
            if (ModHelper.GetModDataBool(mod, WorkshopCompleteKey(2), false) &&
                (!SilvaFarewellDone || ModHelper.GetModDataInt(mod, WorkshopReferralKey, 0) == 2))
                ModHelper.SetModDataBool(mod, PocketGreeting, true);
            ModHelper.SetModDataBool(mod, EndingSave, true);
        }
    }
}
