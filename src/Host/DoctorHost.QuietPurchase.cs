using System.Linq;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string QuietRecoveryDue = "clinic.quiet-recovery.due",
            QuietRecoveryPortrait = "clinic.quiet-recovery.portrait";

        private bool QuietRetailChosen => CriticalCatalog.IndexForSeed(caseSeed) == CriticalCatalog.QuietPurchase &&
            ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".quiet-retail",false);
        private static bool QuietRecoveryPending => ModHelper.GetModDataInt(DoctorMod.ModId,QuietRecoveryDue,0) > 0;

        private void BeginQuietRetail()
        {
            if (!AtCounter() || !visitPending || QuietRetailChosen ||
                CriticalCatalog.IndexForSeed(caseSeed) != CriticalCatalog.QuietPurchase ||
                bedside != null && (bedside.Visible || bedside.HasDayOneVisit) ||
                ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".admitted",false)) return;

            ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".quiet-retail",true);
            ConfigureQuietRetail(visitor);
            DialogUIManager.Instance.StartDialogue(visitor.mainDialogue,true);
        }

        private void ConfigureQuietRetail(StoreClient client)
        {
            client.dismissable = true;
            client.clientIntent = StoreClient.ClientIntent.BUY;
            client.SetClientBudget(VisitBudget);
            if (!client.clientBuyingIdList.Contains(NativeMedicine.Oxymore))
                client.clientBuyingIdList.Add(NativeMedicine.Oxymore);
            // A native sale is evaluated after the player places a lot on the counter.
            // Here we only check whether the shop can put out an acceptable unit.
            bool canOffer = DoctorSupplies.TreatmentStock(identifier: NativeMedicine.Oxymore)
                .Any(client.IsClientBuyingThisItem);
            client.mainDialogue = canOffer
                ? new Dialogue().SetText(client.displayName,Texts.T("Just Oxymore, please. I'll take it if I can cover the price."))
                : new Dialogue().SetText("PLAYER",Texts.T("I don't have any Oxymore I can sell right now."));
        }

        private void BookQuietRecovery(string portrait)
        {
            ModHelper.SetModData(DoctorMod.ModId,QuietRecoveryPortrait,portrait ?? "");
            ModHelper.SetModDataInt(DoctorMod.ModId,QuietRecoveryDue,visitDay+2);
        }

        private int DueQuietRecovery(int draw)
        {
            int due = ModHelper.GetModDataInt(DoctorMod.ModId,QuietRecoveryDue,0);
            if (due <= 0 || visitDay < due) return 0;
            int seed = CriticalCatalog.QuietRecoverySeed(draw);
            return DoctorRack.ReadyForReferral(seed,referralTier) ? seed : 0;
        }

        private static void CompleteQuietRecovery() => ModHelper.SetModDataInt(DoctorMod.ModId,QuietRecoveryDue,0);
    }
}
