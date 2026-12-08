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
        internal Func<string> CalendarPrepNotice { get; set; }
        public Action<int> DispatchCommand { get; set; }
        public Func<bool> OverflowAvailable { get; set; }
        public Func<bool> ToggleOverflow { get; set; }
        internal Func<int,bool> DispatchBooked { get; set; }
        internal Func<int,bool> DispatchBookingAvailable { get; set; }
        internal Func<int,string> DispatchReadiness { get; set; }
        internal Func<int,string> BookingOrigin { get; set; }
        internal Func<int,string> ReferralOrigin { get; set; }
        private int _referralPanel;
        private bool _areaBooked, _wardBooked, _referralCanBook;
        private string _referralReadiness, _referralNetworkHint;
        private const string AreaTransferDescription =
            "Nearby clinics and crews send patients. Fit gear for every area to book. Cases you haven't seen come first.";
        private const string WardTransferDescription =
            "When the station ward is full, it sends a patient here and pays for care and supplies up to its limit.";

        private void DrawDispatch()
        {
            if (DoctorRack.Tier != 4 || DispatchCommand == null) return;
            DrawDispatchTab(new Rect(264,10,221,39),"Area transfers",DoctorHost.AreaOrder);
            DrawDispatchTab(new Rect(491,10,221,39),"Ward transfers",DoctorHost.OverflowOrder);
            if (_referralPanel == 0) return;

            bool ward = _referralPanel == DoctorHost.OverflowOrder;
            DrawStatusPlate(new Rect(39,244,348,58),Texts.T(ward ? WardTransferDescription : AreaTransferDescription));
            if (!string.IsNullOrEmpty(_referralReadiness))
                DrawStatusPlate(new Rect(39,304,348,50),_referralReadiness);

            string action = ward ? (_wardBooked ? "Cancel ward booking" : "Book ward transfer") :
                (_areaBooked ? "Cancel area booking" : "Book area transfer");
            if (Control(new Rect(39,358,348,36),Texts.T(action),_referralCanBook,tone:ControlTone.Handover))
            {
                if (ward) ToggleOverflow?.Invoke();
                else DispatchCommand(DoctorHost.AreaOrder);
                ReadReferralPanel();
            }
        }

        private void DrawDispatchTab(Rect rect,string caption,int channel)
        {
            bool selected = _referralPanel == channel;
            bool booked = channel == DoctorHost.OverflowOrder ? _wardBooked : _areaBooked;
            string label = Texts.T(caption);
            if (Control(rect,label,true,visibleCaption:booked ? label+"  ✓" : null,
                tone:selected ? ControlTone.Handover : ControlTone.Navigation))
            {
                _referralPanel = selected ? 0 : channel;
                ReadReferralPanel();
            }
            if (selected && Event.current.type == EventType.Repaint)
                Fill(new Rect(rect.x+12,rect.yMax-5,rect.width-24,2),Ink);
        }

        private void ReadReferralPanel()
        {
            _areaBooked = DispatchBooked?.Invoke(DoctorHost.AreaOrder) == true;
            _wardBooked = DispatchBooked?.Invoke(DoctorHost.OverflowOrder) == true;
            if (_referralPanel == 0) return;
            _referralCanBook = DispatchBookingAvailable?.Invoke(_referralPanel) == true;
            _referralReadiness = DispatchReadiness?.Invoke(_referralPanel);
            if (_referralPanel == DoctorHost.OverflowOrder && !_wardBooked && OverflowAvailable?.Invoke() != true)
                _referralReadiness = _referralNetworkHint ?? Texts.T("Unlock Ward overflow referrals through Wild’s network.");
        }

        private readonly bool[] _fitted = new bool[DoctorRack.Instruments.Length];

        private void DrawReferralReadiness()
        {
            if (_shopContext && DoctorRack.Tier >= 2 && (DoctorRack.Tier != 4 || _referralPanel == 0) &&
                !string.IsNullOrEmpty(_referralNetworkHint))
                DrawStatusPlate(new Rect(39,244,348,96),_referralNetworkHint);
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
        private string _vacantBedHint, _calendarPrepNotice;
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
            _referralPanel = 0;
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
            if (_shopContext && DoctorRack.Tier == 4 && _referralPanel == 0)
            {
                if (DispatchBooked?.Invoke(DoctorHost.AreaOrder) == true) _referralPanel = DoctorHost.AreaOrder;
                else if (DispatchBooked?.Invoke(DoctorHost.OverflowOrder) == true) _referralPanel = DoctorHost.OverflowOrder;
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
                _vacantBedHint = IntakeHint?.Invoke() ?? (DoctorRack.ShopReady
                    ? "The gear is ready. I'll call the next customer at the counter."
                    : "I can treat simple wounds. For resuscitation I need the rack fitted and powered.");
                _referralNetworkHint = DoctorReferralNetwork.NextReferralHint(DoctorRack.ActiveStore);
                if (DoctorRack.Tier == 4) ReadReferralPanel();
            }
            if (_model < 4 || !_fitted[2]) _automaticCuff = false;
            _calendarPrepNotice = Visible && VacantShopBed ? CalendarPrepNotice?.Invoke() : null;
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

        private void DrawReferralStock()
        {
            ReadableLabel(new Rect(420,605,460,27),Texts.T(_trayFitted ?
                "Supplies available for referrals" : "Fit the syringe tray for injection referrals."),_small);
            void Count(float x,float y,string item,long units)
            {
                ReadableLabel(new Rect(x,y,227,27),Texts.T(item)+"  × "+units,units == 0 ? _warning : _small);
            }
            Count(420,635,"Sterile syringe",_referralSyringes);
            Count(658,635,"Blood Bag",_referralBlood);
            Count(420,665,"BroadGuard",_referralBroadGuard);
            Count(658,665,"GlucoRescue",_referralGlucoRescue);
        }

        private void DrawMountedKit()
        {
            Frame(new Rect(11,465,1258,236));
            ReadableLabel(new Rect(22,466,400,26),Texts.T("Fitted equipment"),_title);
            int slot=0;
            int count=(_samplerFitted ? 1 : 0)+(_trayFitted ? 1 : 0);
            foreach(bool fitted in _fitted) if(fitted) count++;
            int columns=count>12 ? Math.Max(7,(count+2)/3) : count>10 ? 6 : 5, cellWidth=1235/columns;
            bool compact=count>12;
            var kitLabel = compact ? new GUIStyle(_small) {fontSize=columns >= 10 ? 14 : 15} : _small;
            void DrawItem(string name,Sprite icon)
            {
                float x = 20 + (slot % columns) * cellWidth, y = (compact ? 492 : 502) + (slot / columns) * (compact ? 37 : 48);
                slot++;
                Fill(new Rect(x, y, cellWidth-4, compact ? 35 : 44), Background);
                int inset=columns >= 10 ? 16 : compact ? 24 : 39;
                if (icon != null) GUI.DrawTexture(new Rect(x+2, y+3, inset-4, compact ? 28 : 33), icon.texture, ScaleMode.ScaleToFit);
                ReadableLabel(new Rect(x+inset,y,cellWidth-inset-5,compact ? 37 : 43),Texts.T(name),kitLabel);
            }
            for (int i=0;i<_fitted.Length;i++)
                if (_fitted[i]) DrawItem(DoctorRack.Instruments[i].Name,_icons[i]);
            if (_samplerFitted) DrawItem("Glucose sampler",_samplerIcon);
            if (_trayFitted) DrawItem("Syringe tray",_trayIcon);
            if (slot == 0) ReadableLabel(new Rect(22,502,600,43),Texts.T("No equipment fitted."),_label);
            DrawPowerSummary(605,_monitorId,_monitorPower,_monitorCapacity);
            DrawPowerSummary(635,_defibId,_defibPower,_defibCapacity);
            if (_fitted[7]) DrawPowerSummary(665,DoctorKit.Station,_stationPower,_stationCapacity);
            DrawHubPower(new Rect(888,605,365,28));
            if (PhysicalEquipment && DoctorRack.Tier >= 2) DrawReferralStock();
            if (_hasRack && OpenInventory != null &&
                Control(new Rect(888, 638, 365, 48), Texts.T("Open equipment rack"), true))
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
