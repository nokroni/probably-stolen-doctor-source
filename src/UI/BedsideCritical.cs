using System;
using System.Collections.Generic;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private int _criticalPage;
        private bool _criticalOpen, _caseLibrary;
        private CriticalAction? _selectedTreatment;
        private bool _returnAfterBloodConfirmation;
        private Action _criticalDrillDone;
        private readonly WaveformTexture _arterialTrace = WaveformTexture.Live(ArterialInk, true, AuxiliaryTraceWidth, AuxiliaryTraceHeight);
        private readonly WaveformTexture _co2Trace = WaveformTexture.Live(CapnographyInk, true, AuxiliaryTraceWidth, AuxiliaryTraceHeight, fillBelow:true);
        private readonly double[] _auxSamples = new double[TraceSamples];
        private readonly double[] _capnogramSamples = new double[18 * ClinicSession.WaveformSampleRate];
        private string _deviceNotice = "";
        private const CriticalGear EveryDevice = CriticalGear.TwelveLead | CriticalGear.Manual | CriticalGear.Arterial |
            CriticalGear.Pump | CriticalGear.Ventilator | CriticalGear.BloodStation | CriticalGear.Ultrasound |
            CriticalGear.Surgery | CriticalGear.Monitor3 | CriticalGear.Monitor4 | CriticalGear.Laboratory | CriticalGear.Microsurgery;
        private CriticalGear _readyCriticalDevices, _connectedCriticalDevices;
        private readonly Dictionary<CriticalGear,string> _criticalPowerIssues = new Dictionary<CriticalGear,string>();
        private Sprite _naloxIcon, _kitIcon;
        private const string NeedGlucoseSampler = "Fit the glucose sampler.";
        private static readonly int CotIconIndex = Array.FindIndex(DoctorRack.Instruments, item => item.Id == "doctor_second_bed");
        private readonly Sprite[] _criticalPacks = new Sprite[PackIds.Length];
        private bool _loadedCriticalIcons;
        private void LoadCriticalIcons()
        {
            if (_loadedCriticalIcons) return;
            foreach (var mod in ModLoader.Mods)
            {
                if (mod.Manifest == null || mod.Manifest.ID != DoctorMod.ModId || mod.Sprites == null || mod.Sprites.Count == 0) continue;
                mod.Sprites.TryGetValue("doctor_syringe",out _naloxIcon);
                mod.Sprites.TryGetValue("doctor_sterile_kit",out _kitIcon);
                for (int i=0;i<PackIds.Length;i++) mod.Sprites.TryGetValue("doctor_"+PackIds[i],out _criticalPacks[i]);
                _loadedCriticalIcons = true; break;
            }
        }
        private Sprite CriticalGlyph(CriticalAction action)
        {
            var gear = action == CriticalAction.StopVentilator ? CriticalGear.Ventilator : ClinicSession.DeviceFor(action);
            if (gear != CriticalGear.None)
            {
                string id = DoctorCriticalEquipment.Item(gear);
                for (int i=0;i<DoctorRack.Instruments.Length;i++)
                    if (DoctorRack.Instruments[i].Id==id && _icons[i]!=null) return _icons[i];
            }
            int pack = Array.IndexOf(PackIds,ClinicSession.StockFor(action));
            if (pack >= 0) return _criticalPacks[pack] ?? _trayIcon;
            switch (action)
            {
                case CriticalAction.ServiceCircuit: return _icons[3];
                case CriticalAction.SampleGlucose: return _samplerIcon;
                case CriticalAction.GiveAntidote: return _naloxIcon ?? _trayIcon;
                case CriticalAction.DrainChest:
                case CriticalAction.SecureFragment: return _kitIcon;
                default: return null;
            }
        }
        private static readonly string[] LeadNames = {"I","II","III","aVR","aVL","aVF","V1","V2","V3","V4","V5","V6"};
        private static readonly string[] ControlLabels = { "Examine", "Acquire 12-lead", "Connect / zero ART", "Start infusion",
            "Start ventilator", "Stop ventilator", "Capture ultrasound", "Screened blood", "Blue Blood", "Automatic repair",
            "Check glucose", "Check chemistry", "BroadGuard", "GlucoRescue", "PulseLift", "Electrolyte support",
            "Warm patient", "Cool patient", "Reseat circuit", "Isolate service port", "Call Medbay", "SYNC", "Seal exposure kit", "Read exposure label", "Naloxgone", "Secure fragment", "Isolate power", "Discuss consent", "Mark scar outline", "Defer revision" };
        private static readonly CriticalAction[][] DevicePages = {
            new[] {CriticalAction.TwelveLead,CriticalAction.Arterial,CriticalAction.Scan,CriticalAction.SampleGlucose,CriticalAction.SampleChemistry,CriticalAction.InspectExposure},
            new[] {CriticalAction.Pump,CriticalAction.Ventilate,CriticalAction.ServiceCircuit,CriticalAction.Warm,CriticalAction.Cool},
            new[] {CriticalAction.GiveAntimicrobial,CriticalAction.GiveGlucose,CriticalAction.GiveSupport,CriticalAction.GiveElectrolyte,CriticalAction.Blood,CriticalAction.Biogel,CriticalAction.GiveAntidote},
            new[] {CriticalAction.Repair,CriticalAction.ReviewPort,CriticalAction.IsolateExposure,CriticalAction.SecureFragment,CriticalAction.IsolatePower}
        };
        private static readonly CriticalAction[] ElectiveActions = {CriticalAction.AskConsent,CriticalAction.MarkScar,
            CriticalAction.Repair,CriticalAction.DeferRevision};
        private static readonly CriticalAction[] ChestProcedureActions = {
            CriticalAction.Repair,CriticalAction.ReviewPort,CriticalAction.IsolateExposure,CriticalAction.SecureFragment,
            CriticalAction.IsolatePower,CriticalAction.DrainChest
        };
        private static readonly string[] PageNames = {"Diagnostics","Support","Treatment tray","Source / transfer"};
        public bool HasCriticalDrill { get { return _criticalDrillDone != null; } }
        private bool FailedCriticalDrill => HasCriticalDrill && _session.View.Stage == ClinicStage.Failed;
        public void StartCriticalDrill(int index, Action passed)
        {
            if (passed == null || HasDayOneVisit || HasSilvaVisit || HasCriticalDrill || index<0 ||
                index>CriticalCatalog.NightBreathing || index==CriticalCatalog.CosmeticIndex) return;
            _criticalDrillDone = passed;
            if (_monitorCellId != 0) _monitorMinutesInProgress[_monitorCellId] = _monitorRunSeconds;
            _monitorCellId = 0; _monitorRunSeconds = 0;
            ResetCriticalDrill(CriticalCatalog.Seed(311,index));
        }
        private void ResetCriticalDrill(int seed)
        {
            NewPatient(seed);
            _scene.SetVisitorSprite("doctor_manikin_bed");
            Visible = true;
        }
        private void EndCriticalDrill(bool returnToRack = false)
        {
            if (!HasCriticalDrill) return;
            _criticalDrillDone = null; _monitorRunSeconds = 0;
            Visible = returnToRack;
            NewPatient(100);
        }
        private void FinishCriticalDrill()
        {
            if (!HasCriticalDrill || _session.View.Stage != ClinicStage.HandedOver) return;
            var callback = _criticalDrillDone;
            EndCriticalDrill(); callback();
        }
        private void DrawFailedCriticalDrill(bool active)
        {
            Frame(new Rect(808,606,461,95));
            if (Control(new Rect(818,627,214,50),Texts.T("Retry drill"),active))
                ResetCriticalDrill(_patientSeed);
            else if (Control(new Rect(1040,627,219,50),Texts.T("Return to rack"),active))
                EndCriticalDrill(returnToRack:true);
        }
        public void RestoreCriticalDoses(Func<string,DoseResult> saved)
        { _session.RestoreCriticalDoses(saved); RefreshText(); }
        private bool ShowsInstrumentRail => _session.IsCriticalReferral || _session.IsEquipmentEligible;
        private bool ShowsChestTwelveLead => _session.CoronaryCase ||
            _session.IsEquipmentEligible && (_session.ChestComplaintVisit || _session.ChestWallVisit ||
                (PhysicalEquipment ? DoctorRack.Mounted(DoctorCriticalEquipment.Item(CriticalGear.TwelveLead)) : _model >= 3));
        private void PollCriticalGear()
        {
            if (_session == null || HasSilvaVisit && !_session.PressureLesson) return;
            if (_session.PressureLesson)
            {
                _readyCriticalDevices = _connectedCriticalDevices = CriticalGear.Arterial | CriticalGear.Monitor3 | CriticalGear.Monitor4;
                _session.ConfigureCriticalGear(_connectedCriticalDevices);
                return;
            }
            _connectedCriticalDevices = _readyCriticalDevices = PhysicalEquipment ? CriticalGear.None : EveryDevice;
            if (!PhysicalEquipment && _fitted[EcmoSlot])
            {
                _readyCriticalDevices |= CriticalGear.Ecmo;
                _connectedCriticalDevices |= CriticalGear.Ecmo;
            }
            _criticalPowerIssues.Clear();
            if (PhysicalEquipment && _hasRack)
                foreach (var device in DoctorCriticalEquipment.Channels)
                {
                    bool connected = DoctorCriticalEquipment.Connected(device,out bool ready,out string issue);
                    if (issue != null) _criticalPowerIssues[device] = issue;
                    if (!connected) continue;
                    _connectedCriticalDevices |= device;
                    if (ready) _readyCriticalDevices |= device;
                }
            _session.ConfigureCriticalGear(_connectedCriticalDevices);
        }
        private string CriticalEquipmentIssue(CriticalAction action,bool acquiring=true)
        {
            if (action == CriticalAction.CoreReplant && (_readyCriticalDevices & CriticalGear.Microsurgery) == 0)
                return "Fit the microscope cradle beside the surgery core.";
            bool stop = action == CriticalAction.StopVentilator;
            if (stop && _session.VentilatorRunning) return null;
            if (stop) action = CriticalAction.Ventilate;
            var device = ClinicSession.DeviceFor(action);
            var required = ClinicSession.NeedsFor(action);
            if ((required & CriticalGear.Monitor4) != 0 && _model < 4) return "Fit an M4 monitor.";
            if ((required & CriticalGear.Monitor3) != 0 && _model < 3) return "Fit an M3 or M4 monitor.";
            if ((required & (CriticalGear.Monitor3 | CriticalGear.Monitor4)) != 0 && MonitorIssue != null) return MonitorIssue;
            if (action == CriticalAction.ToggleSync && _defibId != DoctorKit.ManualDefib) return "Fit a manual defibrillator.";
            if (action == CriticalAction.ToggleSync && !_session.SyncEnabled)
            {
                string issue = DefibPowerIssue(1);
                if (issue != null) return issue;
            }
            if (action == CriticalAction.SampleGlucose)
            {
                if (PhysicalEquipment && (!_hasRack || !_samplerFitted)) return NeedGlucoseSampler;
                if (!CriticalStock("glucose")) return Workflow ? NeedGlucoseSampler : "No eligible stock is reserved.";
            }
            if (PhysicalEquipment)
            {
                string stock = ClinicSession.StockFor(action);
                if ((action == CriticalAction.GiveHeparin || Array.IndexOf(PackIds,stock) >= 0 || ClinicSession.IsCompoundKey(stock)) &&
                    (!_hasRack || !_trayFitted)) return "Fit the syringe tray.";
                if (device != CriticalGear.None)
                {
                    string id = DoctorCriticalEquipment.Item(device);
                    for (int i=0; i<_fitted.Length; i++)
                        if (DoctorRack.Instruments[i].Id == id && (!_hasRack || !_fitted[i]))
                            return Format("Fit {0} to the bedside rack.",Texts.T(DoctorRack.Instruments[i].Name));
                }
            }
            bool starting = acquiring && !stop && !(action == CriticalAction.ToggleSync && _session.SyncEnabled);
            var supplied = starting ? _readyCriticalDevices : _connectedCriticalDevices;
            return (supplied & device) == device ? null : _criticalPowerIssues.TryGetValue(device,out string powerIssue) ? powerIssue : NeedCell;
        }
        private bool CriticalStock(string key) { return HasCriticalDrill || HasStock(key); }
        private bool ExtraProcedureStock(CriticalAction action) => action == CriticalAction.DrainChest && !_session.ChestDrainIndicated;
        private bool CriticalTreatmentStock(CriticalAction action,string key) => ExtraProcedureStock(action) ?
            !_shopContext || HasCriticalDrill || (ExtraMedicineLots(key)?.Count ?? 0) > 0 : CriticalStock(key);
        private string CriticalStockIssue(CriticalAction action,string key)
        {
            if (key==null || CriticalTreatmentStock(action,key)) return null;
            if (action==CriticalAction.DrainChest) return ClinicSession.DrainKitMissing;
            if (!Workflow || !_shopContext) return "No eligible stock is reserved.";
            string pack=key switch {
                ClinicSession.CaptureKey=>"Sealed capture cassette", ClinicSession.CouplerKey=>"Sterile finger coupler",
                "sterile"=>"Sterile procedure kit", _=>QuickName(key)
            };
            return SupplyAdvice(Format("No usable {0} in shop stock.",Texts.T(pack)));
        }
        private bool CriticalPower(CriticalGear gear,double units)
        { return !PhysicalEquipment || DoctorCriticalEquipment.Spend(gear,units); }
        private bool RunPoweredCriticalOperation(CriticalGear gear,double units,Func<bool> commit) =>
            PhysicalEquipment ? DoctorCriticalEquipment.RunPoweredOperation(gear,units,commit) : commit();
        private void RunCritical(CriticalAction a, GameItem pack = null, int expectedPrice = -1, bool toolsetAssist = false)
        {
            ReadEquipment();
            string missing = CriticalEquipmentIssue(a);
            if (missing != null) { _deviceNotice = missing; _pressedCue = null; return; }
            bool accepted;
            if (a == CriticalAction.SampleChemistry)
            {
                BodyPart site = _selectedPart == BodyPart.RightForearm ? BodyPart.RightForearm : BodyPart.LeftForearm;
                accepted = _session.TryBeginChemistrySample(site,() =>
                {
                    ReadEquipment();
                    return _session.TryCritical(a,site,null,null,CriticalPower);
                });
            }
            else accepted = _session.TryCritical(a,_selectedPart,SameAvailableStock,
                key => ExtraProcedureStock(a) ? AdministerExtra(key,pack) :
                    HasCriticalDrill ? DoseResult.Responded : Administer(key,pack),CriticalPower,toolsetAssist,
                RunPoweredCriticalOperation);
            if (!accepted) _pressedCue = null;
            if (_session.ActiveProcedure != null || _session.View.SettlementReady) _criticalOpen = false;
            _deviceNotice = _session.View.ActionFeedback;
            ShowProcedureResult();

            bool SameAvailableStock(string key)
            {
                if (key == NativeMedicine.SurgeryToolset) return HasStock(key);
                if (pack == null) return CriticalTreatmentStock(a,key);
                var current = ExtraProcedureStock(a) ? ExtraMedicineLots(key) : MedicineLots(key);
                if (expectedPrice < 0 && !ExtraProcedureStock(a)) return CriticalStock(key);
                if (current == null) return false;
                foreach (var lot in current)
                    if (lot.Pack == pack && (expectedPrice < 0 || lot.Price == expectedPrice)) return true;
                return false;
            }
        }
        private string CurrentSiteClue() => CompressorChestExamNote ??
            (_selectedPart == BodyPart.Chest ? _session.TamponadeScanReport ?? _session.ChestDrainScanReport :
             _selectedPart == BodyPart.Head ? _session.StockRoomEvidence :
             _selectedPart == BodyPart.Abdomen ? _session.AbdominalUltrasoundResult : null) ??
            _session.SourceFinding(_selectedPart);

        private void DrawRescueFinding()
        {
            if (_selectedPart==BodyPart.None || _session.CompletedBodyExam==null) return;
            string clue=_session.IsCriticalReferral ?
                _session.CurrentBleedFinding(_selectedPart) ?? CurrentSiteClue() : "";
            DrawSiteFinding(new Rect(20,532,466,57),CriticalSiteFinding(clue),_small);
        }

        private void DrawCriticalSite(bool active)
        {
            if (_session.CurrentBleedFinding(_selectedPart) is string updated)
            {
                // A spreading infection can still have an untreated burn on this arm.
                if (!DrawBurnFinding(updated,active,true))
                    DrawSiteFinding(WardSiteField(new Rect(425,293,368,96)),Texts.T(updated),_small);
                DrawCriticalProcedure(active);
                return;
            }
            string clue = CurrentSiteClue();
            var injury = _session.VisibleInjury(_selectedPart);
            if (DrawWorkOrderSite(clue,injury,active)) return;
            if (DrawCoreSite(active,clue,injury)) return;
            if (_session.DetailedTrauma)
            {
                DrawDetailedTraumaSite(clue,injury,active);
                return;
            }
            if (!DrawBurnFinding(clue,active,true))
            {
                if ((injury & PartInjury.Bleeding) != 0)
                {
                    bool dry = (injury & PartInjury.Dressed) != 0;
                    ReadableLabel(WardSiteField(new Rect(425,291,368,34)),Texts.T(dry ? "Bleeding controlled" : "Bleeding"),_label);
                    if (!dry) DrawBleedingCare(WardSiteField(new Rect(425,327,368,37)),active);
                }
                else
                {
                    var bounds = WardSiteField(new Rect(425,293,368,72));
                    if (InteractiveWard) bounds.width = WardCareWidth;
                    DrawSiteFinding(bounds,CriticalSiteFinding(clue),_small);
                }
            }
            bool hasPaper = _selectedPart == BodyPart.Chest && _session.PrintSamples != null;
            bool hasLaundryHistory = _selectedPart == BodyPart.Chest && _session.LaundryHistoryFinding.Length > 0;
            if (hasLaundryHistory) ReadableLabel(WardSiteField(new Rect(425,367,368,66)),Texts.T(_session.LaundryHistoryFinding),_small);
            if (hasPaper) DrawReadTwelveLeads(WardSiteField(new Rect(592,hasLaundryHistory ? 438 : 368,201,36)),active);
            DrawCriticalProcedure(active);
        }
        private string CriticalSiteFinding(string clue) => clue.Length > 0 ? Texts.T(clue) :
            _session.CompletedBodyExam == null ? Texts.T("Use Body exam to check all sites.") :
            ExamFindingText(_session.LastBodyFinding(_selectedPart));

        private void DrawDetailedTraumaSite(string clue,PartInjury injury,bool active)
        {
            bool bleeding = (injury & PartInjury.Bleeding) != 0, dressed = (injury & PartInjury.Dressed) != 0;
            bool fractured = (injury & PartInjury.Fracture) != 0, splinted = (injury & PartInjury.Splinted) != 0;
            if (clue.Length == 0 || _session.VisibleLimbLoss == LimbLoss.None && (dressed || splinted))
            {
                clue = bleeding ? Texts.T(dressed ? "Bleeding controlled" : "Bleeding") : "";
                if (fractured) clue += (bleeding ? " · " : "") + Texts.T(splinted ? "Splint in place" : "Fracture");
                if (clue.Length == 0) clue = CriticalSiteFinding(clue);
            }
            else clue = Texts.T(clue);
            DrawSiteFinding(WardSiteField(new Rect(425,293,368,68)),clue,_small);
            bool hasPaper = _selectedPart == BodyPart.Chest && _session.PrintSamples != null;
            if (hasPaper) DrawReadTwelveLeads(WardSiteField(new Rect(592,368,201,36)),active);
            var care = WardSiteField(new Rect(425,411,368,42));
            if (bleeding && !dressed) DrawBleedingCare(care,active);
            else if (fractured && !splinted) LocalTreatment(care,Texts.T("Apply splint"),PartTreatment.Splint,active);
            else DrawCriticalProcedure(active);
        }
        private void DrawChestTwelveLead(Rect rect,bool active)
        {
            const CriticalAction capture = CriticalAction.TwelveLead;
            int seconds = _session.MachineSeconds(capture);
            string caption = Texts.T("Acquire 12-lead");
            if (seconds > 0) caption += " · " + Format("{0}s",seconds);
            string issue = CriticalEquipmentIssue(capture) ?? _session.CriticalActionIssue(capture,BodyPart.Chest);
            if (ProcedureControl(rect,caption,active,issue,tone:ProcedureTone(capture)))
            {
                if (Workflow) _selectedPart=BodyPart.Chest;
                RunCritical(capture);
            }
            if (issue != null && rect.Contains(_pointer)) _hoverReason = issue;
        }
        private void DrawChestMonitorActions(Rect ecg,Rect recorder,bool active)
        {
            bool connected = _session.View.EcgConnected;
            if (ShowsChestTwelveLead)
            {
                BodyAction(ecg,connected ? _connections : _attachEcg,active,
                    connected ? ClinicalAction.CheckConnections : ClinicalAction.AttachEcg);
                DrawChestTwelveLead(recorder,active);
            }
            else BodyAction(ecg,_attachEcg,active && !connected,ClinicalAction.AttachEcg);
        }
        private void DrawReadTwelveLeads(Rect rect,bool active)
        {
            var strips = _session.CareJournal.Strips;
            for (int i=strips.Count-1; i>=0; i--)
                if (strips[i].Kind == CareStripKind.TwelveLead)
                {
                    if (ReportButton(rect,Texts.T("Read twelve leads"),active)) OpenCurrentStrips(CareStripKind.TwelveLead);
                    return;
                }
        }

        private void ShowCompletedTwelveLead(double previousPrint)
        {
            double printedAt = _session.PrintedAt;
            if (!Visible || !LiveCare || printedAt == previousPrint) return;
            var strips = _session.CareJournal.Strips;
            for (int i=strips.Count-1; i>=0 && strips[i].Time >= printedAt; i--)
            {
                if (strips[i].Kind != CareStripKind.TwelveLead) continue;
                OpenCurrentStrips(CareStripKind.TwelveLead);
                return;
            }
        }
        private bool CriticalGlucoseAtHand { get { return _session.IsCriticalReferral &&
            (_selectedPart == BodyPart.LeftHand || _selectedPart == BodyPart.RightHand) &&
            CriticalCatalog.NeedsGlucose(CriticalCatalog.IndexForSeed(_patientSeed)); } }
        private void DrawGlucoseAction(Rect rect,bool active)
        {
            const CriticalAction sample = CriticalAction.SampleGlucose;
            string missing = CriticalEquipmentIssue(sample);
            string issue = missing ?? _session.CriticalActionIssue(sample,_selectedPart);
            if (ProcedureControl(rect,Texts.T(CriticalCaption(sample)),active,issue,tone:ProcedureTone(sample),hardware:missing == NeedGlucoseSampler))
                RunCritical(sample);
        }
        private bool GlucoseAvailable(string key)
        {
            return key == "glucose" && (_session.IsCriticalReferral ?
                CriticalEquipmentIssue(CriticalAction.SampleGlucose) == null : HasStock(key));
        }
        private bool DrawGlucoseDetails(Rect rect,bool active,string missing)
        {
            string result = double.IsNaN(_session.MeasuredGlucose) ? "" : Format("Glucose · {0:0.0} mmol/L",_session.MeasuredGlucose);
            string status = _session.GlucoseReferred ? "Crew to check glucose." : missing;
            if (status == null && result.Length == 0) return false;
            string label = status == null ? result : Texts.T(status);
            if (status != null && result.Length > 0) label += "\n"+result;
            ReadableLabel(rect,label,_small);
            if (missing != null && _session.CanReferWithoutGlucose(GlucoseAvailable) &&
                Control(new Rect(rect.x,rect.y+rect.height+3,rect.width,38),Texts.T("Refer without glucose test"),active,
                    tone:ControlTone.Handover))
            {
                ReadEquipment();
                if (_session.TryReferWithoutGlucose(GlucoseAvailable)) ShowProcedureResult();
            }
            return true;
        }
        private void DrawCriticalProcedure(bool active)
        {
            var rect = WardSiteField(new Rect(425,411,368,42));
            if (DrawCoronarySiteProcedure(rect,active)) return;
            if (DrawBedsideChestDrain(rect,active)) return;
            if (_session.DialysisArrest && DrawDialysisStep(rect,active)) return;
            if (_session.LocalProcedure(_selectedPart) is CriticalAction action)
            {
                string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
                if (ProcedureControl(rect,Texts.T(CriticalCaption(action)),active,issue,tone:ProcedureTone(action)))
                    RunCritical(action);
                return;
            }
            if (DrawGuidedCriticalAction(rect,active)) return;
            if (CriticalGlucoseAtHand && DrawGlucoseDetails(rect,active,CriticalEquipmentIssue(CriticalAction.SampleGlucose)))
                return;
            if (!_session.CriticalAntimicrobialPending || _session.BroadGuardNeedsMedbay)
            {
                DrawAvailableCompoundActions(rect,active);
                return;
            }
            if (_selectedPart != BodyPart.RightForearm && _selectedPart != BodyPart.LeftForearm)
            {
                ReadableLabel(rect,Texts.T("Suspected infection · BroadGuard at either forearm"),_small);
                return;
            }
            const CriticalAction medicine = CriticalAction.GiveAntimicrobial;
            DrawBroadGuard(rect,active,CriticalEquipmentIssue(medicine) ?? _session.CriticalActionIssue(medicine,_selectedPart));
        }

        private bool DrawBedsideChestDrain(Rect rect,bool active,bool scanAlreadyOffered = false)
        {
            if (_selectedPart != BodyPart.Chest || !_session.ShowChestDrain) return false;
            if (_session.ChestDrainPlaced)
            {
                ReadableLabel(rect,Texts.T(_session.ChestDrainNote),_small);
                return true;
            }
            const CriticalAction action = CriticalAction.DrainChest;
            string issue = _session.CriticalActionIssue(action,_selectedPart);
            if (issue == null && !CriticalStock(ClinicSession.StockFor(action))) issue = ClinicSession.DrainKitMissing;
            if (ProcedureControl(rect,Texts.T(ClinicSession.DrainChestCaption),active,issue)) RunCritical(action);
            var hint = new Rect(rect.x,InteractiveWard ? rect.yMax+3 : 455,rect.width,InteractiveWard ? 27 : 39);
            if (issue == ClinicSession.DrainScanNeeded && !scanAlreadyOffered)
            {
                DrawGuidedInstrument(new Rect(hint.x,hint.y,179,hint.height),CriticalAction.Scan,active);
                ReadableLabel(new Rect(hint.x+187,hint.y,hint.width-187,hint.height),Texts.T(issue),_small);
            }
            else if (issue != null) ReadableLabel(hint,Texts.T(issue),_small);
            else if (_quote != null && !HasCriticalDrill)
                ReadableLabel(hint,StockQuote(ClinicSession.StockFor(action)),_small);
            return true;
        }

        private bool DrawGuidedCriticalAction(Rect rect,bool active)
        {
            if (_selectedPart == BodyPart.Chest && _session.CanStartGuidedVentilation)
            {
                DrawGuidedInstrument(rect,CriticalAction.Ventilate,active);
                return true;
            }
            if (_session.ShowPrimaryCriticalPulseLift && (_selectedPart == BodyPart.LeftForearm || _selectedPart == BodyPart.RightForearm))
            {
                DrawPulseLift(rect,active);
                return true;
            }
            if (_session.NeedAbdomenScan && _selectedPart == BodyPart.Abdomen)
            {
                DrawGuidedInstrument(rect,CriticalAction.Scan,active);
                return true;
            }
            if ((!_session.NeedsScreenedBlood && !_session.LimbBloodAvailable && !_session.WorkOrderTransfusionReady && !_session.RevolutionBloodAvailable &&
                _session.MachineSeconds(CriticalAction.Blood) <= 0) ||
                _selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm)
                return false;
            const CriticalAction blood = CriticalAction.Blood;
            int remaining = _session.MachineSeconds(blood);
            if (remaining > 0)
            {
                ReadableLabel(rect,Texts.T(ClinicSession.BloodRunningCue),_small);
                return true;
            }
            if (WardBloodConsole)
            {
                ReadableLabel(rect,Texts.T(WardBloodGuide),_small);
                return true;
            }
            string blocked = CriticalEquipmentIssue(blood) ?? _session.CriticalActionIssue(blood,_selectedPart);
            if (blocked == null && !CriticalStock(ClinicSession.StockFor(blood))) blocked = "No eligible stock is reserved.";
            if (ProcedureControl(rect,Texts.T(CriticalCaption(blood)),active,blocked))
            {
                _criticalPage = 2;
                _criticalOpen = true;
                SelectCriticalTreatment(blood,returnAfterBloodConfirmation:true);
            }
            if (blocked != null) ReadableLabel(new Rect(rect.x,455,rect.width,41),Texts.T(blocked),_small);
            return true;
        }

        private void DrawGuidedInstrument(Rect rect,CriticalAction action,bool active)
        {
            string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
            int remaining = _session.MachineSeconds(action);
            string caption = Texts.T(CriticalCaption(action));
            if (remaining > 0) caption += "  " + Format("{0} s",remaining);
            if (ProcedureControl(rect,caption,active,issue,tone:ProcedureTone(action))) RunCritical(action);
        }

        private void DrawAbdominalCareShortcut(bool active)
        {
            if (!_session.IsEquipmentEligible) return;
            var rect = CareNavigationBounds;
            int bloodSeconds = _session.GuidingAbdominalBlood ? _session.MachineSeconds(CriticalAction.Blood) : 0;
            if (bloodSeconds > 0)
            {
                ReadableLabel(rect,Texts.T("Screened blood") + " · " + Format("{0} s",bloodSeconds),_small);
                return;
            }
            if (_session.AbdominalCuffNeeded)
            {
                DrawGuidedCuff(rect,active);
                return;
            }
            if (_session.AbdominalReviewPending && _selectedPart != BodyPart.Abdomen)
            {
                if (Control(rect,Texts.T("Go to abdomen"),active))
                {
                    CloseAccessoryFace();
                    _selectedPart = BodyPart.Abdomen;
                }
                return;
            }
            if (_session.AbdominalBloodReady && _selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm &&
                Control(rect,Texts.T("Go to forearm for screened blood"),active))
            {
                CloseAccessoryFace();
                _selectedPart = BodyPart.LeftForearm;
            }
        }

        private void DrawSealantCareShortcut(bool active)
        {
            var rect = CareNavigationBounds;
            if (_session.SealantNeedsChest)
            {
                if (_selectedPart != BodyPart.Chest && Control(rect,Texts.T("Go to chest"),active))
                {
                    CloseAccessoryFace();
                    _selectedPart = BodyPart.Chest;
                }
                return;
            }
            if (_session.SealantDosePending && _selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm &&
                Control(rect,Texts.T("Go to forearm for PulseLift"),active))
            {
                CloseAccessoryFace();
                _selectedPart = BodyPart.LeftForearm;
            }
            if (_session.SealantPressureDue) DrawGuidedCuff(rect,active);
        }

        private void DrawLimbLossShortcut(bool active)
        {
            var rect = CareNavigationBounds;
            BodyPart wound = _session.LimbBleedingSite;
            if (wound != BodyPart.None && wound != _selectedPart &&
                Control(rect,Format("Go to bleeding site · {0}",PartName(wound)),active))
            {
                CloseAccessoryFace();
                _selectedPart = wound;
            }
            else if (_session.LimbCuffNeeded) DrawGuidedCuff(rect,active);
            else if (_session.LimbBloodAvailable && _session.LimbBleedingSite == BodyPart.None &&
                _selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm &&
                _session.CriticalActionIssue(CriticalAction.Blood,_session.PreferredAccess) == null &&
                Control(rect,Texts.T("Go to forearm for screened blood"),active))
            {
                CloseAccessoryFace();
                _selectedPart = _session.PreferredAccess;
            }
        }

        private void DrawGuidedCuff(Rect rect,bool active)
        {
            if (_session.View.CuffMeasuring)
                ReadableLabel(rect,Texts.T("Measuring blood pressure."),_small);
            else if (_accessoryFace != AccessoryFace.Cuff &&
                Control(rect,Texts.T("Open upper-arm cuff"),active,EquipmentIssue(ClinicalAction.MeasureCuff),
                    tone:ControlTone.Assessment))
            {
                if (Workflow) { WorkCuff(); return; }
                _selectedPart = _cuffWrappedAt == BodyPart.None ? BodyPart.LeftUpperArm : _cuffWrappedAt;
                _accessoryFace = AccessoryFace.Cuff;
            }
        }

        private void SelectCriticalTreatment(CriticalAction action,bool returnAfterBloodConfirmation = false)
        {
            _selectedTreatment = action;
            _returnAfterBloodConfirmation = returnAfterBloodConfirmation;
            _selectedMedicineLot = null;
            _deviceNotice = action == CriticalAction.DeferRevision ? "Finish this visit as a consultation?" : "Confirm the selected product at the bedside.";
        }

        private bool DrawDialysisStep(Rect rect,bool active)
        {
            if (_selectedPart != BodyPart.LeftForearm && _selectedPart != BodyPart.RightForearm) return false;
            const string stock = "clearflow";
            if (_session.DialysisElectrolytesPending)
            {
                const CriticalAction action = CriticalAction.GiveElectrolyte;
                string issue = CriticalEquipmentIssue(action) ?? _session.CriticalActionIssue(action,_selectedPart);
                if (issue == null && !CriticalStock(stock)) issue = "A sealed pack and a syringe are needed.";
                if (Control(rect,Texts.T("ClearFlow · Electrolytes"),active,issue,tone:ControlTone.Treatment)) OpenMedicineTray(stock);
            }
            else if (_selectedPart == BodyPart.LeftForearm && _session.DialysisCardChecked &&
                string.IsNullOrEmpty(_session.SampleFinding))
            {
                const CriticalAction sample = CriticalAction.SampleChemistry;
                string issue = CriticalEquipmentIssue(sample) ?? _session.CriticalActionIssue(sample,_selectedPart);
                if (ProcedureControl(rect,Texts.T("Check chemistry"),active,issue,tone:ProcedureTone(sample)))
                    RunCritical(sample);
            }
            return true;
        }
        private bool DrawCoronarySiteProcedure(Rect rect,bool active)
        {
            if (!_session.CoronaryCase) return false;
            if (_selectedPart == BodyPart.Chest) DrawCoronaryChest(rect,active);
            else if (_selectedPart == BodyPart.RightForearm || _selectedPart == BodyPart.LeftForearm) DrawCoronaryForearm(rect,active);
            else return false;
            return true;
        }
        private void DrawCriticalRail(bool active)
        {
            if (!_session.IsCriticalReferral || _session.ChaseDispatch) return;
            if (_session.WardLift && _session.WardMovedAt < 0)
            {
                string issue = _session.CriticalActionIssue(CriticalAction.MoveToCot,_selectedPart);
                var cot = InteractiveWard ? CareNavigationBounds : new Rect(29,366,210,39);
                if (ProcedureControl(cot,Texts.T("Ward stretcher"),active && issue == null,issue,tone:ControlTone.Handover))
                    RunCritical(CriticalAction.MoveToCot);
            }
        }
        private void DrawCotIcon(Rect rect)
        {
            if (CotIconIndex >= 0 && _icons[CotIconIndex] != null && _icons[CotIconIndex].texture != null)
                GUI.DrawTexture(rect,_icons[CotIconIndex].texture,ScaleMode.ScaleToFit);
        }
        private string CriticalCaption(CriticalAction a)
        {
            if (a == CriticalAction.SampleChemistry && (_session.BleedLab || _session.ClotSampleCurrent || _session.ClotFollowUp))
                return _session.BleedLab ? "Test clotting" : "Recheck clotting";
            if (a == CriticalAction.DrainChest) return ClinicSession.DrainChestCaption;
            if (a == CriticalAction.ServiceCircuit && _session.HasBedsideMaskCheck) return "Refit mask";
            if (a == CriticalAction.AskWitness) return "Ask the witness";
            if (a == CriticalAction.InspectExposure && _session.GateLockers) return "Read both labels";
            if (a == CriticalAction.InspectExposure && _session.LunchTinExposure) return "Check the lunch tin";
            if (a == CriticalAction.InspectExposure && _session.OneNameMissingVisit) return "Read dose badge";
            if (a == CriticalAction.FileFirst || a == CriticalAction.FileSecond) return _session.PropertyCaption(a == CriticalAction.FileFirst);
            if (a == CriticalAction.ReseatProbe) return "Refit finger clip";
            return _session.IsElective && a == CriticalAction.Repair ? "Surface revision" : ControlLabels[(int)a];
        }
        private void DrawCriticalPanel(bool active)
        {
            bool dock=Workflow;
            if (!dock && RoomBedside && _session.View.CprActive)
                DrawCompressionCue(new Rect(817,514,370,52));
            bool focused = WardFocusedInstrument;
            bool support = _criticalPage == 1 || WardVentilatorFace;
            bool diagnostic = _criticalPage == 0 || WardDiagnosticFace;
            Frame(dock ? new Rect(12,99,480,544) : new Rect(15,290,785,343));
            bool soundControls = WardDiagnosticFace && !IsLesson;
            string heading = soundControls ? "Monitor" : focused ? WardInstrumentName : "Clinical instruments";
            bool infusion=dock && WardPumpFace;
            if (infusion) DrawPumpMiniature(new Rect(23,105,32,51));
            ReadableLabel(dock ? (infusion ? new Rect(61,105,294,34) : new Rect(25,105,330,34)) :
                new Rect(29,296,soundControls ? 184 : 519,34),Texts.T(heading),_title);
            if (soundControls)
            {
                if (Control(dock ? new Rect(23,142,78,35) : new Rect(217,296,85,34),Texts.T(_audio.EcgOnly ? "ECG" : "Auto"),active))
                    _audio.SwitchToneSource();
                if (Control(dock ? new Rect(105,142,89,35) : new Rect(306,296,103,34),Format("Beat {0}%",(int)(_audio.BeatGain*100)),active))
                    _audio.BeatGain = _audio.BeatGain <= 0 ? 1 : _audio.BeatGain-.5f;
                if (Control(dock ? new Rect(198,142,89,35) : new Rect(413,296,105,34),Format("Alert {0}%",(int)(_audio.AlarmGain*100)),active))
                    _audio.AlarmGain = _audio.AlarmGain <= 0 ? 1 : _audio.AlarmGain-.5f;
                if (Control(dock ? new Rect(291,142,108,35) : new Rect(522,296,107,34),_audio.QuietSeconds > 0 ?
                    Format("Resume {0}s",_audio.QuietSeconds) : Texts.T("Quiet 15s"),active))
                    _audio.ToggleQuiet(_session);
                if (Control(dock ? new Rect(403,142,76,35) : new Rect(633,296,73,34),Texts.T(_steadyAlarm ? "Steady" : "Blink"),true))
                    _steadyAlarm=!_steadyAlarm;
            }
            if (Control(dock ? new Rect(363,105,116,33) : new Rect(soundControls ? 710 : 635,296,soundControls ? 75 : 150,34),Texts.T("Close"),true))
            {
                _criticalOpen = false;
                if (focused) _criticalPage = 0;
                return;
            }
            if (_criticalPage == (int)WardInstrument.Ecmo)
            {
                DrawEcmoFace(active);
                return;
            }
            if (!focused)
                for (int i = 0; i < PageNames.Length; i++)
                {
                    var tab = dock ? new Rect(23+115*i,144,111,39) : new Rect(28 + 190 * i,335,182,34);
                string tabName=dock && i==1 ? "More procedures" : PageNames[i];
                if (Control(tab,Texts.T(tabName),true)) { _criticalPage = i; _selectedTreatment = null; _deviceNotice = ""; }
                    if (i == _criticalPage) Fill(new Rect(tab.x+4,tab.yMax-4,tab.width-8,3),EcgInk);
                }
            if (WardDiagnosticFace)
            {
                DrawWardMonitorConnectorKeys(active);
                if (!_criticalOpen || IsLesson) return;
            }
            bool fixedSite = dock && (WardPumpFace || WardVentilatorFace);
            if (!fixedSite)
            {
                if (Control(dock ? new Rect(23,264,44,32) : new Rect(29,373,54,31),"‹",true)) CycleCriticalSite(-1);
                ReadableLabel(dock ? new Rect(70,264,166,32) : new Rect(94,373,393,31),InteractiveWard ? PartName(_selectedPart) :
                    Texts.T("Body chart")+" · "+PartName(_selectedPart),_label);
                if (Control(dock ? new Rect(239,264,44,32) : new Rect(493,373,54,31),"›",true)) CycleCriticalSite(1);
            }
            if (WardPumpFace)
            {
                if (Control(dock ? new Rect(23,168,224,40) : new Rect(29,335,365,34),PartName(BodyPart.LeftForearm),active,
                        _session.ForearmAccessIssue(BodyPart.LeftForearm))) SelectWardAccess(BodyPart.LeftForearm);
                if (Control(dock ? new Rect(253,168,226,40) : new Rect(407,335,365,34),PartName(BodyPart.RightForearm),active,
                        _session.ForearmAccessIssue(BodyPart.RightForearm))) SelectWardAccess(BodyPart.RightForearm);
                if (dock && _selectedPart is BodyPart.LeftForearm or BodyPart.RightForearm)
                    Fill(new Rect(_selectedPart==BodyPart.LeftForearm ? 27 : 257,204,216,3),WorkSelectionInk);
            }
            else if (_criticalPage == 1 || _criticalPage == 2)
            {
                if (Control(dock ? new Rect(288,264,191,32) : new Rect(560,373,222,31),Texts.T("Forearm port"),true)) { _selectedPart=BodyPart.RightForearm; _deviceNotice=""; }
            }
            else if (!fixedSite && _session.PrintSamples != null) DrawReadTwelveLeads(dock ? new Rect(288,264,191,32) : new Rect(560,373,222,31),true);
            if (dock && !soundControls && !infusion)
            {
                string detail = WardVentilatorFace ? (_session.VentilatorRunning ? "Ventilator running" : "Open ventilator") :
                    _selectedPart==BodyPart.None ? "Select a site on the patient." : null;
                if (detail != null) DrawStatusPlate(new Rect(23,212,456,48),Texts.T(detail));
            }
            LoadCriticalIcons();
            var controls = focused ? WardInstrumentActions : _session.IsElective && _criticalPage == 3 ? ElectiveActions :
                _session.NeedsPropertyEntry && _criticalPage == 3 ? PropertyControls :
                _session.CanOfferChestDrain && _criticalPage == 3 ? ChestProcedureActions : DevicePages[_criticalPage];
            float actionsTop = dock ? fixedSite ? 267 : 303 : 408, actionPitch = dock ? 45 : 36, actionHeight = dock ? 40 : 32;
            Rect DeviceKey(int column,float top) => dock ? new Rect(23+230*column,top,225,actionHeight) :
                new Rect(29+378*column,top,365,actionHeight);
            float extraRow = actionsTop + 3 * actionPitch;
            string hoveredMissing = null;
            string pumpReason=infusion && !_selectedTreatment.HasValue ? RouteReason(_session.ExitDecision.reason) : null;
            string pumpIssue=null;
            bool bagAvailable=false;
            for (int i = 0; i < controls.Length; i++)
            {
                var a = controls[i] == CriticalAction.GiveElectrolyte ? _session.ClearFlowTreatmentAction : controls[i];
                if (InteractiveWard && a == CriticalAction.InspectExposure) continue;
                bool blood = a == CriticalAction.Blood || a == CriticalAction.Biogel;
                if (blood && !WardPumpFace && WardBloodConsole) continue;
                var rect = DeviceKey(i%2,actionsTop+(i/2)*actionPitch);
                string caption = PanelCriticalCaption(a);
                string text = Texts.T(caption);
                int left = _session.MachineSeconds(a);
                if (left > 0) text += "  " + Format("{0} s",left);
                string missing = CriticalEquipmentIssue(a);
                BodyPart target = Workflow ? WorkTestSite(a) : _selectedPart;
                if (a == CriticalAction.SecureFragment) target = _session.ExaminedFragmentSite;
                if (a == CriticalAction.SampleGlucose &&
                    (target != BodyPart.LeftHand && target != BodyPart.RightHand || _session.SiteAbsent(target)))
                    target = _session.PreferredFinger;
                string rule = _session.CriticalActionIssue(a,target);
                string key = ClinicSession.StockFor(a);
                bool extraBlood = WardPumpFace && blood && missing == null && rule != null && !HasCriticalDrill &&
                    _extraMedicineLots != null && _session.ExtraMedicineIssue(key,_selectedPart) == null &&
                    ExtraMedicineLots(key)?.Count > 0;
                string blocker = extraBlood ? null : missing ?? rule ?? CriticalStockIssue(a,key);
                if (infusion)
                {
                    if (blocker==null) bagAvailable=true;
                    if (a==CriticalAction.Pump && pumpReason==ClinicSession.InfusionCue ||
                        a==CriticalAction.Blood && pumpReason is ClinicSession.BloodTransfusionCue or "Recheck pressure and the blood station.")
                        pumpIssue=blocker;
                }
                bool hardwareMissing = missing != null && (a != CriticalAction.SampleGlucose || missing == NeedGlucoseSampler);
                if (ProcedureControl(rect,text,active,blocker,
                    tone:ProcedureTone(a),hardware:hardwareMissing))
                {
                    ReadEquipment();
                    string equipmentIssue = CriticalEquipmentIssue(a);
                    string issue = equipmentIssue ?? _session.CriticalActionIssue(a,target) ?? CriticalStockIssue(a,key);
                    if (issue != null && extraBlood && equipmentIssue == null && _session.ExtraMedicineIssue(key,target) == null &&
                        ExtraMedicineLots(key)?.Count > 0)
                    {
                        _criticalOpen = false;
                        _criticalPage = 0;
                        OpenQuickCare(QuickPanel.Dose,key);
                        return;
                    }
                    if (issue != null) { _deviceNotice = issue; _selectedTreatment = null; }
                    else if (key != null || a == CriticalAction.DeferRevision)
                        SelectCriticalTreatment(a,returnAfterBloodConfirmation:WardPumpFace && blood);
                    else
                    {
                        _selectedTreatment = null;
                        _selectedPart = target;
                        RunCritical(a);
                    }
                }
                Sprite glyph = missing == null ? CriticalGlyph(a) : null;
                if (!dock && glyph != null && glyph.texture != null) GUI.DrawTexture(new Rect(rect.x+7,rect.y+4,24,24),glyph.texture,ScaleMode.ScaleToFit);
                if (rect.Contains(_pointer))
                {
                    hoveredMissing = blocker;
                    _hoverReason = hoveredMissing ?? (a == CriticalAction.GiveSupport ? PulseLiftUsesNote : caption);
                }
                if (_selectedTreatment == a) Fill(new Rect(rect.x+4,rect.yMax-4,rect.width-8,3),EcgInk);
                if (a==CriticalAction.Pump && WardPumpFace && active && blocker==null &&
                    !_selectedTreatment.HasValue && GuideInfusion && Event.current.type==EventType.Repaint && WorkHighlight())
                    DrawWardFocus(rect,BedsideHighlightInk);
            }
            if (infusion)
            {
                string detail=_session.MachineSeconds(CriticalAction.Blood)>0 ? Texts.T(ClinicSession.BloodRunningCue) :
                    _session.MachineSeconds(CriticalAction.Pump)>0 ? Texts.T("ClearFlow infusion is running.") :
                    _selectedTreatment.HasValue ? Texts.T("Check the arm and confirm.") :
                    !bagAvailable && _session.PumpRoomCorrectedByPump ? Texts.T(ClinicSession.PumpRoomCorrected) :
                    bagAvailable ? Texts.T("Check the forearm, choose a bag and confirm.") :
                    Texts.T("No bag available. Tap a locked option to see why.");
                DrawStatusPlate(new Rect(23,212,456,48),detail);
            }
            if (infusion && !_selectedTreatment.HasValue && !_session.PumpRoomNoPulse &&
                (_session.PumpSite!=BodyPart.None || _session.BloodSite!=BodyPart.None) &&
                _session.MachineSeconds(CriticalAction.Pump)==0 && _session.MachineSeconds(CriticalAction.Blood)==0 &&
                Control(DeviceKey(0,actionsTop+2*actionPitch),Texts.T("Recheck pressure"),
                    active && !_session.View.CuffMeasuring && !_session.View.HandsBusy,
                    EquipmentIssue(ClinicalAction.MeasureCuff),tone:ControlTone.Assessment))
            {
                WorkCuffReading(CanRepeatCuff);
                return;
            }
            if (!InteractiveWard && _criticalPage == 0 && _session.HasWitnessSlip &&
                Control(DeviceKey(1,extraRow),Texts.T("Ask the witness"),active,
                    tone:ControlTone.Assessment))
                RunCritical(CriticalAction.AskWitness);
            if (_criticalPage == 1 && _session.HasMovingProbe)
            {
                string issue = _session.CriticalActionIssue(CriticalAction.ReseatProbe,_selectedPart);
                if (ProcedureControl(DeviceKey(0,extraRow),Texts.T("Refit finger clip"),
                    active,issue,tone:ControlTone.Assessment))
                    RunCritical(CriticalAction.ReseatProbe);
            }
            if (_criticalPage == 1 && _session.IsEquipmentEligible && !_session.HasMovingProbe && !_session.HasPressureNote)
                DrawChestCompressions(DeviceKey(0,extraRow),active);
            if (support && _session.IsEquipmentEligible)
            {
                bool attached = _session.CapnographyLineAttached;
                string caption = attached ? "Disconnect CO₂ line" : _session.VentilatorRunning ? "Reconnect CO₂ line" : "Fit CO₂ line";
                string missing = CriticalEquipmentIssue(CriticalAction.Ventilate,acquiring:false) ?? _session.CapnographyLineIssue;
                var line = DeviceKey(1,actionsTop+2*actionPitch);
                if (line.Contains(_pointer) && missing != null) hoveredMissing = missing;
                if (ProcedureControl(line,Texts.T(caption),active,missing,tone:ControlTone.Assessment) &&
                    _session.SetCapnographyLine(!attached))
                    _deviceNotice = attached ? "CO₂ line disconnected" : "Awaiting CO₂ sample";
            }
            if (!focused && _criticalPage == 1 && _session.HasPressureNote && !_selectedTreatment.HasValue)
            {
                bool steady = Control(DeviceKey(0,extraRow),Texts.T("Pressure holding"),
                    active && _session.CanFilePressure,tone:ControlTone.Assessment);
                bool low = Control(DeviceKey(1,extraRow),Texts.T("Flag low pressure"),
                    active && _session.CanFilePressure,tone:ControlTone.Assessment);
                if (steady || low)
                {
                    _session.FilePressure(low);
                    _deviceNotice = _session.View.ActionFeedback;
                }
            }
            else if (support && !_selectedTreatment.HasValue && _session.CapnogramFinding.Length > 0)
                ReadableLabel(DeviceKey(1,extraRow),Texts.T(_session.CapnogramFinding),_small);
            string finding = string.IsNullOrEmpty(_deviceNotice) ? _hoverReason ?? "" : _deviceNotice;
            // The last device click and the recorded lab finding outlive the running infusion.
            // Show live follow-up guidance here, leaving the original lab in the chart.
            bool pumpCourse = infusion && (_session.PumpRoomInfusing || _session.PumpRoomCorrectedByPump);
            if (pumpCourse && !_selectedTreatment.HasValue)
                finding = _session.PumpRoomAftercare ?? "";
            if (diagnostic)
            {
                string result = _session.View.ActionFeedback;
                if (result == _session.ScanFinding || result == ClinicSession.EcgFiled || result == ClinicSession.EcgSignalMissing || result == "Arterial line zeroed." ||
                    result == "Capture interrupted. Reconnect and repeat.") finding = result;
            }
            var confirmRect = dock ? new Rect(253,578,226,54) : new Rect(404,590,377,38);
            string selectedMissing = _selectedTreatment.HasValue ? CriticalEquipmentIssue(_selectedTreatment.Value) : null;
            string selectedStock = _selectedTreatment.HasValue ? ClinicSession.StockFor(_selectedTreatment.Value) : null;
            bool extraProcedure = _selectedTreatment.HasValue && ExtraProcedureStock(_selectedTreatment.Value);
            var lots = selectedMissing == null ? extraProcedure ? ExtraMedicineLots(selectedStock) : MedicineLots(selectedStock) : null;
            var lot = DrawMedicineLot(lots,DeviceKey(1,extraRow),active);
            string lotIssue = MissingMedicineLot(lots) ? "Select a current batch before giving it." :
                lots != null && lot.Pack == null ? "No eligible stock is reserved." : null;
            string confirmIssue = _selectedTreatment is CriticalAction selected ?
                selectedMissing ?? _session.CriticalActionIssue(selected,_selectedPart) ?? lotIssue ?? CriticalStockIssue(selected,selectedStock) : null;
            string quote = selectedMissing != null || lotIssue != null ? "" :
                _selectedTreatment == CriticalAction.DrainChest ? ClinicSession.DrainWarning : lot.Pack != null ?
                (selectedStock == "redblood" || selectedStock == "blueblood" || selectedStock == "sterile" ? "" :
                    Format("Purity {0}% · Response chance {1}%",lot.Purity,PreviewDoseChance(selectedStock,lot.Purity)) + "\n") + StockQuote(lot.Price) :
                StockQuote(selectedStock);
            if (infusion && _selectedTreatment.HasValue && selectedStock!=null)
            {
                // Keep the selected arm and pack visible through lot selection; hovering
                // a different locked product must never cover a pending price.
                DrawStatusPlate(new Rect(23,451,456,33),PartName(_selectedPart)+" · "+
                    Format("{0} ×{1}",Texts.T(QuickName(selectedStock)),1));
                if (!_shopContext && quote.Length==0) quote=Texts.T("Practice · no bill or reputation change.");
            }
            string notice = infusion && _selectedTreatment.HasValue ? confirmIssue ?? quote :
                hoveredMissing ?? confirmIssue ?? pumpIssue ?? (quote.Length > 0 ? quote : finding);
            ReadableLabel(dock ? new Rect(24,485,454,85) : new Rect(31,552,752,37),Texts.T(notice),lot.Pack != null ? _small : _label,fit:dock);
            if (_selectedTreatment.HasValue)
            {
                var a = _selectedTreatment.Value;
                if (a == CriticalAction.Repair && _session.MayUseToolsetRevision && HasDayOneVisit && _shopContext)
                {
                    string issue = selectedMissing ?? _session.CriticalActionIssue(a,_selectedPart) ??
                        (!HasStock(NativeMedicine.SurgeryToolset) ? "Place a Surgery Toolset in shop stock." :
                         lot.Pack == null ? "A sterile procedure kit is needed for the toolset." : null);
                    if (ProcedureControl(DeviceKey(0,extraRow),Texts.T("Toolset prep · 8 s"),active,issue))
                    {
                        _selectedTreatment = null;
                        RunCritical(a,lot.Pack,lot.Price,toolsetAssist:true);
                    }
                }
                if (Control(dock ? new Rect(23,578,224,54) : new Rect(30,590,360,38),Texts.T("Cancel"),true)) _selectedTreatment = null;
                if (ProcedureControl(confirmRect,Texts.T("Confirm")+" · "+Texts.T(PanelCriticalCaption(a)),active,
                    confirmIssue,tone:ProcedureTone(a),hardware:selectedMissing != null))
                {
                    _selectedTreatment = null;
                    RunCritical(a,lot.Pack,infusion && lot.Pack!=null ? lot.Price : -1);
                    if (_returnAfterBloodConfirmation && _session.MachineSeconds(a) > 0) _criticalOpen = false;
                    _returnAfterBloodConfirmation = false;
                }
                if (a==CriticalAction.Pump && WardPumpFace && active && confirmIssue==null &&
                    GuideInfusion && Event.current.type==EventType.Repaint && WorkHighlight())
                    DrawWardFocus(confirmRect,BedsideHighlightInk);
            }
            else
            {
                string report = diagnostic && _session.LastChemistryAt>=0 && _session.View.Time-_session.LastChemistryAt<8 &&
                    _session.LastChemistryAt>=_session.LastScanAt ? Texts.T(_session.SampleFinding) :
                    diagnostic && _session.ScanAge >= 0 ? Format("Scan · {0}s ago",_session.ScanAge)+"  "+Texts.T(_session.ScanFinding) :
                    diagnostic && !double.IsNaN(_session.MeasuredGlucose) ? Format("Glucose · {0:0.0} mmol/L",_session.MeasuredGlucose) :
                    _session.CriticalBusy ? Texts.T("Machine operating. You can continue bedside care.") :
                    pumpCourse ? "" : Texts.T(_session.SampleFinding);
                if (support && !InteractiveWard && String.IsNullOrEmpty(report)) report = TransportAirCue(instruments:true) ?? report;
                bool thermalReview = dock && !focused && support && _session.ThermalResponsePending;
                ReadableLabel(dock ? new Rect(24,573,thermalReview ? 221 : 454,61) : new Rect(31,590,749,39),report,_small,fit:dock);
                if (thermalReview && Control(confirmRect,Texts.T("Review treatment"),active,tone:ControlTone.Navigation))
                    OpenWorkRecord(WardChartPage.Care);
            }

            string PanelCriticalCaption(CriticalAction action) => (_criticalPage == 2 || WardPumpFace) && action == CriticalAction.Pump ?
                "ClearFlow infusion" : CriticalCaption(action);
        }

        private void DrawPumpMiniature(Rect bounds)
        {
            if (Event.current.type!=EventType.Repaint) return;
            var sprite=_wardSprites[Array.IndexOf(WardSpriteNames,"doctor_ward_pump")];
            if (sprite!=null) GUI.DrawTexture(bounds,sprite,ScaleMode.ScaleToFit);
        }

        private void SelectWardAccess(BodyPart site)
        {
            if (_selectedPart == site) return;
            _selectedPart = site;
            _selectedTreatment = null;
            _selectedMedicineLot = null;
            _deviceNotice = "";
        }
        private void CycleCriticalSite(int direction)
        {
            int i = Array.IndexOf(ChartOrder,_selectedPart);
            _selectedPart = ChartOrder[(Math.Max(-1,i) + direction + ChartOrder.Length) % ChartOrder.Length];
            _selectedTreatment = null; _deviceNotice = "";
        }
        private static readonly CriticalAction[] PropertyControls = { CriticalAction.IsolateExposure, CriticalAction.InspectExposure,
            CriticalAction.FileFirst, CriticalAction.FileSecond, CriticalAction.BookCrew, CriticalAction.Repair };
        private void DrawSyncMarkers(Rect graph)
        {
            if (!_session.RMarkers || Event.current.type != EventType.Repaint) return;
            for (int i=0;i<_session.MarkerCount;i++)
            {
                double beat = _session.MarkerTime(i);
                if (_session.View.Time - beat > 5.82) break;
                int column = (int)(Math.Round(beat * ClinicSession.WaveformSampleRate) % TraceSamples);
                float x = SnapTracePixel(graph.x + graph.width * _ecgTrace.SampleCellCenter(column, TraceSamples));
                Fill(new Rect(x-2,graph.y,5,3),WarningInk);
                Fill(new Rect(x,graph.y+3,1,3),WarningInk);
            }
        }
        private static string NumberOrDash(double number) { return double.IsNaN(number) || number <= 0 ? "—" : ((int)Math.Round(number)).ToString(); }
        private void DrawCompressionCue(Rect? placement = null)
        {
            var cue = placement ?? (RoomBedside ? RoomCompressionCue : new Rect(423,149,373,52));
            if (!DrawWardPlate(cue)) Fill(cue,Background);
            bool powered = _session.View.PoweredCprActive;
            bool compact = cue.height < 45;
            bool stacked = cue.width < 300;
            float width = cue.width-22;
            var title=stacked ? new Rect(cue.x+10,cue.y+2,width,18) :
                new Rect(cue.x+12,cue.y+3,compact ? 145 : 348,23);
            var status=stacked ? new Rect(cue.x+10,cue.y+20,width,17) :
                compact ? new Rect(cue.x+162,cue.y+4,195,22) : new Rect(cue.x+12,cue.y+23,348,20);
            ReadableLabel(title,Texts.T(powered ? "CPR · Compressor" : "CPR · Space"),_label,fit:compact || stacked);
            ReadableLabel(status,Texts.T(_session.View.CompressionFeedback),_small,fit:compact || stacked);
            double since = _session.SecondsSinceCompression;
            float line = cue.yMax-7;
            Fill(new Rect(cue.x+12,line,width,4),Grid);
            if (!powered) Fill(new Rect(cue.x+12+width*.53f,line-1,width*.26f,6),EcgInk);
            Fill(new Rect(cue.x+12+(width-6)*(float)Math.Min(1,since),line-2,6,8),WarningInk);
        }
        private void ReleaseCriticalTextures()
        {
            _arterialTrace.Dispose();
            _co2Trace.Dispose();
        }
    }
}

