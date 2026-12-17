using System;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;

namespace ProbablyStolenDoctor.Host
{
    // Chart flags use the host's current-run mod data and commit with the native overnight save.
    internal sealed class DoctorSentinel
    {
        internal const string Module = "doctor_immune_regulator", Core = "doctor_surgery_core", Lab = "doctor_bedside_lab";
        internal const string NightBook = "s17_night_log";
        internal const int Hire = 160;
        private int quoteDay = -1, dailyQuote;
        private readonly PlayerStore store;
        private readonly int slot;
        private readonly string run;
        private bool settling;
        internal SentinelProcedure Procedure { get; private set; }
        internal ChartFilings Filings { get; } = new ChartFilings();
        internal string Notice { get; private set; }
        internal DoctorSentinel(PlayerStore store) { this.store = store; slot = store.saveSlotId; run = store.runID; }
        internal bool Current { get { return store == DoctorRack.ActiveStore && store.saveSlotId == slot && store.runID == run; } }
        internal static int Get(string key) { return ModHelper.GetModDataInt(DoctorMod.ModId,"sentinel." + key,0); }
        private static void Set(string key,int value) { ModHelper.SetModDataInt(DoctorMod.ModId,"sentinel." + key,value); }
        internal static int Day { get { return StoreStation.Instance.dayCounter; } }
        internal static string Key(SentinelPatient patient) { return patient == SentinelPatient.Shopkeeper ? "player." : "mara."; }
        internal bool Archive { get { return Current && DoctorRack.Tier == 4 && ModHelper.GetModDataBool(DoctorMod.ModId,DoctorMerchant.ResearchFiled,false); } }
        internal bool Running { get { return Procedure != null && Procedure.Running; } }
        internal const string MaraId = DoctorMod.ModId + ".s17.mara";
        internal bool Busy(SentinelPatient p)
        {
            var client = store.currentClientInstance?.GetClientBlueprint();
            return client != null && (p != SentinelPatient.Mara || client.identifier != MaraId);
        }
        internal bool Trained { get { return Get("practice") > 0; } }
        internal bool Affected(SentinelPatient patient)
        {
            if (!Current || patient == SentinelPatient.Practice || Get(Key(patient)+"cured") > 0) return false;
            return patient == SentinelPatient.Shopkeeper ? SentinelNative.Active : Get("mara.appointment") > 0;
        }
        internal const string TwoChartsThought = "One sterile kit. Two charts. Whose do I open first?";
        internal const string CuredChartThought = "Same name on the patient line and the doctor line.";
        internal const string CureMorningThought = "Slept straight through. First time.";

        internal bool TakeTwoChartsThought()
        {
            if (!Archive || !Affected(SentinelPatient.Shopkeeper) || !Affected(SentinelPatient.Mara) ||
                Get("player.two-charts-thought") > 0) return false;
            int kits = 0;
            foreach (var item in DoctorSupplies.TreatmentStock(identifier: "doctor_sterile_kit"))
                kits += item.unitCount;
            if (kits != 1) return false;
            Set("player.two-charts-thought", Day);
            return true;
        }

        internal bool TakeCuredChartThought()
        {
            if (!Current || Get("player.cured") == 0 || Get("player.cured-chart-thought") > 0) return false;
            Set("player.cured-chart-thought", Day);
            return true;
        }

        internal static bool CureMorningThoughtDue
        {
            get
            {
                int cured = Get("player.cured");
                return cured > 0 && Day == cured + 1 && Get("player.cure-morning-thought") == 0;
            }
        }
        internal static void MarkCureMorningThought() => Set("player.cure-morning-thought", Day);

        internal int DoseAge(SentinelPatient patient)
        {
            return patient == SentinelPatient.Shopkeeper ? SentinelNative.Age : Math.Max(0,Day-Get("mara.dosed"));
        }
        internal int Due(SentinelPatient patient) { return Day + 6 - DoseAge(patient); }
        internal int Damage(SentinelPatient patient)
        {
            return patient == SentinelPatient.Shopkeeper ? SentinelNative.Damage : Get("mara.damage");
        }
        internal int Fee(SentinelPatient patient)
        { return patient == SentinelPatient.Shopkeeper && !DoctorRack.Mounted("doctor_second_bed") ? Hire : 0; }
        internal bool CanWork { get { return Current && !Running && !settling; } }
        internal void Compare(bool second)
        {
            if (!CanWork || !Archive || Get("log") == 0 || Get("compared") > 0) return;
            if (Get("marked-slips")!=3) { Notice="Mark the time on both slips first."; return; }
            if (!second) { Notice = "That's only the first slip. The night log has another line."; return; }
            // R4 item 3: the right answer brings Jackson's slip through the log's issuer. A full File Box and desk
            // leave the answer open, as they leave the log, so the slip is issued once, when it has somewhere to go.
            if (!IssueJacksonSlip()) return;
            Set("compared",Day);
            Filings.Add(ChartFilingKind.History);
            Notice = JacksonSlipNotice;
        }

        // R4 item 3 (D-014 to D-017): Jackson's first contact. The empty bed carries his account once, in the
        // doctor's words, for a player who never opens the paper.
        internal const string JacksonBook = "jackson_slip";
        internal const string JacksonSlipNotice = "Both traces filed. Jackson has sent a slip and set up a practice bed.";
        internal const string JacksonThought =
            "Jackson signed at 02:25. Only the first slip went downstairs, so his regulator was shelved. She walked off that ward on her own. Nobody ever told Silva.";
        private bool IssueJacksonSlip()
        {
            if (Get("jackson-slip") > 0) return true;
            if (!DoctorGuide.TryIssuePaper(store,JacksonBook)) { Notice = "Make room in the File Box or on the desk."; return false; }
            Set("jackson-slip",Day);
            Set("jackson-thought",1);
            return true;
        }
        // A save that compared the two entries before 1.0.47 never reached the issuer, because Compare returns once
        // the flag is set. Its slip arrives once, the next time the Ward archive tab opens.
        internal void CatchUpJacksonSlip()
        {
            if (!CanWork || !Archive || Get("compared") == 0 || Get("jackson-slip") > 0) return;
            if (IssueJacksonSlip()) Notice = JacksonSlipNotice;
        }
        // Taken once at the empty bed after the slip has arrived.
        internal static bool TakeJacksonThought()
        {
            if (Get("jackson-thought") != 1) return false;
            Set("jackson-thought",2);
            return true;
        }

        // R4 item 4: after the right answer the doctor writes one of two true lines under Silva's question. The
        // choice is saved once with the run, stays on the tab and is printed on the back of his note. The note
        // was addressed to the doctor on duty; that address is the signature.
        internal static readonly string[] NoteWordings =
        {
            "02:25. The second pressure held. Someone waited for it. — doctor on duty, day {0}",
            "She came through that night, Doc. Someone stayed with her. — doctor on duty, day {0}",
        };
        internal static int NoteWording => Get("note-line");
        internal bool CanWriteOnNote => CanWork && Archive && Get("compared") > 0 && NoteWording == 0;
        internal void WriteOnNote(int wording)
        {
            if (!CanWriteOnNote || wording < 1 || wording > NoteWordings.Length) return;
            Set("note-line-day",Day);
            Set("note-line",wording);
        }
        internal static string NoteWordingText(int wording, int day) =>
            string.Format(CultureInfo.InvariantCulture,Texts.T(NoteWordings[wording-1]),day);
        // The written line in the current language, or null before one is chosen.
        internal static string WrittenLine
        {
            get
            {
                int wording = NoteWording;
                return wording < 1 || wording > NoteWordings.Length ? null : NoteWordingText(wording,Math.Max(1,Get("note-line-day")));
            }
        }
        internal void MarkSlip(bool late)
        {
            if (CanWork && Archive && Get("log")>0) Set("marked-slips",Get("marked-slips") | (late ? 2 : 1));
        }
        internal void FindLog()
        {
            if (!CanWork || !Archive || Get("log") != 0) return;
            if (Get("log-due") == 0) { Set("log-due",Day+1); Notice = "The night ward will send the observation log tomorrow."; return; }
            if (Get("log-due") > Day) return;
            if (!DoctorGuide.TryIssuePaper(store,NightBook)) { Notice = "Make room in the File Box or on the desk."; return; }
            Set("log",Day);
            Filings.Add(ChartFilingKind.History);
        }
        // R5 step 2: on the log's due day Mara brings the page to the window. Her visit writes the same flag as the bed
        // button above; with the File Box and the desk full it stays pending for that button.
        internal bool DeliverLog()
        {
            if (!Current || !Archive || Get("log") != 0 || Get("log-due") == 0 || Get("log-due") > Day) return false;
            if (!DoctorGuide.TryIssuePaper(store,NightBook)) return false;
            Set("log",Day);
            Filings.Add(ChartFilingKind.History);
            return true;
        }
        // R5 step 4: after her fourth return without an operation the ward keeps her and the chart offers a new booking.
        internal bool CanDeferMara => CanWork && Get("mara.cured")==0 && Get("mara.appointment")>0 &&
            Get("mara.appointment")<=Day+1 && Get("mara.deferred")!=Day && store.currentClientInstance==null &&
            store.storeClientManager!=null && !System.Linq.Enumerable.Any(store.storeClientManager.clientStack,c=>c?.identifier==MaraId);
        internal void DeferMara()
        {
            // Keep her maintenance clock, bill and booked fee. No dose or refund.
            if (!CanDeferMara) return;
            Set("mara.appointment",Math.Max(Day,Get("mara.appointment"))+1);
            Set("mara.deferred",Day);
        }
        internal static void EndBooking() => Set("mara.appointment",0);
        // R5 step 6: her own preference decides the strip. It is assigned when her follow-up is first scheduled, at the
        // cure (or, on a save cured before 1.0.47, the first time it is read), and kept.
        internal static bool MaraSharesStrip
        {
            get
            {
                if (Get("mara.strip-preference") == 0) AssignStripPreference(DoctorRack.ActiveStore?.runID ?? "");
                return Get("mara.strip-preference") == 1;
            }
        }
        private static void AssignStripPreference(string runId) =>
            Set("mara.strip-preference",(ClinicSession.ReferralSeed(Math.Max(2,Get("mara.cured")),runId+"/mara-strip") & 1) == 0 ? 1 : 2);
        internal void Claim()
        {
            if (!CanWork || !Archive || !Trained || Get("award") != 0) return;
            if (DoctorKit.Give(store,Module)) { Set("award",Day); Notice = "Jackson sent the module. His slip has one line: “Where he'd have looked for it.” Fit it beside the surgery core."; }
            else Notice = "Make room in the shop for the module.";
        }
        internal void Book()
        {
            if (!CanWork || !Trained || Get("mara.appointment") != 0 || Get("mara.cured") != 0) return;
            string issue = MaraBookingReadiness(out bool doseAllowsBooking);
            if (issue != null && !doseAllowsBooking) { Notice = issue; return; }
            Set("mara.budget",WardBudget);
            ClinicInvoice.RecordServiceBase("sentinel.mara",DoctorRack.Tier,ClinicInvoice.SpecialistCaseAllowance);
            Set("mara.dosed",Day); Set("mara.appointment",Day+1);
            Notice = "Mara will return tomorrow. Her ward gave a verified dose today.";
        }
        internal string MaraBookingReadiness(out bool doseAllowsBooking)
        {
            string issue = KitIssue(SentinelPatient.Mara);
            // The ward supplies Mara's dose before transfer. Verified shop stock can let her visit before surgery is ready.
            doseAllowsBooking = issue != null && SentinelNative.Unit(true) != null;
            return issue;
        }
        internal int WardBudget
        {
            get
            {
                int saved=Get("mara.budget");
                return saved>0 ? saved : ClinicInvoice.Budget(ClinicSession.ReferralSeed(Day,store.runID),4);
            }
        }
        internal int WardServiceFee => ClinicInvoice.ServiceFee(200,"Night ward",Get("mara.appointment") == 0 ?
            ClinicInvoice.ServiceBase(DoctorRack.Tier,ClinicInvoice.SpecialistCaseAllowance) :
            ClinicInvoice.SavedServiceBase("sentinel.mara"));
        private void WardExpense(int credits)
        {
            Set("mara.expense",(int)Math.Min(1000000L,(long)Get("mara.expense")+credits));
        }
        internal void Followup(bool share)
        {
            if (!CanWork || Get("mara.cured") == 0 || Day <= Get("mara.cured") || Get("mara.followup") > 0) return;
            if (share)
                ModHelper.SetModData(DoctorMod.ModId,"sentinel.jackson.strip",ClinicSession.EncodeStrip(MorningRecording(Day)));
            Set("mara.permission",share ? 1 : 2);
            Set("mara.reply-pending",1);
            Set("mara.followup",Day);
            Filings.Add(share ? ChartFilingKind.Ecg : ChartFilingKind.History);
            Notice = share ? "You can show Jackson the strip. Leave my name off it, please." :
                "I'd like to take my strip home. Thanks for asking.";
        }

        private const int PriorMorningSamples = CareStrip.RhythmSeconds * ClinicSession.WaveformSampleRate;
        private static double[] MorningRecording(int day)
        {
            var recording=ClinicSession.CreateRecoveryMonitor();
            recording.Advance(8 + day % 5);
            return recording.FillPrintRhythm();
        }

        internal static string SharedMorningPaper => Get("mara.permission")==1 && Get("mara.followup")>0 &&
            Get("mara.cured")>0 ? ModHelper.GetModData(DoctorMod.ModId,"sentinel.jackson.strip","") : "";

        internal static double[] SharedMorningStrip() => SharedMorningStrip(out _);

        internal static double[] SharedMorningStrip(out int sampleRate)
        {
            string paper = SharedMorningPaper;
            var samples = ClinicSession.ReadStrip(paper,CareStrip.PrintRhythmSamples) ??
                ClinicSession.ReadStrip(paper,PriorMorningSamples);
            // Consent-only checkpoints have no recorded waveform.
            if (!CareStrip.ContainsSignal(samples))
            {
                sampleRate = 0;
                return null;
            }
            sampleRate = samples.Length / CareStrip.RhythmSeconds;
            return samples;
        }
        internal static void CloseDay(int day)
        {
            if (Get("mara.appointment")==0 || Get("mara.cured")>0 || Get("mara.night")>=day) return;
            int age=day+1-Get("mara.dosed");
            int damage=Get("mara.damage")+(age>=14 ? 3 : age>=10 ? 2 : age>=7 ? 1 : 0);
            Set("mara.damage",damage); Set("mara.night",day);
            // An unadmitted patient remains under the ward's care. They take over
            // before critical harm and arrange a fresh, stabilized return visit.
            if (damage >= 15 && age >= 7) { Set("mara.rebooked",day+1); Set("mara.dosed",day+1); Set("mara.appointment",day+2); }
        }
        internal int Delivery(SentinelPatient patient)
        {
            int existing = Get(Key(patient)+"order");
            return existing > 0 ? existing : Math.Max(Day, Math.Min(Day+1, Due(patient)));
        }
        internal int Price(SentinelPatient patient)
        {
            if (Get(Key(patient)+"order")>0) return Get(Key(patient)+"quote");
            if (quoteDay!=Day) { dailyQuote=SentinelNative.Quote(); quoteDay=Day; }
            return dailyQuote;
        }
        internal bool CanOrder(SentinelPatient patient)
        {
            int filled = Get(Key(patient)+"filled");
            return CanWork && Affected(patient) && (filled == 0 || Day-filled >= 6);
        }
        internal void Order(SentinelPatient patient)
        {
            if (!CanOrder(patient)) return;
            string key = Key(patient);
            int price = Price(patient);
            if (price < 0) return;
            int delivery = Delivery(patient);
            if (Get(key+"order") == 0) { Set(key+"quote",price); Set(key+"order",delivery); }
            if (Day < delivery) { Notice = "Reserved. Pay the quoted price when you collect it."; return; }
            if (DoctorRack.Balance < price) { Notice = "Insufficient Credits for the quoted injector."; return; }
            settling = true;
            try
            {
                if (!SentinelNative.Deliver()) { Notice = "Make room in shop stock to collect the injector."; return; }
                ModHelper.AddCredit(-price,false);
                Set(key+"filled",Day); Set(key+"order",0);
                Notice = "Verified Immunivax delivered to shop stock.";
            }
            finally { settling = false; }
        }
        internal void Dose(SentinelPatient patient)
        {
            if (!CanWork || !Affected(patient) || DoseAge(patient) < 1) return;
            var item = SentinelNative.Unit(true);
            int cost = patient == SentinelPatient.Mara && item != null ? SentinelNative.ReplacementPrice(item) : 0;
            if (item == null || !SentinelNative.ApplyDose(item,patient==SentinelPatient.Shopkeeper)) { Notice = "A genuine, usable Immunivax is required."; return; }
            Set(Key(patient)+"dosed",Day);
            Filings.Add(ChartFilingKind.Treatment);
            if (patient==SentinelPatient.Mara) WardExpense(cost);
            Notice = patient==SentinelPatient.Mara ? "Mara: My hands feel steadier. They were like this after the last dose, too." :
                "Verified dose given. The next maintenance date has been updated.";
        }
        internal bool CanUseWardBridge => CanWork && Affected(SentinelPatient.Mara) &&
            !Busy(SentinelPatient.Mara) && store.currentClientInstance?.GetClientBlueprint()?.identifier == MaraId &&
            Day >= Get("mara.appointment") && Get("mara.bridge-ward") == 0 && DoseAge(SentinelPatient.Mara) >= 1;

        internal void UseWardBridge()
        {
            if (!CanUseWardBridge) return;
            settling=true;
            try
            {
                if (!SentinelNative.ApplyWardDose()) { Notice = "A genuine, usable Immunivax is required."; return; }
                Set("mara.bridge-ward",Day);
                Set("mara.dosed",Day);
                Filings.Add(ChartFilingKind.Treatment);
                Notice = "Mara: My hands feel steadier. They were like this after the last dose, too.";
            }
            finally { settling=false; }
        }
        private bool Charged(string device, double units)
        { return device != null && DoctorPower.SupplyIssue(store,device,units) == null; }
        private static int MonitorUnits => CriticalDevice.HasCell(Lab) ? 2 : 3;
        internal string[] SurgeryChecklist(SentinelPatient patient,out int shopCost)
        {
            // Match the spend order and shared hub balance used at the actual point of purchase.
            int fee = Fee(patient);
            int cash = Math.Max(0,DoctorRack.Balance - fee);
            var power = new DoctorPower.Reservation(store,cash);
            string State(string id,int draw=0)
            {
                if (id == null || !DoctorRack.Mounted(id))
                    return id != null && DoctorSupplies.OwnsShopItem(id) ? "Fit" : "Missing";
                return draw > 0 && !power.TryAdd(id,draw) ? "Power short" : "Ready";
            }
            string core = State(Core,4);
            string monitor = State(DoctorRack.MonitorId,MonitorUnits);
            if (DoctorRack.MonitorId == null && (DoctorSupplies.OwnsShopItem(DoctorKit.Monitor4) ||
                DoctorSupplies.OwnsShopItem(DoctorKit.Monitor3) || DoctorSupplies.OwnsShopItem(DoctorKit.Monitor))) monitor="Fit";
            string lab = State(Lab,CriticalDevice.HasCell(Lab) ? 1 : 0);
            var kit = SentinelNative.Unit(false);
            int excess = patient == SentinelPatient.Mara ?
                Math.Max(0,Get("mara.expense") + (kit == null ? 0 : SentinelNative.ReplacementPrice(kit)) + WardServiceFee - WardBudget) : 0;
            shopCost = core=="Power short" || lab=="Power short" || monitor=="Power short" || kit == null ||
                core!="Ready" || lab!="Ready" || monitor!="Ready" ? -1 : fee + cash - power.Credits + excess;
            return new[] {core,State(Module),lab,monitor,State(DoctorKit.Probe),State(DoctorKit.Cuff),State(DoctorKit.BagMask),
                kit != null ? "Ready" : DoctorSupplies.OwnsShopItem("doctor_sterile_kit") ? "Locked" : "Missing"};
        }
        private string KitIssue(SentinelPatient patient)
        {
            if (!DoctorRack.Mounted(Core))
                return DoctorSupplies.OwnsShopItem(Core) ? "Fit your Automatic surgery core to the bedside rack." :
                    "The medical supplier sometimes brings an Automatic surgery core. Fit one to the bedside rack.";
            if (!Charged(Core,4)) return "The Automatic surgery core needs four units of power.";
            if (!DoctorRack.Mounted(Module)) return "Fit the Immune Regulation Module in the bedside rack.";
            if (!DoctorRack.Mounted(Lab)) return "Fit the bedside laboratory.";
            if (CriticalDevice.HasCell(Lab) && !Charged(Lab,1)) return "Fit a charged lab cell.";
            if (!Charged(DoctorRack.MonitorId,MonitorUnits) || !DoctorRack.Mounted(DoctorKit.Cuff) || !DoctorRack.Mounted(DoctorKit.Probe) || !DoctorRack.Mounted(DoctorKit.BagMask))
                return "Fit a powered monitor, probe, cuff and bag-mask.";
            if (SentinelNative.Unit(false) == null) return "Place one unlocked sterile kit in shop stock.";
            int credits = DoctorRack.Balance - Fee(patient);
            if (credits < 0) return "Reserve 160 Credits for the bedside assistant.";
            bool separateLab = CriticalDevice.HasCell(Lab);
            var power = new DoctorPower.Reservation(store,credits);
            return power.TryAdd(Core,4) && power.TryAdd(DoctorRack.MonitorId,MonitorUnits) &&
                (!separateLab || power.TryAdd(Lab,1)) ? null :
                (DoctorPower.ReadSupply(store,DoctorKit.PowerHub).Issue(1) == null ?
                    "Reserve enough rack power and Credits for the procedure." :
                    "Reserve Credits for the current converters and assistant before starting.");
        }
        internal string Issue(SentinelPatient patient)
        {
            if (!Current || Busy(patient)) return "Finish the current counter visit first.";
            if (!Archive || Get("compared") == 0) return "Compare Silva’s two observations first.";
            if (patient == SentinelPatient.Practice) return null;
            if (!Trained) return "Complete Jackson’s practice first.";
            if (!Affected(patient)) return "No active Sentinel diagnosis on this chart.";
            if (patient == SentinelPatient.Shopkeeper && !SentinelNative.Supported) return "Maintenance is available. This game build awaits a native cure checkpoint test.";
            if (patient == SentinelPatient.Mara && Day < Get("mara.appointment")) return "The patient is due tomorrow.";
            return KitIssue(patient);
        }
        internal bool Start(SentinelPatient patient)
        {
            if (!CanWork || Issue(patient) != null) return false;
            settling = true;
            try
            {
                if (patient != SentinelPatient.Practice)
                {
                    var kit = SentinelNative.Unit(false);
                    int fee = Fee(patient);
                    int cost = patient == SentinelPatient.Mara && kit != null ? SentinelNative.ReplacementPrice(kit) : 0;
                    if (kit == null || !DoctorPower.TrySpendEnergy(store,Core,4) ||
                        !DoctorPower.TrySpendEnergy(store,DoctorRack.MonitorId,MonitorUnits) ||
                        (CriticalDevice.HasCell(Lab) && !DoctorPower.TrySpendEnergy(store,Lab,1))) return false;
                    SentinelNative.Spend(kit);
                    if (fee > 0) ModHelper.AddCredit(-fee,false);
                    if (patient == SentinelPatient.Mara) WardExpense(cost);
                    Set(Key(patient)+"fee",fee); Set(Key(patient)+"attempt",Day);
                }
                int run=Get("practice-attempt");
                var fault=(patient==SentinelPatient.Practice ? run : ClinicSession.ReferralSeed(Day,store.runID)) % 2 == 0 ?
                    RecoveryFault.LooseProbe : RecoveryFault.BreathingHandoff;
                Procedure = new SentinelProcedure(patient,fault);
                if (patient==SentinelPatient.Practice) Set("practice-attempt",run+1);
                Notice = null;
                return true;
            }
            finally { settling = false; }
        }
        internal void Advance(float seconds)
        {
            if (!Running) return;
            if (!Current || Busy(Procedure.Patient)) { Abort(); return; }
            Procedure.Advance(seconds);
        }
        internal void Confirm(SentinelPhase phase)
        {
            if (!Current || settling || !Running || Busy(Procedure.Patient) || Procedure.Phase != phase || !Procedure.CanConfirm) return;
            if (phase != SentinelPhase.Sign) { Procedure.Confirm(phase); return; }
            settling = true;
            try
            {
                SentinelPatient p = Procedure.Patient;
                if (p == SentinelPatient.Shopkeeper && (!Affected(p) || !SentinelNative.Cure())) { Abort(); return; }
                if (p == SentinelPatient.Practice) Set("practice",Day);
                else
                {
                    Set(Key(p)+"history",Damage(p)); Set(Key(p)+"cured",Day); Set(Key(p)+"order",0);
                    if (p==SentinelPatient.Mara)
                    {
                        int payment=ClinicInvoice.Pay(WardServiceFee,Get("mara.expense"),WardBudget);
                        Set("mara.paid",payment);
                        ModHelper.AddCredit(payment,false);
                        DoctorRack.RecordHandover();
                        if (Get("mara.strip-preference") == 0) AssignStripPreference(run);
                    }
                }
                if (Procedure.Confirm(phase)) Filings.Add(ChartFilingKind.Handover);
            }
            finally { settling = false; }
        }
        internal void Abort()
        {
            if (!Running) return;
            bool practice = Procedure.Patient == SentinelPatient.Practice;
            if (Current && !practice) Set(Key(Procedure.Patient)+"aborted",Day);
            Procedure.Abort();
            Notice = practice ? "Practice ended. You can start a fresh run anytime." :
                "Maintenance required. Continue the dose schedule and rebook the bed.";
        }
    }
}
