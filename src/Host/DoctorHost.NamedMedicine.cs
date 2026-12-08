using System;
using HarmonyLib;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private const string LunDuty = "officerLunBackOnDuty", Volunteer = "clinicVolunteer",
            LiPrototype = "wanted6", LiSupplies = "wanted6_supply", LiFinale = "wanted6_finale";
        private const string LunConsultationId = DoctorMod.ModId + ".lun-private-consultation";
        internal const string LunConsultationDue = "clinic.lun-private-consultation.due";
        private StoreClient namedMedicineClient, lunConsultation;
        private Dialogue namedMedicineAnchor, namedMedicineInsertion, namedMedicineContinuation;

        private static bool NamedMedicineVisit(string id) => id is LunDuty or Volunteer or LiPrototype or LiSupplies or LiFinale;
        private bool NamedMedicineAtCounter(StoreClient current) =>
            current != null && (current == namedMedicineClient || current == lunConsultation);

        private bool CanSpeakAtNativeCounter(StoreClient client) => shopLoaded && doctorStore != null &&
            doctorStore == PlayerStore.Instance && doctorStore.storeState == PlayerStore.StoreState.OPEN &&
            doctorStore.currentClientInstance?.GetClientBlueprint() == client && visitDay == StoreStation.Instance.dayCounter &&
            (bedside == null || !bedside.Visible && !bedside.HasDayOneVisit && !bedside.HasSilvaVisit &&
                !bedside.HasCriticalDrill && !bedside.HasSentinelProcedure);

        internal void IntroduceNamedMedicine(StoreClient client)
        {
            if (client == null || client == namedMedicineClient || client.isMainDialogueStarted ||
                !String.IsNullOrEmpty(client.sourceModId) || !CanSpeakAtNativeCounter(client)) return;
            if (namedMedicineClient != null) CloseNamedMedicineOpening();

            // Each seam names the native dialogue node directly before and after our line.
            // Keep the original callback-bearing nodes attached to the original customer.
            (string anchor,string next,string line) = (client.identifier,client.clientIntent) switch
            {
                (LunDuty, StoreClient.ClientIntent.BUY) when DoctorStory.Available(doctorStore,StoryVisit.WoundedLun) =>
                    ("dialog_lun_duty_6",null,"If that pain's still catching up with you on patrol, we can talk off duty."),
                (Volunteer, StoreClient.ClientIntent.SELL) when client.eventSourceId == "oxymoreWave" =>
                    ("dialog_clinic_volunteer_2","dialog_clinic_volunteer_3",
                        "I'll keep some by the bed. If another clinic's running low, tell me which one."),
                (LiPrototype, StoreClient.ClientIntent.SELL) =>
                    ("dialog_wanted6_7","dialog_wanted6_8",
                        "Let me look at the labels. If the price works, I can take a few samples."),
                (LiSupplies, StoreClient.ClientIntent.BUY) =>
                    ("dialog_wanted6_supply_2","dialog_wanted6_supply_5",
                        "If I've got Chemical Supplies (Common) or Chemical Supplies (Restricted) in the cabinet, I'll put them on the counter."),
                (LiFinale, StoreClient.ClientIntent.DIALOGUE) =>
                    ("dialog_wanted6_finale_3","dialog_wanted6_finale_4","You got it working? I'll keep the samples separate."),
                _ => (null,null,null)
            };
            if (anchor == null) return;
            Dialogue original = FindMedicineSeam(client.mainDialogue,anchor,next);
            if (original == null) return;
            var addition = new Dialogue().SetText("PLAYER",Texts.T(line));
            addition.priority = original.priority;
            var continuation = original.nextDialogue;
            addition.nextDialogue = continuation;
            if (client.identifier == LunDuty && ModHelper.GetModDataInt(DoctorMod.ModId,LunConsultationDue,0) == 0)
                OfferPrivateLunConversation(client,addition);
            namedMedicineClient = client;
            namedMedicineAnchor = original;
            namedMedicineInsertion = addition;
            namedMedicineContinuation = continuation;
            original.nextDialogue = addition;
        }

        private static Dialogue FindMedicineSeam(Dialogue head,string anchorKey,string nextKey)
        {
            string anchor = LocHelper.GetLocalizedDialogue(anchorKey);
            string next = nextKey == null ? null : LocHelper.GetLocalizedDialogue(nextKey);
            var node = head;
            for (int i=0; node != null && i<16; i++,node=node.nextDialogue)
            {
                if (node.HasChoices()) return null;
                if (node.plainText != anchor) continue;
                if (node.isEndActionExecuted || (nextKey == null ? node.nextDialogue != null : node.nextDialogue?.plainText != next))
                    return null;
                return node;
            }
            return null;
        }

        private void OfferPrivateLunConversation(StoreClient client,Dialogue introduction)
        {
            int generation = visitGeneration;
            string makeTime = Texts.T("Make time to talk after your shift.");
            string checkStock = Texts.T("Let's see what's in stock.");
            var choice = new Dialogue().SetText("PLAYER",makeTime);
            choice.NextDialogue().SetText(client.displayName,Texts.T("I'll come by when I'm off shift. Keep it between us, Doc."));
            introduction.AddChoice(DirectoryMaster.Item("yes",true),makeTime,"",choice,() =>
            {
                if (generation != visitGeneration || namedMedicineClient != client || !CanSpeakAtNativeCounter(client) ||
                    !DoctorStory.Available(doctorStore,StoryVisit.WoundedLun) ||
                    ModHelper.GetModDataInt(DoctorMod.ModId,LunConsultationDue,0) != 0) return;
                ModHelper.SetModDataInt(DoctorMod.ModId,LunConsultationDue,visitDay+1);
            });
            introduction.AddChoice(DirectoryMaster.Item("yes",true),checkStock,"",new Dialogue().SetText("PLAYER",checkStock),null);
        }

        private void ObserveNamedMedicineDeparture()
        {
            if (namedMedicineClient != null && doctorStore?.currentClientInstance?.GetClientBlueprint() != namedMedicineClient)
                CloseNamedMedicineOpening();
        }

        private void CloseNamedMedicineOpening()
        {
            if (namedMedicineAnchor != null && namedMedicineAnchor.nextDialogue == namedMedicineInsertion)
                namedMedicineAnchor.nextDialogue = namedMedicineContinuation;
            namedMedicineClient = null;
            namedMedicineAnchor = namedMedicineInsertion = namedMedicineContinuation = null;
        }

        private void ClearNamedMedicineCounter()
        {
            CloseNamedMedicineOpening();
            if (lunConsultation != null) doctorStore?.storeClientManager.clientStack.Remove(lunConsultation);
            lunConsultation = null;
        }

        private void QueueLunConsultation(StoreClientManager manager)
        {
            int due = ModHelper.GetModDataInt(DoctorMod.ModId,LunConsultationDue,0);
            if (due <= 0 || due > visitDay || lunConsultation != null) return;
            if (!DoctorStory.Available(doctorStore,StoryVisit.WoundedLun))
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,LunConsultationDue,-1);
                return;
            }
            bool IsLun(StoreClient client) => client?.spriteName == "officer_lun";
            if (!PlateOpen || manager.clientStack.Exists(IsLun) ||
                IsLun(doctorStore.currentClientInstance?.GetClientBlueprint())) return;
            var talk = new StoreClient {
                identifier = LunConsultationId, displayName = LocHelper.GetLocalizedClientName("name_lun"),
                spriteName = "officer_lun", bubbleColor = "sec", clientIntent = StoreClient.ClientIntent.DIALOGUE,
                dismissable = true, nonShootable = true, arrestable = false, CanReturn = false, CanReturnAsBuyer = false
            };
            int generation = visitGeneration;
            talk.mainDialogue = new Dialogue().SetText(talk.displayName,
                Texts.T("I'm off duty, Doc. My right arm still hurts when I lift the patrol bag. Last night the pain shot wore off before I'd even made it halfway round."));
            bool Current() => generation == visitGeneration && lunConsultation == talk && CanSpeakAtNativeCounter(talk) &&
                DoctorStory.Available(doctorStore,StoryVisit.WoundedLun) &&
                ModHelper.GetModDataInt(DoctorMod.ModId,LunConsultationDue,0) == due;
            void Finish()
            {
                if (Current()) ModHelper.SetModDataInt(DoctorMod.ModId,LunConsultationDue,-1);
            }
            void Ask(string icon,string question,string history,string advice,string reply)
            {
                string label = Texts.T(question);
                var answer = new Dialogue().SetText("PLAYER",label);
                answer.NextDialogue().SetText(talk.displayName,Texts.T(history))
                    .NextDialogue().SetText("PLAYER",Texts.T(advice))
                    .NextDialogue().SetText(talk.displayName,Texts.T(reply))
                    .SetEndAction(Finish);
                talk.mainDialogue.AddChoice(DirectoryMaster.Item(icon,true),label,"",answer,null,Current);
            }
            Ask(NativeMedicine.Oxymore,"What did you take before patrol?",
                "A pain shot. The empty injector's in my locker. Last night I almost asked my partner for another one. I hadn't even made it to the freight lift.",
                "Check the name on the injector. If the pain comes back on patrol, ask your partner to take over.",
                "I'll ask him for a shift at the desk. He already offered last week. I should've said yes.");
            Ask(DoctorKit.Dressing,"What makes your arm hurt?",
                "Picking up the bag pulls right where they stitched me. Last night I couldn't get my cuff done up. My partner had to do it for me.",
                "Tell your partner it's still pulling at the stitches. Ask him to carry the bag, and get the wound checked before you're back on rounds.",
                "All right. I'll ask him to cover my rounds. Thanks for hearing me out, Doc.");
            ModHelper.SetClientSource(talk,DoctorMod.ModId);
            talk.CompleteClientCreation(false);
            manager.TryAddClient(talk,true);
            if (manager.clientStack.Contains(talk)) lunConsultation = talk;
        }
    }

    [HarmonyPatch(typeof(StoreClient),"StartMainDialogue")]
    internal static class DoctorNamedMedicineDialogue
    {
        internal static DoctorHost Active;

        [HarmonyPrefix]
        internal static void BeforeNativeOpening(StoreClient __instance) => Active?.IntroduceNamedMedicine(__instance);
    }
}
