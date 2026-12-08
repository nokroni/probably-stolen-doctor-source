using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    // R2 of the second reading (docs/plot-and-immersion-revision.md): Silva between handovers 18 and 40. Three
    // counter-only visits, none with a bedside, a fee, license credit or a gate. A asks after the last transfer the
    // first morning after paid handover 26; B has the doctor address the fold the first morning after handover 34 and
    // says when he means to come back (D-025); C comes the morning after the first recorded death. Stage values below 4
    // are workshops, so these are 5 to 7.
    public sealed partial class DoctorHost
    {
        internal const int VisitA = 5, VisitB = 6, VisitC = 7;
        internal const string VisitADue = "silva.visit-a-due", VisitBDue = "silva.visit-b-due";
        internal const string TransferOnRecord = "silva.transfer-on-record";
        internal const string FirstDeath = "silva.first-death", FirstDeathDay = "silva.first-death-day";
        private const string SilvaVisitDay = "silva.visit-day", SilvaVisitStage = "silva.visit-stage";
        private int silvaStage;

        private static string CounterVisitKey(int stage) =>
            stage == VisitA ? "silva.visit-a" : stage == VisitB ? "silva.visit-b" : "silva.visit-c";
        // "" while it may still come, "seen" once the player has answered, "dropped" once its drop rule applied.
        internal static string CounterVisitState(int stage) => ModHelper.GetModData(DoctorMod.ModId, CounterVisitKey(stage), "");
        internal static bool CounterVisitSeen(int stage) => CounterVisitState(stage) == "seen";
        private static void SetCounterVisit(int stage, string state) => ModHelper.SetModData(DoctorMod.ModId, CounterVisitKey(stage), state);

        // D-030: Lin knew Silva. His one line at the Desk plays while Silva is alive and after Visit A.
        internal static bool LinRemembersSilva => !SilvaFarewellDone && CounterVisitSeen(VisitA);

        // Whether a counter visit may come this morning. A drop rule, once it applies, is final.
        private bool CounterVisitDue(int stage)
        {
            if (CounterVisitState(stage) != "") return false;
            string mod = DoctorMod.ModId;
            int cases = DoctorRack.Cases;
            if (stage == VisitA)
            {
                if (cases < 26 || visitDay < ModHelper.GetModDataInt(mod, VisitADue, visitDay)) return false;
                if (cases < 34 && ModHelper.GetModDataBool(mod, TransferOnRecord, false)) return true;
            }
            else if (stage == VisitB)
            {
                if (cases < 34 || visitDay < ModHelper.GetModDataInt(mod, VisitBDue, visitDay)) return false;
                if (cases < 40) return true;
            }
            else
            {
                // C is never deferred: only the morning after the death, and only while Recent cases still holds that chart.
                int death = ModHelper.GetModDataInt(mod, FirstDeathDay, 0);
                if (death == 0 || visitDay <= death) return false;
                if (visitDay == death + 1 && Array.IndexOf(ClinicCareArchive.Recent(), ModHelper.GetModData(mod, FirstDeath, "")) >= 0)
                    return true;
            }
            SetCounterVisit(stage, "dropped");
            return false;
        }

        // Routine and story outcomes pass here once each, after the receipt is committed.
        private void NoteVisitOutcome(string receipt, VisitDisposition outcome)
        {
            RecordCounterConsequence(receipt, outcome);
            string mod = DoctorMod.ModId;
            if (outcome == VisitDisposition.Transfer)
            {
                ModHelper.SetModDataBool(mod, TransferOnRecord, true);
                ScheduleMaraSlipVisit();
            }
            else if (outcome == VisitDisposition.Death && ModHelper.GetModData(mod, FirstDeath, "") == "")
            {
                ModHelper.SetModData(mod, FirstDeath, receipt);
                ModHelper.SetModDataInt(mod, FirstDeathDay, visitDay);
            }
            WithdrawDroppedSilvaVisit();
        }

        // A handover can reach 34 (A) or 40 (B) while Silva still waits in the queue for that visit. He is called off.
        private void WithdrawDroppedSilvaVisit()
        {
            if (silva == null || silvaStage < VisitA || SilvaAtCounter() || CounterVisitDue(silvaStage)) return;
            // Only Silva leaves the line; the receipt being settled keeps its reply.
            silva.OnDismiss = silva.OnArrival = null;
            doctorStore?.storeClientManager.clientStack.Remove(silva);
            silva = null;
            silvaStage = 0;
        }

        private void MarkSilvaVisit(int stage)
        {
            ModHelper.SetModDataInt(DoctorMod.ModId, SilvaVisitDay, visitDay);
            ModHelper.SetModDataInt(DoctorMod.ModId, SilvaVisitStage, stage);
        }

        // One Silva visit fits in a morning. Once one has come, only that visit may come back to finish.
        private int SilvaVisitToday => ModHelper.GetModDataInt(DoctorMod.ModId, SilvaVisitDay, 0) == visitDay ?
            ModHelper.GetModDataInt(DoctorMod.ModId, SilvaVisitStage, 0) : 0;

        // Saves from before these visits: 1.0.46 and the earlier 1.0.47 builds, so its own flag. One that already held more
        // than 34 handovers fires neither A nor B; from 34 A drops by its own rule. Outcomes recorded before the update count:
        // a transfer on record serves A, and a death on record means the first loss is past, so C never comes.
        internal const string CounterVisitsSave = "story.second-reading-visits-save";
        private static void MigrateCounterVisits()
        {
            string mod = DoctorMod.ModId;
            if (ModHelper.GetModDataBool(mod, CounterVisitsSave, false)) return;
            if (DoctorRack.Cases > 34)
                foreach (int stage in new[] { VisitA, VisitB })
                    if (CounterVisitState(stage) == "") SetCounterVisit(stage, "dropped");
            bool transfer = false, death = false;
            foreach (string key in ModHelper.GetModDataKeys(mod))
            {
                const string legacyOutcome = ".disposition";
                if (key.StartsWith(FarewellCareRecord, StringComparison.Ordinal)) continue;
                if (key.EndsWith(legacyOutcome, StringComparison.Ordinal))
                {
                    string receipt = key.Substring(0, key.Length - legacyOutcome.Length);
                    if (ModHelper.GetModData(mod, receipt + ClinicInvoice.OutcomeEvidence, null) != null) continue;
                }
                else if (!key.EndsWith(ClinicInvoice.OutcomeEvidence, StringComparison.Ordinal)) continue;
                if (!int.TryParse(ModHelper.GetModData(mod, key, ""), out int outcome)) continue;
                transfer |= outcome == (int)VisitDisposition.Transfer;
                death |= outcome == (int)VisitDisposition.Death;
            }
            if (transfer) ModHelper.SetModDataBool(mod, TransferOnRecord, true);
            if (death && CounterVisitState(VisitC) == "") SetCounterVisit(VisitC, "dropped");
            ModHelper.SetModDataBool(mod, CounterVisitsSave, true);
        }
    }
}
