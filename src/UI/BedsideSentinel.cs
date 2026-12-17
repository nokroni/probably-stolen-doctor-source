using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private DoctorSentinel _sentinel;
        private bool _sentinelOpen, _confirmAbort;
        private int _chartPage;
        private double _chartCache;
        private bool _verifiedStock;
        private string _sentinelThought;
        private int _sentinelThoughtPage;
        private SentinelProcedure _shownRecovery;
        private BodyPart _recoverySite;
        private const string MorningFileTitle = "Jackson's copy · morning strip, name withheld";
        private bool _morningFileOpen;
        private string _morningFileData;
        private WaveformTexture _morningFileTrace;
        private float _morningFileScale;
        private int _morningFileSampleRate, _morningFileSampleCount;
        private GUIStyle _slipButtonSource, _slipButton;
        internal bool HasSentinelProcedure { get { return _sentinel != null && _sentinel.Running; } }
        internal void ClearSentinel(bool recordAbort = true)
        {
            if (_sentinelOpen) ClearPaperMotion();
            if (recordAbort) _sentinel?.Abort();
            else _sentinel?.Procedure?.Abort();
            _sentinelOpen = _confirmAbort = _morningFileOpen = false;
            _sentinel = null;
        }
        private void CloseSentinel()
        {
            if (_morningFileOpen) { _morningFileOpen = false; return; }
            if (HasSentinelProcedure) { _sentinel.Procedure.Monitor.CancelBodyExam(); _confirmAbort = true; return; }
            ClearPaperMotion();
            _sentinelOpen = _confirmAbort = false;
            // Back at the rack, a line that became due on the S-17 page (Jackson's slip) can still play this opening.
            if (_emptyBedNotice == "") _emptyBedNotice = null;
        }

        private void DrawMorningFileEntry(Rect rect)
        {
            string paper = DoctorSentinel.SharedMorningPaper;
            if (String.IsNullOrEmpty(paper)) return;
            if (_morningFileData != paper || _morningFileScale != _canvasScale)
            {
                _morningFileData = paper;
                UpdateMorningTrace();
            }
            if (_morningFileTrace.HasSignal && Control(rect,Texts.T(MorningFileTitle),true)) _morningFileOpen = true;
        }

        private void DrawMorningFile()
        {
            if (DoctorSentinel.SharedMorningPaper != _morningFileData) { _morningFileOpen = false; return; }
            if (_morningFileScale != _canvasScale) UpdateMorningTrace();
            DrawReportPaper(new Rect(23,14,1234,708));
            ReportLabel(new Rect(46,28,890,44),Texts.T("Patient chart"),_reportTitle);
            if (ReportButton(new Rect(1022,28,205,40),Texts.T("Back"),true)) { _morningFileOpen = false; return; }
            bool calibrated = _morningFileSampleRate == CareStrip.PrintSampleRate;
            if (calibrated) Fill(EcgSheet,StripStock);
            else DrawEcgPaper(EcgSheet);
            ReportLabel(new Rect(60,110,1150,43),Texts.T(MorningFileTitle),_reportTitle);
            ReportLabel(new Rect(60,160,1150,37),calibrated ?
                Format("{0} Hz · 25 mm/s · 10 mm/mV",_morningFileSampleRate) :
                Texts.T("6 s · Relative amplitude"),_reportBody);
            DrawRecordedLead(EcgGraphs,Texts.T("ECG"),ref _morningFileTrace,null,0,_morningFileSampleCount,
                CareStrip.RhythmSeconds,calibrated);
        }

        private void UpdateMorningTrace()
        {
            _morningFileScale = _canvasScale;
            var samples = DoctorSentinel.SharedMorningStrip(out _morningFileSampleRate) ?? Array.Empty<double>();
            _morningFileSampleCount = samples.Length;
            bool calibrated = _morningFileSampleRate == CareStrip.PrintSampleRate;
            Rect graph = calibrated ? CalibratedGraph(EcgGraphs,CareStrip.RhythmSeconds) : PaperGraph(EcgGraphs);
            float gain = calibrated ? graph.width * _canvasScale * EcgPaperGain / (EcgPaperSpeed * CareStrip.RhythmSeconds) : 0;
            UpdatePaperTrace(ref _morningFileTrace,graph,samples,0,samples.Length,gain);
        }
        private void OpenSentinel()
        {
            if (DoctorRack.ActiveStore == null || HasSilvaVisit || HasDayOneVisit || HasCriticalDrill) return;
            if (_sentinel == null || !_sentinel.Current) _sentinel = new DoctorSentinel(DoctorRack.ActiveStore);
            if (!_sentinelOpen) ClearPaperMotion();
            _morningFileOpen = false; _sentinelOpen = true; _chartCache = 0; _archiveTabShown = false;
            _sentinelThought = null;
            _sentinelThoughtPage = -1;
        }
        internal void OpenMaraChart()
        {
            if (HasDayOneVisit || HasCriticalDrill || HasSilvaVisit) return;
            _chartPage = 2;
            OpenSentinel(); Visible = _sentinelOpen;
        }
        private void DrawSentinelRecords()
        {
            if (_morningFileOpen) { DrawMorningFile(); return; }
            var chart = _sentinel;
            // R1: before Silva's note is delivered the page is the shopkeeper's own maintenance chart. It keeps the
            // header bar under the label of the control that opened it, with no tab strip and no operation rows.
            bool clinic = DoctorHost.SentinelAccess == DoctorHost.S17Access.Clinic;
            if (!clinic && !chart.Affected(SentinelPatient.Shopkeeper)) { CloseSentinel(); return; }
            Frame(new Rect(5,5,1270,734)); Fill(new Rect(10,10,1260,50),Edge);
            ReadableLabel(new Rect(24,19,620,35),Texts.T(clinic ? "S-17  /  Sentinel clinic" : "Shopkeeper chart"),_title);
            if (Control(new Rect(1070,16,180,37),Texts.T("Return to rack"),true)) { CloseSentinel(); return; }
            string previousNotice = chart.Notice;
            if (!clinic) DrawSentinelChart(chart,SentinelPatient.Shopkeeper,maintenanceOnly:true);
            else
            {
                // Mara's tab joins once Jackson's practice is signed or she is booked; the others keep their columns.
                string[] tabs = DoctorHost.MaraTabShown ? new[] {"Ward archive","Shopkeeper chart","Mara’s referral"} :
                    new[] {"Ward archive","Shopkeeper chart"};
                if (_chartPage >= tabs.Length) _chartPage = 0;
                for (int i=0;i<tabs.Length;i++)
                {
                    var tab = new Rect(30+i*405,75,396,48);
                    if (SentinelKey(tab,tabs[i],true)) _chartPage=i;
                    if (i==_chartPage) Fill(new Rect(tab.x+4,tab.yMax-5,tab.width-8,4),EcgInk);
                }
                if (_chartPage != 0) _archiveTabShown = false;
                if (_chartPage == 0) DrawSentinelResearch(chart);
                else DrawSentinelChart(chart,_chartPage == 1 ? SentinelPatient.Shopkeeper : SentinelPatient.Mara);
            }
            if (clinic && _sentinelThoughtPage != _chartPage)
            {
                _sentinelThoughtPage = _chartPage;
                _sentinelThought = null;
                if (chart.Notice == previousNotice)
                {
                    if (_chartPage == 0 && chart.TakeTwoChartsThought()) _sentinelThought = DoctorSentinel.TwoChartsThought;
                    if (_chartPage == 1 && chart.TakeCuredChartThought()) _sentinelThought = DoctorSentinel.CuredChartThought;
                }
            }
            // Operation and filing feedback takes precedence over a story line once the player acts.
            if (chart.Notice != previousNotice) _sentinelThought = null;
            string notice = _sentinelThought ?? chart.Notice;
            if (notice != null) ReadableLabel(new Rect(37,655,1200,65),Texts.T(notice),_warning);
        }
        private void DrawSentinelResearch(DoctorSentinel chart)
        {
            // R4: a save that compared both entries before 1.0.47 receives Jackson's slip once, the first time the tab
            // opens. One try per opening of the tab: a full File Box waits for the next one.
            if (!_archiveTabShown) { _archiveTabShown = true; chart.CatchUpJacksonSlip(); }
            Frame(new Rect(28,145,1220,470));
            if (!chart.Archive)
            {
                string next = "Doctor IV · Follow Silva’s note and ask the medical supplier for the S-17 carbon copy.";
                if (DoctorRack.Tier < 4) next = "Grade IV clearance required to request ward records.";
                else if (ModHelper.GetModDataInt(DoctorMod.ModId,DoctorMerchant.ResearchPickup,0) > 0)
                    next = "The supplier is looking for the S-17 copy. Ask for it the next time the cart comes by.";
                ReadableLabel(new Rect(54,180,1155,84),Texts.T(next),_label);
                return;
            }
            if (DoctorSentinel.Get("log") == 0)
            {
                int due = DoctorSentinel.Get("log-due");
                ReadableLabel(new Rect(54,180,1155,80),Texts.T("Silva wrote two times in the margin: 01:40 and 02:25. The night ward kept a separate observation log."),_label);
                if (due>0) ReadableLabel(new Rect(54,278,1100,44),Format("Archive delivery · day {0}",due),_label);
                if (Control(new Rect(54,365,540,58),Texts.T(due==0 ? "Request the night log" : "File the night log"),due <= DoctorSentinel.Day)) chart.FindLog();
                return;
            }
            ReadableLabel(new Rect(54,165,1155,55),Texts.T("Night ward · S-17"),_title);
            int marked=DoctorSentinel.Get("marked-slips");
            if (SentinelReading(new Rect(54,223,1155,58),"01:40  |  Implant signal steady. The signed slip lists only this reading.",(marked&1)!=0)) chart.MarkSlip(false);
            if (SentinelReading(new Rect(54,286,1155,68),"02:25  |  Oxygen fell after transfer. Assisted breathing restored it. Pressure held on the second check.",(marked&2)!=0)) chart.MarkSlip(true);
            if (DoctorSentinel.Get("compared") == 0)
            {
                bool readyToCompare = marked == 3;
                if (readyToCompare)
                {
                    // The question is Silva's own, copied from the carbon. The line above it says whose hand and which paper,
                    // in the tab's body style, and both keep the slips' left edge.
                    ReadableLabel(new Rect(54,370,1120,28),Texts.T("Silva wrote in the margin of the carbon copy:"),_label);
                    ReadableLabel(new Rect(54,400,1120,55),Texts.T("We signed for her transfer. Who checked on her after that?"),_title);
                }
                else ReadableLabel(new Rect(54,385,1120,55),Texts.T("Mark the time on both slips first."),_title);
                if (Control(new Rect(54,470,530,58),Texts.T("After 01:40, no one on this slip."),readyToCompare)) chart.Compare(false);
                if (Control(new Rect(615,470,570,58),Texts.T("Night ward, 02:25. They helped her breathe and took a second pressure. It held."),readyToCompare)) chart.Compare(true);
            }
            else
            {
                // R4 items 3 and 4: Silva's page first, where his question stood, then Jackson's label over his practice.
                // Every row keeps the slips' left and right edges and both columns share one width.
                DrawNoteWriteIn(chart);
                ReadableLabel(new Rect(54,470,1155,50),Texts.T(JacksonRepeat),_label);
                string practice = chart.Trained ? "Repeat Jackson’s practice" : "Jackson’s free practice";
                if (SentinelKey(new Rect(54,526,570,50),practice,chart.Issue(SentinelPatient.Practice)==null))
                    chart.Start(SentinelPatient.Practice);
                if (Control(new Rect(639,526,570,50),Texts.T(DoctorSentinel.Get("award")>0 ? "Module issued" : "Collect the research module"),chart.Trained && DoctorSentinel.Get("award")==0)) chart.Claim();
                DrawMorningFileEntry(new Rect(54,582,1155,32));
            }
        }

        private bool SentinelKey(Rect rect,string key,bool enabled,ControlTone tone = ControlTone.Navigation)
        {
            string label=Texts.T(key);
            return Control(rect,label,enabled,visibleCaption:Texts.EastAsian ? label : label.Replace('\u2019','\u0027'),tone:tone);
        }

        private bool SentinelReading(Rect rect,string key,bool marked)
        {
            if (!ReferenceEquals(_slipButtonSource,_button))
            {
                _slipButtonSource=_button;
                _slipButton=new GUIStyle(_button){alignment=TextAnchor.MiddleLeft,padding=new RectOffset(44,12,3,3)};
            }
            string label=Texts.T(key);
            bool pressed=Control(rect,(marked ? "✓  " : "")+label,true,visibleCaption:label,captionStyle:_slipButton);
            if (Event.current.type==EventType.Repaint)
            {
                float x=rect.x+14,y=rect.y+(rect.height-20)*.5f;
                Fill(new Rect(x,y,20,20),Ink);
                Fill(new Rect(x+2,y+2,16,16),Panel);
                if (marked)
                {
                    for (int i=0;i<4;i++) Fill(new Rect(x+3+i,y+9+i,3,3),EcgInk);
                    for (int i=0;i<9;i++) Fill(new Rect(x+6+i,y+12-i,3,3),EcgInk);
                }
            }
            return pressed;
        }

        // The label above the practice button gives Jackson's recorder back (R4 item 3, from s17_048).
        internal const string JacksonRepeat =
            "Jackson: That second check is what Silva was looking for. The recorder that went with her that night is wired to the manikin. Repeat the check after the move.";
        internal const string NoteWriteCaption = "Write it on Silva's note", NoteWrittenCaption = "Written on Silva's note";
        // Pen ink lightened from the paper's #23408e so it reads on the dark chart.
        private static readonly Color NoteInk = new Color(.62f,.72f,.95f,1f);
        private GUIStyle _noteInk, _noteInkBase;
        private bool _archiveTabShown;

        // R4 item 4: the doctor's answer goes on Silva's note under the caption that replaces his question. Two true
        // wordings until one is written; then the written line stays in pen ink on the same row, and the caption says
        // it is done rather than asking for it again.
        private void DrawNoteWriteIn(DoctorSentinel chart)
        {
            string written = DoctorSentinel.WrittenLine;
            ReadableLabel(new Rect(54,370,1155,28),Texts.T(written != null ? NoteWrittenCaption : NoteWriteCaption),_label);
            if (written != null)
            {
                if (!ReferenceEquals(_noteInkBase,_label)) { _noteInkBase = _label; _noteInk = new GUIStyle(_label); _noteInk.normal.textColor = NoteInk; }
                ReadableLabel(new Rect(54,402,1155,60),written,_noteInk);
                return;
            }
            for (int wording = 1; wording <= DoctorSentinel.NoteWordings.Length; wording++)
                if (Control(new Rect(wording == 1 ? 54 : 639,402,570,60),DoctorSentinel.NoteWordingText(wording,DoctorSentinel.Day),chart.CanWriteOnNote))
                    chart.WriteOnNote(wording);
        }
        private void DrawSentinelChart(DoctorSentinel chart, SentinelPatient p, bool maintenanceOnly = false)
        {
            string prefix = DoctorSentinel.Key(p);
            bool self = p == SentinelPatient.Shopkeeper;
            int cured=DoctorSentinel.Get(prefix+"cured");
            if (cured > 0)
            {
                ReadableLabel(new Rect(50,175,1165,65),Format("Injections stopped, signed on day {0} · Prior damage {1}",cured,DoctorSentinel.Get(prefix+"history")),_title);
                ReadableLabel(new Rect(50,265,1165,76),Texts.T("Observation signed. The day’s treatment is saved at sleep."),_label);
                if (!self)
                {
                    ReadableLabel(new Rect(50,335,1165,40),Format("Ward paid {0} Credits · Expense {1} · Budget {2}",DoctorSentinel.Get("mara.paid"),DoctorSentinel.Get("mara.expense"),chart.WardBudget),_small);
                    DrawMorningFileEntry(new Rect(50,399,1155,51));
                }
                return;
            }
            if (!chart.Affected(p))
            {
                string text = self ? "Your chart shows no active Sentinel diagnosis." : "Mara, a ward porter, has requested a visit for Sentinel care. The ward can stabilize her before transfer.";
                ReadableLabel(new Rect(50,178,1155,90),Texts.T(text),_label);
                if (self) return;
                ReadableLabel(new Rect(50,262,1155,44),Format("Ward budget {0} Credits · Fee {1} plus supplies, up to the signed budget.",chart.WardBudget,chart.WardServiceFee),_small);
                bool trained = chart.Trained;
                bool doseAllowsBooking = false;
                string bookingIssue = trained ? chart.MaraBookingReadiness(out doseAllowsBooking) : null;
                if (SentinelKey(new Rect(50,310,570,56),"Book tomorrow’s appointment",
                    trained && (bookingIssue == null || doseAllowsBooking),tone:ControlTone.Handover)) chart.Book();
                if (!trained)
                {
                    string next = "Open Ward archive and follow Silva’s notes to find both records.";
                    if (DoctorSentinel.Get("compared") > 0)
                        next = "Open Ward archive and finish Jackson’s practice. Sign the observation sheet at the end.";
                    else if (DoctorSentinel.Get("log") > 0)
                        next = "The night log is on file. Open Ward archive and compare the two entries.";
                    ReadableLabel(new Rect(50,376,1155,66),Texts.T(next),_label);
                }
                else
                {
                    ReadableLabel(new Rect(50,376,1155,58),Texts.T(bookingIssue ?? "Bed, lab, stock and power ready."),
                        bookingIssue == null ? _label : _warning,fit:true);
                    if (bookingIssue != null)
                        ReadableLabel(new Rect(50,440,1155,58),Texts.T(doseAllowsBooking ?
                            "Verified Immunivax in stock. You can book the appointment." :
                            "You can also book with a verified Immunivax in stock."),_label,fit:true);
                }
                if (trained) DrawSurgeryReadiness(chart,p,509);
                return;
            }
            int day=DoctorSentinel.Day, age=chart.DoseAge(p), damage=chart.Damage(p);
            if (Time.unscaledTime >= _chartCache) { _verifiedStock = SentinelNative.Unit(true) != null; _chartCache=Time.unscaledTime+.5; }
            Frame(new Rect(28,146,1220,202));
            ReadableLabel(new Rect(49,157,1150,42),Format(age == 0 ? "Last dose today · Next dose day {1} · Damage {2}" :
                age == 1 ? "Last dose yesterday · Next dose day {1} · Damage {2}" :
                "Last dose {0} days ago · Next dose day {1} · Damage {2}",age,chart.Due(p),damage),_title);
            string risk = age+1>=14 ? "Next night: critical" : age+1>=10 ? "Next night: severe" : age+1>=7 ? "Next night: damage risk" : age+1>=6 ? "Next night: maintenance warning" : "Next night: stable interval";
            ReadableLabel(new Rect(50,211,565,40),Texts.T(risk),_label);
            ReadableLabel(new Rect(630,211,594,40),Texts.T(_verifiedStock ? "Verified Immunivax in stock" : "No verified Immunivax in stock"),_label);
            int filled=DoctorSentinel.Get(prefix+"filled");
            int delivery=chart.Delivery(p);
            int price=chart.Price(p);
            ReadableLabel(new Rect(50,258,1150,73),price<0 ? Texts.T("A genuine, usable Immunivax is required.") : Format("Immunivax · {0} Credits · Delivery day {1} · Next order day {2}",price,delivery,filled>0 ? Math.Max(day,filled+6) : day),_label);
            if (Control(new Rect(39,362,575,46),Texts.T(delivery<=day ? "Collect protected injector" : "Reserve protected injector"),price>=0 && chart.CanOrder(p))) { chart.Order(p); _chartCache=0; }
            bool wardBridge = !self && chart.CanUseWardBridge;
            if (ProcedureControl(new Rect(632,362,wardBridge ? 294 : 588,46),Texts.T("Use verified Immunivax"),_verifiedStock && age>0))
            { chart.Dose(p); _chartCache=0; }
            if (wardBridge && SentinelKey(new Rect(932,362,288,46),"Use Mara’s ward dose",true,ControlTone.Treatment)) chart.UseWardBridge();
            if (maintenanceOnly) return;
            string issue=chart.Issue(p);
            DrawSurgeryReadiness(chart,p,418);
            string bill = !self ? Format("Ward cap {0} · Stock used {1}",chart.WardBudget,DoctorSentinel.Get("mara.expense")) :
                Texts.T(chart.Fee(p)>0 ? "Bedside assignment: hired assistant · 160 Credits at start" : "Bedside assignment: recovery cot attendant");
            if (_surgeryCost>=0) bill+=" · "+Format("Shop share est. {0}",_surgeryCost);
            ReadableLabel(new Rect(39,482,1188,35),bill,_label,fit:true);
            if (!self)
            {
                int visit=DoctorSentinel.Get("mara.appointment");
                ReadableLabel(new Rect(39,520,1188,34),Format(day<visit ?
                    (DoctorSentinel.Get("mara.rebooked")==day ? "Ward gave a protective dose. Rebooked for day {0}." :
                    "Ward dose given today. Mara arrives on day {0}.") :
                    age==0 ? (DoctorSentinel.Get("mara.bridge-ward")==day ? "Ward dose given today · Next due day {0}" :
                    "Shop dose given today · Next due day {0}") : "Booked day {0} · Maintenance due day {1}",
                    day<visit || age>0 ? visit : chart.Due(p),chart.Due(p)),_small,fit:true);
            }
            if (ProcedureControl(new Rect(39,566,478,54),Texts.T("Accept and begin operation"),issue==null)) chart.Start(p);
            ReadableLabel(new Rect(540,563,676,70),Texts.T(issue ?? "Bed, lab, stock and power ready."),_warning);
        }
        private string[] _kitStates;
        private int _surgeryCost;
        private DoctorSentinel _kitOwner;
        private SentinelPatient _kitPatient;
        private float _kitRefresh;
        private void DrawSurgeryReadiness(DoctorSentinel chart,SentinelPatient patient,float y)
        {
            if (_kitOwner!=chart || _kitPatient!=patient || Time.unscaledTime>=_kitRefresh)
            {
                _kitStates=chart.SurgeryChecklist(patient,out _surgeryCost);
                _kitOwner=chart; _kitPatient=patient; _kitRefresh=Time.unscaledTime+.4f;
            }
            string[] labels={"Core","Regulator","Lab","Monitor","Probe","Cuff","Bag-mask","Sterile kit"};
            for (int i=0;i<_kitStates.Length;i++)
            {
                var box=new Rect(39+i%4*297,y+i/4*30,290,28);
                bool ready=_kitStates[i]=="Ready";
                Fill(new Rect(box.x,box.y+5,4,18),ready ? EcgInk : WarningInk);
                int inset=i==0 ? 47 : 9;
                if (i==0) CpImage(5,new Rect(box.x+8,box.y+1,35,26));
                ReadableLabel(new Rect(box.x+inset,box.y,290-inset,28),Texts.T(labels[i])+" · "+Texts.T(_kitStates[i]),_small,fit:true);
            }
        }
        private void PrepareSentinelPatient(SentinelProcedure procedure)
        {
            if (_shownRecovery == procedure) return;
            _shownRecovery = procedure;
            _recoverySite = BodyPart.None;
            bool mara = procedure.Patient == SentinelPatient.Mara;
            _scene.SetVisitorSprite(procedure.Patient == SentinelPatient.Practice ? "doctor_manikin_bed" :
                mara ? DoctorHost.MaraPortrait() : null, femaleFallback:mara);
        }

        private void DrawSentinelProcedure(DoctorSentinel chart)
        {
            if (_morningFileOpen) { DrawMorningFile(); return; }
            var procedure = chart.Procedure;
            var phase = procedure.Phase;
            bool practice = procedure.Patient == SentinelPatient.Practice;
            bool ward = InteractiveWard;
            // R6: once Silva's manikin is back in the clinic, Jackson's practice runs on it and the title says whose it is.
            bool silvas = practice && DoctorHost.SilvaManikinBack;
            string name = silvas ? SilvaManikinTitle : practice ? "Jackson’s training manikin" :
                procedure.Patient == SentinelPatient.Mara ? "Mara · ward porter" : "Shopkeeper chart";
            var monitor = procedure.Monitor;
            var view = monitor.View;
            if (!ward) DrawRoomImage();
            ReadableLabel(new Rect(22,14,298,32),Texts.T(name),_title);
            if (silvas) DrawSilvaManikinRecorder(ward);
            ReadableLabel(new Rect(326,12,279,31),procedure.Remaining > 0 ?
                Format("{0} s left · {1}/65 s",procedure.Remaining,(int)procedure.Seconds) :
                Format("Check · {0}/65 s",(int)procedure.Seconds),_small);
            Fill(new Rect(326,43,279,3),Grid);
            Fill(new Rect(326,43,(float)(279*procedure.Seconds/65),3),EcgInk);
            DrawBedsideMonitor(monitor,practice ? 2 : Math.Max(2,DoctorRack.Model));
            if (_confirmAbort)
            {
                DrawSentinelAbort(chart,practice);
                return;
            }
            if (Control(new Rect(617,13,176,34),Texts.T(practice ? "End practice" : "Abort procedure"),true))
            {
                CloseSentinel();
                return;
            }
            if (AnatomyVisible)
            {
                ReadableLabel(new Rect(27,77,205,33),Texts.T("Body chart"),_label);
                ObserveAnatomy(RoomBodyMap,monitor.VisibleLimbLoss);
                var hit = AnatomyMap.HitTest(RoomBodyMap,_pointer,monitor.VisibleLimbLoss);
                if (Pressed(RoomBodyMap,GUIContent.none,GUIStyle.none,
                    hit != _recoverySite && hit != BodyPart.None ? "doctor-exam-cloth" : null))
                    _recoverySite=hit;
            }
            DrawRoomBodyTargets(monitor,ref _recoverySite,GUI.enabled,
                phase == SentinelPhase.Airway && !view.HandsBusy && (!procedure.Corrected || !monitor.PulseAssessed) ?
                    BodyPart.RightHand : BodyPart.None,
                phase == SentinelPhase.Airway && !procedure.Corrected ? BodyPart.Chest : BodyPart.None);
            if (AnatomyVisible && Event.current.type==EventType.Repaint)
            {
                _anatomy.Draw(RoomBodyMap,_recoverySite,null,ExamFocus(monitor,BodyPart.None),monitor.VisibleLimbLoss);
                DrawExamMarkers(RoomBodyMap,monitor);
            }
            float railTop = ward ? 100 : 328;
            if (_recoverySite != BodyPart.None)
            {
                DrawStatusPlate(new Rect(20,railTop,193,27),PartName(_recoverySite));
                string localText = monitor.BodyExamAt >= 0 ? ExamFindingText(monitor.LastBodyFinding(_recoverySite)) :
                    Texts.T(procedure.Finding.Length == 0 ? "Use Body exam to check all sites." : procedure.Finding);
                // R4 item 3: on Jackson's manikin the wrist is the drill's pulse bulb, not a patient's pulse.
                if (_recoverySite == BodyPart.RightHand && monitor.RecoveryWristChecked)
                    localText+="\n"+Texts.T(practice ? PracticeWrist(procedure) : "Pulse felt here.");
                DrawSiteFinding(new Rect(28,railTop+37,366,76),localText,_small);
            }
            else if (procedure.Finding.Length > 0)
                DrawSiteFinding(new Rect(28,railTop+5,366,76),Texts.T(procedure.Finding),_small);
            var action = new Rect(20,railTop+120,191,40);
            var support = new Rect(219,railTop+120,191,40);
            if (_recoverySite == BodyPart.RightHand)
            {
                if (ProcedureControl(action,Texts.T("Check circulation"),!view.HandsBusy,tone:ControlTone.Assessment))
                    procedure.Wrist();
                if (phase == SentinelPhase.Airway && !procedure.Corrected &&
                    ProcedureControl(support,Texts.T("Refit finger clip"),true,tone:ControlTone.Assessment)) procedure.Correct(true);
            }
            if (_recoverySite == BodyPart.Chest && phase == SentinelPhase.Airway && !procedure.Corrected &&
                ProcedureControl(new Rect(action.x,action.y,action.width+support.width+8,action.height),
                    Texts.T("Assign bag-mask support"),true,tone:ControlTone.Resuscitation))
                procedure.Correct(false);
            if (practice) DrawMorningFileEntry(new Rect(20,ward ? 275 : 505,390,55));
            DrawSentinelConfirmation(chart,procedure);
            DrawBodyExamButton(monitor,procedure.BodyExamIssue,procedure.TryStartBodyExam);
        }

        // R6: "Silva's manikin · on Jackson's recorder" does not fit the 298-unit title plate in either language. The title
        // face keeps his name on the one-row header; the recorder line sits under it in the small face, on the title's
        // left edge. Over the room it is plain, as the Body chart label under it is; over the ward it takes the findings'
        // enamel plate. Either way it ends above that layout's next row.
        internal const string SilvaManikinTitle = "Silva's manikin", SilvaManikinRecorder = "on Jackson's recorder";
        private void DrawSilvaManikinRecorder(bool ward)
        {
            if (ward) DrawSiteFinding(new Rect(28,63,290,23),Texts.T(SilvaManikinRecorder),_small);
            else ReadableLabel(new Rect(22,52,298,23),Texts.T(SilvaManikinRecorder),_small);
        }

        // R6: the first wrist check on Silva's manikin says whose it is, once per save and for the whole of that run;
        // after it the wrist is the drill's pulse bulb again. The second sentence is the Doctor start's, where Silva
        // told the resident on Day 1 that he had fixed that pump.
        internal const string SilvaPump = "The little pump in the wrist still beats.",
            SilvaPumpFixed = "The little pump in the wrist still beats. He fixed that.";
        private SentinelProcedure _silvaPumpRun;
        private string PracticeWrist(SentinelProcedure procedure)
        {
            if (_silvaPumpRun != procedure && DoctorHost.TakeSilvaPumpLine()) _silvaPumpRun = procedure;
            return _silvaPumpRun == procedure ? (DoctorHost.SilvaFixedThePump ? SilvaPumpFixed : SilvaPump) : "Pulse bulb beating.";
        }

        private void DrawSentinelAbort(DoctorSentinel chart,bool practice)
        {
            var panel = new Rect(20,100,390,176);
            if (!DrawWardPlate(panel)) Frame(panel);
            ReadableLabel(new Rect(33,110,364,92),Texts.T(practice
                ? "End this practice run? You can start over later."
                : "Stop the operation? The opened kit and staff booking have been used. Maintenance will continue."),_label);
            if (Control(new Rect(30,216,179,47),Texts.T(practice ? "Keep practicing" : "Keep treating"),true)) _confirmAbort = false;
            if (Control(new Rect(216,216,184,47),Texts.T(practice ? "End practice" : "Stop and hand over"),true,
                tone:practice ? ControlTone.Navigation : ControlTone.Handover))
            {
                chart.Abort();
                _confirmAbort = false;
            }
        }

        private void DrawSentinelConfirmation(DoctorSentinel chart,SentinelProcedure procedure)
        {
            bool ward = InteractiveWard;
            var monitor = procedure.Monitor;
            Rect cuff = ward ? new Rect(465,699,204,38) : new Rect(231,699,182,38);
            if (ProcedureControl(cuff,Texts.T("Measure cuff pressure"),!monitor.View.CuffMeasuring,tone:ControlTone.Assessment))
                procedure.Cuff();
            var phase = procedure.Phase;
            string action = phase switch
            {
                SentinelPhase.Airway => "Confirm transfer checks",
                SentinelPhase.Reassess => "File recovery check",
                SentinelPhase.Sign => "Sign completed observation",
                _ => null
            };
            Rect confirm = ward ? WardFinishAction : WardFinishReason;
            if (action != null && HandoverControl(confirm,Texts.T(action),procedure.CanConfirm))
            {
                chart.Confirm(phase);
                if ((phase == SentinelPhase.Reassess && procedure.Phase == SentinelPhase.FinalWatch) ||
                    (phase == SentinelPhase.Sign && procedure.Phase == SentinelPhase.Cured))
                    _audio.AnimationCue("doctor-marker-stroke");
            }
            string reason = action == null || procedure.CanConfirm || procedure.Phase != phase ? null : phase switch
            {
                SentinelPhase.Airway when !procedure.Corrected => "After the move, check the finger clip and breathing.",
                SentinelPhase.Airway when !procedure.ChestChecked => "Use Body exam to check all sites.",
                SentinelPhase.Airway => "Check the wrist for a pulse.",
                SentinelPhase.Reassess when !procedure.ChestChecked && procedure.FreshPressure => "Pressure recorded. Use Body exam to check chest rise.",
                SentinelPhase.Reassess when !procedure.ChestChecked => "Repeat Body exam, then take a fresh cuff reading.",
                _ => "Repeat the cuff pressure before handover."
            };
            string thought = monitor.BodyExamRunning ? ExamThought(monitor) :
                monitor.View.CuffMeasuring ? CareThought("Measuring blood pressure.") :
                reason != null ? Texts.T(reason) :
                phase == SentinelPhase.Airway ? Texts.T("Confirm transfer checks") :
                phase == SentinelPhase.Reassess ? Texts.T("Checks complete. File the recovery check.") :
                procedure.Filed ? Texts.T("Both observations are on file. Review and sign.") : null;
            if (thought != null) DrawDoctorThought(HintBox,thought,_thoughtTop,_thoughtRight);
        }
    }
}
