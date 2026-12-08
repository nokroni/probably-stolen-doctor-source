using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string LaundryDeclined = "laundry-declined";
        private const string ForemanVisit = "shift-foreman";
        private const string ForemanSister = "foreman-sister";
        private const string SecurityVisit = "security-asks-luo";
        private const string LuoSister = "luo-sister";
        private const string Consequence = "clinic.consequence.";

        private const string LaundryReturns =
            "I went back to the queue that day. Missed the shift and lost half a day's pay. The work kit still needs its bandage. Have you got a plain one?";
        private const string ForemanAsks =
            "I run dock three. One of my crew came in limping, and someone saw him leave your door. Write me a slip so I can log it.";
        private const string SecurityAsks =
            "There's a dispatcher, name of Luo. His wristband hasn't scanned at Medbay's door in days. Someone says he came down to this level.";

        internal static bool LuoSentPatients =>
            DoctorRack.InShop && ModHelper.GetModDataInt(DoctorMod.ModId, Consequence + SecurityVisit + ".answer", 0) == 1;

        private const string CharityTransfer = Consequence + "charity-transfer";
        private const string NurseAsked = Consequence + "nurse-asked";

        private bool ReplyToRefusal()
        {
            if (!IntakeReady || !visitPending || Teaching) return false;
            bool laundry = CriticalCatalog.IndexForSeed(caseSeed) == CriticalCatalog.LaundryQueue;
            if (!laundry && !ClinicSession.IsBuildingSecondOpinion(caseSeed)) return false;
            if (laundry)
                PlanConsequence(LaundryDeclined, VisitKey, 3);
            selection = CounterChoice.None;
            thankDialogueOpen = true;
            var client = visitor;
            int generation = visitGeneration;
            var reply = new Dialogue().SetText(client.displayName, Texts.T(laundry ?
                "Right. Back to the queue, then." :
                "No matter. The building doctor has a slot this afternoon. I'll go back up."));
            reply.SetEndAction(() =>
            {
                if (generation != visitGeneration || visitor != client || !AtCounter()) return;
                thankDialogueOpen = false;
                releaseVisitor = true;
            });
            DialogUIManager.Instance.StartDialogue(reply, true);
            return true;
        }

        private void PlanConsequence(string category, string receipt, int wait)
        {
            string key = Consequence + category;
            if (ModHelper.GetModDataInt(DoctorMod.ModId, key + ".opening", 0) > 0) return;
            ModHelper.SetModData(DoctorMod.ModId, key + ".receipt", receipt);
            ModHelper.SetModDataInt(DoctorMod.ModId, key + ".opening", DoctorStory.Opening(visitDay) + wait);
        }

        private void RecordCounterConsequence(string receipt, VisitDisposition outcome)
        {
            int seed = ModHelper.GetModDataInt(DoctorMod.ModId, receipt + ".seed", 0);
            if (seed == ClinicSession.RevolutionWoundSeed && outcome is VisitDisposition.Transfer or VisitDisposition.Discharged)
                PlanConsequence(ForemanVisit, receipt, 2);
            if (CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed)) && outcome == VisitDisposition.Discharged)
                PlanConsequence(SecurityVisit, receipt, 2);
            if (outcome == VisitDisposition.Transfer && DoctorStory.Get("public-care") == 1 &&
                receipt == DoctorStory.Prefix + StoryReceiptKey(StoryVisit.Charity, visitDay))
                ModHelper.SetModData(DoctorMod.ModId, CharityTransfer, receipt);
        }

        private string CounterRecordLine()
        {
            string mod = DoctorMod.ModId;
            string visitLine = VisitKey + ".record-line";
            string saved = ModHelper.GetModData(mod, visitLine, null);
            if (saved != null) return saved.Length == 0 ? null : saved;
            if (FirstClinicShift || !IntakeReady || !ClinicSession.CounterHasTimeToTalk(caseSeed, referralTier) ||
                ClinicSession.CounterLocalCareReason(caseSeed, referralTier) != null) return null;
            string offerKey = Consequence + "record-offers";
            int offer = ModHelper.GetModDataInt(mod, offerKey, 0) + 1;
            ModHelper.SetModDataInt(mod, offerKey, offer);
            string line = offer % 3 == 0 ? SelectCounterRecordLine() : "";
            ModHelper.SetModData(mod, visitLine, line);
            return line.Length == 0 ? null : line;
        }

        private string SelectCounterRecordLine()
        {
            string mod = DoctorMod.ModId, faction = DoctorVisitor.FactionFor(caseSeed, referralTier);
            string Remember(string key, string line)
            {
                string flag = Consequence + "heard." + key;
                if (ModHelper.GetModDataBool(mod, flag, false)) return "";
                ModHelper.SetModDataBool(mod, flag, true);
                return line;
            }
            if (ClinicSession.IsSelfPresenting(caseSeed) && DoctorRack.Tier == 2 && DoctorKit.LicenseOnDisplay)
            {
                string plate = Remember("plate", "New plate in your case. Grade two? Then I'm done queuing upstairs.");
                if (plate.Length > 0) return plate;
            }
            int shared = 0, privateCount = 0;
            bool checkedFreight = false;
            foreach (string receipt in ClinicCareArchive.Recent())
            {
                if (!ModHelper.GetModData(mod, receipt, "").StartsWith("settled/", StringComparison.Ordinal)) continue;
                int seed = ModHelper.GetModDataInt(mod, receipt + ".seed", 0);
                if (!checkedFreight && CriticalCatalog.IsEastFreight(CriticalCatalog.IndexForSeed(seed)) &&
                    DoctorVisitor.FactionFor(seed, referralTier) == faction)
                {
                    checkedFreight = true;
                    if (ClinicInvoice.ReadRecordedOutcome(receipt) == VisitDisposition.Death)
                    {
                        string freight = Remember("freight", "The whole dock knows the last one didn't make it. You're still the only doctor on this level with a bed.");
                        if (freight.Length > 0) return freight;
                    }
                }
                bool? patrol = ClinicInvoice.PatrolSlipConsent(receipt);
                var revolution = ReadRevolutionCredit(receipt);
                if (patrol == true || revolution == RevolutionReceiptCredit.ReliefDesk) shared++;
                if (patrol == false || revolution == RevolutionReceiptCredit.Private) privateCount++;
            }
            if (ClinicSession.IsSelfPresenting(caseSeed)) return "";
            if (privateCount > shared)
                return Remember("private", "Word is your receipts don't go to anyone's office. Take a look, will you?");
            return shared > privateCount && faction == StoreReputation.FACTION_SECURITY ?
                Remember("shared", "The squad says accounts takes your slips. See to my partner first.") : "";
        }

        private void AddNurseWardReply(StoreClient client, Dialogue acknowledgement)
        {
            string mod = DoctorMod.ModId;
            string receipt = ModHelper.GetModData(mod, CharityTransfer, "");
            if (receipt.Length == 0 || ModHelper.GetModDataBool(mod, NurseAsked, false)) return;
            var tail = acknowledgement.nextDialogue;
            acknowledgement.nextDialogue = null;
            var question = acknowledgement.NextDialogue().SetText(client.displayName, Texts.T(
                "The one from our line who came to you. Did the ward get your handover sheet? Nobody's sent word back to my clinic."));
            question.SetStartAction(() =>
            {
                if (CanSpeakAtNativeCounter(client)) ModHelper.SetModDataBool(mod, NurseAsked, true);
            });
            bool signed = DoctorNightDesk.WardIntakeSigned(receipt);
            var reply = question.NextDialogue().SetText("PLAYER", Texts.T(signed ?
                "They did. The night nurse signed for it." : "I'm still waiting too."));
            if (!signed) reply = reply.NextDialogue().SetText(client.displayName, Texts.T("Then we're waiting on the same slip."));
            reply.nextDialogue = tail;
        }

        private void QueueCounterConsequences()
        {
            foreach (string category in new[] { LaundryDeclined, ForemanVisit, SecurityVisit })
            {
                string key = Consequence + category;
                int due = ModHelper.GetModDataInt(DoctorMod.ModId, key + ".opening", 0);
                if (due <= 0 || ModHelper.GetModDataBool(DoctorMod.ModId, key + ".queued", false) ||
                    DoctorStory.Opening(visitDay) < due) continue;
                string receipt = ModHelper.GetModData(DoctorMod.ModId, key + ".receipt", "");
                if (receipt.Length == 0) continue;
                string line = category == LaundryDeclined ? LaundryReturns : category == ForemanVisit ? ForemanAsks : SecurityAsks;
                string portrait = category == LaundryDeclined ?
                    ModHelper.GetModData(DoctorMod.ModId, receipt + ".portrait", "") :
                    category == ForemanVisit ? SpriteDict.GetClerkSpriteName() : SpriteDict.GetRandomMedMaleSpriteName();
                ScheduleDispatchReply(category, 0, line, portrait, "", receipt);
                ModHelper.SetModDataBool(DoctorMod.ModId, key + ".queued", true);
            }
        }

        private void AddConsequenceChoices(Dialogue prompt, string category, string receipt, Func<bool> current,
            Action acknowledge, Action<string> reply)
        {
            bool security = category == SecurityVisit;
            void AddAnswer(string caption, int answer)
            {
                StoryChoice(prompt, caption, () =>
                {
                    if (!current()) return;
                    ModHelper.SetModDataInt(DoctorMod.ModId, Consequence + category + ".answer", answer);
                    string sisterLine = security
                        ? answer == 1 ? "Security asked at the shift clinic. Nobody could say where he'd been. He made the six o'clock check."
                            : "Security went to the shift clinic. He didn't dare go to the six o'clock check."
                        : answer == 1 ? "The foreman got nothing out of anyone. They docked him half a shift, but his number isn't on anything. Thanks, Doc."
                            : "Your slip saved his half shift. But now the foreman has it on paper that he came to you.";
                    string portrait = security ? ModHelper.GetModData(DoctorMod.ModId, receipt + ".portrait", "") :
                        SpriteDict.GetRandomScavFemaleSpriteName();
                    ScheduleDispatchReply(security ? LuoSister : ForemanSister, 1, sisterLine, portrait, "", receipt);
                    acknowledge();
                    reply(security ? "Noted." : answer == 1 ? "Then I log him half a shift short." : "Date and amount. That's enough for my log.");
                });
            }
            AddAnswer(security ? "My charts go to the patient and the ward that receives them." :
                "Charts go to the patient. If he wants a slip, he can ask me himself.", 1);
            if (security || ReadRevolutionCredit(receipt) == RevolutionReceiptCredit.ReliefDesk)
                AddAnswer(security ? "He was here. He walked out on his own." :
                    "I'll write one. Date and amount, nothing else.", 2);
        }
    }
}
