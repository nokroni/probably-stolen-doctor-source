using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    internal enum RevolutionReceiptCredit { Unrecorded, Private, ReliefDesk }

    public sealed partial class DoctorHost
    {
        private const string RevolutionWardReply = "revolution-companion";
        private const string RevolutionRecoveredLine =
            "First thing he asked was, “Who’s covering my shift?” I told him the crates could wait. Thanks for staying with him till the crew came, Doc.";
        private const string RevolutionPendingLine =
            "The nurse says they’re still watching his pressure. I’m keeping the radio on. When they know more, they'll call me.";
        private const string RevolutionConsent = ".revolution-consent";

        private RevolutionReceiptCredit VisitRevolutionCredit => CriticalCatalog.IsRevolutionSeed(caseSeed) ?
            ReadRevolutionCredit(VisitKey) : RevolutionReceiptCredit.Unrecorded;

        internal static RevolutionReceiptCredit ReadRevolutionCredit(string visit)
        {
            int recorded = ModHelper.GetModDataInt(DoctorMod.ModId,visit+RevolutionConsent,0);
            if (recorded == (int)RevolutionReceiptCredit.Private || recorded == (int)RevolutionReceiptCredit.ReliefDesk)
                return (RevolutionReceiptCredit)recorded;
            // Older pilot visits stored the choice in their standing flag only.
            return ModHelper.GetModDataInt(DoctorMod.ModId,visit+".private-standing",-1) switch
            {
                1 => RevolutionReceiptCredit.Private,
                0 => RevolutionReceiptCredit.ReliefDesk,
                _ => RevolutionReceiptCredit.Unrecorded
            };
        }

        private void RecordRevolutionPaperwork()
        {
            if (!CriticalCatalog.IsRevolutionSeed(caseSeed)) return;
            var credit = VisitRevolutionCredit;
            if (credit == RevolutionReceiptCredit.Unrecorded)
                credit = RevolutionReceiptCredit.Private;
            ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+RevolutionConsent,(int)credit);
        }

        private string RevolutionReceiptNote => VisitRevolutionCredit switch
        {
            RevolutionReceiptCredit.Private => "Relief desk omitted",
            RevolutionReceiptCredit.ReliefDesk => "Relief desk credited",
            _ => null
        };

        private Dialogue AddRevolutionReceiptReply(Dialogue reply,VisitDisposition result)
        {
            if (result != VisitDisposition.Discharged && result != VisitDisposition.Transfer) return reply;
            string line = VisitRevolutionCredit switch
            {
                RevolutionReceiptCredit.Private => "I put down what you and the crew paid. I left off the relief desk and his worker number.",
                RevolutionReceiptCredit.ReliefDesk => "I credited the relief desk on your receipt. I left his worker number off.",
                _ => null
            };
            if (line == null) return reply;
            var receipt = new Dialogue().SetText("PLAYER",Texts.T(line));
            receipt.nextDialogue = reply;
            return receipt;
        }

        private void RecordRevolutionWardOutcome(VisitDisposition disposition)
        {
            if (CriticalCatalog.IndexForSeed(caseSeed) != CriticalCatalog.RevolutionCompanion) return;
            var result = (RevolutionWardReport)bedside.RecordedRevolutionWardReport;
            int outcome = disposition == VisitDisposition.Transfer && VisitRevolutionCredit != RevolutionReceiptCredit.Unrecorded ?
                (int)(result == RevolutionWardReport.Recovered ? result : RevolutionWardReport.Pending) : 0;
            ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".revolution-ward-outcome",outcome);
        }

        private RevolutionWardReport SavedRevolutionWardOutcome()
        {
            if (ClinicInvoice.ReadRecordedOutcome(VisitKey) != VisitDisposition.Transfer) return RevolutionWardReport.Unverified;
            return ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".revolution-ward-outcome",0) switch
            {
                (int)RevolutionWardReport.Pending => RevolutionWardReport.Pending,
                (int)RevolutionWardReport.Recovered => RevolutionWardReport.Recovered,
                _ => RevolutionWardReport.Unverified
            };
        }
    }
}
