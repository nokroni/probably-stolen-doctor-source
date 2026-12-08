using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.Host
{
    internal enum CounterChoice { None, Setup, Accept, Refer, AcceptNamed, QuietRetail }

    internal static class DoctorVisitor
    {
        internal const string Id = DoctorMod.ModId + ".counter-referral";
        internal const string CourierId = DoctorMod.ModId + ".parcel-courier";
        // Mara's name at her own visits and, on the Night-ward lift calls she pushes, the porter's role (R5 step 7).
        internal const string MaraPorter = "Mara · ward porter";
        internal static string FactionFor(int seed,int tier)
        {
            if (CriticalCatalog.IsRevolutionSeed(seed)) return StoreReputation.FACTION_REVOLUTION;
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.QuietPurchase || CriticalCatalog.IsQuietRecovery(seed))
                return StoreReputation.FACTION_BLACK_MARKET;
            switch (ClinicSession.PatientOrigin(seed,tier))
            {
                case ReferralOrigin.SecurityPatrol: return StoreReputation.FACTION_SECURITY;
                case ReferralOrigin.UpperLevelResident: return StoreReputation.FACTION_UPPER_LEVEL;
                default: return StoreReputation.FACTION_LOWER_LEVEL;
            }
        }

        internal static string WitnessRole(string faction, int seed)
        {
            if (CriticalCatalog.IsRevolutionSeed(seed)) return "Sister";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.SpareStamp) return "Print-room worker";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.GloveLeftBehind) return "Machinist";
            if (ClinicSession.IsSelfPresenting(seed)) return "Clinic patient";
            if (CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed))) return "Luo Ming’s sister";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag) return "Kitchen shift lead";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.SecondWorkOrder) return "Freight clerk";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneNameMissing) return "Decontamination attendant";
            if (CriticalCatalog.IsWardLift(CriticalCatalog.IndexForSeed(seed))) return DoctorHost.MaraPortersCall(seed) ? MaraPorter : "Night porter";
            if (CriticalCatalog.IsSponsoredRod(seed)) return "Evacuation porter";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.ServiceStepsBoot) return "Lift porter";
            if (faction == StoreReputation.FACTION_SECURITY) return "Patrol partner";
            if (faction == StoreReputation.FACTION_UPPER_LEVEL) return "Neighbor";
            return "Coworker";
        }
        internal static string FactionName(int seed, int tier)
        {
            if (CriticalCatalog.IsRevolutionSeed(seed)) return "Revolution";
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.QuietPurchase || CriticalCatalog.IsQuietRecovery(seed))
                return "Black Market";
            switch (ClinicSession.PatientOrigin(seed,tier))
            {
                case ReferralOrigin.SecurityPatrol: return "Station Security";
                case ReferralOrigin.UpperLevelResident: return "Upper Level";
                default: return "Lower Level";
            }
        }
        internal const string SilvaSprite = "doctor_silva";
        internal const string ManikinSprite = "doctor_manikin_bed";
        internal const string DayOneHistory = "Training manikin. Resin shell, metal frame, simulated pulse. Dr. Silva has switched on the arrest drill.";
        internal static string MentorName { get { return Texts.T("Dr. Silva"); } }

        internal static string MentorPortrait
        {
            get
            {
                // GetNextClient resolves spriteName through SpriteDict before OnArrival.
                // The asset loader already creates 100-PPU, centre-pivot, point-filtered sprites.
                var dict = SpriteDict.Instance;
                if (dict != null && dict.spriteDictionary != null)
                {
                    foreach (var mod in ModLoader.Mods)
                    {
                        Sprite portrait;
                        if (mod.Manifest == null || mod.Manifest.ID != DoctorMod.ModId || mod.Sprites == null ||
                            !mod.Sprites.TryGetValue(SilvaSprite, out portrait) || portrait == null) continue;
                        dict.spriteDictionary[SilvaSprite] = portrait;
                        return SilvaSprite;
                    }
                }
                return SpriteDict.GetRandomMedMaleSpriteName();
            }
        }

        internal static StoreClient Build(int seed, bool firstDay, int tier = 1)
        {
            var client = new StoreClient
            {
                identifier = !firstDay && seed == ClinicSession.CourierWoundSeed ? CourierId : Id,
                clientIntent = StoreClient.ClientIntent.DIALOGUE,
                dismissable = false,
                arrestable = false,
                nonShootable = true,
                CanReturn = false,
                CanReturnAsBuyer = false
            };
            if (firstDay) { client.displayName = MentorName; client.spriteName = MentorPortrait; }
            else switch (ClinicSession.PatientOrigin(seed,tier))
            {
                case ReferralOrigin.SecurityPatrol:
                    StoreClientFactionSetup.InitSecurity(client);
                    client.displayName = Texts.T("Security officer and patrol partner");
                    client.spriteName = SpriteDict.GetRandomSecSpriteName();
                    break;
                case ReferralOrigin.UpperLevelResident:
                    StoreClientFactionSetup.InitUpperLevelCitizen(client);
                    client.displayName = Texts.T("Upper Level resident and neighbor");
                    client.spriteName = SpriteDict.GetRandomUpperSpriteName();
                    break;
                default:
                    StoreClientFactionSetup.InitWorker(client);
                    client.displayName = Texts.T(seed == ClinicSession.CourierWoundSeed ? "Parcel courier and coworker" :
                        ClinicSession.MedicalCaseForSeed(seed) != MedicalCase.None ? "Worker and coworker" :
                        ClinicSession.IsFreightReferral(seed,tier) ? "Freight worker and coworker" :
                        (ClinicSession.OriginalReferralSeed(seed) & 1) == 0 ? "Dock porter and coworker" : "Pump-room mechanic and coworker");
                    client.spriteName = SpriteDict.GetRandomMinerSpriteName();
                    break;
            }
            if (!firstDay && CriticalCatalog.IsWardLift(CriticalCatalog.IndexForSeed(seed)))
            {
                // R5 step 7: on the calls she pushes, the porter is Mara, with her own face.
                bool mara = DoctorHost.MaraPortersCall(seed);
                client.displayName = Texts.T(mara ? MaraPorter : "Night porter");
                if (mara) client.spriteName = DoctorHost.MaraPortrait();
            }
            if (!firstDay && CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed)))
            {
                client.displayName = Texts.T("Luo Ming’s sister");
                client.spriteName = SpriteDict.GetRandomScavFemaleSpriteName();
            }
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag)
            {
                client.displayName = Texts.T("Kitchen shift lead");
                client.spriteName = SpriteDict.GetClerkSpriteName();
            }
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.SecondWorkOrder)
            {
                client.displayName = Texts.T("Freight clerk");
                client.spriteName = SpriteDict.GetClerkSpriteName();
            }
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneNameMissing)
            {
                client.displayName = Texts.T("Decontamination attendant");
                client.spriteName = SpriteDict.GetRandomMedMaleSpriteName();
            }
            if (!firstDay && CriticalCatalog.IsRevolutionSeed(seed))
            {
                client.clientFaction = StoreReputation.FACTION_REVOLUTION;
                client.displayName = Texts.T("Freight worker and sister");
                client.spriteName = SpriteDict.GetRandomScavFemaleSpriteName();
            }
            if (!firstDay && ClinicSession.IsSelfPresenting(seed)) client.displayName = Texts.T("Clinic patient");
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.LaundryQueue)
                client.displayName = Texts.T("Laundry worker");
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.SpareStamp) client.displayName = Texts.T("Print-room worker");
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.GloveLeftBehind) client.displayName = Texts.T("Machinist");
            if (!firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.ServiceStepsBoot) client.displayName = Texts.T("Lift porter");
            if (!firstDay && (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.QuietPurchase || CriticalCatalog.IsQuietRecovery(seed)))
            {
                StoreClientFactionSetup.InitBlackMarket(client);
                client.displayName = Texts.T("Freight runner");
                if (!CriticalCatalog.IsQuietRecovery(seed))
                {
                    client.AddBasicDialog();
                    client.AddBasicCheck();
                }
            }
            ModHelper.SetClientSource(client, DoctorMod.ModId);
            return client;
        }

        internal static string PatientSprite(StoreClient visitor)
        {
            return visitor.spriteName == SilvaSprite || visitor.displayName == MentorName ? ManikinSprite : visitor.spriteName;
        }

        internal static string AccompaniedPatient(string visitKey, string escort, bool security = false, bool female = false)
        {
            string key = visitKey + ".patient-portrait";
            string patient = ModHelper.GetModData(DoctorMod.ModId, key, "");
            if (String.IsNullOrEmpty(patient) || patient == escort)
            {
                patient = security ? SpriteDict.GetRandomSecSpriteName() : female ?
                    SpriteDict.GetRandomScavFemaleSpriteName() : SpriteDict.GetRandomMinerSpriteName();
                // The game's miner picker draws from the male scavenger pool.
                if (patient == escort) patient = female ? SpriteDict.GetRandomMinerSpriteName() : SpriteDict.GetRandomScavFemaleSpriteName();
                ModHelper.SetModData(DoctorMod.ModId, key, patient);
            }
            return patient;
        }

        internal static Dialogue RefreshInterview(StoreClient visitor, int seed, bool firstDay, bool ready, Action<CounterChoice> select,
            int licenseTier = 1, bool internStart = false, Func<bool> intakeOpen = null, bool overflow = false, int budget = 0,
            bool nightReferral = false, bool sponsored = false, bool nightRecheck = false, int buildingFinance = 0,
            int rideWardChoice = 0,int householdScope = 0,string recordLine = null,string preparation = null)
        {
            bool laundry = !firstDay && CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.LaundryQueue;
            string localCareReason = firstDay ? null : ClinicSession.CounterLocalCareReason(seed,licenseTier);
            string speaker = firstDay ? MentorName : Texts.T(laundry ? "Laundry worker" : WitnessRole(visitor.clientFaction,seed));
            var opening = new Dialogue();
            var line = opening;
            if (!firstDay && nightReferral)
            {
                string introduction = nightRecheck ? DoctorNightDesk.RecheckHistory :
                    DoctorNightDesk.CommunityIntroduction(seed);
                opening.SetText(speaker,Texts.T(introduction));
                if (!nightRecheck) line = line.NextDialogue().SetText(speaker,Texts.T(ClinicSession.ReferralHistory(seed,licenseTier)));
            }
            else if (!firstDay)
            {
                opening.SetText(speaker, Texts.T(ClinicSession.ReferralHistory(seed, licenseTier)));
                // R5 step 7: the cot brake takes Mara two goes before her second return, and one after the cure.
                if (CriticalCatalog.IsWardLift(CriticalCatalog.IndexForSeed(seed)) && DoctorHost.MaraPortersCall(seed))
                    line = line.NextDialogue().SetText(speaker, Texts.T(DoctorSentinel.Get("mara.cured") > 0 ?
                        "Got the brake first time. You take the pressure after the move and I'll sign for it. The night nurse only takes slips with both times on them now." :
                        "Took me two goes to get the brake on. Take your reading, Doc. I've got the cot."));
            }
            else if (internStart)
            {
                opening.SetText(speaker, Texts.T("Joe said I'd find you here. I'm Silva. Give me a hand with this dummy?"));
                line = line.NextDialogue().SetText("PLAYER", Texts.T("Sure. Which end do I take?"));
                line = line.NextDialogue().SetText(speaker, Texts.T("Take the feet. There's a little pump in the wrist. I'll show you how it works."));
                line = line.NextDialogue().SetText("PLAYER", Texts.T("When we're done, who signs the handover?"));
                line = line.NextDialogue().SetText(speaker, Texts.T("You do. I'll watch."));
                string trade = PlayerStore.Instance?.startType switch
                {
                    NewGameData.StartType.WATER_MERCHANT => "Joe says you sell this level its water. Then you know better than I do who's buying it on credit this month. The same people get sick.",
                    NewGameData.StartType.AQUAFARMER => "Joe says you work the tanks. Then you know how long people will stand in a wet boot to finish a shift.",
                    NewGameData.StartType.RANCHER => "Joe says you keep rats. Been bitten? Then you know a wound tells the truth on the second day.",
                    _ => null
                };
                if (trade != null) line = line.NextDialogue().SetText(speaker, Texts.T(trade));
            }
            else
            {
                opening.SetText(speaker, Texts.T("Your name on the door at last. Give me a hand with our old dummy?"));
                line = line.NextDialogue().SetText("PLAYER", Texts.T("Feet first, like always. I've got this end, Doc."));
                line = line.NextDialogue().SetText(speaker, Texts.T("Mind the cable. I finally got the pump in his wrist working again."));
                line = line.NextDialogue().SetText("PLAYER", Texts.T("Am I signing the handover this time?"));
                line = line.NextDialogue().SetText(speaker, Texts.T("I always slept well when you had the night shift. It's your call, doctor."));
            }
            if (budget == 0) budget = ClinicInvoice.Budget(seed,licenseTier,overflow);
            string request = firstDay
                ? Texts.T(ready ? "Ready to get him onto the bed?" : "Go on, fit the monitor and the AED to the rack. I'll keep the dummy from sliding off the bed.")
                : string.Format(Texts.T("We have {0} credits for the visit, supplies included. Can you help?"),budget);
            if (!firstDay)
            {
                string payer=ClinicInvoice.Payer(seed,licenseTier,overflow);
                string quote=sponsored ? (DoctorNightDesk.SponsoredDrug(seed) switch
                    {
                        "broadguard" => "The relief fund covers up to {0} credits. I’ve got one sealed, prefilled BroadGuard for her.",
                        "redblood" => "The Night Desk relief fund covers up to {0} credits. We brought one sealed Blood Bag for this patient.",
                        _ => "The Night Desk relief fund can cover up to {0} credits for this visit, including supplies."
                    }) :
                    overflow && DoctorHost.LuoSentPatients ? "Luo Ming's on the board tonight. He said this one comes to you. The ward's full. It can cover up to {0} credits, supplies included." :
                    overflow ? "The station ward is full. It can cover up to {0} credits here, supplies included." :
                    payer=="East freight fund" ? "The freight fund signed for {0}, including supplies." :
                    payer=="Night ward" ? "The ward can cover {0} credits for the whole transfer." :
                    payer=="Print-room voucher" ? "My supervisor's voucher is for {0} credits. The staff clinic's all the way upstairs. I wasn't going to make it there." :
                    payer=="Lift crew fund" ? "The lift crew pooled {0} credits. We can settle up now if you can take them." :
                    payer=="Patrol voucher" ? "The patrol voucher covers {0} credits, kit included. Is that enough?" :
                    payer=="Building medical voucher" ? "My building issued a {0}-credit voucher. Can I settle everything here?" :
                    laundry ? "I've got {0} credits. If I don't make it back to work, that's my food money too." :
                    ClinicSession.IsSelfPresenting(seed) ? "I've set aside {0} credits for today, supplies included." : null;
                if (!sponsored && !ClinicSession.IsSelfPresenting(seed) && (overflow || quote == null))
                {
                    if (CurrentConverterHelper.IsBlackedOut())
                        quote = "The lift's dead. We carried them down the stairs. The crew scraped together {0} credits, supplies included. Can you take them?";
                    else if (DoctorNightDesk.ClinicSupplyShortage)
                        quote = "Medbay's rationing dressings this week, one roll a head. We've got {0} credits, supplies included. Can you take us?";
                }
                if (quote!=null) request=string.Format(Texts.T(quote),budget);
            }
            bool chase = CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed));
            if (chase)
            {
                line = line.NextDialogue().SetText(speaker,
                    Texts.T("Security flagged him after the walkout. Medbay scans every wrist at the door. They'll take him into custody before he sees a doctor."));
                line = line.NextDialogue().SetText("PLAYER",Texts.T(
                    "Luo, can you hear me? His chest isn't moving."));
                line = line.NextDialogue().SetText(speaker,Texts.T(
                    "I'm Luo Qing. On the way down he told me not to stand waiting by the lift. Let me come in with him."));
                request = string.Format(Texts.T("Dispatch cleared {0} credits for the visit. Tell me where you need me."),budget);
            }
            if (CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RedTag)
            {
                line = line.NextDialogue().SetText(Texts.T("Kitchen courier"),Texts.T(
                    "Doc, can you look at my arm? If they take me upstairs, keep the intake slip. Ask the ward to call the kitchen radio. If my sister calls in, tell her which ward."));
                if (sponsored) line = line.NextDialogue().SetText(speaker,Texts.T(
                    "Lin had the pack ready before we left. I got someone to cover the trays while I'm here with her."));
            }
            bool missingName = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneNameMissing;
            if (missingName)
                line = line.NextDialogue().SetText(Texts.T("Shift worker"),Texts.T(
                    householdScope == 2 ? "You have my chart. If my sister asks, tell her which ward. That's all she needs." :
                    householdScope == 1 ? "You have my chart. I'm still asking you to leave my family out of it." :
                    "You can hand the dose badge to Medbay. Keep a copy of the admission slip, Doc. Leave my name off the roster."));
            bool oneRide = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneRideApproved;
            bool revolution = CriticalCatalog.IsRevolutionSeed(seed);
            bool companion = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RevolutionCompanion;
            bool quiet = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.QuietPurchase;
            if (revolution)
            {
                line = line.NextDialogue().SetText(Texts.T("Freight worker"),
                    Texts.T(companion ? "The relief desk knows me. My crew put money in. Doc, if I go upstairs, let the ward call my sister." :
                        "I volunteer at the Revolution relief desk. The crew put in a little for the dressing. Use my share first, sis."));
                if (companion)
                    line = line.NextDialogue().SetText("PLAYER",Texts.T("Medbay may ask for his details at intake. I'll send the care chart and your number with him."));
                request = string.Format(Texts.T(companion ? "We have {0} credits. Please see him now, Doc." :
                    "That's fine. We've got {0} credits, including the dressing."),budget);
            }
            if (ClinicSession.IsBuildingSecondOpinion(seed))
            {
                var secondOpinion = line.NextDialogue();
                if (buildingFinance == 0)
                {
                    secondOpinion.SetText("PLAYER",string.Format(Texts.T(
                        "Use the {0}-Credit voucher and building accounts get the date and the amount, so they know you came down today. Pay yourself, up to {1} Credits, and the receipt stays with me."),
                        ClinicInvoice.BuildingVoucherCap,ClinicInvoice.BuildingSelfPayCap));
                    AddChoice(secondOpinion,"yes","Use the voucher and send the slip.",
                        ()=>select(ready ? CounterChoice.AcceptNamed : CounterChoice.Setup),intakeOpen);
                    AddChoice(secondOpinion,"yes","Keep this visit private.",
                        ()=>select(ready ? CounterChoice.Accept : CounterChoice.Setup),intakeOpen);
                }
                else
                {
                    secondOpinion.SetText(speaker,Texts.T("The payment we agreed on is in the chart. Can you pick up where we left off?"));
                    AddChoice(secondOpinion,"yes","Come in. I'll take a look.",
                        ()=>select(ready ? CounterChoice.Accept : CounterChoice.Setup),intakeOpen);
                }
                AddChoice(secondOpinion,"yes","I can't see you this shift.",()=>select(CounterChoice.Refer));
                visitor.mainDialogue = opening;
                return secondOpinion;
            }
            if (DoctorHost.LuoSentPatients && CriticalCatalog.IndexForSeed(seed) is CriticalCatalog.SpareStamp or CriticalCatalog.GloveLeftBehind)
                localCareReason = "Luo Ming on the dispatch desk says you're the nearest door that can stop a bleed. Can you see me now?";
            if ((localCareReason ?? recordLine) is string context)
                line = line.NextDialogue().SetText(speaker,Texts.T(context));
            var offer = line.NextDialogue().SetText(revolution && !companion ? Texts.T("Freight worker") : speaker, request);
            if (quiet)
            {
                AddChoice(offer,"yes","Let me check the shoulder in private.",
                    ()=>select(ready ? CounterChoice.Accept : CounterChoice.Setup),intakeOpen);
                AddChoice(offer,"yes","Let's stick to the sale.",()=>select(CounterChoice.QuietRetail));
                AddChoice(offer,"yes","I'm going to pass.",()=>select(CounterChoice.Refer));
                visitor.mainDialogue = opening;
                return offer;
            }
            if (ready && chase)
                AddChoice(offer,"yes","Help me get him onto the bed.",()=>select(CounterChoice.Accept),intakeOpen);
            else if (ready && oneRide && rideWardChoice == 0)
            {
                offer = offer.NextDialogue().SetText("PLAYER",Texts.T(
                    "If you sign, the ward can send this clinic an update and we may be able to book a recheck. If you keep it private, the update stays with the ward."));
                AddChoice(offer,"yes","Come in. The ward can send me an update.",()=>select(CounterChoice.AcceptNamed),intakeOpen);
                AddChoice(offer,"yes","Come in. We'll leave your updates at the ward.",()=>select(CounterChoice.Accept),intakeOpen);
            }
            else if (ready) AddChoice(offer, "yes", firstDay ? "On three. Lift." :
                laundry || ClinicSession.IsComplaintSeed(seed) || ClinicSession.IsSelfPresenting(seed) &&
                (CriticalCatalog.IsNativeMedicineChart(CriticalCatalog.IndexForSeed(seed)) ||
                 CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.OneRideApproved) ?
                    "Come in. I'll take a look." : "Bring the patient inside.", () => select(CounterChoice.Accept), intakeOpen);
            else AddChoice(offer, "toolbox", preparation ?? "Set up the bedside first.", () => select(CounterChoice.Setup), intakeOpen);
            AddChoice(offer, "$", firstDay ? "Not today, Doc." : sponsored ? "Decline this sponsored shift." :
                laundry ? "I can't fit you in this shift." :
                CriticalCatalog.IsBoughtOxymore(seed) ? "I can’t see you this shift." :
                CriticalCatalog.IsAppointment(CriticalCatalog.IndexForSeed(seed)) ? "Ask dispatch to call next week." :
                ClinicSession.IsSelfPresenting(seed) || chase ? "I can't see you this shift." : "Send them on to Medbay.",
                () => select(CounterChoice.Refer));
            visitor.mainDialogue = opening;
            return offer;
        }

        internal static Dialogue MentorVisit(int lesson, Action done, bool internStart = false, Action askAboutHands = null)
        {
            string first, second;
            switch (lesson)
            {
                case 1:
                    first = "Got a minute? That wrist pump of ours could use a test.";
                    second = "Start at the wrist. Once you've worked through the drill, check again before you hand over.";
                    break;
                case 2:
                    first = internStart ? "Brought you a spare roll of strip paper. Keep it by the bed." :
                        "Found a roll of strip paper in my coat. You always made sure I had a spare.";
                    second = "Get six seconds of the dummy's rhythm on paper. Then you set the manual defibrillator. I'll keep my hands in my pockets.";
                    break;
                case 3:
                    first = "Give me a hand with this latch? My fingers keep slipping off it.";
                    second = "Set the cuff to repeat on the dummy. Let it finish twice. Tell me what changed between the readings.";
                    break;
                case 4:
                    first = "Mind if I sit down? I had to stop twice on the way from the lift.";
                    second = "Here, take my arm. Where's your case?";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(lesson));
            }
            var opening = new Dialogue().SetText(MentorName, Texts.T(first));
            var last = opening;
            if (lesson == 2 && internStart)
                last = last.NextDialogue().SetText(MentorName, string.Format(Texts.T("{0} handovers. Joe owes me a drink."), DoctorRack.Cases));
            if (lesson == 2 && SentinelNative.Active)
                last = last.NextDialogue().SetText(MentorName, Texts.T("Write the days that matter on the back of your plate. Don't keep them in your head."));
            last = last.NextDialogue().SetText(lesson == 4 ? "PLAYER" : MentorName, Texts.T(second));
            if (lesson == 4) last = last.NextDialogue().SetText(MentorName, Texts.T("Left it at home. Just came to see you today."));
            AddChoice(last, "yes", lesson == 4 ? "Take your time, Doc." : "Let's practice.", done);
            if (lesson == 3 && askAboutHands != null)
                AddChoice(last, "yes", "Let me see your hands first.", askAboutHands);
            return opening;
        }

        // R2: Silva's counter-only visits. Two of his bubbles at most, then the player's answer; his reply comes after it.
        // Visit A's second answer exists only once the ward porter has brought a slip back (R5 step 1).
        internal static Dialogue SilvaCounterVisit(int stage, bool slipCameBack, Action<int> choose)
        {
            var opening = new Dialogue();
            var last = opening;
            string[] answers;
            switch (stage)
            {
                case DoctorHost.VisitA:
                    opening.SetText(MentorName, Texts.T(
                        "No manikin today. Just passing. That last one you sent upstairs. You kept a copy of the handover sheet? Let me see it."));
                    last = opening.NextDialogue().SetText(MentorName, Texts.T("Clear signature. Did the ward ever send word back?"));
                    answers = slipCameBack ?
                        new[] { "They signed for the chart. I didn't ask after that.", "One came back. The night nurse wanted the time written next to the pressure." } :
                        new[] { "They signed for the chart. I didn't ask after that." };
                    break;
                case DoctorHost.VisitB:
                    opening.SetText(MentorName, Texts.T(
                        "I stopped once on the way from the lift. Write a line for me, would you? My hand won't hold a pen steady."));
                    last = opening.NextDialogue().SetText(MentorName, Texts.T("On the outside of the fold. “For the doctor on duty.”"));
                    answers = new[] { "Done.", "Who's it for?" };
                    break;
                case DoctorHost.VisitC:
                    opening.SetText(MentorName, Texts.T("I heard you lost one yesterday. Have you been back through the chart?"));
                    answers = new[] { "I have. The last reading on it is mine.", "Not yet." };
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(stage));
            }
            for (int i = 0; i < answers.Length; i++)
            {
                int answer = i + 1;
                AddChoice(last, "yes", answers[i], () => choose(answer));
            }
            return opening;
        }

        // Visit B carries his leaving line after the reply (D-025): he counts the register and says when he means to come back.
        internal static Dialogue SilvaCounterReply(int stage, int answer, int handovers)
        {
            string line = stage == DoctorHost.VisitA ? (answer == 2 ?
                    "Then you're ahead of me. There's one slip I waited years on. Nothing ever came back down." :
                    "There was one time I didn't ask, either. Just the once. It's still with me.") :
                stage == DoctorHost.VisitB ? "Whoever's on duty. It's theirs." :
                answer == 1 ? "Then you did it right. The ones you lose are still your patients." :
                    "It's under Recent cases by the empty bed. Find the time of the last reading before anything else. The ones you lose are still your patients.";
            var reply = new Dialogue().SetText(MentorName, Texts.T(line));
            if (stage == DoctorHost.VisitB)
                reply.NextDialogue().SetText(MentorName, string.Format(Texts.T(
                    "{0} handovers. At forty the licensing office comes round. I'd like to get here once more before they do."), handovers));
            return reply;
        }

        // The shipped silva_last_b. Its older literal stays in ScriptAliases for anything saved with it.
        internal const string FarewellWords = "It's a comfort having you here. Thank you.";

        internal static Dialogue LastWords(bool afterBedside, Action done, bool internStart = false)
        {
            string company = internStart ? "I'm here, Doc. Take my hand." : "It's my shift, Doc. I've got time.";
            var opening = new Dialogue().SetText("PLAYER", Texts.T(afterBedside ? "I sign my name at the bottom of his chart." : company));
            var last = opening;
            if (!afterBedside)
            {
                last = last.NextDialogue().SetText(MentorName, Texts.T(FarewellWords));
                // R3: at the counter the death reaches the player through their fingers on his wrist.
                last = last.NextDialogue().SetText("PLAYER", Texts.T("Your fingers are on his wrist. The beat slows, then stops."));
            }
            AddChoice(last, "yes", "Goodbye, Doc.", done);
            return opening;
        }

        internal static Dialogue SilvaCrewReply(Action done)
        {
            var opening = new Dialogue().SetText(Texts.T("Medbay attendant"),
                Texts.T("We've got him, Doc. I'll bring word when the ward signs the report."));
            var response = opening.NextDialogue().SetText("PLAYER",Texts.T("I'll keep the clinic open."));
            AddChoice(response,"yes","Goodbye, Doc.",done);
            return opening;
        }

        internal static Dialogue HandoverReply(StoreClient visitor, int seed, bool training, Action dismiss,
            VisitDisposition result = VisitDisposition.Transfer, string speakerRole = null, Action bookRecheck = null,
            Action bookQuietRecovery = null,int filedChaseStrips = 0,bool internStart = false)
        {
            if (training) return TrainingDebrief(visitor.displayName, dismiss, internStart);
            if (result == VisitDisposition.Death && (speakerRole ?? WitnessRole(visitor.clientFaction,seed)) == "Sister" &&
                CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.RevolutionCompanion)
            {
                var notice = new Dialogue().SetText("PLAYER",Texts.T("He died here at the clinic."));
                var sister = notice.NextDialogue().SetText(Texts.T("Sister"),Texts.T("He asked me to save him some dinner this morning. Can I take a minute here?"));
                AddChoice(sister,"yes","Of course. I'll stay a moment.",dismiss);
                return notice;
            }
            string speaker = speakerRole ?? WitnessRole(visitor.clientFaction,seed);
            bool alone = speaker == "Clinic patient" || speaker == "Medbay attendant" || ClinicSession.IsSelfPresenting(seed);
            bool witnessedTakeover = result == VisitDisposition.CrewTakeover && !alone &&
                CriticalCatalog.AllowsStaffedTakeover(CriticalCatalog.IndexForSeed(seed));
            bool laundry = CriticalCatalog.IndexForSeed(seed) == CriticalCatalog.LaundryQueue;
            if (laundry && result != VisitDisposition.Death && result != VisitDisposition.CrewTakeover)
                speaker = "Laundry worker";
            if (result == VisitDisposition.CrewTakeover && !witnessedTakeover || result == VisitDisposition.Death && alone)
                speaker = "Medbay attendant";
            int variation = ClinicSession.OriginalReferralSeed(seed) & 3;
            bool chase = CriticalCatalog.IsChase(CriticalCatalog.IndexForSeed(seed));
            if (chase && result == VisitDisposition.Death && speaker == "Luo Ming’s sister")
            {
                var notice = new Dialogue().SetText("PLAYER",Texts.T("Luo died here at the clinic. I'm so sorry."));
                var sister = notice.NextDialogue().SetText(Texts.T(speaker),Texts.T(filedChaseStrips == 2 ?
                    "He said he'd tell me about the shift when he got back. Can I keep both strips from my envelope?" :
                    "He always called me when he got off shift. I was still waiting for him to call. I've got his shift log here."));
                AddChoice(sister,"yes",filedChaseStrips == 2 ? "Keep the paper copies. His chart has both strips." : "Take all the time you need.",dismiss);
                return notice;
            }
            (string line, string answer) = result switch
                {
                    VisitDisposition.Death when alone =>
                        ("I'll take the chart. Take a moment before you call the next patient.", "Thanks. I need a moment."),
                    VisitDisposition.Death when CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.OneNameMissing =>
                        ("I’ll wait by the door. Tell me when you need his badge.", "Keep it with the chart."),
                    VisitDisposition.Death =>
                        ("I'll go tell the others. Give me a minute before you send the next person in.", "Take all the time you need."),
                    VisitDisposition.CrewTakeover when witnessedTakeover =>
                        ("Thanks for calling them, Doc. Has Medbay taken over?", "They have. I sent the chart with them."),
                    VisitDisposition.CrewTakeover =>
                        ("We've got the patient now. I'll take the chart up with them.", "The latest findings are in the chart."),
                    VisitDisposition.ElectiveDeferred =>
                        ("Thanks for hearing me out. I'll leave it there for today.", "We can talk again if you like."),
                    VisitDisposition.Discharged when seed==ClinicSession.RevolutionWoundSeed =>
                        ("Thanks, Doc. I'll get him home before he talks himself into another shift.", "Come back if it starts bleeding again."),
                    VisitDisposition.Discharged when CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.BriefFaint =>
                        ("My head's clear now. I'm going back to thank the stallkeeper before I go home.", "Take the note with you."),
                    VisitDisposition.Discharged when CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.PatrolBlackout =>
                        ("I'll take his gate shift. He can tell the chief what happened when he's ready. Thanks, Doc.", "Give his wrist a rest for today."),
                    VisitDisposition.Discharged when CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.QuietPurchase =>
                        ("I'll ask my partner to take the lift tonight. Thanks for seeing me back here.", "Take care of that shoulder."),
                    VisitDisposition.Discharged when laundry =>
                        ("Thanks for getting me in. I'll ask someone else to lift the wet sheets today.", "Come back if the breathing gets harder."),
                    VisitDisposition.Discharged when chase =>
                        ("He asked if I could get his jacket. First thing he's said to me all night without stopping for breath. Thank you, Doc.",
                            "Keep the follow-up slip. The shift nurse goes on at six."),
                    VisitDisposition.Discharged when ClinicSession.IsBuildingSecondOpinion(seed) =>
                        ("Thanks for looking again. At least now I know which movement brings it on.", "Take the visit note with you."),
                    VisitDisposition.Discharged => DischargeReply(alone,variation),
                    VisitDisposition.Transfer when ClinicSession.IsBuildingSecondOpinion(seed) =>
                        ("Thanks for taking the pressure seriously. Will the crew have what you found?", "I'll send them what we found."),
                    VisitDisposition.Transfer when chase =>
                        ("They've got him now. I'll take the shift log back to dispatch.", filedChaseStrips > 0 ?
                            "The referring clinic's strips are filed in his chart." : "The latest findings are in the chart."),
                    VisitDisposition.Transfer when laundry =>
                        ("I'll tell my boss I'm going upstairs. Thanks for getting someone to take me.", "The crew has the chest findings."),
                    VisitDisposition.Transfer when CriticalCatalog.IndexForSeed(seed)==CriticalCatalog.RedTag =>
                        ("They've got her now. I'll wait to hear which ward she's in.", "The crew has the wound and breathing notes."),
                    VisitDisposition.Transfer => TransferReply(seed,speaker,alone,variation),
                    _ => ("I filed the record for this visit.", "Back to the counter.")
                };
            var reply = new Dialogue().SetText(result == VisitDisposition.Unknown ? "PLAYER" : Texts.T(speaker), Texts.T(line));
            var options = reply;
            if (bookQuietRecovery != null)
            {
                options = reply.NextDialogue().SetText(Texts.T("Clinic patient"),
                    Texts.T("Could I come back off shift? We could talk about the shots then."));
                AddChoice(options,"yes","Come by after your shift.",bookQuietRecovery);
            }
            else if (bookRecheck != null)
            {
                options = reply.NextDialogue().SetText(Texts.T("Clinic patient"),
                    Texts.T("Could you leave a slip with the night clerk? If this acts up again, I’d rather come back to you."));
                AddChoice(options,"yes","I’ll leave a slip for a recheck.",bookRecheck);
            }
            AddChoice(options, "yes", answer, dismiss);
            return reply;
        }

        private static Dialogue TrainingDebrief(string speaker, Action dismiss, bool internStart)
        {
            var question = new Dialogue().SetText(speaker, Texts.T("I saw you go back to the wrist. Did you feel the pump kick in?"));
            const string pulseAnswer = "Felt it that time.";
            if (DoctorKit.LicenseOnDisplay)
            {
                AddChoice(question, "yes", pulseAnswer, dismiss);
                return question;
            }

            string label = Texts.T(pulseAnswer);
            var answer = new Dialogue().SetText("PLAYER", label);
            answer.NextDialogue().SetText(speaker, Texts.T(internStart ?
                "Most of the people Joe sends stop after this drill. Put your Doctor license plate in the display case left of the shutter and I'll know you're not one of them." :
                "Don't leave your Doctor license plate in a drawer. Put it in the display case left of the shutter. Nobody knocks on a window with no plate."))
                .SetEndAction(dismiss);
            // A native choice can play its dialogue chain when there is no callback on the choice itself.
            question.AddChoice(DirectoryMaster.Item("yes", true), label, "", answer, null);
            return question;
        }

        private static (string, string) DischargeReply(bool alone,int variation)
        {
            if (alone)
            {
                if ((variation & 2) == 0)
                    return ("Thanks, Doc. I'll take the note with me.", "Keep it handy. Come back if you feel worse.");
                return ("I'm feeling better now. Thanks for seeing me, Doc.", "Give yourself some time to rest.");
            }
            return ((variation & 1) == 0) ?
                ("Thanks, Doc. We'll head home and take it easy.", "Good. Give them a chance to rest.") :
                ("They're doing better already. Thanks for fitting us in.", "Bring them back if things get worse.");
        }

        private static (string, string) TransferReply(int seed,string speaker,bool alone,int variation)
        {
            int chart = CriticalCatalog.IndexForSeed(seed);
            if (chart == CriticalCatalog.RevolutionCompanion)
                return ("They've got my brother on the stretcher. Who do I call for an update?", "Call the Medbay intake desk. They have your number too.");
            if (chart == CriticalCatalog.PatrolBlackout)
                return ("I'll cover his gate. The crew knows when he last spoke clearly, right?", "I sent your account with the chart.");
            if (chart == CriticalCatalog.OneNameMissing)
                return ("The crew has him. The shift sheet stays here with me.", "The crew has the clinic's notes.");
            if (chart == CriticalCatalog.GloveLeftBehind)
                return ("Will the crew know what you did with my finger?", "The handover lists what we did here.");
            if (chart == CriticalCatalog.SpareStamp)
                return ("The press keys are in my jacket. Can you get them to my supervisor?", "I'll ask the crew to pass them on.");
            if (chart == CriticalCatalog.ServiceStepsBoot)
                return ("I'll tell the lift crew someone's taken over. I've never seen those steps so quiet.", "We'll leave the medical update with the ward.");
            if (alone)
                return (variation & 2) == 0 ?
                    ("Thanks, Doc. I'll take the note with me.", "Show the crew that note when you get there.") :
                    ("Thanks for getting me a ride, Doc. What should I tell them?", "Tell the crew if anything changes on the way.");
            // The porter's own reply, whoever pushed the cot (R5 step 7 keeps this test matching Mara's role).
            if (speaker == "Night porter" || speaker == MaraPorter)
                return ("I'll sign here. Thanks, Doc. The night nurse will want the reading you took on the cot.", "I've marked the cot reading for the nurse.");
            if (ClinicSession.IsGrateSeed(seed))
                return ("Thanks, Doc. I'll ride with my mate. We can send someone back for the boot.", "The boot can wait. Keep the slip with you.");
            if (seed == ClinicSession.CourierWoundSeed)
                return ("I'll take the rest of the parcels. Thanks for patching up my partner, Doc.", "Check in on your partner after your run.");
            if (speaker == "Patrol partner")
                return ("I'll let the gate know Medbay has my partner. Thanks for taking us in, Doc.", "Medbay has the handover details.");
            if (speaker == "Neighbor")
                return ("I'll tell the family which ward to go to. Thank you for looking after my neighbor.", "The ward can tell the family what happens next.");
            switch (variation)
            {
                case 0: return ("Medbay's got them. Thanks, Doc. I'll call the crew. They've been waiting to hear.", "They can ask for news at Medbay.");
                case 1: return ("They've gone on with Medbay. Thanks for letting me stay. I didn't want them going in alone.", "I'm glad you could stay.");
                case 2: return ("Got the handover slip. I'll ride along to Medbay. Thanks for opening that door, Doc.", "Give the crew that slip when you get there.");
                default: return ("I told the shift boss we'd be late. He can wait. Thanks for looking after my friend.", "If the boss asks, send him here.");
            }
        }

        private static void AddChoice(Dialogue prompt, string icon, string text, Action choose, Func<bool> enabled = null)
        {
            string label = Texts.T(text);
            // Native DisplayChoice draws the follow-up's plainText. The host waits
            // for the next Update before replacing dialogue or dismissing a visitor.
            var response = new Dialogue().SetText("PLAYER", label);
            prompt.AddChoice(DirectoryMaster.Item(icon, true), label, "", response, choose, enabled);
        }
    }
}
