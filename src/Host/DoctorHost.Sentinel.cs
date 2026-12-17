using System;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    // Mara at the counter. R5 of the second reading (docs/plot-and-immersion-revision.md): she is met as the ward porter
    // who brings a transfer slip back (step 1, through the return-visitor queue), brings the night log's page (step 2),
    // tells of Silva on her first booked arrival (step 3), returns on a ladder rather than a loop (step 4), comes back
    // once after the cure (step 6, D-021) and pushes the Night-ward lift cot (step 7).
    public sealed partial class DoctorHost
    {
        private StoreClient sentinelVisitor;
        private Action sentinelReply;
        private bool maraLogVisit;
        internal const string MaraSlipVisitKey = "mara.slip-visit", MaraSlipCategory = "mara-slip";
        private const string MaraPortraitKey = "sentinel.mara.portrait", MaraSlipDue = "sentinel.mara.slip-due";
        private const string MaraLiftCall = "sentinel.mara.lift-call.";
        // After her fourth return without an operation she stops coming by herself and the chart offers a new booking.
        internal const int MaraReturns = 4;
        internal const string MaraSlipLine =
            "The night nurse sent this slip back down. She wants the time written in next to the pressure, in your own hand.";
        private bool MaraAtCounter()
        {
            return sentinelVisitor != null && doctorStore?.currentClientInstance?.GetClientBlueprint()==sentinelVisitor;
        }
        private void ClearMara()
        {
            if (sentinelVisitor!=null)
            {
                sentinelVisitor.OnArrival=sentinelVisitor.OnDismiss=null;
                doctorStore?.storeClientManager.clientStack.Remove(sentinelVisitor);
            }
            sentinelVisitor=null; sentinelReply=null; maraLogVisit=false;
        }

        // Early bookings could save a miner's portrait. Resolve Mara's identity here for every visit.
        internal static string MaraPortrait()
        {
            string portrait = ModHelper.GetModData(DoctorMod.ModId, MaraPortraitKey, "");
            if (portrait != null && portrait.StartsWith("female",StringComparison.Ordinal)) return portrait;
            portrait = SpriteDict.GetRandomScavFemaleSpriteName();
            if (String.IsNullOrEmpty(portrait) || !portrait.StartsWith("female",StringComparison.Ordinal))
                portrait = "femaleScav10";
            ModHelper.SetModData(DoctorMod.ModId, MaraPortraitKey, portrait);
            return portrait;
        }

        // Step 7: the lift porter is Mara from her slip visit until her second return without an operation, and again once
        // she is cured. Each call keeps the porter it was queued with; a call queued before this rule keeps its stranger.
        internal static bool MaraPortersCall(int seed) => ModHelper.GetModDataInt(DoctorMod.ModId, MaraLiftCall + seed, 0) == 1;
        private static void DecideWardPorter(int seed, bool queuedBefore)
        {
            string key = MaraLiftCall + seed;
            if (ModHelper.GetModDataInt(DoctorMod.ModId, key, 0) != 0) return;
            bool mara = !queuedBefore && (DoctorSentinel.Get("mara.cured") > 0 ||
                DoctorSentinel.Get(MaraSlipVisitKey) > 0 && DoctorSentinel.Get("mara.visits") < 2);
            ModHelper.SetModDataInt(DoctorMod.ModId, key, mara ? 1 : 2);
        }

        // Step 1: the first Medbay transfer made at or after paid handover 22, before the farewell, brings its slip back
        // the next morning. Her portrait is saved then, under the key her referral reads.
        private void ScheduleMaraSlipVisit()
        {
            if (DoctorRack.Cases < 22 || SilvaFarewellDone || ModHelper.GetModDataInt(DoctorMod.ModId, MaraSlipDue, 0) > 0) return;
            ScheduleDispatchReply(MaraSlipCategory, 1, MaraSlipLine, MaraPortrait(), "", null);
            ModHelper.SetModDataInt(DoctorMod.ModId, MaraSlipDue, visitDay + 1);
        }

        private static void MarkMaraSlipVisit(int day) => ModHelper.SetModDataInt(DoctorMod.ModId, "sentinel." + MaraSlipVisitKey, day);

        // Step 2: on the night log's due day she brings the page to the window, once.
        private bool MaraLogDue => DoctorRack.Tier == 4 && ModHelper.GetModDataBool(DoctorMod.ModId, DoctorMerchant.ResearchFiled, false) &&
            DoctorSentinel.Get("log") == 0 && DoctorSentinel.Get("log-due") > 0 && DoctorSentinel.Get("log-due") <= visitDay &&
            DoctorSentinel.Get("mara.log-visit") == 0;

        // The bed button filed the page first: she is not called to bring it.
        private void WithdrawFiledMaraLog()
        {
            if (maraLogVisit && !MaraAtCounter() && DoctorSentinel.Get("log") > 0) ClearMara();
        }

        private void QueueMaraLog(StoreClientManager manager)
        {
            var client=new StoreClient {identifier=DoctorSentinel.MaraId, displayName=Texts.T(DoctorVisitor.MaraPorter),spriteName=MaraPortrait(),
                clientIntent=StoreClient.ClientIntent.DIALOGUE,dismissable=true,nonShootable=true,arrestable=false,CanReturn=false,CanReturnAsBuyer=false};
            int generation=visitGeneration;
            bool Current() => generation==visitGeneration && sentinelVisitor==client && MaraAtCounter();
            client.OnArrival=()=>
            {
                if (!Current()) return;
                ModHelper.SetModDataInt(DoctorMod.ModId,"sentinel.mara.log-visit",visitDay);
                // Her visit files the page as the bed button does; the issuer is safe to call twice. With the File Box and
                // the desk full the page stays pending for that button, and she says so here.
                bool filed=new DoctorSentinel(doctorStore).DeliverLog();
                string name=client.displayName;
                var page=new Dialogue().SetText(name,Texts.T(DoctorSentinel.Get(MaraSlipVisitKey)>0 ?
                    "The night ward sent me down with this page of the log. It's signed out and stamped." :
                    "I'm Mara, from the night ward. They sent me down with this page of the log. It's signed out and stamped."));
                var request=page.NextDialogue().SetText(name,Texts.T(filed ? "Take it from me, would you? My hands aren't listening today." :
                    "You've no room for it here. Clear a space in your File Box or on the desk, and the ward will hold the page for you."));
                var silva=request.NextDialogue().SetText(name,Texts.T(
                    "Dr. Silva came up asking for it three times. Every time they told him a retired doctor couldn't sign it out."));
                // Both replies ask to put her name down for the regulator: the referral on the chart is what she said here.
                void Answer(string caption,string reply)
                {
                    string label=Texts.T(caption);
                    silva.AddChoice(DirectoryMaster.Item("yes",true),label,"",new Dialogue().SetText("PLAYER",label),()=>
                    {
                        if (!Current() || sentinelReply!=null) return;
                        sentinelReply=()=>
                        {
                            if (!Current()) return;
                            var answer=new Dialogue().SetText(name,Texts.T(reply));
                            answer.SetEndAction(()=> { if(Current()) sentinelReply=()=> { if(Current()) doctorStore.DismissCurrentClient(false,true,true); }; });
                            DialogUIManager.Instance.StartDialogue(answer,true);
                        };
                    });
                }
                Answer("He wanted the line at 02:25.","I read that line on the way down. If anyone's fitting that regulator again, put my name down.");
                Answer("Thanks for bringing it down.","It's on my way. If anyone's fitting that regulator again, put my name down.");
                client.mainDialogue=page;
            };
            client.OnDismiss=()=>
            {
                if (sentinelVisitor!=client) return;
                sentinelVisitor=null; sentinelReply=null; maraLogVisit=false;
            };
            ModHelper.SetClientSource(client,DoctorMod.ModId);
            client.CompleteClientCreation(false); manager.AddClient(client);
            if (manager.clientStack.Contains(client)) { sentinelVisitor=client; maraLogVisit=true; }
        }

        private void QueueMara(StoreClientManager manager)
        {
            if (sentinelVisitor!=null || manager.clientStack.Exists(c=>c?.identifier==DoctorSentinel.MaraId)) return;
            if (MaraLogDue) { QueueMaraLog(manager); return; }
            int due=DoctorSentinel.Get("mara.appointment"), cured=DoctorSentinel.Get("mara.cured");
            bool replyDue=DoctorSentinel.Get("mara.reply-pending")>0;
            if (due==0 || due>visitDay || DoctorRack.Tier!=4) return;
            // Step 4: after her fourth return without an operation she no longer queues herself; the chart offers a new
            // booking. After a new booking she comes once on the booked day.
            if (cured==0 && !replyDue && DoctorSentinel.Get("mara.visits")>=MaraReturns && DoctorSentinel.Get("mara.called")>=due)
            {
                DoctorSentinel.EndBooking();
                return;
            }
            if (!replyDue && (cured==0 && DoctorSentinel.Get("mara.called")==visitDay || cured>0 && (cured>=visitDay || DoctorSentinel.Get("mara.followup")>0)))
                return;
            var client=new StoreClient {identifier=DoctorSentinel.MaraId, displayName=Texts.T(DoctorVisitor.MaraPorter),spriteName=MaraPortrait(),
                clientIntent=StoreClient.ClientIntent.DIALOGUE,dismissable=true,nonShootable=true,arrestable=false,CanReturn=false,CanReturnAsBuyer=false};
            int generation=visitGeneration;
            bool Current() => generation==visitGeneration && sentinelVisitor==client && MaraAtCounter();
            // Step 6 (D-021): her own preference decided the strip. Her answer, her one line about Silva after the cure,
            // and the doctor's closing line.
            Dialogue Answer()
            {
                string reply=DoctorSentinel.Get("mara.permission")==1 ? "You can show Jackson the strip. Leave my name off it, please." :
                    "I'd like to take my strip home. Thanks for asking.";
                var answer=new Dialogue().SetText(client.displayName,Texts.T(reply));
                var closing=answer.NextDialogue().SetText(client.displayName,Texts.T("Dr. Silva used to stand in our line. He always took the last number."))
                    .NextDialogue().SetText("PLAYER",Texts.T("Someone's on duty. Sleep easy."));
                closing.SetEndAction(()=> { if(Current()) {
                    ModHelper.SetModDataInt(DoctorMod.ModId,"sentinel.mara.reply-pending",0);
                    sentinelReply=()=> { if(Current()) doctorStore.DismissCurrentClient(false,true,true); }; } });
                return answer;
            }
            client.OnArrival=()=>
            {
                if (!Current()) return;
                bool firstToday=DoctorSentinel.Get("mara.called")!=visitDay;
                ModHelper.SetModDataInt(DoctorMod.ModId,"sentinel.mara.called",visitDay);
                bool recovered=DoctorSentinel.Get("mara.cured")>0;
                if (replyDue) { client.mainDialogue=Answer(); return; }
                int visit=DoctorSentinel.Get("mara.visits");
                if (!recovered && firstToday) ModHelper.SetModDataInt(DoctorMod.ModId,"sentinel.mara.visits",++visit);
                // Her second, third and fourth returns each have a line of their own in place of the opening.
                bool ladder=!recovered && visit>=2 && visit<=MaraReturns;
                string message=Texts.T(recovered ? "I slept through the night. Here's the strip they took this morning." :
                    visit==2 ? "They've taken me off the heavy end. I only push the empty cots now. Any word on the regulator?" :
                    visit==3 ? "Me again. Not ready yet? I'll work tomorrow's shift anyway. Shaking or not." :
                    visit==4 ? "The nurse had to press the lift button for me this time. I'm not rushing you, Doc. Just asking." :
                    DoctorSentinel.Get("mara.bridge-ward")==0 ?
                        "The ward sent me for the regulator. I have the spare Immunivax they signed out to me. My hands are starting up again." :
                        "The ward sent me back for the regulator. The last shot bought me a few days. Have you got my chart?");
                if (!recovered && !ladder && new DoctorSentinel(doctorStore).Issue(SentinelPatient.Mara) != null)
                    message += " " + Texts.T("If we need to wait, I can go back to the ward and come another day.");
                var greeting=new Dialogue().SetText(client.displayName,message);
                if (recovered)
                {
                    // The thank-you the C/D draft wrote for a player who completed recovery, before either question.
                    var thanks=greeting.NextDialogue().SetText("PLAYER",Texts.T("How did your hands feel this morning?"))
                        .NextDialogue().SetText(client.displayName,Texts.T("I poured tea before work. Didn't spill a drop."))
                        .NextDialogue().SetText(client.displayName,
                        Texts.T("You waited with me for that second reading. I remember. Thanks, Doc."));
                    void Choice(string caption)
                    {
                        string labelText=Texts.T(caption);
                        thanks.AddChoice(DirectoryMaster.Item("yes",true),labelText,"",new Dialogue().SetText("PLAYER",labelText),()=>{
                            if (!Current() || DoctorSentinel.Get("mara.followup")>0) return;
                            new DoctorSentinel(doctorStore).Followup(DoctorSentinel.MaraSharesStrip);
                            sentinelReply=()=>{if(Current()) DialogUIManager.Instance.StartDialogue(Answer(),true);};
                        });
                    }
                    Choice("May Jackson keep a copy without your name?");
                    Choice("Would you like to keep the strip yourself?");
                    client.mainDialogue=greeting;
                    return;
                }
                // Step 3: on her first booked arrival, one sentence that recalls something Silva used to say.
                var prompt=visit==1 ? greeting.NextDialogue().SetText(client.displayName,
                    Texts.T("Dr. Silva used to say there's a doctor downstairs who waits for the second reading.")) : greeting;
                string label=Texts.T("Open Mara’s chart");
                prompt.AddChoice(DirectoryMaster.Item("toolbox",true),label,"",new Dialogue().SetText("PLAYER",label),()=>
                {
                    if (!Current()) return;
                    sentinelReply=()=>
                    {
                        if (!Current()) return;
                        if (bedside!=null && (bedside.HasDayOneVisit || bedside.HasSilvaVisit || bedside.HasCriticalDrill)) return;
                        DialogUIManager.Instance.InterruptDialog(); EnsureView(); bedside.OpenMaraChart();
                    };
                });
                client.mainDialogue=greeting;
            };
            client.OnDismiss=()=>
            {
                if (sentinelVisitor!=client) return;
                if (bedside!=null) bedside.ClearSentinel();
                sentinelVisitor=null; sentinelReply=null;
            };
            ModHelper.SetClientSource(client,DoctorMod.ModId);
            client.CompleteClientCreation(false); manager.AddClient(client);
            if (manager.clientStack.Contains(client)) sentinelVisitor=client;
        }
    }
}
