using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        // Navigation is a projection of the current visit. It never advances or rewinds the simulation.
        private enum WorkArea { Site, Tests, Care, Support, Rescue, Preferences, Shortcuts }
        private enum Shortcut { Cuff, Pulse, Chart, Tracing, Scan, Lab, Pump, Oxygen, Monitor, Medicine, None }
        private const string WorkSetting = "clinic.workbench.";
        private const int ManualRescue = 1, HideGuidance = 2, ShowPinned = 4, QuietPaper = 8;
        private ClinicSession _workVisit;
        private bool _workShop, _wasUrgent;
        private WorkArea _workArea;
        private int _workSettings, _workSlot;
        private readonly Shortcut[] _shortcuts = { Shortcut.Cuff, Shortcut.Tracing, Shortcut.Chart };
        private string _workNotice;
        private double _workNoticeUntil;
        private WorkLocation? _resumeAfterRescue;
        private bool Workflow => _session != null && LiveCare && !HasSilvaVisit && !_caseLibrary &&
            !_sentinelOpen && WardUpright;
        private bool WorkPanel => Workflow && (_criticalOpen || QuickCareOpen || _defibOpen || _compressorOpen) &&
            !_chestPadsOpen && !_wardChartOpen && _session.ActiveProcedure==null && !_diagnosisOpen &&
            !_trayOpen && !_chaseReferralOpen;

        private bool WorkFlag(int option) => (_workSettings & option) != 0;

        private struct WorkLocation
        {
            internal WorkArea Area;
            internal BodyPart Site;
            internal AccessoryFace Accessory;
            internal bool Chart, Instrument, Drugs, Handbook, Defib, Compressor, Transfer;
            internal bool Diagnosis, EarlierExam;
            internal int CarePage, ExamStart, PatientPage, CompanionPage, DoctorPage;
            internal int Sheet;
            internal WardChartPage Page;
            internal int Device;
            internal CareStrip Strip;
            internal int Lead;
            internal bool Later;
        }

        private bool VacantPreferences => InteractiveWard && VacantShopBed &&
            (_workArea==WorkArea.Preferences || _workArea==WorkArea.Shortcuts);

        private void LoadWorkSettings()
        {
            _workSettings = _shopContext ? ModHelper.GetModDataInt(DoctorMod.ModId,WorkSetting+"options",0) & 15 : 0;
            for (int i=0; i<_shortcuts.Length; i++)
            {
                var initial = i == 0 ? Shortcut.Cuff : i == 1 ? Shortcut.Tracing : Shortcut.Chart;
                string value = _shopContext ? ModHelper.GetModData(DoctorMod.ModId,WorkSetting+i,"") : "";
                _shortcuts[i] = Enum.TryParse<Shortcut>(value,out var s) && Enum.IsDefined(typeof(Shortcut),s) ? s : initial;
            }
        }

        private void PrepareWorkflow()
        {
            if (!Workflow) return;
            if (_workVisit != _session || _workShop != _shopContext)
            {
                bool load = _workVisit == null || _workShop != _shopContext;
                _workVisit = _session;
                _workShop = _shopContext;
                _workArea = WorkArea.Site;
                _resumeAfterRescue = null;
                _wasUrgent = false;
                _workNotice = null;
                _workNoticeUntil = 0;
                _workSlot = 0;
                if (load) LoadWorkSettings();
            }
            if (Paused || _hostPaused || _confirmReset || !ControlsAvailable) return;
            // Only a *new, witnessed* deterioration may change focus, and never in mid-gesture.
            bool urgent = _observedCritical && !_session.PowerNeedsIsolation;
            if (_session.ActiveProcedure != null || _chestPadsOpen ||
                _manualShockConfirmation || _turningEnergy || GUIUtility.hotControl != 0) return;
            if (!urgent)
            {
                // If the patient settled during a device interaction, wait until the panel
                // is closed. A manually opened rescue face stays until the player returns.
                if (_wasUrgent && _resumeAfterRescue != null && _workArea == WorkArea.Rescue)
                {
                    if (WorkBusy) return;
                    ResumeWork();
                }
                _wasUrgent = false;
                return;
            }
            if (_wasUrgent) return;
            _wasUrgent = true;
            if (!WorkFlag(ManualRescue) && _workArea != WorkArea.Rescue && !_defibOpen && !_compressorOpen &&
                !(_criticalOpen && (WardVentilatorFace || WardPumpFace || _criticalPage==(int)WardInstrument.Ecmo)))
                EnterRescue();
        }

        private bool WorkBusy => _criticalOpen || _defibOpen || _compressorOpen || _chestPadsOpen || _handbookOpen ||
            _wardChartOpen || _trayOpen || _diagnosisOpen || QuickCareOpen || CareReviewOpen || _session.ActiveProcedure != null;

        private void LeaveWorkFace()
        {
            if (_handbookOpen) CloseHandbook(false);
            // A zoomed strip normally consumes one Back just to zoom out.
            // Changing work area must leave the complete paper in one action.
            if (_stripFromPatientFile) ResetReviewStripDetail();
            if (CareReviewOpen) CloseCareReview();
            if (_wardChartOpen) CloseWardChart();
            if (_defibOpen) ReleaseEnergyDial();
            if (_chestPadsOpen) CloseChestPadPlacement();
            _defibOpen = _manualShockConfirmation = _compressorOpen = _criticalOpen = false;
            _confirmEcmoWithdrawal = _returnAfterBloodConfirmation = false;
            _trayOpen = _diagnosisOpen = _bodyExamListOpen = _chaseReferralOpen = false;
            _traySelection = null;
            _selectedTreatment = null;
            _selectedMedicineLot = null;
            _deviceNotice = "";
            if (QuickCareOpen) CloseQuickCare();
            CloseAccessoryFace();
            _workNotice = null;
        }

        private void EnterRescue()
        {
            if (_workArea != WorkArea.Rescue)
                _resumeAfterRescue = new WorkLocation {
                    Area=_workArea, Site=_selectedPart, Accessory=_accessoryFace, Chart=_wardChartOpen,
                    Page=_wardChartPage, Instrument=_criticalOpen,
                    Diagnosis=_diagnosisOpen, EarlierExam=_showEarlierBodyExam,
                    CarePage=_wardCarePage, ExamStart=_bodyExamReportStart,
                    PatientPage=_wardPatientNotes.Page, CompanionPage=_wardCompanionNotes.Page,
                    DoctorPage=_wardDoctorNotes.Page,
                    Device=_criticalPage, Drugs=QuickCareOpen, Handbook=_handbookOpen, Sheet=_handbookPage,
                    Compressor=_compressorOpen, Defib=_defibOpen, Transfer=_chaseReferralOpen,
                    Strip=_stripFromPatientFile && _reviewStripIndex>=0 && _reviewStripIndex<_session.CareJournal.Strips.Count ?
                        _session.CareJournal.Strips[_reviewStripIndex] : null,
                    Lead=_reviewLead, Later=_laterLeadWindow
                };
            if (_session.ActiveProcedure != null) CancelLocalProcedure();
            LeaveWorkFace();
            _workArea = WorkArea.Rescue;
        }

        private void ResumeWork()
        {
            var previous = _resumeAfterRescue;
            _resumeAfterRescue = null;
            LeaveWorkFace();
            _workArea = previous?.Area ?? WorkArea.Site;
            if (!previous.HasValue) return;
            var place = previous.Value;
            _selectedPart = place.Site!=BodyPart.None && _session.SiteAbsent(place.Site) ? BodyPart.None : place.Site;
            if (place.Chart)
            {
                OpenWardChart();
                _wardChartPage=place.Page;
                _wardCarePage=place.CarePage;
                _bodyExamReportStart=place.ExamStart;
                _showEarlierBodyExam=place.EarlierExam;
                _wardPatientNotes.Page=place.PatientPage;
                _wardCompanionNotes.Page=place.CompanionPage;
                _wardDoctorNotes.Page=place.DoctorPage;
                _diagnosisOpen=place.Diagnosis && _session.NeedsWorkingDiagnosis;
            }
            else if (place.Defib && _defibId!=null && DefibPadsAttached) OpenWardDefibrillator();
            else if (place.Compressor && (_session.CompressorAttached || _session.CompressorFitting || HasCompressorDevice)) OpenCompressorPanel();
            else if (place.Transfer) _chaseReferralOpen=true;
            else if (place.Instrument)
            {
                if (place.Device<(int)WardInstrument.Diagnostics) OpenWorkInstrument(place.Device);
                else OpenWardInstrument((WardInstrument)place.Device);
            }
            // A stale dose, shock or withdrawal confirmation is never replayed.
            else if (place.Drugs) OpenQuickCare(QuickPanel.Medicines);
            else if (place.Accessory != AccessoryFace.Dressing) _accessoryFace=place.Accessory;
            if (place.Strip!=null)
            {
                var strips=_session.CareJournal.Strips;
                for (int i=0;i<strips.Count;i++)
                {
                    if (strips[i]!=place.Strip) continue;
                    OpenCurrentStrips(place.Strip.Kind);
                    _reviewStripIndex=i;
                    _reviewLead=place.Lead;
                    _laterLeadWindow=place.Later;
                    break;
                }
            }
            if (place.Handbook && HandbookAvailable && _handbook!=null)
            {
                OpenHandbook(_handbook);
                _handbookPage=place.Sheet;
            }
        }

        private void ChooseArea(WorkArea area)
        {
            LeaveWorkFace();
            _resumeAfterRescue = null;
            _testsHere=false;
            _workArea = area;
        }

        private void SelectWorkSite(BodyPart previous)
        {
            if (!Workflow) return;
            if (_criticalOpen && WardPumpFace &&
                (_selectedPart == BodyPart.LeftForearm || _selectedPart == BodyPart.RightForearm))
            {
                var next=_selectedPart;
                _selectedPart=previous;
                SelectWardAccess(next);
                return;
            }
            if (QuickCareOpen && (_quickPanel == QuickPanel.Medicines || _quickPanel == QuickPanel.Dose) &&
                (_selectedPart == BodyPart.LeftForearm || _selectedPart == BodyPart.RightForearm))
            {
                if (_session.ForearmAccessIssue(_selectedPart) is string reason)
                {
                    _selectedPart=previous;
                    _quickNotice=reason;
                    return;
                }
                _quickAccess = _selectedPart;
                _quickConfirmExtra = null;
                _quickNotice = null;
                return;
            }
            ChooseArea(WorkArea.Site);
        }

        private string ActiveWorkNotice => _session.View.Time<_workNoticeUntil ? _workNotice : null;

        private void WorkNotice(string message, double seconds = 4)
        {
            _workNotice = message;
            _workNoticeUntil = _session.View.Time + seconds;
        }

        private string WorkIssue(string issue)
        {
            string reason=Texts.T(issue);
            if (issue is "Connect ECG first." or "Attach the ECG at the chest.")
                return EquipmentIssue(ClinicalAction.AttachEcg) is string needed ? WorkIssue(needed) :
                    Texts.T("Connect the ECG leads at Chest or under Tests.");
            if (!_shopContext || HasCriticalDrill) return reason;
            if (issue==NeedCell) return Format("{0} Check the device's power slot on the rack.",reason);
            if (issue is NeedMonitor or "Fit a pressure cuff." or "Fit a finger probe." or "Fit a bag and mask." or
                "Fit the syringe tray." or NeedGlucoseSampler or "Fit a defibrillator." or "Fit a manual defibrillator." or
                "Fit a thermometer to the bedside rack." or "Fit an M3 or M4 monitor." or "Fit an M4 monitor." or
                "Fit the microscope cradle beside the surgery core." ||
                issue==Format("Fit {0} to the bedside rack.",Texts.T("Infusion pump")) ||
                issue==Format("Fit {0} to the bedside rack.",Texts.T("Blood station")))
                return Format("{0} Check the equipment rack. The medical supplier sells devices.",reason);
            if (issue is "Out of stock" or "A sealed pack and a syringe are needed." or ClinicSession.DrainKitMissing or
                "No eligible stock is reserved.")
                return SupplyAdvice(reason);
            return reason;
        }

        private string SupplyAdvice(string reason)
        {
            // Only offer a route that is actually live in the footer.
            if (!_session.DischargeInShop && !_session.ChaseDispatch && !_session.OneRideVisit &&
                !_session.ExitDecision.booked && CanOfferTransport(out var canCall) && canCall)
                return Format("{0} You can call Medbay below.",reason);
            return Format("{0} Check shop stock or restock at the Night Desk.",reason);
        }

        private string WorkStage()
        {
            if (_workArea == WorkArea.Rescue) return "Resuscitating";
            var v = _session.View;
            var exit = _session.ExitDecision;
            if (exit.ready || exit.staffed) return "Disposition";
            if (v.Stage == ClinicStage.Recovery || WatchRemaining > .001 ||
                _session.FindingAfterDose != null) return "Reassessment";
            if (v.CprActive || _session.VentilatorRunning || _session.EcmoRunning || !String.IsNullOrEmpty(_session.WorkingDiagnosis) ||
                _session.BagRemaining(false)>0 || _session.BagRemaining(true)>0) return "Treatment";
            return _session.BodyExamAt >= 0 || v.SuccessfulCuffReadings>0 || v.EcgConnected || v.OximeterConnected ||
                _session.PulseAssessed ? "Focused assessment" : "Initial assessment";
        }

        // Both resuscitation units have 454-pixel panels. Move them intact, including the
        // dial, the animated press and the keys, below the navigation instead of over the tower.
        private Rect MobileFace(float x,float y,float w,float h) => Workflow ?
            new Rect(x-796,y-323,w,h) : new Rect(x,y,w,h);

        private static readonly Rect RescueKey = new Rect(508,12,120,34);

        private void DrawRescueKey(bool active)
        {
            if (Control(RescueKey,Texts.T("Emergency"),active,tone:ControlTone.Resuscitation)) EnterRescue();
        }

        private void DrawWorkVitals()
        {
            var phase = new Rect(19,13,189,33);
            DrawSingleLineStatusPlate(phase,Texts.T(WorkStage())+"   "+_clock);
            var message = new Rect(212,12,291,36);
            string alert = String.IsNullOrEmpty(_clinicalAlert) ? _technicalAlert : _clinicalAlert;
            if (!String.IsNullOrEmpty(alert)) DrawAlertPlate(message,alert,_observedCritical);
            else DrawSingleLineStatusPlate(message,Texts.T(_shopContext ? "Resuscitation bed" : "Practice bed"));
            DrawBedsideLamp(new Rect(680,62,115,30));
            if (_session.View.CprActive) DrawCompressionCue(new Rect(431,49,243,47));
        }

        private void DrawWorkflowHeader(bool active)
        {
            DrawWorkVitals();
            bool back = _workArea == WorkArea.Rescue && !WorkBusy;
            if (Control(RescueKey,Texts.T(back ? "Resume task" : "Emergency"),active,
                tone:back ? ControlTone.Navigation : ControlTone.Resuscitation))
            {
                if (back) ResumeWork();
                else EnterRescue();
            }
            bool options = _workArea == WorkArea.Preferences || _workArea == WorkArea.Shortcuts;
            if (Control(new Rect(632,12,116,34),Texts.T(options ? "Back to care" : "Shortcuts"),
                active && !_chestPadsOpen && _session.ActiveProcedure==null))
                ChooseArea(options ? WorkArea.Site : WorkArea.Preferences);
        }

        private void DrawWorkTabs(bool active)
        {
            for (int i=0;i<4;i++)
            {
                var area = i == 0 ? WorkArea.Tests : i == 1 ? WorkArea.Care : i == 3 ? WorkArea.Support : WorkArea.Site;
                var rect = new Rect(20+i*102,59,98,36);
                string caption=Texts.T(i==0 ? "Tests" : i==1 ? "Procedures" : i==2 ? "Medicines" : "Support");
                int instrumentTab = _criticalPage switch
                {
                    0 or (int)WardInstrument.Diagnostics => 0,
                    1 or 3 => 1,
                    2 => 2,
                    _ => 3
                };
                bool selected=_criticalOpen ? i==instrumentTab : i==2 ? QuickCareOpen :
                    !WorkBusy && (_workArea==area || i==0 && AccessoryAtSite && _accessoryFace!=AccessoryFace.Dressing);
                if (Control(rect,caption,active,tone:i==0 ? ControlTone.Assessment :
                    i==3 ? ControlTone.Navigation : ControlTone.Treatment))
                {
                    bool wasQuick=QuickCareOpen;
                    bool mainPanel=selected && !WorkBusy && !AccessoryAtSite;
                    ChooseArea(mainPanel ? WorkArea.Site : area);
                    if (i==2 && !wasQuick) OpenQuickCare(QuickPanel.Medicines);
                }
                if (selected) Fill(new Rect(rect.x+5,rect.yMax-4,rect.width-10,2),EcgInk);
                if (i==0 && active && !selected && !WorkBusy && GuideArterial && !(_workArea==WorkArea.Site && ForearmLineVisible) &&
                    Event.current.type==EventType.Repaint && WorkHighlight())
                    DrawWardFocus(rect,BedsideHighlightInk);
            }
        }

        private bool DrawWorkArea(bool active)
        {
            if (_session.PowerNeedsIsolation || _workArea==WorkArea.Site || AccessoryAtSite) return false;
            if (_workArea==WorkArea.Preferences || _workArea==WorkArea.Shortcuts)
            {
                DrawWorkPreferences(active);
                return true;
            }
            bool rescue = _workArea==WorkArea.Rescue;
            if (!rescue)
            {
                DrawSingleLineStatusPlate(new Rect(20,100,193,30),_selectedPart == BodyPart.None ?
                    Texts.T("Select a site on the patient.") : PartName(_selectedPart));
                if (Control(new Rect(222,100,_workArea==WorkArea.Tests && _selectedPart!=BodyPart.None ? 92 : 198,30),Texts.T("Site actions"),active,
                    _selectedPart==BodyPart.None ? "Select a site on the patient." : null)) ChooseArea(WorkArea.Site);
            }
            switch (_workArea)
            {
                case WorkArea.Tests: DrawWorkTests(active); break;
                case WorkArea.Care: DrawWorkProcedures(active); break;
                case WorkArea.Rescue:
                case WorkArea.Support: DrawWorkSupport(active,rescue); break;
            }
            return true;
        }

        private Rect WorkButton(int index) => new Rect(20+index%3*152,140+index/3*43,147,38);

        private void WorkCuff(BodyPart site=BodyPart.None)
        {
            if (site==BodyPart.None)
                site = _cuffWrappedAt!=BodyPart.None ? _cuffWrappedAt :
                    _selectedPart is BodyPart.LeftUpperArm or BodyPart.RightUpperArm ? _selectedPart : _session.PreferredUpperArm;
            string issue=EquipmentIssue(ClinicalAction.MeasureCuff) ?? _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,site);
            if (issue!=null && !_session.View.CuffMeasuring) { WorkNotice(WorkIssue(issue),6); return; }
            ChooseArea(WorkArea.Site);
            _selectedPart=site;
            _accessoryFace=AccessoryFace.Cuff;
        }

        private bool _testsHere;
        private readonly int[] _testSlots=new int[12];

        private BodyPart CuffTarget => _selectedPart is BodyPart.LeftUpperArm or BodyPart.RightUpperArm ?
            _selectedPart : _cuffWrappedAt!=BodyPart.None ? _cuffWrappedAt : _session.PreferredUpperArm;

        private BodyPart TestTarget(int index) => index switch
        {
            0 => CuffTarget,
            1 or 2 or 6 => WorkTestSite(CriticalAction.SampleGlucose),
            3 or 4 => BodyPart.Chest,
            5 => WorkTestSite(CriticalAction.Scan),
            7 or 8 => WardAccessSite(),
            9 => BodyPart.Head,
            _ => BodyPart.None
        };

        // Keep the whole list one tap away. Anatomical order never depends on a hidden diagnosis.
        private void DrawWorkTests(bool active)
        {
            var site=_selectedPart;
            bool local=site!=BodyPart.None;
            if (local && Control(new Rect(319,100,152,30),Texts.T(_testsHere ? "All tests" : "This site only"),active))
                _testsHere=!_testsHere;
            int count=0;
            if (local)
                for (int i=0;i<10;i++)
                    if (TestTarget(i)==site) _testSlots[count++]=i;
            if (!local || !_testsHere)
                for (int i=0;i<12;i++)
                    if (!local || TestTarget(i)!=site) _testSlots[count++]=i;
            for (int slot=0;slot<count;slot++)
            {
                int id=_testSlots[slot];
                var part=TestTarget(id);
                var box=WorkButton(slot);
                if (part!=BodyPart.None)
                {
                    DrawTestBadge(box,part,local && part==site);
                    box.x+=19;
                    box.width-=19;
                    if (box.Contains(_pointer) || new Rect(box.x-19,box.y,19,box.height).Contains(_pointer))
                        _hoverReason=part==site ? PartName(part) : Format("Switch to {0}",PartName(part));
                }
                DrawTestChoice(id,box,active);
                if (_workArea!=WorkArea.Tests || _selectedPart!=site || WorkBusy) break;
            }
        }

        private void DrawTestBadge(Rect box,BodyPart part,bool here)
        {
            if (Event.current.type!=EventType.Repaint) return;
            Fill(new Rect(box.x,box.y,19,box.height),GlassBlack);
            float x=box.x+9, y=box.y+7;
            Color faint=new Color(.43f,.55f,.50f,1);
            void Pixel(int dx,int dy,int w,int h,BodyPart at) =>
                Fill(new Rect(x+dx,y+dy,w,h),at==part ? (here ? EcgInk : Ink) : faint);
            Pixel(-2,0,5,4,BodyPart.Head);
            Pixel(-3,5,7,5,BodyPart.Chest);
            Pixel(-2,10,5,4,BodyPart.Abdomen);
            for (int side=0;side<2;side++)
            {
                int arm=side==0 ? -7 : 5, leg=side==0 ? -3 : 1;
                Pixel(arm,5,3,4,side==0 ? BodyPart.RightUpperArm : BodyPart.LeftUpperArm);
                Pixel(arm,10,3,3,side==0 ? BodyPart.RightForearm : BodyPart.LeftForearm);
                Pixel(arm,14,3,3,side==0 ? BodyPart.RightHand : BodyPart.LeftHand);
                Pixel(leg,15,3,4,side==0 ? BodyPart.RightThigh : BodyPart.LeftThigh);
                Pixel(leg,20,3,3,side==0 ? BodyPart.RightLowerLeg : BodyPart.LeftLowerLeg);
                Pixel(leg,24,3,2,side==0 ? BodyPart.RightFoot : BodyPart.LeftFoot);
            }
        }

        private void DrawTestChoice(int id,Rect box,bool active)
        {
            switch(id)
            {
                case 0:
                    if (Control(box,Texts.T("Open pressure cuff"),active,EquipmentIssue(ClinicalAction.MeasureCuff),
                        tone:ControlTone.Assessment)) WorkCuff(CuffTarget);
                    break;
                case 1:
                    if (Control(box,_assess.text,active,tone:ControlTone.Assessment)) WorkSensor(ClinicalAction.AssessPulse);
                    break;
                case 2:
                    if (Control(box,_attachOx.text,active && !_session.View.OximeterConnected,
                        EquipmentIssue(ClinicalAction.AttachOximeter),tone:ControlTone.Assessment)) WorkSensor(ClinicalAction.AttachOximeter);
                    break;
                case 3:
                    if (Control(box,_session.View.EcgConnected ? _connections.text : _attachEcg.text,active,
                        EquipmentIssue(ClinicalAction.AttachEcg),tone:ControlTone.Assessment))
                        WorkSensor(_session.View.EcgConnected ? ClinicalAction.CheckConnections : ClinicalAction.AttachEcg);
                    break;
                case 4: DrawChestTwelveLead(box,active); break;
                case 5: WorkTest(box,CriticalAction.Scan,active); break;
                case 6: WorkTest(box,CriticalAction.SampleGlucose,active); break;
                case 7: WorkTest(box,CriticalAction.SampleChemistry,active); break;
                case 8: WorkTest(box,CriticalAction.Arterial,active); break;
                case 9:
                    if (Control(box,Texts.T("Open thermometer"),active,
                        _session.TemperatureMode != ThermometerMode.None ? null :
                        _fitted[ThermalMonitorSlot] ? ThermalPowerIssue : "Fit a thermometer to the bedside rack.",tone:ControlTone.Assessment))
                    {
                        ChooseArea(WorkArea.Site);
                        _selectedPart=BodyPart.Head;
                        _accessoryFace=AccessoryFace.Thermometer;
                    }
                    break;
                case 10: DrawWorkExamLink(box,active); break;
                case 11:
                    if (Control(box,Texts.T("Monitor"),active,_model>=2 ? null : MonitorIssue))
                        OpenWardInstrument(WardInstrument.Diagnostics);
                    break;
            }
        }

        private void WorkSensor(ClinicalAction action)
        {
            ChooseArea(WorkArea.Site);
            _selectedPart=action==ClinicalAction.AssessPulse || action==ClinicalAction.AttachOximeter ?
                WorkTestSite(CriticalAction.SampleGlucose) : BodyPart.Chest;
            Act(action);
        }

        private BodyPart WorkTestSite(CriticalAction action) => action switch
        {
            CriticalAction.SampleGlucose => _selectedPart is BodyPart.LeftHand or BodyPart.RightHand && !_session.SiteAbsent(_selectedPart) ?
                _selectedPart : _session.PreferredFinger,
            CriticalAction.SampleChemistry or CriticalAction.Arterial => WardAccessSite(),
            CriticalAction.TwelveLead => BodyPart.Chest,
            CriticalAction.Scan when _selectedPart==BodyPart.None => BodyPart.Chest,
            _ => _selectedPart
        };

        private bool ForearmLineVisible => Workflow && _selectedPart is BodyPart.LeftForearm or BodyPart.RightForearm &&
            WardFitted(CriticalGear.Arterial) && !_session.ArtConnected;
        private bool GuideArterial => Workflow && !_observedCritical &&
            _session.View.HandoverReason=="Connect and zero the arterial transducer." &&
            !_session.View.CuffMeasuring && _session.MachineSeconds(CriticalAction.Arterial)<=0;

        private bool GuideInfusion
        {
            get
            {
                if (!Workflow || _observedCritical || _session.View.CuffMeasuring) return false;
                string reason=_session.View.HandoverReason;
                if (reason!=ClinicSession.InfusionCue && !(_session.BleedNeedsFlow && reason==_session.BleedCue &&
                    _session.BleedFlowCue==ClinicSession.InfusionCue)) return false;
                return _session.MachineSeconds(CriticalAction.Pump)<=0 &&
                    (WardFitted(CriticalGear.Pump) || WardFitted(CriticalGear.BloodStation)) &&
                    CriticalEquipmentIssue(CriticalAction.Pump)==null && HasStock("clearflow") &&
                    _session.CriticalActionIssue(CriticalAction.Pump,WardAccessSite())==null;
            }
        }

        // Keep a newly discovered complication next to its site. Calls and
        // handover must stay available while the player investigates it.
        private bool WorkBleedAtSite => Workflow && _workArea==WorkArea.Site && !WorkBusy &&
            !AccessoryAtSite && !_session.PowerNeedsIsolation && !_session.View.CuffMeasuring &&
            (_session.BleedLab || _session.BleedScan || _session.CanSecureBleed) &&
            _session.CurrentBleedFinding(_selectedPart)!=null;

        private void DrawWorkBleedAction(bool active)
        {
            var rect=new Rect(220,99,203,32);
            bool secure=_session.CanSecureBleed;
            var action=_session.BleedLab ? CriticalAction.SampleChemistry : CriticalAction.Scan;
            string label=secure ? (_session.BleedKind==ReturnBleed.Loose ?
                "Secure dressing edge" : "Use station clotting pack") :
                _session.BleedLab ? "Test clotting" : "Scan abdomen";
            string issue=secure ? null : CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
            if (ProcedureControl(rect,Texts.T(label),active,issue,
                tone:secure ? ControlTone.Treatment : ControlTone.Assessment))
            {
                if (!secure) RunCritical(action);
                else if (_session.SecureBleed(_selectedPart)) { ShowProcedureResult(); RefreshText(); }
            }
            if (active && issue==null && !_observedCritical && !GuideInfusion && !GuideArterial &&
                Event.current.type==EventType.Repaint && WorkHighlight())
                DrawWardFocus(rect,BedsideHighlightInk);
        }

        private void WorkTest(Rect target,CriticalAction action,bool active)
        {
            var site=WorkTestSite(action);
            string stock=ClinicSession.StockFor(action);
            string gear=CriticalEquipmentIssue(action);
            string issue=gear ?? _session.CriticalActionIssue(action,site) ?? CriticalStockIssue(action,stock);
            int seconds=_session.MachineSeconds(action);
            string caption=Texts.T(CriticalCaption(action));
            if (seconds>0) caption+=" · "+Format("{0}s",seconds);
            bool pressed=ProcedureControl(target,caption,active,issue,tone:ProcedureTone(action),
                hardware:gear!=null && gear!="No eligible stock is reserved.");
            if (active && issue==null && action==CriticalAction.Arterial && GuideArterial &&
                Event.current.type==EventType.Repaint && WorkHighlight())
                DrawWardFocus(target,BedsideHighlightInk);
            if (!pressed) return;
            _selectedPart=site;
            if (stock!=null || action==CriticalAction.DeferRevision)
            {
                OpenWorkInstrument(2);
                SelectCriticalTreatment(action);
                return;
            }
            RunCritical(action);
        }

        private void DrawWorkProcedures(bool active)
        {
            var sites=QuickDressingSites();
            bool pressure=sites.Count==1 && QuickNeedsPressure(sites[0]);
            string caption=Texts.T(pressure ? ClinicSession.HoldPressureCaption : QuickDressingName);
            if (sites.Count==1 && TryQuickWrap(sites[0],out var wrap) && wrap.Graft)
                caption=Texts.T("Fish skin")+" · "+wrap.Price;
            if (Control(WorkButton(0),caption,active,
                sites.Count==0 ? "No observed wound has an available dressing." : null,tone:ControlTone.Treatment))
            {
                if (sites.Count==1) { _workArea=WorkArea.Site; StartQuickDressing(sites[0]); }
                else OpenQuickCare(QuickPanel.DressingSite);
            }
            if (Control(WorkButton(1),Texts.T("Treat this site"),active,_selectedPart==BodyPart.None ?
                "Select a site on the patient." : null,tone:ControlTone.Treatment)) ChooseArea(WorkArea.Site);
            if (_selectedPart!=BodyPart.None && _session.LocalProcedure(_selectedPart) is CriticalAction procedure)
                WorkTest(WorkButton(2),procedure,active);
            else if (Control(WorkButton(2),Texts.T("View chart"),active)) OpenWardChart();
            DrawWorkPump(WorkButton(3),active);
            if (Control(WorkButton(4),Texts.T("Treatment tray"),active)) OpenWorkInstrument(2);
            if (Control(WorkButton(5),Texts.T("More procedures"),active)) OpenWorkInstrument(1);
            if (Control(WorkButton(6),Texts.T("Exposure & transport"),active)) OpenWorkInstrument(3);
            if (_session.PrintSamples!=null) DrawReadTwelveLeads(WorkButton(7),active);
            DrawEpinephrineShortcut(WorkButton(8),active);
        }

        private void OpenWorkInstrument(int page)
        {
            OpenWardInstrument(WardInstrument.Diagnostics);
            _criticalPage=page;
        }

        private string WorkPumpIssue => WardFitted(CriticalGear.Pump) || WardFitted(CriticalGear.BloodStation) ?
            null : CriticalEquipmentIssue(CriticalAction.Pump,acquiring:false);

        private void DrawWorkPump(Rect rect,bool active)
        {
            if (Control(rect,Texts.T("Pump / blood"),active,WorkPumpIssue))
                OpenWardInstrument(WardInstrument.Pump);
        }

        private void DrawWorkSupport(bool active,bool rescue)
        {
            if (rescue) DrawSingleLineStatusPlate(new Rect(20,100,402,31),Texts.T("Emergency controls"));
            if (Control(WorkButton(0),Texts.T(_session.View.ManualDefibrillator ? "Manual defib" : "AED"),active,_defibId==null ?
                "Fit a defibrillator to the bedside rack." : null,tone:ControlTone.Resuscitation)) OpenWardDefibrillator();
            DrawChestCompressions(WorkButton(1),active);
            BodyAction(WorkButton(2),_airway,active && !_session.View.AirwaySupported,ClinicalAction.SupportAirway);
            if (Control(WorkButton(3),Texts.T("Ventilator"),active,
                WardFitted(CriticalGear.Ventilator) ? null : CriticalEquipmentIssue(CriticalAction.Ventilate,acquiring:false)))
                OpenWardInstrument(WardInstrument.Ventilator,BodyPart.Head);
            DrawWorkPump(WorkButton(4),active);
            if (Control(WorkButton(5),Texts.T("ECMO support"),active,EcmoConsoleVisible ? null :
                "Fit ECMO to the bedside rack.")) OpenWardInstrument(WardInstrument.Ecmo);
            if (Control(WorkButton(6),Texts.T("Monitor"),active,_model>=2 ? null : MonitorIssue))
                OpenWardInstrument(WardInstrument.Diagnostics);
            if (Control(WorkButton(7),_assess.text,active && _session.PulseSeconds==0,tone:ControlTone.Assessment))
            {
                _selectedPart=_session.PreferredFinger;
                Act(ClinicalAction.AssessPulse);
            }
            if (active && UrgentPulse && _session.PulseSeconds==0 && Event.current.type==EventType.Repaint && WorkHighlight())
                DrawWardFocus(WorkButton(7),BedsideHighlightInk);
            if (!DrawEpinephrineShortcut(WorkButton(8),active) &&
                Control(WorkButton(8),Texts.T("Medicine list"),active)) OpenQuickCare(QuickPanel.Medicines);
            if (Control(WorkButton(9),Texts.T("Open pressure cuff"),active,EquipmentIssue(ClinicalAction.MeasureCuff)))
                WorkCuff();
            if (Control(WorkButton(10),Texts.T("More procedures"),active)) OpenWorkInstrument(1);
            if (Control(WorkButton(11),Texts.T("View chart"),active)) OpenWardChart();
        }
    }
}
