using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    public sealed partial class DoctorHost
    {
        private string reservedEncounter;
        private string EncounterId { get { return doctorStore.runID + "/" + doctorStore.saveSlotId + "/" + VisitKey; } }

        private bool OverflowVisit => dispatchVisit && ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".overflow",false);
        private int RideFinance => CriticalCatalog.IndexForSeed(caseSeed) == CriticalCatalog.OneRideApproved ?
            ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".ride-finance",0) : 0;
        private int BuildingFinance => ClinicSession.IsBuildingSecondOpinion(caseSeed) ?
            ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".building-finance",0) : 0;
        private int VisitBudget => ClinicInvoice.FinanceBudget(BuildingFinance,RideFinance) ??
            ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".budget",ClinicInvoice.Budget(caseSeed,referralTier,OverflowVisit));
        private string VisitPayer => SponsoredVisit ? ClinicInvoice.SponsoredPayer : CriticalCatalog.IsRevolutionSeed(caseSeed) ?
            "Patient and crew" :
            RideFinance == 1 || BuildingFinance == 1 ? "Building medical voucher" :
            RideFinance == 2 || BuildingFinance == 2 ? "Clinic patient" :
            ClinicInvoice.Payer(caseSeed,referralTier,OverflowVisit);

        private void ConfigureOneRideFinance(int generation,string runId,int slot)
        {
            string visit = VisitKey;
            bedside.ConfigureRideFinance(RideFinance,(payer) =>
            {
                if (payer != 1 && payer != 2 || generation != visitGeneration || doctorStore?.runID != runId ||
                    doctorStore.saveSlotId != slot || VisitKey != visit ||
                    ModHelper.GetModData(DoctorMod.ModId,visit,"") != Waiting) return false;
                ModHelper.SetModDataInt(DoctorMod.ModId,visit+".ride-finance",payer);
                ConfigureInvoice();
                return true;
            });
        }
        private void ConfigureInvoice()
        {
            string key = EncounterId;
            bool recovery=CriticalCatalog.IndexForSeed(caseSeed)==CriticalCatalog.HalfShift;
            bool covered=ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".urgent-cover",0)==1;
            bedside.RecoveryKey=recovery || covered ? VisitKey : null;
            bedside.RecoveryEncounter=recovery || covered ? key : null;
            bool initial = recovery && !CriticalCatalog.IsBoughtOxymore(caseSeed) && !CriticalCatalog.IsQuietRecovery(caseSeed)
                && ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",0)==0;
            if (CriticalCatalog.IndexForSeed(caseSeed)==24) bedside.RecoveryKey=VisitKey;
            bedside.RecoveryDate=(initial || CriticalCatalog.IndexForSeed(caseSeed)==24) &&
                ModHelper.GetModDataInt(DoctorMod.ModId,RecoveryDueKey,0)==0 ? visitDay+2 : 0;
            bedside.ReturnAgreed=bedside.RecoveryDate>0 && ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".return-agreed",false);
            if (recovery && VisitPayer=="Clinic patient" && !SponsoredVisit && !dispatchVisit &&
                (CriticalCatalog.IsBoughtOxymore(caseSeed) || CriticalCatalog.IsQuietRecovery(caseSeed) ||
                 ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".return-kind",0)>0))
                ModHelper.SetModDataInt(DoctorMod.ModId,VisitKey+".eligible-aid",1);
            bedside.ConfigureInvoice(VisitBudget,() => DoctorSupplies.Expense(key),
                drug => SponsorHas(drug) ? 0 : DoctorSupplies.PreviewPrice(key,drug),VisitPayer,() =>
                {
                    string receipt = SupplyReceipt(key);
                    string revolutionCredit = RevolutionReceiptNote;
                    if (revolutionCredit != null)
                        receipt = Texts.T(revolutionCredit) + (receipt.Length == 0 ? "" : " · " + receipt);
                    string supplied=SponsoredVisit ? DoctorNightDesk.SponsoredDrug(caseSeed) : null;
                    if (supplied != null && SavedDose(supplied) == DoseResult.Responded)
                        receipt += (receipt.Length == 0 ? "" : " · ") + Texts.T(supplied == "redblood" ?
                            "Blood Bag supplied by the Night Desk relief fund" : "BroadGuard supplied by the Night Desk relief fund");
                    if (CriticalCatalog.IndexForSeed(caseSeed) == CriticalCatalog.PatrolBlackout &&
                        ClinicInvoice.PatrolSlipConsent(VisitKey) is bool share)
                        receipt += (receipt.Length == 0 ? "" : " · ") + Texts.T(share
                            ? "Patrol slip lists the date and payment."
                            : "Receipt filed at the clinic.");
                    return receipt;
                },ClinicInvoice.SavedServiceBase(VisitKey));
        }

        private string SponsoredStock => SponsoredVisit && DoctorNightDesk.SponsoredSeed(visitDay) == caseSeed
            ? DoctorNightDesk.SponsoredDrug(caseSeed) : null;
        private bool SponsorHas(string drug) => drug != null && SponsoredStock == drug &&
            SavedDose(drug) == DoseResult.Unavailable;
        private static readonly (string Id,string Name)[] ReceiptConsumables = {
            ("blood_bag","Blood Bag"), ("blue_blood_bag","Blue Blood"),
            ("bandage_item","Basic Bandage"), ("hemostatic_bandage_item","Hemostatic Bandage"),
            ("topical_bandage_item","Topical Medication Bandage"), ("tilapia_skin_graft","Tilapia Skin Graft"),
            ("doctor_painease","PainEase"), ("doctor_clinic_biogel","Clinic Biogel"),
            ("doctor_capture_cassette","Sealed capture cassette"), ("doctor_finger_coupler","Sterile finger coupler"),
            ("doctor_sterile_kit","Sterile procedure kit"), ("doctor_syringe","Sterile syringe"),
            ("doctor_broadguard","BroadGuard"), ("doctor_glucorescue","GlucoRescue"),
            ("doctor_clearflow","ClearFlow"), ("doctor_pulselift","PulseLift"), ("doctor_heparin","Heparin"),
            ("doctor_pressor_bridge","Pressor Bridge"), ("doctor_rhythm_buffer","Rhythm Buffer"),
            ("doctor_epinephrine","Epinephrine"),
            (NativeMedicine.Naloxgone,"Naloxgone")
        };

        private static string SupplyReceipt(string encounter)
        {
            var result = new List<string>();
            foreach (var entry in ReceiptConsumables) Add(entry.Id,entry.Name);
            foreach (var id in NativeMedicine.BedsideItems) Add(id,NativeMedicine.MedicalName(id));
            return string.Join(" · ",result);

            void Add(string id,string name)
            {
                string key = "clinic.expense."+encounter+"."+id;
                int units = ModHelper.GetModDataInt(DoctorMod.ModId,key,0);
                int layers = ModHelper.GetModDataInt(DoctorMod.ModId,key+".layers-v1",0);
                if (layers > 0) result.Add(Texts.T(name)+" ×"+(units*DoctorSupplies.RollLayers+layers)+"/"+DoctorSupplies.RollLayers);
                else if (units > 0) result.Add(Texts.T(name)+" ×"+units);
            }
        }

        private int DrawPatient(int seed,out DoctorCalendar.Event? calendarOffer)
        {
            calendarOffer=null;
            // Only new appointments advance the rotation. Pending patients keep their saved seed.
            if (FirstClinicShift) return seed;
            int sequence = AdvanceReferralSequence();
            // Extras share case history but do not consume a main slot in the rotation.
            int mainSequence = ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.main-offer-count",sequence-1)+1;
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.main-offer-count",mainSequence);
            int workshop=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.workshop-referral",0);
            int example=workshop==2 ? CriticalCatalog.BreakerPulse : CriticalCatalog.RanchRelapse;
            if (workshop>=2 && DoctorRack.ReadyForReferral(CriticalCatalog.Seed(seed,example),referralTier))
            {
                ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.workshop-referral",0);
                return AssignCritical(seed,example,sequence);
            }
            int deviceExample=FindDeviceExample(seed,sequence);
            bool postponed=ModHelper.GetModDataBool(DoctorMod.ModId,"clinic.deferred-device",false);
            if (postponed) ModHelper.SetModDataBool(DoctorMod.ModId,"clinic.deferred-device",false);
            if (deviceExample>=0 && postponed) return AssignCritical(seed,deviceExample,sequence);
            bool preferInjury = InjuryOpportunity(sequence,mainSequence);
            if (RevolutionCandidate(seed)==seed && TryDrawCalendar(seed,sequence,preferInjury,out int themed,out var active))
            {
                if (deviceExample>=0) ModHelper.SetModDataBool(DoctorMod.ModId,"clinic.deferred-device",true);
                calendarOffer=active;
                return themed;
            }
            if (deviceExample>=0) return AssignCritical(seed,deviceExample,sequence);
            if (referralTier >= 2 && (ClassicRotation || (ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-work",0)&255)!=0x33))
            {
                int advanced = DrawAdvancedReferral(seed,sequence,mainSequence,preferInjury);
                if (advanced >= 0) return AssignCritical(seed,advanced,sequence);
            }
            return DrawRoutinePatient(seed,sequence,preferInjury);
        }

        private static int AdvanceReferralSequence()
        {
            int sequence = ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.offer-count",0)+1;
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.offer-count",sequence);
            return sequence;
        }

        private const string LastBloodReferral = "clinic.last-blood-referral";
        private const int BloodReferralInterval = 5; // Existing calendar cohort cooldown.
        private static bool ClassicRotation => ModHelper.GetModDataBool(DoctorMod.ModId,"clinic.disable-shift-mix",false);
        internal static bool BloodOpportunity(int seed,int age)
        {
            if (age<=2) return false;
            // Mix the patient seed to avoid locking onto a calendar or family period.
            uint x=unchecked((uint)seed+0x9e3779b9u);
            x=unchecked((x^(x>>16))*0x7feb352du);
            x=unchecked((x^(x>>15))*0x846ca68bu);
            int chance=age>=10 ? 100 : age>=8 ? 48 : 25;
            return (x^(x>>16))%100<chance;
        }
        private const string LastTraumaReferral = "clinic.last-trauma-referral";
        private const int TraumaReferralInterval = 4;
        private static bool InjuryOpportunity(int sequence,int ordinarySlots)
        {
            // A transfusion already takes an injury slot. Leave the following shifts
            // free for other complaints rather than adding another optional trauma.
            int lastBlood = ModHelper.GetModDataInt(DoctorMod.ModId,LastBloodReferral,0);
            return ordinarySlots % 3 == 0 && (lastBlood == 0 || sequence - lastBlood >= 3);
        }

        private static bool NeedsBloodStation(int index)
        {
            return (CriticalCatalog.RequiredGear(index)&CriticalGear.BloodStation) != 0;
        }

        private int DrawAdvancedReferral(int seed,int sequence,int mainSequence,bool preferInjury)
        {
            // Give a working transfusion setup a recurring opportunity at its new license.
            // A failed eligibility check leaves that slot available when the kit is restored.
            int lastBlood = ModHelper.GetModDataInt(DoctorMod.ModId,LastBloodReferral,0);
            if (referralTier >= 3 && (lastBlood == 0 || (ClassicRotation ? sequence-lastBlood>=5 : BloodOpportunity(seed,sequence-lastBlood))))
            {
                int blood = FindCriticalReferral(seed,sequence,index => NeedsBloodStation(index) && CriticalCatalog.IsNewTrauma(index) &&
                    ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-case."+index,0)==0);
                if (blood < 0) blood = FindCriticalReferral(seed,sequence,NeedsBloodStation);
                if (blood>=0)
                {
                    if (!ClassicRotation && mainSequence%3==2)
                        ModHelper.SetModDataBool(DoctorMod.ModId,"clinic.short-slot",true);
                    return blood;
                }
            }
            // Leave room for ordinary intake and favor the best available license
            // on the other shifts. Grade IV's dispatches remain separate bookings.
            if (mainSequence % 3 == 2) return -1;
            if (!ClassicRotation && ModHelper.GetModDataBool(DoctorMod.ModId,"clinic.short-slot",false))
            {
                ModHelper.SetModDataBool(DoctorMod.ModId,"clinic.short-slot",false);
                return -1;
            }
            int lastTrauma = ModHelper.GetModDataInt(DoctorMod.ModId,LastTraumaReferral,0);
            if (preferInjury && (lastTrauma == 0 || sequence-lastTrauma >= TraumaReferralInterval))
            {
                int trauma = FindCriticalReferral(seed,sequence,index => CriticalCatalog.IsNewTrauma(index) && !NeedsBloodStation(index));
                if (trauma >= 0) return trauma;
            }
            int grade = referralTier >= 3 ? 3 : 2;
            bool OtherAdvanced(int index) => IsAdvancedChart(index) && !NeedsBloodStation(index) &&
                !CriticalCatalog.IsNewTrauma(index) && IsInjuryChart(index) == preferInjury;
            int current = FindCriticalReferral(seed,sequence,index => CriticalCatalog.Tier(index) >= grade && OtherAdvanced(index));
            return current >= 0 || grade == 2 ? current : FindCriticalReferral(seed,sequence,OtherAdvanced);
        }

        private bool IsAdvancedChart(int index)
        {
            var chart = CriticalCatalog.Get(index);
            return chart.Tier > 1 &&
                CriticalCatalog.Acuity(index,chart,referralTier,0) >= CaseAcuity.Moderate;
        }

        private static bool IsInjuryChart(int index) => CriticalCatalog.IsNewTrauma(index) ||
            index is CriticalCatalog.BurnDressing or CriticalCatalog.BoilerWatch or CriticalCatalog.PalletSurface or
                CriticalCatalog.QuietPurchase ||
            CriticalCatalog.Get(index).Has(Care.Wound | Care.Blood | Care.Repair | Care.ChestRepair);

        // Preserve chart slots and their case histories. Chest-wall strain has its own
        // family so injury bookings do not push coronary and other chest complaints back.
        private static readonly int[] MedicalReferralFamilies = { 1, 3, 7, 4, 28, 10, 10, 11, 11, 1, 1, 10, 24, 25, 25, 26, 27, 26, 27, 1, 1 };
        private const int LegacyRoutineCriticalCharts = CriticalCatalog.Count + CriticalCatalog.RanchRelapse-CriticalCatalog.LunchPlain+1;
        private const int FirstLimbLossSlot = LegacyRoutineCriticalCharts + CriticalCatalog.FallenSupportRod-CriticalCatalog.ServiceRailFall+1;
        private const int FirstAidSlot = FirstLimbLossSlot + CriticalCatalog.HalfShift-CriticalCatalog.SpareStamp+1;
        private const int RoutineCriticalCharts = FirstAidSlot + CriticalCatalog.FentanylExposure - CriticalCatalog.BriefFaint + 1;
        private static int RoutineCriticalIndex(int slot)
        {
            if (slot >= FirstAidSlot) return CriticalCatalog.BriefFaint + slot - FirstAidSlot;
            if (slot >= FirstLimbLossSlot) return CriticalCatalog.SpareStamp + slot - FirstLimbLossSlot;
            if (slot >= LegacyRoutineCriticalCharts) return CriticalCatalog.ServiceRailFall + slot - LegacyRoutineCriticalCharts;
            return slot < CriticalCatalog.Count ? slot : slot+CriticalCatalog.LunchPlain-CriticalCatalog.Count;
        }

        private static int ExpectedWork(int chart)
        {
            var info=CriticalCatalog.Get(chart);
            if (info.Has(Care.VF|Care.VT|Care.Arrest|Care.Flat)) return 3;
            if (info.Has(Care.Wound)) return 1;
            return info.Has(Care.Glucose|Care.Infect|Care.Allergy|Care.Salts) ? 2 : 0;
        }
        internal static int RepeatCost(int history,int next)
        {
            if (next==0) next=4;
            int repeats=0;
            if ((history&255)==next*17) return 5;
            for (int i=0;i<6;i++,history>>=4) if ((history&15)==next) repeats++;
            return repeats>=3 ? 3 : repeats>=2 ? 2 : 0;
        }
        private int DrawRoutinePatient(int seed,int sequence,bool preferInjury,bool extra=false)
        {
            const int woundFamily = 5;
            int recent=ClassicRotation ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-work",0);
            int medical = MedicalReferralFamilies.Length;
            int total = medical + RoutineCriticalCharts + 1;
            int best = ClinicSession.BasicWoundSeed(seed), bestChart = -1, bestSlot = total-1;
            int bestPriority = int.MaxValue, oldestFamily = int.MaxValue, oldestCase = int.MaxValue, selectedFamily = woundFamily;
            for (int offset = 0; offset < total; offset++)
            {
                int slot = (int)(((uint)seed + (uint)offset) % (uint)total);
                int chart = -1, candidate, family;
                if (slot < medical)
                {
                    if (slot>=13 && referralTier<ClinicSession.CardiovascularGrade(slot-13)) continue;
                    // The urgent chest slot keeps its existing rotation and history keys.
                    candidate = slot==3 && referralTier>=2 && (uint)seed%3==1 ? ClinicSession.ScrapeRecheckSeed(seed) :
                        slot == 10 && referralTier >= 2 && (uint)seed % 9 == 0 ? ClinicSession.NewEsophagealRuptureSeed(seed) :
                        slot == 10 && referralTier >= 4 && (uint)seed % 3 != 0 ? ClinicSession.NewPulmonaryEmbolismSeed(seed) :
                        ClinicSession.NewMedicalReferralSeed(seed,slot);
                    if (extra && ClinicSession.IsUrgentComplaintSeed(candidate)) continue;
                    family = MedicalReferralFamilies[slot];
                }
                else if (slot < total-1)
                {
                    chart = RoutineCriticalIndex(slot-medical);
                    if (CriticalCatalog.Tier(chart) > referralTier || IsAdvancedChart(chart)) continue;
                    candidate = CriticalCatalog.Seed(seed,chart);
                    family = CriticalCatalog.Family(chart);
                }
                else
                {
                    // Main appointments can offer street injuries in the normal rotation.
                    // Extra appointments already have this wound as their last resort.
                    if (extra) continue;
                    candidate = (sequence & 3) == 2 ? ClinicSession.GrateSeed(seed) : ClinicSession.BasicWoundSeed(seed);
                    family = woundFamily;
                }
                int familyAge = ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-family."+family,0);
                int caseAge = ModHelper.GetModDataInt(DoctorMod.ModId,
                    chart >= 0 ? "clinic.last-case."+chart : RoutineHistory(slot,medical),0);
                bool injury = chart >= 0 ? IsInjuryChart(chart) : slot == total-1 ||
                    ClinicSession.MedicalCaseForSeed(candidate) is MedicalCase.ChestWall or MedicalCase.Infection;
                // On injury shifts, normal case history can still put a medical
                // case first. The other shifts prefer illness with injury as fallback.
                int priority = injury && !preferInjury ? 1 : 0;
                if (recent!=0)
                {
                    int work=chart<0 ? (slot==total-1 ? 1 : ClinicSession.MedicalCaseForSeed(candidate) is
                        MedicalCase.LowGlucose or MedicalCase.Infection ? 2 : 0) : ExpectedWork(chart);
                    priority+=RepeatCost(recent,work);
                    if (recent==1 && work!=0) priority+=4; // After the courier, prefer a short consultation.
                }
                if (priority > bestPriority || priority == bestPriority &&
                    (familyAge > oldestFamily || familyAge == oldestFamily && caseAge >= oldestCase) ||
                    !DoctorRack.ReadyForReferral(candidate,referralTier)) continue;
                bestPriority = priority;
                oldestFamily = familyAge;
                oldestCase = caseAge;
                selectedFamily = family;
                best = candidate;
                bestChart = chart;
                bestSlot = slot;
            }
            if (bestChart >= 0) return AssignCritical(seed,bestChart,sequence);
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.last-family."+selectedFamily,sequence);
            ModHelper.SetModDataInt(DoctorMod.ModId,RoutineHistory(bestSlot,medical),visitDay);
            return best;
        }

        private static string RoutineHistory(int slot,int medical)
        {
            // The simple walk-in slot kept its original saved key when the catalogue gained revision charts.
            return "clinic.last-grade-one."+(slot < medical ? slot : 4+CriticalCatalog.Count);
        }

        private int NetworkReferralChart(int seed,int sequence,bool preferInjury)
        {
            if (!DoctorReferralNetwork.HardUnlocked(doctorStore)) return -1;
            string previousVisit = "day"+visitDay+".counter-patient";
            if (ModHelper.GetModData(DoctorMod.ModId,previousVisit,"").StartsWith("settled/0/",System.StringComparison.Ordinal))
                return -1;
            int priorSeed = ModHelper.GetModDataInt(DoctorMod.ModId,previousVisit+".seed",0);
            int prior = CriticalCatalog.IndexForSeed(priorSeed);
            if (prior >= 0 && CriticalCatalog.Acuity(prior,CriticalCatalog.Get(prior),referralTier,0) >= CaseAcuity.Hard)
                return -1;
            bool FitsLicense(int index)
            {
                int grade = CriticalCatalog.Tier(index);
                if (referralTier == 2)
                    return grade == 2 && CriticalCatalog.Acuity(index,CriticalCatalog.Get(index),2,0) == CaseAcuity.Moderate;
                return CriticalCatalog.Acuity(index,CriticalCatalog.Get(index),referralTier,0) >= CaseAcuity.Hard;
            }
            int preferred = FindCriticalReferral(seed,sequence,index => FitsLicense(index) && IsInjuryChart(index) == preferInjury);
            return preferred >= 0 ? preferred : FindCriticalReferral(seed,sequence,FitsLicense);
        }

        private int DrawLatePatient(int seed)
        {
            int sequence = AdvanceReferralSequence();
            bool preferInjury = InjuryOpportunity(sequence,sequence);
            int index = NetworkReferralChart(seed,sequence,preferInjury);
            return index < 0 ? DrawRoutinePatient(seed,sequence,preferInjury,extra:true) : AssignCritical(seed,index,sequence);
        }

        private int FindCriticalReferral(int seed,int sequence,System.Func<int,bool> matches=null)
        {
            int oldest=int.MaxValue, chosen=-1, oldestFamily=int.MaxValue;
            bool chosenCooling=false;
            int history=ClassicRotation ? 0 : ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-work",0);
            int bestWork=int.MaxValue;
            int slots = RoutineCriticalCharts + (referralTier >= 4 ? CriticalCatalog.GradeFourChallengeCount : 0);
            for (int offset=0; offset<slots; offset++)
            {
                int slot=(int)(((uint)seed+(uint)offset)%(uint)slots);
                int index=RoutineCriticalIndex(slot);
                if (CriticalCatalog.Tier(index)>referralTier || (matches!=null && !matches(index))) continue;
                int seen=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-case."+index,0);
                int family=ModHelper.GetModDataInt(DoctorMod.ModId,"clinic.last-family."+CriticalCatalog.Family(index),0);
                bool cooling=family>0 && sequence-family<=3;
                int cost=RepeatCost(history,ExpectedWork(index));
                if (chosen>=0 && (cost>bestWork || cost==bestWork &&
                    (cooling && !chosenCooling || cooling==chosenCooling && (seen>oldest || seen==oldest && family>=oldestFamily)))) continue;
                if (!DoctorRack.ReadyForReferral(CriticalCatalog.Seed(seed,index),referralTier)) continue;
                oldest=seen; oldestFamily=family; chosenCooling=cooling; chosen=index; bestWork=cost;
            }
            return chosen;
        }

        private static bool MountedExampleDevice(string id)
        {
            if (id==DoctorKit.Monitor3 || id==DoctorKit.Monitor4) return DoctorRack.MonitorId==id;
            if (id==DoctorKit.ManualDefib) return DoctorRack.DefibId==id;
            return DoctorRack.Mounted(id);
        }

        private static bool UsesExampleDevice(int index,string id,CriticalGear gear)
        {
            if (id==DoctorSupplies.Meter) return CriticalCatalog.NeedsGlucose(index);
            if (id==DoctorSupplies.Tray) return CriticalCatalog.NeedsDrugs(index);
            return (CriticalCatalog.RequiredGear(index)&gear)!=0;
        }

        private static bool UsesMonitorFeature(int index,string id)
        {
            // If a monitor was bought alone, teach the strip on a shockable ECG
            // or the automatic cuff on a chart with baseline and repeat pressures.
            return id==DoctorKit.Monitor3 && CriticalCatalog.NeedsShock(index) ||
                id==DoctorKit.Monitor4 && index==CriticalCatalog.PalletSurface;
        }

        private int FindDeviceExample(int seed,int sequence)
        {
            int oldest=int.MaxValue, chosen=-1;
            foreach (var device in DoctorMerchant.ExampleDevices)
            {
                int purchased=DoctorMerchant.ExampleDay(device.Id);
                if (purchased<=0 || purchased>=oldest || !MountedExampleDevice(device.Id)) continue;
                int index=FindCriticalReferral(seed,sequence,chart=>!CriticalCatalog.IsGradeFourChallenge(chart) &&
                    UsesExampleDevice(chart,device.Id,device.Gear));
                if (index<0 && (device.Id==DoctorKit.Monitor3 || device.Id==DoctorKit.Monitor4))
                    index=FindCriticalReferral(seed,sequence,chart=>!CriticalCatalog.IsGradeFourChallenge(chart) &&
                        UsesMonitorFeature(chart,device.Id));
                if (index<0) continue;
                oldest=purchased; chosen=index;
            }
            return chosen;
        }

        private void ConfirmDeviceExamples(int index)
        {
            if (index<0 || CriticalCatalog.IsAppointment(index) || !DoctorCriticalEquipment.Ready(index)) return;
            foreach (var device in DoctorMerchant.ExampleDevices)
                if (DoctorMerchant.ExampleDay(device.Id)>0 && MountedExampleDevice(device.Id) &&
                    (UsesExampleDevice(index,device.Id,device.Gear) || UsesMonitorFeature(index,device.Id)))
                    DoctorMerchant.CompleteExample(device.Id);
        }
        private int AssignCritical(int seed,int index,int sequence)
        {
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.last-case."+index,visitDay);
            ModHelper.SetModDataInt(DoctorMod.ModId,"clinic.last-family."+CriticalCatalog.Family(index),sequence);
            if (NeedsBloodStation(index)) ModHelper.SetModDataInt(DoctorMod.ModId,LastBloodReferral,sequence);
            else if (CriticalCatalog.IsNewTrauma(index)) ModHelper.SetModDataInt(DoctorMod.ModId,LastTraumaReferral,sequence);
            return CriticalCatalog.Seed(seed,index);
        }

        private void ReturnReservedSupplies()
        {
            if (reservedEncounter == null) return;
            if (EmporiumEntry.Instance != null && doctorStore == PlayerStore.Instance)
                DoctorSupplies.Release(reservedEncounter, RecordDose);
            reservedEncounter = null;
        }

        // Bedside clocks restart on load, but an item already spent in this appointment must not.
        private DoseResult SavedDose(string drug)
        {
            return (DoseResult)ModHelper.GetModDataInt(DoctorMod.ModId, VisitKey + ".dose." + drug, 0);
        }
        private DoseResult SavedTreatment(string key)
        {
            if (ClinicSession.IsPrescriptionKey(key)) return DoctorSupplies.RestorePrescription(EncounterId,key);
            if (!ClinicSession.IsGraftKey(key) && !ClinicSession.IsDressingKey(key)) return SavedDose(key);
            return DoctorSupplies.RestoreWoundProduct(EncounterId,key) ? DoseResult.Responded : DoseResult.Unavailable;
        }
        private void RecordDose(string drug, DoseResult result)
        {
            if (drug == ClinicSession.EpinephrineKey && result == DoseResult.NoResponse &&
                SavedDose(drug) == DoseResult.Responded) return;
            ModHelper.SetModDataInt(DoctorMod.ModId, VisitKey + ".dose." + drug, (int)result);
        }
        private bool CriticalAdmissionRecorded(int index)
        {
            if (ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".admitted",false) ||
                DoctorSupplies.CriticalHeld(EncounterId,index)) return true;
            // Older saves recorded doses before they recorded admissions.
            foreach (string drug in CriticalCatalog.RequiredStock(index))
                if (SavedDose(drug) != DoseResult.Unavailable) return true;
            return false;
        }
        private bool CanResumeDosedReferral()
        {
            if (caseSeed==ClinicSession.RevolutionWoundSeed)
                return DoctorSupplies.WoundProductRecorded(EncounterId,BodyPart.LeftThigh) ||
                    DoctorSupplies.CanFinishBandage(EncounterId,BodyPart.LeftThigh,false);
            int index = CriticalCatalog.IndexForSeed(caseSeed);
            if (index>=0) return CriticalAdmissionRecorded(index) &&
                (DoctorSupplies.CriticalHeld(EncounterId,index) || DoctorSupplies.CriticalReady(index,SavedTreatment,SponsoredStock,encounter:EncounterId));
            var family = ClinicSession.MedicalCaseForSeed(caseSeed);
            string primary = DoctorRack.MedicineFor(family);
            bool admittedBurn = family == MedicalCase.Infection && ModHelper.GetModDataBool(DoctorMod.ModId,VisitKey+".admitted",false);
            return primary != null && (SavedDose(primary) != DoseResult.Unavailable || admittedBurn) &&
                DoctorSupplies.Ready(null, DoctorRack.NeedsSampler(family));
        }

        private bool CanAdmitWithoutGlucoseSampler(int index)
        {
            return MayDelegateGlucoseCheck(index) && DoctorCriticalEquipment.Ready(index) &&
                DoctorSupplies.CriticalReady(index,SavedTreatment,allowMissingGlucoseSampler:true);
        }

        private bool MayDelegateGlucoseCheck(int index)
        {
            // An existing routine appointment can use provisional Medbay transfer.
            // The case draw still requires a fitted sampler when booking these charts.
            return (index is CriticalCatalog.LastKettle or CriticalCatalog.BriefFaint or CriticalCatalog.PatrolBlackout) &&
                visitPending && !FirstClinicShift && !dispatchVisit && !lateVisit && storyVisit == StoryVisit.None &&
                ModHelper.GetModData(DoctorMod.ModId,VisitKey,"") == Waiting &&
                ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".seed",0) == caseSeed &&
                ModHelper.GetModDataInt(DoctorMod.ModId,VisitKey+".tier",0) == referralTier &&
                !DoctorRack.Mounted(DoctorSupplies.Meter);
        }

        private bool PrepareMedicalSupplies(int generation)
        {
            var family = ClinicSession.MedicalCaseForSeed(caseSeed);
            int index = CriticalCatalog.IndexForSeed(caseSeed);
            string key = EncounterId;
            string primary = DoctorRack.MedicineFor(family);
            bool sampler = DoctorRack.NeedsSampler(family);
            if (index>=0)
            {
                // Starting a new appointment promises two machine cycles. Returning to an
                // admitted patient uses the actual remaining charge, checked at the bedside.
                if (!CriticalAdmissionRecorded(index) && !DoctorCriticalEquipment.Ready(index)) return false;
                if (!DoctorSupplies.ReserveCritical(key,index,SavedTreatment,SponsoredStock,
                    allowMissingGlucoseSampler:CanAdmitWithoutGlucoseSampler(index))) return false;
                ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".admitted",true);
            }
            else if (!DoctorSupplies.TryReserve(key,primary,sampler,primary != null && SavedDose(primary) == DoseResult.NoResponse) &&
                !(CanResumeDosedReferral() && DoctorSupplies.TryReserve(key,null,sampler))) return false;
            if (family == MedicalCase.Infection) ModHelper.SetModDataBool(DoctorMod.ModId,VisitKey+".admitted",true);
            reservedEncounter = key;
            bool Current() { return generation == visitGeneration && reservedEncounter == key && doctorStore == PlayerStore.Instance; }
            DoseResult Apply(string drug,GameItem pack,BodyPart site)
            {
                if (!Current() || drug != ClinicSession.EpinephrineKey && SavedDose(drug) == DoseResult.Responded)
                    return DoseResult.Unavailable;
                if (SponsorHas(drug))
                {
                    // The sealed sponsor unit stays off the counter, including the
                    // prefilled BroadGuard. The patient's chart records its accepted use.
                    string id=drug=="redblood" ? DoctorKit.Blood : "doctor_broadguard";
                    if (drug=="broadguard" && !DoctorRack.Mounted(DoctorSupplies.Tray)) return DoseResult.Unavailable;
                    var supply=ModHelper.SpawnItem(id);
                    if (supply == null) return DoseResult.Unavailable;
                    try
                    {
                        if (supply.identifier != id || supply.unitCount < 1) return DoseResult.Unavailable;
                        RecordDose(drug,DoseResult.Responded);
                        return DoseResult.Responded;
                    }
                    finally { GraphUtils.DestroyIfUnplaced(supply,null); }
                }
                var result = DoctorSupplies.TryAdminister(key,drug,pack,site);
                if (result != DoseResult.Unavailable) RecordDose(drug,result);
                return result;
            }
            bedside.ConfigureMedicalSupplies(
                drug => Current() && (SponsorHas(drug) || DoctorSupplies.Available(key, drug)),
                drug => Current() ? SponsorHas(drug) ? (drug == "redblood" ? 100 : 99) : DoctorSupplies.PreviewPurity(key, drug) : -1,
                drug => Apply(drug,null,BodyPart.None),
                drug => Current() ? DoctorSupplies.FailedDoseChance(key,drug) : 0);
            bedside.ConfigureMedicineLots(
                drug => Current() && !SponsorHas(drug) ? DoctorSupplies.DoseLots(key,drug) : null, Apply);
            bedside.ConfigureExtraMedicines(
                drug => Current() ? DoctorSupplies.ExtraDoseLots(key,drug) : null,
                (drug,pack) => Current() ? DoctorSupplies.TryAdministerExtra(key,drug,pack) : DoseResult.Unavailable);
            return true;
        }
    }
}
