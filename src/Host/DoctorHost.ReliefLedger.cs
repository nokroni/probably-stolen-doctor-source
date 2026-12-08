using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const int IndependentReliefCap = 95;
        private const string ChengReliefPayer = "Cheng memorial fund";
        private const string ChengReliefHistory =
            "Grandpa Cheng's money is paying for this. He wouldn't take treatment himself. Said to leave it for whoever came after.";

        private static bool ReliefLedgerVisit(StoryVisit visit) =>
            visit is StoryVisit.Contract or StoryVisit.ReliefOne or StoryVisit.ReliefTwo or StoryVisit.Charity;

        private bool CanContinueStory(StoryVisit visit) =>
            (ReliefLedgerVisit(visit) && DoctorStory.Get("pending") == (int)visit) ||
            DoctorStory.Available(doctorStore,visit);

        private string ProposedReliefPayer(StoryVisit visit)
        {
            if (!DoctorStory.Available(doctorStore,visit)) return null;
            if (visit == StoryVisit.Charity)
                return DoctorStory.Get("public-care") == 1 ? StoryPayer() : null;
            if (visit is StoryVisit.ReliefOne or StoryVisit.ReliefTwo &&
                DoctorStory.Get("public-care") == 1 && DoctorStory.Recovered(StoryVisit.Eleanor))
                return "Civilian relief fund";
            return DoctorStory.Get("sponsored") == 1 && DoctorStory.Recovered(StoryVisit.Serpico) ? "Revolution" : null;
        }

        private bool OfferReliefFunding(Dialogue prompt,StoreClient client,int generation,int budget,bool resume)
        {
            if (!ReliefLedgerVisit(storyVisit)) return false;
            if (resume && ModHelper.GetModData(DoctorMod.ModId,VisitKey+".relief-payer-v1","").Length > 0)
            {
                var recorded = prompt.NextDialogue().SetText(client.displayName,
                    Texts.T("The payment we agreed on is in the chart. Can you pick up where we left off?"));
                StoryChoice(recorded,"Continue the assessment.",() => { if (StoryCurrent(client,generation)) storyAction = StartStory; },
                    () => StoryCurrent(client,generation) && StoryBedReady());
                return true;
            }
            string funding = ProposedReliefPayer(storyVisit);
            if (resume || funding == null) return false;

            if (funding == ChengReliefPayer)
                prompt = prompt.NextDialogue().SetText(client.displayName, Texts.T(ChengReliefHistory));

            if (offeredStoryTier < 3)
            {
                string quote = funding == "Revolution" ?
                    "The Revolution signed this slip for {0} credits. Medicines are included." : funding == ChengReliefPayer ?
                    "The memorial fund signed this slip for {0} credits. Medicines are included." :
                    "The civilian fund signed this slip for {0} credits. Medicines are included.";
                var funded = prompt.NextDialogue().SetText(client.displayName, string.Format(Texts.T(quote), budget));
                StoryChoice(funded,"Admit to the clinic.",() => Choose(false),Open);
                StoryChoice(funded,"Another shift.",() => { if (StoryCurrent(client,generation)) storyAction = FinishStoryCounter; });
                return true;
            }
            string disclosure = funding == "Revolution" ?
                "I signed for the Revolution fund. It covers up to {0} Credits, medicine included. If we keep the receipt here, I can put in up to {1} myself." :
                funding == ChengReliefPayer ?
                "It covers up to {0} Credits, medicine included. If we keep the receipt here, I can put in up to {1} myself." :
                "I signed for the civilian fund. It covers up to {0} Credits, medicine included. If we keep the receipt here, I can put in up to {1} myself.";
            var patient = prompt.NextDialogue().SetText(Texts.T("Clinic patient"),
                string.Format(Texts.T(disclosure),budget,System.Math.Min(budget,IndependentReliefCap)));
            bool Open() => StoryCurrent(client,generation) && StoryBedReady() && ProposedReliefPayer(storyVisit) == funding;
            void Choose(bool independent)
            {
                if (Open()) storyAction = () => {
                    if (Open()) StartStoryWithFunding(independent,funding);
                };
            }
            StoryChoice(patient,"We’ll use your signed funding slip.",() => Choose(false),Open);
            StoryChoice(patient,"We’ll settle here and keep it private.",() => Choose(true),Open);
            StoryChoice(patient,"Another shift.",() => { if (StoryCurrent(client,generation)) storyAction = FinishStoryCounter; });
            return true;
        }

        private void FreezeReliefTerms(StoryVisit visit,bool independent,string funding,bool fresh)
        {
            if (!ReliefLedgerVisit(visit) || ModHelper.GetModData(DoctorMod.ModId,VisitKey+".relief-payer-v1","").Length > 0)
                return;
            int cap = VisitBudget;
            ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".budget",independent ? System.Math.Min(cap,IndependentReliefCap) : cap);
            string payer = independent ? "Clinic patient" : funding ?? (fresh ? "Patient and escort" : StoryPayer());
            ModHelper.SetModData(DoctorMod.ModId,VisitKey+".relief-payer-v1",payer);
        }

        private Dialogue ReliefReturn(StoreClient client,int generation)
        {
            string payer = ModHelper.GetModData(DoctorMod.ModId,DoctorStory.Prefix+"charity-return-payer","");
            bool recheck = DoctorStory.Get("charity-recheck") == 1 || DoctorStory.Get("pending") == (int)StoryVisit.CharityFollowup;
            string thanks = payer.Length == 0 ? "I wanted to thank you for taking the time to look at my arm." : payer == "Clinic patient" ?
                "Thanks for keeping that visit between us. Nobody at work has asked me about it." :
                DoctorStory.Available(doctorStore,StoryVisit.Eleanor) ?
                "The fund helped with the bill. I had enough left for rent. If you see Eleanor, tell her I said thanks." :
                "The fund helped with the bill. I had enough left for rent. If you see someone from the desk, tell them I said thanks.";
            var reply = new Dialogue().SetText(client.displayName,Texts.T(thanks));
            void Finish()
            {
                if (!StoryCurrent(client,generation) || DoctorStory.Get("pending") == (int)StoryVisit.CharityFollowup) return;
                DoctorStory.Set(DoctorStory.Outcome(StoryVisit.CharityFollowup),1);
                storyAction = FinishStoryCounter;
            }
            if (!recheck)
            {
                reply.SetEndAction(Finish);
                return reply;
            }
            var exam = reply.NextDialogue().SetText(client.displayName,Texts.T(ReliefRecheckHistory));
            StoryOffer(exam);
            return reply;
        }

        internal const string ReliefRecheckHistory = "The cut on my right forearm's closed up. I'm due to carry boxes at the relief station. Could you look at it before I go?";
    }
}
