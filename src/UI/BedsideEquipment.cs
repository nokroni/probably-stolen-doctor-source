using System;
using System.Globalization;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private bool _shopContext, _automaticCuff;
        public Action OpenInventory { get; set; }
        internal Func<string> IntakeHint { get; set; }
        internal Func<DoctorCalendarPrep.Forecast> CalendarPrepNotice { get; set; }
        public Action<int> DispatchCommand { get; set; }
        public Func<bool> OverflowAvailable { get; set; }
        internal Func<PlayerStore,int,int,bool> BookSponsor { get; set; }
        internal Func<int,string> SponsorIssue { get; set; }
        internal Func<int> BookedSponsor { get; set; }
        public Func<bool> ToggleOverflow { get; set; }
        internal Func<int,bool> DispatchBooked { get; set; }
        internal Func<int,bool> DispatchBookingAvailable { get; set; }
        internal Func<int,string> DispatchReadiness { get; set; }
        internal Func<int,string> BookingOrigin { get; set; }
        internal Func<int,string> ReferralOrigin { get; set; }
        private readonly bool[] _fitted = new bool[DoctorRack.Instruments.Length];
        private bool _dispatchOpen, _showReferralUnlock;
        private int _dispatchPage;
        private string _referralNetworkHint;
        private readonly System.Collections.Generic.List<(string source,string text,string detail,string action,bool booked,Action take)> _offers = new();
        private const string AreaTransferDescription =
            "Nearby clinics and crews send patients. Fit gear for every area to book. Cases you haven't seen come first.";
        private const string WardTransferDescription =
            "When the station ward is full, it sends a patient here and pays for care and supplies up to its limit.";

        private void DrawDispatch()
        {
            if (DispatchCommand==null || DoctorRack.Tier<1) return;
            if (Control(new Rect(264,10,221,39),Texts.T("Receive referrals"),true,tone:ControlTone.Handover))
            {
                _pairDay=0;
                _dispatchPage=0;
                ReadReferralPanel();
                _showReferralUnlock=InteractiveWard && _offers.Count==0;
                _dispatchOpen=!_showReferralUnlock;
            }
            string shift=_schedule;
            if (!string.IsNullOrEmpty(shift)) DrawStatusPlate(new Rect(491,10,223,39),shift);
        }
        private string _schedule;
        internal Func<int> FollowupDate { get; set; }
        internal Func<string> AreaInvoice { get; set; }
        internal Func<string> ShiftSummary { get; set; }
        private void ReadReferralPanel()
        {
            _offers.Clear();
            int day=StoreStation.Instance?.dayCounter ?? 0;
            var store=DoctorRack.ActiveStore;
            if (store==null) return;
            string due=Format("From day {0}",day+1);
            string Held(int when) => Format("Booked · day {0}",when);
            void Add(string source,string description,string detail,string action,bool booked,Action take)
            {
                var entry=(Texts.T(source),description,detail,Texts.T(action),booked,take);
                int rank=booked ? 0 : take!=null ? 1 : 2;
                int pos=_offers.FindIndex(x=>(x.booked ? 0 : x.take!=null ? 1 : 2)>rank);
                if (pos<0) _offers.Add(entry); else _offers.Insert(pos,entry);
            }
            if (DoctorRack.Tier==4)
            {
                foreach (int channel in new[]{DoctorHost.AreaOrder,DoctorHost.OverflowOrder})
                {
                    bool ward=channel==DoctorHost.OverflowOrder;
                    bool booked=DispatchBooked?.Invoke(channel)==true;
                    string detail=DispatchReadiness?.Invoke(channel);
                    if (ward && !booked && OverflowAvailable?.Invoke()==false)
                        detail=_referralNetworkHint ?? Texts.T("Unlock Ward overflow referrals through Wild’s network.");
                    string action=ward ? (booked ? "Cancel ward booking" : "Book ward transfer") :
                        (booked ? "Cancel area booking" : "Book area transfer");
                    string bill=ward ? Format("{0} · limit {1}",Texts.T(ClinicInvoice.OverflowPayer),550) : AreaInvoice?.Invoke();
                    if (!string.IsNullOrEmpty(bill)) detail=bill+" · "+detail;
                    Add(ward ? "Ward transfers" : "Area transfers",Texts.T(ward ? WardTransferDescription : AreaTransferDescription),
                        (booked ? "" : due+" · ")+(detail ?? ""),action,booked,
                        DispatchBookingAvailable?.Invoke(channel)==true ? () => {
                            if (ward) ToggleOverflow?.Invoke(); else DispatchCommand?.Invoke(channel);
                        } : null);
                }
            }
            _schedule=ShiftSummary?.Invoke();
            foreach (var category in new[]{"scar","freight"})
                if (DoctorHost.ShiftNote(category,day) is string line && line.Length>0)
                    Add("Follow-up",Texts.T("News from the last shift"),Texts.T(line),"Message received",true,null);
            if (DoctorNightDesk.OtherPatient(day) is string news)
                Add("Mutual aid",Texts.T("One bed · word from the crew"),Texts.T(news),"Message received",true,null);
            string shortage=DoctorNightDesk.BookingNeeds(day);
            foreach (var item in shortage.Split(new[]{" / "},StringSplitOptions.RemoveEmptyEntries))
                Add("Referrals",Texts.T("Set aside stock for booked patients"),item,"Stock needed",true,null);
            bool blocked=DoctorNightDesk.BookedCommunityReferral(day)!=0;
            bool taken=false;
            foreach (var row in DoctorHost.ReturnQueue())
            {
                int seed=DoctorHost.ReturnSeed(row.kind,1);
                string need=DoctorRack.Tier<3 && row.kind==0 ? "Grade III license required." : DoctorRack.ReferralIssue(seed,DoctorRack.Tier);
                string name=row.kind==0 ? "Back after a shift · discuss recovery and the cost of Synaprest." :
                    row.kind==1 ? "Private follow-up after a quiet purchase" : "Oxymore purchase · return visit";
                string status=need;
                if (string.IsNullOrEmpty(status))
                {
                    bool wait=row.date<=day && (taken || (blocked && DoctorHost.ReturnDelays(row.kind)<2));
                    status=wait ? "Regular slot taken. Your booking carries over." :
                        row.date<day ? "Overdue · first available regular slot" : "Next free regular slot. No injection required.";
                    if (row.date<=day) taken=true;
                }
                Add("Follow-up",Texts.T(name),Held(row.date)+" · "+Texts.T(status),"Booked",true,null);
            }
            int sentinel=DoctorSentinel.Get("mara.appointment");
            if (sentinel>0 && DoctorSentinel.Get("mara.cured")==0)
            {
                var chart=_sentinel!=null && _sentinel.Current ? _sentinel : new DoctorSentinel(store);
                string[] states=chart.SurgeryChecklist(SentinelPatient.Mara,out int cost);
                string[] names={"Core","Regulator","Lab","Monitor","Probe","Cuff","Bag-mask","Sterile kit"};
                int first=Array.FindIndex(states,s=>s!="Ready");
                string status=first<0 ? Format("Ready · shop cost {0}",cost) : Texts.T(names[first])+" · "+Texts.T(states[first]);
                bool defer=chart.CanDeferMara;
                Add("Follow-up",Texts.T("Sentinel · planned surgery"),Held(sentinel)+" · "+status,
                    defer ? "Delay a day" : "Booked",true,defer ? () => chart.DeferMara() : null);
            }
            int held=DoctorNightDesk.CommunityHeld;
            void Local(int seed,string text,bool repeat)
            {
                if (seed==0) return;
                bool booked=held==seed;
                bool can=DoctorNightDesk.LocalEligible(seed,repeat);
                string info=(booked ? Held(DoctorNightDesk.CommunityDue) : due)+" · "+
                    Format("{0} · limit {1}",Texts.T(ClinicInvoice.Payer(seed,DoctorRack.Tier)),ClinicInvoice.Budget(seed,DoctorRack.Tier));
                string issue=DoctorRack.ReferralIssue(seed,DoctorRack.Tier);
                if (!string.IsNullOrEmpty(issue)) info+=" · "+Texts.T(issue);
                Add(repeat ? "Follow-up" : "Referrals",Texts.T(text),info,booked ? "Booked" : "Accept visit",booked,
                    can ? () => DoctorNightDesk.BookLocal(store,day,seed,repeat) : null);
            }
            if (held!=0) Local(held,ClinicSession.ReferralHistory(held,DoctorRack.Tier),DoctorNightDesk.CommunityRecheckPortrait(held).Length>0);
            else
            {
                Local(DoctorNightDesk.CheckIn,"Confirm tomorrow’s follow-up",true);
                if (DoctorNightDesk.Has(DoctorNightDesk.Community))
                {
                    Local(DoctorNightDesk.LocalSeed(store,day,0),"Dock clinic · a worker hurt lifting freight",false);
                    Local(DoctorNightDesk.LocalSeed(store,day,1),"Canteen nurse · a worker with stomach pain",false);
                    Local(DoctorNightDesk.LocalSeed(store,day,2),"Relief desk · a private wound check",false);
                }
            }
            int sponsor=BookedSponsor?.Invoke() ?? 0;
            if (sponsor!=0)
                Add("Mutual aid",BookingOrigin?.Invoke(DoctorHost.OverflowOrder),DispatchReadiness?.Invoke(DoctorHost.OverflowOrder),"Booked",true,null);
            else if (DoctorRack.Tier==4 && DoctorNightDesk.Has(DoctorNightDesk.MutualAid) && BookSponsor!=null)
            {
                if (DoctorNightDesk.PairAvailable(store,day))
                    Add("Mutual aid",Texts.T("One bed · two casualties at the gate"),
                        Texts.T("Take one tomorrow. Medbay takes the other. Fund limit 550."), "Hear the call",false,
                        ()=>OpenPair(store,day));
                foreach (int option in new[]{DoctorNightDesk.SponsoredChestPainOption,CriticalCatalog.FallenSupportRod,CriticalCatalog.RedTag})
                {
                    int seed=DoctorNightDesk.SponsoredOfferSeed(store,day,option);
                    string issue=DoctorHost.OrderedDispatch!=0 ? Texts.T("There’s already a dispatch booking for your clinic.") :
                        !DoctorNightDesk.SponsoredSlotOpen ? Texts.T("Relief fund cooling down") : SponsorIssue?.Invoke(seed);
                    string label=option<0 ? "Chest pain referral" : option==CriticalCatalog.RedTag ?
                        "Red Tag referral · one prefilled BroadGuard (99%)" : "Freight rescue · one Blood Bag";
                    Add("Mutual aid",Texts.T(label),due+" · "+Texts.T("Relief fund · limit 550")+
                        (issue==null ? "" : " · "+issue),"Accept visit",false,
                        issue==null && seed!=0 ? () => { if (seed==DoctorNightDesk.SponsoredOfferSeed(store,day,option)) BookSponsor(store,day,option); } : null);
                }
            }
        }
        private int _pairDay;
        private readonly string[] _pairIssues=new string[2];
        private void OpenPair(PlayerStore store,int day)
        {
            if (!DoctorNightDesk.PairAvailable(store,day)) return;
            _pairDay=day;
            for (int i=0;i<2;i++)
                _pairIssues[i]=SponsorIssue?.Invoke(DoctorNightDesk.SponsoredOfferSeed(store,day,i==0 ? DoctorNightDesk.PairA : DoctorNightDesk.PairB));
        }
        private void DrawPairCall()
        {
            int day=_pairDay;
            var store=DoctorRack.ActiveStore;
            if (store==null || day!=StoreStation.Instance.dayCounter || DoctorHost.OrderedDispatch!=0) { _pairDay=0; ReadReferralPanel(); return; }
            ReadableLabel(new Rect(42,28,920,60),Texts.T("One bed · two casualties at the gate"),_title);
            DrawStatusPlate(new Rect(40,108,1200,58),Texts.T("Shots at the gate. Smoke in the corridor. Ask one question and choose who stays."));
            int asked=DoctorNightDesk.PairAsked(day);
            for (int i=0;i<2;i++)
            {
                int option=i==0 ? DoctorNightDesk.PairA : DoctorNightDesk.PairB;
                bool wound=DoctorNightDesk.PairWound(store,day,option);
                string issue=_pairIssues[i];
                float y=194+168*i;
                Frame(new Rect(40,y,1200,154));
                DrawStatusPlate(new Rect(55,y+9,880,43),Texts.T(wound ?
                    "I can walk. Can someone check my sleeve? It feels wet." : "He said he was fine. Now he barely answers me."));
                DrawStatusPlate(new Rect(55,y+54,880,43),asked==option ?
                    Texts.T(wound ? "Blood on both legs too. The crew has dressings." :
                    "He breathed in smoke. The ambulance can support his breathing.") : Texts.T(asked==0 ? "One question for both patients." : "No further report."));
                DrawStatusPlate(new Rect(55,y+99,880,43),issue ?? Texts.T("Gear and supplies are ready."));
                if (Control(new Rect(965,y+15,253,53),Texts.T("Ask for details"),asked==0))
                    DoctorNightDesk.AskPair(store,day,option);
                if (Control(new Rect(965,y+82,253,55),Texts.T(i==0 ? "Take patient A" : "Take patient B"),
                        issue==null,tone:ControlTone.Handover) && BookSponsor(store,day,option))
                { _pairDay=0; ReadReferralPanel(); return; }
            }
            DrawStatusPlate(new Rect(42,544,1198,55),Texts.T("Take one tomorrow. Medbay takes the other. Fund limit 550."));
            if (Control(new Rect(42,632,300,55),Texts.T("Back"),true)) _pairDay=0;
            if (Control(new Rect(727,632,513,55),Texts.T("Send both to Medbay · no penalty"),true) &&
                DoctorNightDesk.DeclinePair(store,day)) { _pairDay=0; ReadReferralPanel(); }
        }
        private void DrawReferralBoard()
        {
            Frame(new Rect(12,6,1256,729));
            if (_pairDay>0) { DrawPairCall(); return; }
            ReadableLabel(new Rect(36,17,393,41),Texts.T("Receive referrals"),_title);
            if (Control(new Rect(1050,16,185,44),Texts.T("Close"),true)) { _dispatchOpen=false; return; }
            int last=Math.Max(0,(_offers.Count-1)/5);
            _dispatchPage=Math.Min(_dispatchPage,last);
            if (_offers.Count==0) DrawStatusPlate(new Rect(40,135,1160,80),Texts.T("No referrals yet. Unlock clinic contacts through Wild."));
            for (int i=0;i<5 && _dispatchPage*5+i<_offers.Count;i++)
            {
                var row=_offers[_dispatchPage*5+i];
                float y=73+109*i;
                Frame(new Rect(35,y,1200,105));
                ReadableLabel(new Rect(48,y+8,179,86),row.source,row.booked ? _warning : _label,fit:true);
                DrawStatusPlate(new Rect(230,y+5,726,47),row.text ?? "");
                DrawStatusPlate(new Rect(230,y+54,726,46),row.detail ?? "");
                if (Control(new Rect(968,y+22,254,60),row.action,row.take!=null,tone:ControlTone.Handover))
                {
                    row.take?.Invoke(); ReadReferralPanel(); _dispatchPage=0; return;
                }
            }
            if (!string.IsNullOrEmpty(_vacantBedHint)) DrawStatusPlate(new Rect(37,630,790,76),Texts.T(_vacantBedHint));
            if (DoctorRack.Tier>=2) DrawStatusPlate(new Rect(440,15,592,45),Texts.T(DoctorRack.Tier==2 ?
                "Optional practice · main menu · observation and recheck" : DoctorRack.Tier==3 ?
                "Optional practice · main menu · blood selection" : "Optional practice · main menu · B1–B4 rebleeding"));
            if (last>0)
            {
                if (Control(new Rect(843,644,102,47),"‹",_dispatchPage>0)) _dispatchPage--;
                ReadableLabel(new Rect(979,645,106,45),(_dispatchPage+1)+" / "+(last+1),_label);
                if (Control(new Rect(1120,644,102,47),"›",_dispatchPage<last)) _dispatchPage++;
            }
        }

        private void DrawReferralReadiness()
        {
            if (!_shopContext) return;
            string line = _showReferralUnlock ? Texts.T("No referrals yet. Unlock clinic contacts through Wild.") :
                DoctorRack.Tier>=2 ? _referralNetworkHint : null;
            if (string.IsNullOrEmpty(line)) return;
            bool archive = InteractiveWard && (DoctorHost.SilvaArchiveLessonAvailable(2) || DoctorHost.SilvaArchiveLessonAvailable(3));
            DrawStatusPlate(!InteractiveWard ? new Rect(39,244,348,96) :
                archive ? new Rect(20,277,400,43) : new Rect(20,235,400,80),line);
        }
        private static readonly int ThermometerSlot = Array.FindIndex(DoctorRack.Instruments,item => item.Id == DoctorKit.Thermometer);
        private static readonly int DigitalThermometerSlot = Array.FindIndex(DoctorRack.Instruments,item => item.Id == DoctorKit.DigitalThermometer);
        private static readonly int ThermalMonitorSlot = Array.FindIndex(DoctorRack.Instruments,item => item.Id == DoctorKit.ThermalMonitor);
        private readonly Sprite[] _icons = new Sprite[DoctorRack.Instruments.Length];
        private Sprite _samplerIcon, _trayIcon;
        private bool _samplerFitted, _trayFitted;
        private float _nextKitPoll;
        private double _nextCuff, _stripTime = -1;
        private object[] _latestObservation, _previousObservation;
        private const string ObservationLine = "{0}s    ECG {1}    PR {2}    SpO₂ {3}%    NIBP {4}/{5}";
        private GUIStyle _archiveVitals, _archivePressure;
        private static readonly Rect WardObservationPlate = new Rect(418,566,305,37);
        private int _model, _license;
        private bool _hasIcons, _hasRack;
        private string _vacantBedHint;
        private DoctorCalendarPrep.Forecast _calendarForecast;
        private string _calendarPrepNotice => _calendarForecast?.Notice;
        private long _referralSyringes, _referralBroadGuard, _referralGlucoRescue, _referralBlood;
        private bool VacantShopBed => _shopContext && !HasDayOneVisit && !HasSilvaVisit && !HasCriticalDrill;
        private bool LiveCare { get { return _session.View.Stage == ClinicStage.Active || _session.View.Stage == ClinicStage.Recovery; } }

        public void SetShopContext(bool isDoctorShop)
        {
            if (_shopContext == isDoctorShop) return;
            EndSilvaVisit(resetChart: false);
            if (!isDoctorShop) EndDayOneVisit(resetChart: false);
            _shopContext = isDoctorShop;
            _hasTitlePracticePatient = false;
            _dispatchOpen = false;
            _nextKitPoll = 0;
            Visible = false;
            _practiceManual = false;
            _monitorRunSeconds = 0;
            _monitorCellId = 0;
            _monitorMinutesInProgress.Clear();
            _settleVisit = null;
            _receiptPosted = false;
            NewPatient(100);
        }

        public void OpenRack()
        {
            _dispatchOpen=false;
            _showReferralUnlock=false;
            if (VacantShopBed)
            {
                _workArea=WorkArea.Site;
                _prepSelection=null;
                LoadWorkSettings();
            }
            Visible = true;
            ReadEquipment();
        }

        private void ClearDeviceRecord()
        {
            CloseAccessoryFace();
            _cuffWrappedAt = BodyPart.None;
            _automaticCuff = false; _stripTime = -1;
            _latestObservation = _previousObservation = null;
            _identityKnown = false;
            _loanAed = _loanManual = _loanMonitor = 100;
            if (!PhysicalEquipment) _monitorRunSeconds = 0;
        }

        private void ReadEquipment()
        {
            var devices = DoctorRack.Instruments;
            int previousMask = FitMask();
            _model = 0;
            bool pulmonaryPractice = !_shopContext && _session?.PulmonaryTransferVisit == true;
            bool cardiacPractice = !_shopContext && _session?.CardiovascularVisit == true;
            bool loanCriticalGear = HasCriticalDrill || pulmonaryPractice || cardiacPractice || !_shopContext && _session != null && _session.IsCriticalReferral;
            bool loanMedicalGear = !_shopContext && _session != null && _session.IsMedicalReferral;
            int chartIndex = CriticalCatalog.IndexForSeed(_patientSeed);
            int practiceGrade = cardiacPractice ? ClinicSession.CardiovascularGrade(ClinicSession.CardiovascularIndex(_patientSeed)) : pulmonaryPractice ? 4 :
                !PhysicalEquipment && !HasSilvaVisit && chartIndex >= 0 ? CriticalCatalog.Tier(chartIndex) : 1;
            _license = IsLesson ? (int)_silvaVisit : loanCriticalGear ? 4 : loanMedicalGear ? 2 : _shopContext ? DoctorRack.Tier : 1;
            _hasRack = !PhysicalEquipment || DoctorRack.InStock(DoctorKit.Rack);
            _samplerFitted = PhysicalEquipment && DoctorRack.Mounted(DoctorSupplies.Meter);
            _trayFitted = PhysicalEquipment && DoctorRack.Mounted(DoctorSupplies.Tray);
            for (int i = 0; i < devices.Length; i++)
            {
                Instrument item = devices[i];
                _fitted[i] = IsLesson ? LessonInstrument(i) : loanCriticalGear ?
                    (i >= 1 && i <= 3 || i == 6 || i == (_practiceManual ? 8 : 4)) : loanMedicalGear ?
                    (i >= 1 && i <= 3 || i == 5 || i == (_practiceManual ? 8 : 4) || item.Id == "doctor_ecg_cart") : _shopContext ? DoctorRack.Mounted(item.Id)
                    : i < 4 || (i == 4 && !_practiceManual) || (i == 8 && _practiceManual);
                if (!PhysicalEquipment && !HasSilvaVisit)
                {
                    if (i == ThermometerSlot) _fitted[i] = true;
                    else if (i == DigitalThermometerSlot) _fitted[i] = practiceGrade >= 3;
                    else if (i == ThermalMonitorSlot) _fitted[i] = practiceGrade >= 4;
                    else if (i == EcmoSlot) _fitted[i] = practiceGrade >= 4;
                }
                if (_fitted[i]) _model = Math.Max(_model, item.MonitorModel);
            }
            if (_session != null && LiveCare && (previousMask & ~FitMask()) != 0)
                _session.DropMissingEquipment(_model >= 2, _model > 0 && _fitted[1], _model > 0 && _fitted[2], _fitted[3], _fitted[4] || _fitted[8]);
            ReadDevicePower();
            PollCriticalGear();
            ReadMedicineAvailability();
            if (_session != null) ReadCompressorPower();
            if (PhysicalEquipment && !HasDayOneVisit && !HasSilvaVisit)
            {
                if (DoctorRack.Tier >= 2 && Visible && (_wardKitOpen || !InteractiveWard)) ReadReferralStock();
                _schedule=ShiftSummary?.Invoke();
                _vacantBedHint = IntakeHint?.Invoke() ?? (DoctorRack.ShopReady
                    ? "The gear is ready. I'll call the next customer at the counter."
                    : "I can treat simple wounds. For resuscitation I need the rack fitted and powered.");
                _referralNetworkHint = DoctorReferralNetwork.NextReferralHint(DoctorRack.ActiveStore);
                if (_dispatchOpen && _pairDay==0) ReadReferralPanel();
            }
            if (_model < 4 || !_fitted[2]) _automaticCuff = false;
            _calendarForecast = Visible && VacantShopBed ? CalendarPrepNotice?.Invoke() : null;
            if (_calendarForecast == null) _prepSelection=null;
        }

        private void ReadMedicineAvailability()
        {
            if (_session?.NeedsBroadGuard == true)
                _session.SetBroadGuardAvailability(!PhysicalEquipment || _checkStock == null || _trayFitted && HasStock("broadguard"));
            if (_session?.PendingReferralRetry is string pack)
                _session.SetRetryDoseAvailability(CriticalStock("tray") && CriticalStock(pack));
        }

        private int FitMask()
        {
            int mask = 0;
            for (int i = 0; i < _fitted.Length; i++) if (_fitted[i]) mask |= 1 << i;
            return mask;
        }

        private const string NeedMonitor = "Fit a bedside monitor.", NeedCell = DoctorPower.NeedCell;
        private string MonitorIssue
        {
            get { return _model < 2 ? NeedMonitor : DevicePowerIssue(_monitorId,_monitorPower,1); }
        }

        private string DefibIssue
        {
            get { return _defibId == null ? "Fit a defibrillator." : DefibPowerIssue(0); }
        }

        private string DefibControlsIssue => DefibIssue ??
            (PhysicalEquipment ? _defibSupply.IsConverter || _defibSupply.RatedOutput >= 0 ? DefibPowerIssue(1) : _defibSupply.Charge > 0 ? null : NeedCell :
                _defibPower > 0 ? null : NeedCell);

        private string EquipmentIssue(ClinicalAction action)
        {
            switch (action)
            {
                case ClinicalAction.AttachEcg: return MonitorIssue;
                case ClinicalAction.AttachOximeter: return !_fitted[1] ? "Fit a finger probe." : MonitorIssue;
                case ClinicalAction.MeasureCuff: return !_fitted[2] ? "Fit a pressure cuff." : MonitorIssue;
                case ClinicalAction.CheckConnections: return MonitorIssue;
                case ClinicalAction.SupportAirway: return !_fitted[3] ? "Fit a bag and mask." : null;
                case ClinicalAction.AedAnalyze: return DefibControlsIssue;
                case ClinicalAction.ChargeDefibrillator:
                    return DefibIssue ?? (_session.View.ManualDefibrillator ? MonitorIssue : null) ??
                        DefibPowerIssue(_session.View.SelectedJoules / 50.0);
                case ClinicalAction.Shock: return DefibIssue ?? (_session.View.ManualDefibrillator ? MonitorIssue : null);
                default: return null;
            }
        }

        private bool MayUse(ClinicalAction action)
        {
            if (action == ClinicalAction.Admit && IsLesson) return true;
            if (action == ClinicalAction.Admit && _session.UsesLimbHandover) return true;
            if (action == ClinicalAction.Admit && PhysicalEquipment)
                return HasDayOneVisit && DoctorRack.ReadyForReferral(_patientSeed,_admissionTier);
            if (action == ClinicalAction.Admit)
                return _model >= 2 && _monitorPower >= 4 &&
                    _defibPower >= 8 && _fitted[1] && _fitted[2] && _fitted[3] && (_fitted[4] || _fitted[8]);
            if (action == ClinicalAction.CheckConnections && !_session.View.EcgConnected && !_session.View.OximeterConnected) return false;
            return EquipmentIssue(action) == null;
        }

        private void AdvanceDevices()
        {
            if (!_automaticCuff || !LiveCare || _session.View.Time < _nextCuff) return;
            if (_session.View.CuffMeasuring) return;
            if (!MayUse(ClinicalAction.MeasureCuff)) { _automaticCuff = false; return; }
            // The pulse check, mask and rhythm analysis briefly occupy the doctor's hands.
            _nextCuff = _session.View.Time + (BeginCuff() ? 20 : .5);
        }

        private void LoadIcons()
        {
            if (_hasIcons) return;
            foreach (var mod in ModLoader.Mods)
            {
                if (mod.Manifest == null || mod.Manifest.ID != DoctorMod.ModId || mod.Sprites == null || mod.Sprites.Count == 0) continue;
                for (int i = 0; i < _icons.Length; i++)
                    mod.Sprites.TryGetValue(DoctorRack.Instruments[i].Id, out _icons[i]);
                mod.Sprites.TryGetValue(DoctorSupplies.Meter, out _samplerIcon);
                mod.Sprites.TryGetValue(DoctorSupplies.Tray, out _trayIcon);
                mod.Sprites.TryGetValue(DoctorSupplies.PressorBridge,out _compoundIcons[0]);
                mod.Sprites.TryGetValue(DoctorSupplies.RhythmBuffer,out _compoundIcons[1]);
                mod.Sprites.TryGetValue(DoctorSupplies.Epinephrine,out _compoundIcons[2]);
                mod.Sprites.TryGetValue("doctor_silva", out _silvaPortrait);
                _hasIcons = true;
                break;
            }
        }

        private string Format(string key, params object[] values)
        {
            return string.Format(CultureInfo.InvariantCulture, Texts.T(key), values);
        }

        private bool Control(Rect rect, string caption, bool enabled, string equipmentIssue = null, string visibleCaption = null,
            GUIStyle captionStyle = null,ControlTone tone = ControlTone.Navigation,bool hardware = false)
        {
            if (enabled && equipmentIssue == null) return Pressed(rect,caption,captionStyle ?? _button,visibleCaption,tone);
            DrawUnavailable(rect,caption,equipmentIssue,visibleCaption,captionStyle,tone,hardware);
            return false;
        }

        private void ReadReferralStock()
        {
            _referralSyringes = _referralBroadGuard = _referralGlucoRescue = _referralBlood = 0;
            foreach (var item in DoctorSupplies.TreatmentStock())
            {
                switch (item.identifier)
                {
                    case DoctorSupplies.Syringe: _referralSyringes += item.unitCount; break;
                    case "doctor_broadguard": _referralBroadGuard += item.unitCount; break;
                    case "doctor_glucorescue": _referralGlucoRescue += item.unitCount; break;
                    case DoctorKit.Blood: _referralBlood += item.unitCount; break;
                }
            }
        }

        private void DrawReferralStock(float y0)
        {
            ReadableLabel(new Rect(420,y0,460,27),Texts.T(_trayFitted ?
                "Supplies available for referrals" : "Fit the syringe tray for injection referrals."),_small);
            void Count(float x,float y,string item,long units)
            {
                ReadableLabel(new Rect(x,y,227,27),Texts.T(item)+"  × "+units,units == 0 ? _warning : _small);
            }
            Count(420,y0+30,"Sterile syringe",_referralSyringes);
            Count(658,y0+30,"Blood Bag",_referralBlood);
            Count(420,y0+60,"BroadGuard",_referralBroadGuard);
            Count(658,y0+60,"GlucoRescue",_referralGlucoRescue);
        }

        private void DrawMountedKit()
        {
            float top=InteractiveWard ? 392 : 465;
            var board=new Rect(11,top,1258,236);
            Frame(board);
            if (InteractiveWard)
            {
                ReserveThoughtSpace(board);
                if (Control(new Rect(1096,top+1,161,27),Texts.T("Close"),true))
                {
                    _wardKitOpen=false;
                    _prepSelection=null;
                }
            }
            ReadableLabel(new Rect(22,top+1,400,26),Texts.T("Fitted equipment"),_title);
            int slot=0;
            int count=(_samplerFitted ? 1 : 0)+(_trayFitted ? 1 : 0);
            foreach(bool fitted in _fitted) if(fitted) count++;
            int columns=count>12 ? Math.Max(7,(count+2)/3) : count>10 ? 6 : 5, cellWidth=1235/columns;
            bool compact=count>12;
            var kitLabel = compact ? new GUIStyle(_small) {fontSize=columns >= 10 ? 14 : 15} : _small;
            void DrawItem(string id,string name,Sprite icon)
            {
                float x = 20 + (slot % columns) * cellWidth, y = top + (compact ? 27 : 37) + (slot / columns) * (compact ? 37 : 48);
                slot++;
                Fill(new Rect(x, y, cellWidth-4, compact ? 35 : 44), Background);
                if (id==_prepSelection) DrawWardOutline(new Rect(x,y,cellWidth-4,compact ? 35 : 44),BedsideHighlightInk);
                int inset=columns >= 10 ? 16 : compact ? 24 : 39;
                if (icon != null) GUI.DrawTexture(new Rect(x+2, y+3, inset-4, compact ? 28 : 33), icon.texture, ScaleMode.ScaleToFit);
                ReadableLabel(new Rect(x+inset,y,cellWidth-inset-5,compact ? 37 : 43),Texts.T(name),kitLabel);
            }
            for (int i=0;i<_fitted.Length;i++)
                if (_fitted[i]) DrawItem(DoctorRack.Instruments[i].Id,DoctorRack.Instruments[i].Name,_icons[i]);
            if (_samplerFitted) DrawItem(DoctorSupplies.Meter,"Glucose sampler",_samplerIcon);
            if (_trayFitted) DrawItem(DoctorSupplies.Tray,"Syringe tray",_trayIcon);
            if (slot == 0) ReadableLabel(new Rect(22,top+37,600,43),Texts.T("No equipment fitted."),_label);
            DrawPowerSummary(top+140,_monitorId,_monitorPower,_monitorCapacity);
            DrawPowerSummary(top+170,_defibId,_defibPower,_defibCapacity);
            if (_fitted[7]) DrawPowerSummary(top+200,DoctorKit.Station,_stationPower,_stationCapacity);
            DrawHubPower(new Rect(888,top+140,365,28));
            if (PhysicalEquipment && DoctorRack.Tier >= 2) DrawReferralStock(top+140);
            if (_hasRack && OpenInventory != null &&
                Control(new Rect(888,top+173,365,48), Texts.T("Open equipment rack"), true))
            {
                Visible = false;
                OpenInventory();
            }
        }
        private void DrawOperations(bool active)
        {
            string stripIssue = _model < 3 ? "Fit an M3 or M4 monitor." : MonitorIssue;
            string cycleIssue = _model < 4 ? "Fit an M4 monitor." : EquipmentIssue(ClinicalAction.MeasureCuff);
            string stationIssue = !_fitted[7] ? "A station controller is needed to archive vitals." : _model < 4 ? "Fit an M4 monitor." :
                MonitorIssue ?? DevicePowerIssue(DoctorKit.Station,_stationPower,1);
            bool ecg = active && _session.View.EcgConnected;
            bool showStrip = _license >= 2 || _model >= 3;
            bool compactBed = HasSilvaVisit;
            const float toolbarY = 509;
            var capture = WardUpright ? new Rect(752,346,134,34) :
                compactBed ? new Rect(414,470,307,34) : new Rect(815,toolbarY,145,40);
            var automatic = WardUpright ? new Rect(752,385,134,34) :
                compactBed ? new Rect(726,470,318,34) : new Rect(965,toolbarY,145,40);
            var record = WardUpright ? new Rect(752,424,134,34) :
                compactBed ? new Rect(1050,470,209,34) : new Rect(1115,toolbarY,144,40);

            if (_session.PressureLesson)
            {
                if (WorkshopControl(LessonOperation.ZeroLine,capture,Texts.T("Connect / zero ART"),active,null))
                {
                    _session.TryCritical(CriticalAction.Arterial,BodyPart.None,null,null,CriticalPower);
                    RefreshText();
                }
                if (_cuffDrillFinished && WorkshopControl(LessonOperation.FlagPressure,record,Texts.T("Flag low pressure"),active,null))
                {
                    _session.FilePressure(true);
                    RefreshText();
                }
            }
            else if (showStrip && WorkshopControl(LessonOperation.StoreStrip, capture, Texts.T("Save ECG"), ecg, stripIssue))
            {
                ReadEquipment();
                if (_model >= 3 && MonitorIssue == null && _session.View.EcgConnected)
                {
                    if (_session.RecordMonitorStrip())
                    {
                        _stripTime = _session.View.Time;
                        OpenCurrentStrips(CareStripKind.Monitor);
                    }
                    if (IsLesson) RefreshText();
                }
            }
            if (!_session.PressureLesson && showStrip && active && !ecg && stripIssue == null && capture.Contains(_pointer))
                _hoverReason = "Connect ECG first.";
            if (!InteractiveWard) DrawLegacyStripFile(!Paused && !_hostPaused && ControlsAvailable);
            if (!_automaticCuff && (_license >= 3 || _model >= 4) &&
                WorkshopControl(LessonOperation.CycleCuff,automatic,Texts.T("Auto cuff"),active,cycleIssue))
            {
                ReadEquipment();
                _automaticCuff = _model >= 4 && MayUse(ClinicalAction.MeasureCuff);
                _nextCuff = _session.View.Time;
                if (IsLesson) RefreshText();
            }
            if (!IsLesson && (_license >= 4 || _fitted[7]) && ProcedureControl(record,Texts.T("Archive"),active,stationIssue,
                tone:ControlTone.Assessment) &&
                TryPowerRecorder())
            {
                _stationPower = _stationSupply.Charge;
                _session.RecordArchivedObservation();
                ClinicView v = _session.View;
                _previousObservation = _latestObservation;
                _latestObservation = new object[]
                {
                    (int)v.Time, Value(v.HeartRate, "0"), Value(v.PulseRate, "0"),
                    Value(v.OxygenSaturation, "0"), Value(v.Systolic, "0"), Value(v.Diastolic, "0")
                };
            }
            if (_latestObservation == null) return;
            Rect plate = WardUpright ? WardObservationPlate :
                new Rect(compactBed ? 731 : 815,549,compactBed ? 528 : 444,49);
            if (WardUpright) DrawWardPlate(plate);
            float rowHeight = (plate.height-5)/2;
            var row = new Rect(plate.x+6,plate.y+2,plate.width-12,rowHeight);
            if (_previousObservation != null) DrawArchivedObservation(row,_previousObservation);
            row.y += rowHeight+1;
            DrawArchivedObservation(row,_latestObservation);
        }

        private void DrawArchivedObservation(Rect row,object[] values)
        {
            Observe(row,"text",Format(ObservationLine,values),false);
            float pressureWidth = Math.Min(110,row.width*.29f);
            var details = new Rect(row.x,row.y,row.width-pressureWidth-4,row.height);
            var pressure = new Rect(details.xMax+4,row.y,pressureWidth,row.height);
            string measured = Format("{0}s HR {1} PR {2} SpO₂ {3}%",values);
            string bp = Format("BP {0}/{1}",values[4],values[5]);
            _typography.Label(details,measured,_archiveVitals,_chinese,display:false,fit:true);
            _typography.Label(pressure,bp,_archivePressure,_chinese,display:false,fit:true);
        }

        private bool TryPowerRecorder()
        {
            ReadEquipment();
            return _fitted[7] && _model >= 4 && MonitorIssue == null &&
                DoctorPower.TrySpendEnergy(DoctorRack.ActiveStore, DoctorKit.Station, 1);
        }
    }
}
