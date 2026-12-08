using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal static partial class DoctorNightDesk
    {
        private const string WardReceiptIndex = "ward-receipts-v2";
        private const string LegacyWardReceipt = "ward-receipt";
        private const string WardCustody = "ward-custody.";
        private const string WardIntake = "ward-intake.";
        private const string WardRead = "ward-read.";
        private const string WardAuthorized = ".ward-intake-copy-authorized";
        private const string RideWardConsent = ".ride-ward-copy-choice";
        private const string ChaseWardConsent = ".chase-ward-copy-choice";
        private const string ChaseWardCall = "ward-chase-call.";
        private const string ChaseCallHeard = "ward-chase-call-heard.";
        private const string RideDischarge = "ward-ride-discharge.";
        private const string RideDischargeHeard = "ward-ride-discharge-heard.";
        private const string RideRecheckDue = "ward-ride-recheck-due";
        private const string RideRecheckSource = "ward-ride-recheck-source";
        private const string RideRecheckBooked = "ward-ride-recheck-booked.";
        private const string RideRecheckRead = "ward-ride-recheck-read.";
        internal const string RideDischargeLine = "The cardiac ward filed his signed discharge. He was cleared to go home.";
        private const string RedTagIntake = ".red-tag-kitchen-plan";
        private const string RedTagContact = ".red-tag-radio-consent";
        private const int RedTagHoldTrays = 1, RedTagCoverShift = 2;

        private static string WardRecallCategory(int chart) => CriticalCatalog.IsChase(chart) ? "chase" :
            chart == CriticalCatalog.RedTag ? "red-tag" : chart == CriticalCatalog.OneNameMissing ? "missing-name" :
            chart == CriticalCatalog.OneRideApproved ? "one-ride" : null;

        internal static bool HasWardCorrespondence(int chart) => WardRecallCategory(chart) != null;

        internal static void AuthorizeWardIntakeCopy(string receipt, int chart)
        {
            if (HasWardCorrespondence(chart))
                ModHelper.SetModDataBool(DoctorMod.ModId,receipt+WardAuthorized,true);
        }

        private static bool HasWardConsent(string receipt) =>
            ModHelper.GetModDataBool(DoctorMod.ModId,receipt+WardAuthorized,false) &&
            (!CriticalCatalog.IsChase(ReceiptChart(receipt)) || ChaseWardChoice(receipt)==2);

        internal static int RideWardChoice(string receipt) => ModHelper.GetModDataInt(DoctorMod.ModId,receipt+RideWardConsent,0);

        internal static void RecordRideWardChoice(string receipt,bool authorize)
        {
            if (RideWardChoice(receipt) != 0) return;
            ModHelper.SetModDataInt(DoctorMod.ModId,receipt+RideWardConsent,authorize ? 2 : 1);
            ModHelper.SetModDataBool(DoctorMod.ModId,receipt+WardAuthorized,authorize);
        }

        internal static int ChaseWardChoice(string receipt) => ModHelper.GetModDataInt(DoctorMod.ModId,receipt+ChaseWardConsent,0);

        internal static void RecordChaseWardChoice(string receipt,bool authorize)
        {
            if (ChaseWardChoice(receipt) != 0) return;
            ModHelper.SetModDataInt(DoctorMod.ModId,receipt+ChaseWardConsent,authorize ? 2 : 1);
            ModHelper.SetModDataBool(DoctorMod.ModId,receipt+WardAuthorized,authorize);
        }

        internal static int ChaseFiledStrips(string receipt) => Math.Max(0,Math.Min(2,
            ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".chase-filed-strips",0)));

        private static bool ChaseCallShareable(string receipt) => CriticalCatalog.IsChase(ReceiptChart(receipt)) &&
            ChaseWardChoice(receipt)==2 &&
            CanReadWardIntake(receipt) && Number(ChaseWardCall+receipt)>0;

        internal static string PendingChaseCall()
        {
            foreach (var receipt in WardReceipts())
                if (ChaseCallShareable(receipt) && Number(ChaseCallHeard+receipt)==0) return receipt;
            return "";
        }

        internal static void AcknowledgeChaseCall(string receipt)
        {
            if (ChaseCallShareable(receipt)) Number(ChaseCallHeard+receipt,1);
        }

        internal static string ChaseCallReply(string receipt)
        {
            if (!ChaseCallShareable(receipt)) return "I came by to ask if there's any news from the ward.";
            return ChaseFiledStrips(receipt)>0 ?
                "He called me himself. First thing he asked was whether I'd handed his shift log back in. Thanks for filing the heart tracings, Doc." :
                "He called me himself. First thing he asked was whether I'd handed his shift log back in. That's my brother, all right.";
        }

        internal static bool RideDischargeSigned(string receipt) => CanReadWardIntake(receipt) && Number(RideDischarge+receipt) > 0;

        internal static string PendingRideDischarge()
        {
            foreach (var receipt in WardReceipts())
                if (RideDischargeSigned(receipt) && Number(RideDischargeHeard+receipt) == 0) return receipt;
            return "";
        }

        internal static void AcknowledgeRideDischarge(string receipt)
        {
            if (RideDischargeSigned(receipt)) Number(RideDischargeHeard+receipt,1);
        }

        private static bool RideRecheckEligible(string receipt) => !String.IsNullOrEmpty(receipt) &&
            ReceiptChart(receipt)==CriticalCatalog.OneRideApproved && RideWardChoice(receipt)==2 && RideDischargeSigned(receipt) &&
            ModHelper.GetModData(DoctorMod.ModId,receipt+".portrait","").Length>0;

        private static bool MayBookRideRecheck(string receipt) => RideRecheckEligible(receipt) &&
            Number(RideRecheckRead+receipt)>0 && Number(RideRecheckBooked+receipt)==0 && Saved(RideRecheckSource).Length==0;

        internal static string PendingRideRecheck(int day)
        {
            string receipt = Saved(RideRecheckSource);
            return day >= Number(RideRecheckDue) && RideRecheckEligible(receipt) ? receipt : "";
        }

        internal static void AcknowledgeRideRecheck(string receipt)
        {
            if (receipt==Saved(RideRecheckSource)) Saved(RideRecheckSource,"");
        }

        private static string WardUpdateText(string receipt)
        {
            string update = Texts.T(LatestWardLine(receipt));
            if (!RideRecheckEligible(receipt)) return update;
            Number(RideRecheckRead+receipt,1);
            return update+"\n"+Texts.T("He added a note. ‘Can I come by after my next trip upstairs? I’d like to tell you how it went.’");
        }

        internal static void RecordRedTagIntake(string receipt,bool sponsored)
        {
            if (KitchenPlan(receipt) == 0)
                ModHelper.SetModDataInt(DoctorMod.ModId,receipt+RedTagIntake,sponsored ? RedTagCoverShift : RedTagHoldTrays);
            ModHelper.SetModDataBool(DoctorMod.ModId,receipt+RedTagContact,true);
        }

        private static int KitchenPlan(string receipt) => ModHelper.GetModDataInt(DoctorMod.ModId,receipt+RedTagIntake,0);
        private static bool MayUseKitchenRadio(string receipt) => ModHelper.GetModDataBool(DoctorMod.ModId,receipt+RedTagContact,false);

        internal static string RedTagShiftReply(string receipt,DoseResult broadguard)
        {
            int plan = KitchenPlan(receipt);
            if (plan == RedTagCoverShift) return broadguard == DoseResult.Responded ?
                "We got all the trays out. The desk set the donor's pack aside before we left, so I had time to find cover." :
                "We got the trays out. I found cover before we left. The unused pack went back to the relief desk.";
            if (plan == RedTagHoldTrays) return broadguard != DoseResult.Unavailable ?
                "I put the trays on hold that shift. I'll tell the office we had to use a pack from your stock." :
                "I put the trays on hold while I stayed with her. The next crew opened for their shift.";
            return "";
        }

        private static bool HasVerifiedHandoff(string receipt)
        {
            VisitDisposition outcome = ClinicInvoice.ReadRecordedOutcome(receipt);
            return (outcome == VisitDisposition.Transfer || outcome == VisitDisposition.CrewTakeover) &&
                ModHelper.GetModData(DoctorMod.ModId,receipt,"").StartsWith("settled/",StringComparison.Ordinal);
        }

        internal static bool RecordWardHandoff(string receipt, int day)
        {
            if (day <= 0 || !HasVerifiedHandoff(receipt) || !HasWardCorrespondence(ReceiptChart(receipt))) return false;
            var receipts = WardReceipts();
            if (!receipts.Contains(receipt))
            {
                receipts.Insert(0,receipt);
                Saved(WardReceiptIndex,String.Join(";",receipts));
            }
            if (Number(WardCustody+receipt) == 0) Number(WardCustody+receipt,day);
            return true;
        }

        private static List<string> WardReceipts()
        {
            var receipts = new List<string>(Saved(WardReceiptIndex).Split(
                new[]{';'},StringSplitOptions.RemoveEmptyEntries));
            string legacy = Saved(LegacyWardReceipt);
            if (legacy.Length > 0 && !receipts.Contains(legacy)) receipts.Add(legacy);
            return receipts;
        }

        // The receiving ward posts a separate intake slip during a subsequent
        // opening. The original handoff supplies proof of crew custody only.
        internal static void PostWardIntakes(int day)
        {
            foreach (string receipt in WardReceipts())
            {
                int custody = Number(WardCustody+receipt);
                if (custody > 0 && day > custody && Number(WardIntake+receipt) == 0 && HasVerifiedHandoff(receipt))
                    Number(WardIntake+receipt,day);
                int intake = Number(WardIntake+receipt);
                if (intake > 0 && day >= intake+2 && Number(RideDischarge+receipt) == 0 &&
                    ReceiptChart(receipt) == CriticalCatalog.OneRideApproved && HasVerifiedHandoff(receipt) &&
                    ClinicInvoice.ReadRecordedOutcome(receipt) == VisitDisposition.Transfer &&
                    ClinicSession.RideStableCourse(ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".seed",0),
                        DoctorHost.DoubleDiseaseComplications(receipt)))
                    Number(RideDischarge+receipt,day);
                if (intake > 0 && day >= intake+2 && Number(ChaseWardCall+receipt)==0 &&
                    CriticalCatalog.IsChase(ReceiptChart(receipt)) && HasVerifiedHandoff(receipt) &&
                    ClinicInvoice.ReadRecordedOutcome(receipt)==VisitDisposition.Transfer &&
                    ModHelper.GetModDataBool(DoctorMod.ModId,receipt+".chase-observed-recovery",false))
                    Number(ChaseWardCall+receipt,day);
            }
        }

        internal static bool WardIntakeSigned(string receipt) =>
            Number(WardIntake+receipt) > 0 && HasVerifiedHandoff(receipt);

        internal static int OneNameHouseholdScope(string receipt) => ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".household-notice",0);

        internal static bool HasVerifiedOneNameHandoff(string receipt) => receipt.Length > 0 &&
            ReceiptChart(receipt) == CriticalCatalog.OneNameMissing && HasVerifiedHandoff(receipt);

        internal static bool HasOneNameHouseholdConsent(string receipt) =>
            HasVerifiedOneNameHandoff(receipt) && OneNameHouseholdScope(receipt) == 2;

        internal static bool MayNotifyOneNameHousehold(string receipt) =>
            HasOneNameHouseholdConsent(receipt) && WardIntakeSigned(receipt);

        private static string OneNameBadgeIntake(string receipt) =>
            ((ExposureBadgeHandoff)ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".exposure-badge-handoff",0)) switch
            {
                ExposureBadgeHandoff.Unread => "The ward signed for his chart. It says the exposure is still unverified.",
                ExposureBadgeHandoff.AlarmRecord => "The ward signed for his chart and the alarm record. The badge gave no confirmed dose.",
                ExposureBadgeHandoff.Cracked => "The ward signed for his chart and the cracked badge. There was no readable dose.",
                _ => "The ward signed for his chart. The slip has no badge entry."
            };

        private static bool CanReadWardIntake(string receipt) => HasWardConsent(receipt) && WardIntakeSigned(receipt);

        internal static string SignedUpdateForReview(string receipt) =>
            Number(WardRead+receipt)>0 && CanReadWardIntake(receipt) ? LatestWardLine(receipt) : null;

        private static int ReceiptChart(string receipt) =>
            CriticalCatalog.IndexForSeed(ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".seed",0));

        private static string HandoffLine(string receipt)
        {
            if (Number(WardCustody+receipt) == 0 || !HasVerifiedHandoff(receipt))
                return "The old transfer slip is filed. I don’t have a signed ward reply for it.";
            int chart = ReceiptChart(receipt);
            if (CriticalCatalog.IsChase(chart)) return "Luo Ming’s crew signed for his chart. This slip is from the crew.";
            if (chart == CriticalCatalog.RedTag) return "The crew signed for the kitchen courier. This is their copy of the handoff.";
            if (chart == CriticalCatalog.OneNameMissing) return "The crew signed for the medical chart. The work roster stayed with the attendant.";
            if (chart == CriticalCatalog.OneRideApproved) return SavedRideRoute(receipt) == RideRoute.ApprovedShuttle ?
                "The approved shuttle took the patient and the clinic chart." : "The crew took the patient's chart. This slip records the handoff.";
            return "The crew signed for the patient's chart.";
        }

        private static string SignedIntakeLine(string receipt)
        {
            int chart = ReceiptChart(receipt);
            if (CriticalCatalog.IsChase(chart)) return "Ward intake signed for Luo Ming and his chart. His sister is the contact for any news about his condition.";
            if (chart == CriticalCatalog.RedTag) return MayUseKitchenRadio(receipt) ?
                "The receiving nurse signed for the courier and her chart. Her intake slip lists the kitchen radio for contact." :
                "The receiving nurse signed for the courier and her chart.";
            if (chart == CriticalCatalog.OneNameMissing) return OneNameBadgeIntake(receipt);
            if (chart == CriticalCatalog.OneRideApproved)
            {
                return SavedRideRoute(receipt) switch
                {
                    RideRoute.ApprovedShuttle => "East intake signed for him and his chart. That's the shuttle's destination.",
                    RideRoute.StaffedWard => "The staffed crew brought him in. The cardiac ward signed the intake slip.",
                    _ => "The cardiac ward signed for him and his chart."
                };
            }
            return "The receiving ward signed for the patient's chart.";
        }

        private static string LatestWardLine(string receipt) => RideDischargeSigned(receipt) ? RideDischargeLine : SignedIntakeLine(receipt);

        private static RideRoute SavedRideRoute(string receipt) =>
            (RideRoute)ModHelper.GetModDataInt(DoctorMod.ModId,receipt+".ride-route",0);

        internal static string WardDaytimeReply(string receipt,string recall)
        {
            bool matches = receipt.Length > 0 && WardRecallCategory(ReceiptChart(receipt)) == recall;
            bool signed = matches && CanReadWardIntake(receipt);
            if (recall == "chase")
            {
                if (!matches || !HasVerifiedHandoff(receipt)) return "I came by to ask if there's any news from the ward.";
                if (ChaseWardChoice(receipt)==1) return "He asked to keep his updates at the ward. I'll take his log back to dispatch.";
                if (!signed || ChaseWardChoice(receipt)!=2) return "The crew has my brother's chart. I'm still waiting for news.";
                return "The ward signed for my brother and his chart. I don't know anything else yet.";
            }
            if (recall == "red-tag")
            {
                if (!matches || !HasVerifiedHandoff(receipt)) return "I came by to ask if there's any news from the ward.";
                if (!signed) return "The crew has her chart. I’m still waiting to hear from the ward.";
                return MayUseKitchenRadio(receipt) ?
                    "The nurse signed her in. If her sister calls the kitchen, I can give her the ward number." :
                    "The ward signed for her. I don't have any other news yet.";
            }
            if (recall == "one-ride")
            {
                if (!matches || !HasVerifiedHandoff(receipt)) return "I came to check which transfer this receipt belongs to.";
                if (RideWardChoice(receipt) == 1) return "He asked to keep his updates at the ward. I can go over the bill with you.";
                return signed ? SignedIntakeLine(receipt) : HandoffLine(receipt);
            }
            if (!matches || !HasVerifiedHandoff(receipt)) return "I came back to check the old transfer slip. I don't have a ward update for it.";
            if (!signed) return "The crew has his chart. I’m still waiting for the ward to sign for him.";
            return OneNameBadgeIntake(receipt);
        }

        private static void AddWardCorrespondence(CustomUIBuilder builder,PlayerStore store,int day,List<string> receipts,Action<string> show)
        {
            int selected = 0;
            string Receipt() => receipts[selected];
            string RequestIssue()
            {
                string receipt = Receipt();
                if (!HasWardConsent(receipt)) return "This slip doesn’t authorize a ward update.";
                if (!WardIntakeSigned(receipt)) return "The ward hasn’t signed an update for this slip yet.";
                if (Number(WardRead+receipt) != 0) return "Use Read the transfer reply to see the signed update again.";
                int opening = DoctorStory.Get("openings");
                const string wait = "The ward limits requests. Try after a few shop openings.";
                if (opening <= 0 || opening < Number("ward-next")) return wait;
                foreach (string entry in receipts)
                {
                    int read = Number(WardRead+entry);
                    if (read > 0 && opening - read < 3) return wait;
                }
                return null;
            }

            var selection = DeskLabel(builder,"","doctor-night-ward-selection",28);
            CustomUIElement older = null, newer = null, request = null, requestIssue = null, recheck = null;
            builder.AddButton(Texts.T("Read the transfer reply"),() =>
            {
                if (!AtDesk(store,day)) return;
                string receipt = Receipt();
                show(Number(WardRead+receipt) != 0 && CanReadWardIntake(receipt) ? WardUpdateText(receipt) : Texts.T(HandoffLine(receipt)));
                Refresh();
                ModHelper.PlaySound(DoctorMod.ModId,"doctor-exam-page");
            },"doctor-night-read-reply");
            if (receipts.Count > 1)
            {
                builder.BeginRow(6);
                builder.AddButton(Texts.T("Older slip"),() => Move(1),"doctor-night-ward-older");
                older = builder.Last;
                builder.AddButton(Texts.T("Newer slip"),() => Move(-1),"doctor-night-ward-newer");
                newer = builder.Last;
                builder.End();
            }
            if (Has(Correspondence))
            {
                builder.AddButton(Texts.T("Request a signed ward update"),() =>
                {
                    if (!AtDesk(store,day) || !Has(Correspondence) || RequestIssue() != null) return;
                    string receipt = Receipt();
                    Number(WardRead+receipt,DoctorStory.Get("openings"));
                    show(Texts.T("This is the last signed entry we’re cleared to share.") + "\n" + WardUpdateText(receipt));
                    Refresh();
                    ModHelper.PlaySound(DoctorMod.ModId,"doctor-exam-page");
                },"doctor-night-request-report");
                request = builder.Last;
                if (receipts.Exists(RideRecheckEligible))
                {
                    builder.AddButton(Texts.T("Book the requested check-in"),() =>
                    {
                        string receipt = Receipt();
                        if (!AtDesk(store,day) || !MayBookRideRecheck(receipt)) return;
                        Number(RideRecheckDue,day+1);
                        Number(RideRecheckBooked+receipt,1);
                        Saved(RideRecheckSource,receipt);
                        show(Texts.T("I’ll tell him to stop by next time your shop is open. There’s no charge for a chat."));
                        Refresh();
                    },"doctor-night-book-ward-recheck");
                    recheck = builder.Last;
                }
                requestIssue = DeskLabel(builder,"","doctor-night-ward-request-state",42);
            }
            Refresh();

            void Move(int offset)
            {
                int next = selected+offset;
                if (!AtDesk(store,day) || next < 0 || next >= receipts.Count) return;
                selected = next;
                show(Texts.T("Night clerk Lin looks up from the transfer slips."));
                Refresh();
            }

            void Refresh()
            {
                string receipt = Receipt();
                int custody = Number(WardCustody+receipt);
                selection.SetText(custody == 0 ? Texts.T("Older transfer slip") :
                    String.Format(Texts.T("Transfer slip {0}/{1} · Day {2}"),selected+1,receipts.Count,custody));
                older?.SetInteractable(selected+1<receipts.Count);
                newer?.SetInteractable(selected>0);
                if (request != null)
                {
                    string issue = RequestIssue();
                    request.SetInteractable(Has(Correspondence) && issue == null);
                    SetDeskIssue(requestIssue,issue);
                }
                recheck?.SetInteractable(MayBookRideRecheck(receipt));
            }
        }
    }
}
