using System;
using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        // The first four pages are the portable instrument selector. These faces belong to objects in the ward.
        private enum WardInstrument { Diagnostics = 4, Ventilator, Pump, Ecmo }

        private static readonly CriticalAction[] WardDiagnosticActions =
            { CriticalAction.TwelveLead, CriticalAction.Arterial, CriticalAction.Scan, CriticalAction.SampleChemistry, CriticalAction.SampleGlucose };
        private static readonly CriticalAction[] WardVentilatorActions =
            { CriticalAction.Ventilate, CriticalAction.ServiceCircuit };
        private static readonly CriticalAction[] WardPumpActions =
            { CriticalAction.Blood, CriticalAction.Biogel, CriticalAction.Pump };

        private static readonly string[] WardSpriteNames =
        {
            "doctor_ward_chart", "doctor_ward_medicines", "doctor_ward_diagnostics", "doctor_ward_aed",
            "doctor_ward_defibrillator", "doctor_ward_ventilator", "doctor_ward_pump", "doctor_ward_compressor", "doctor_ward_ecmo"
        };
        private readonly Texture2D[] _wardSprites = new Texture2D[WardSpriteNames.Length];
        private static readonly string[] FurnitureIds = { "doctor_ward_clinical_cart", "doctor_ward_rescue_cart",
            "doctor_ward_support_cart", "doctor_ward_monitor_shelf", "doctor_ward_monitor_arm" };
        private readonly Texture2D[] _furniture = new Texture2D[FurnitureIds.Length];
        private readonly GUIContent _wardHint = new GUIContent();
        private bool _wardReturnToDefibrillator, _wardArtReady;
        private static readonly Rect WardChartArt = new Rect(4,67,39,38);
        private static readonly Rect WardMedicinesArt = new Rect(47,71,44,29);
        private static readonly Rect WardDiagnosticsArt = new Rect(47,107,46,30);
        private static readonly Rect WardMonitorArt = new Rect(208,5,112,66);
        // Two columns under the monitor. A replacement or a new device must never move its neighbours.
        private static readonly Rect WardDefibrillatorArt = new Rect(217.5f,72,47,33);
        private static readonly Rect WardVentilatorArt = new Rect(259.5f,72,46,33);
        private static readonly Rect WardPumpArt = new Rect(297.5f,100,22.5f,33.75f);
        private static readonly Rect WardCompressorArt = new Rect(222,109,38,26);
        private static readonly Rect WardEcmoArt = new Rect(260,108,37.5f,28.5f);
        private static readonly Rect WardEcmoHousing = new Rect(8,1,34,26);
        private Rect ChartArt => WardUpright ? new Rect(1.5f,67,39,38) : WardChartArt;
        private Rect MedicinesArt => WardUpright ? new Rect(35.5f,71,44,29) : WardMedicinesArt;
        private Rect DiagnosticsArt => WardUpright ? new Rect(76.5f,70,46,30) : WardDiagnosticsArt;

        private bool WardArtworkAvailable
        {
            get
            {
                if (_wardArtReady) return true;
                foreach (var mod in ModLoader.Mods)
                {
                    if (mod.Manifest?.ID != DoctorMod.ModId || mod.Textures == null) continue;
                    for (int i = 0; i < WardSpriteNames.Length; i++)
                        if (mod.Textures.TryGetValue(WardSpriteNames[i],out _wardSprites[i]) && _wardSprites[i] != null)
                            _wardSprites[i].filterMode = FilterMode.Point;
                    foreach (var sprite in _wardSprites)
                        if (sprite == null) return false;
                    for (int i=0;i<FurnitureIds.Length;i++)
                        if (mod.Textures.TryGetValue(FurnitureIds[i],out _furniture[i]) && _furniture[i] != null)
                            _furniture[i].filterMode=FilterMode.Point;
                    for (int i=0;i<_interiors.Length;i++)
                    {
                        var key="doctor_ward_room_"+(1+i%4)+(i>=4 ? "_backup" : "");
                        if (mod.Textures.TryGetValue(key,out var room) && room!=null &&
                            room.width==960 && room.height==400)
                        {
                            room.filterMode=FilterMode.Point;
                            room.wrapMode=TextureWrapMode.Clamp;
                            _interiors[i]=room;
                        }
                    }
                    _wardArtReady = true;
                    return true;
                }
                return false;
            }
        }

        private bool WardFocusedInstrument => _criticalPage >= (int)WardInstrument.Diagnostics;
        private bool WardDiagnosticFace => _criticalPage == (int)WardInstrument.Diagnostics;
        private bool WardVentilatorFace => _criticalPage == (int)WardInstrument.Ventilator;
        private bool WardPumpFace => _criticalPage == (int)WardInstrument.Pump;
        private string WardInstrumentName => (WardInstrument)_criticalPage switch
        {
            WardInstrument.Diagnostics => "Bedside monitor",
            WardInstrument.Ventilator => "Ventilator",
            WardInstrument.Ecmo => "ECMO console",
            WardInstrument.Pump => InfusionDevice,
            _ => "Clinical instruments"
        };

        private CriticalAction[] WardInstrumentActions => (WardInstrument)_criticalPage switch
        {
            WardInstrument.Diagnostics => WardDiagnosticActions,
            WardInstrument.Ventilator => WardVentilatorActions,
            WardInstrument.Pump => WardPumpActions,
            _ => Array.Empty<CriticalAction>()
        };

        private void OpenWardInstrument(WardInstrument instrument, BodyPart site = BodyPart.None)
        {
            _confirmEcmoWithdrawal = false;
            CloseAccessoryFace();
            _criticalOpen = true;
            _criticalPage = (int)instrument;
            _selectedTreatment = null;
            _selectedMedicineLot = null;
            _returnAfterBloodConfirmation = false;
            _deviceNotice = "";
            if (instrument == WardInstrument.Pump) site = WardAccessSite();
            if (site != BodyPart.None) _selectedPart = site;
        }

        private BodyPart WardAccessSite()
        {
            if (_selectedPart == BodyPart.LeftForearm || _selectedPart == BodyPart.RightForearm)
                return _selectedPart;
            return _session.ForearmAccessIssue(BodyPart.RightForearm) == null ? BodyPart.RightForearm : BodyPart.LeftForearm;
        }

        private bool WardFitted(CriticalGear gear)
        {
            if (PhysicalEquipment) return _hasRack && DoctorRack.Mounted(DoctorCriticalEquipment.Item(gear));
            if (gear == CriticalGear.Ecmo) return _session.IsEquipmentEligible && _fitted[EcmoSlot];
            if (!_session.IsEquipmentEligible) return false;
            return gear == CriticalGear.Ventilator ? _model >= 4 : _model >= 3;
        }

        private bool WardBloodConsole => !HasSilvaVisit && WardArtworkAvailable;
        private string WardBloodGuide => WardFitted(CriticalGear.BloodStation) ? Workflow ?
            "Open pump / blood" : "Open the blood station at the lower right." :
            Format("Fit {0} to the bedside rack.",Texts.T("Blood station"));

        private static Rect ProjectWardArt(Rect stage)
        {
            // The full-screen camera covers the entire 320 × 160 room.
            float horizontal = WardViewport.width/320f;
            float vertical = WardViewport.height/160f;
            return new Rect(WardViewport.x+stage.x*horizontal,WardViewport.y+stage.y*vertical,
                stage.width*horizontal,stage.height*vertical);
        }

        private bool WardChartObject(bool active,bool artworkOnly = false) => WardArtworkAvailable &&
            WardObject(ProjectWardArt(ChartArt),"doctor_ward_chart","Patient chart",
                "Read the history and findings, or record a diagnosis.",active,exposed:active,artworkOnly:artworkOnly,
                visiblePixels:WardUpright ? new Rect(7,4,26,28) : (Rect?)null,
                warning:LessonReadyToFile || _session.ChartActionPending,cue:BedsideAudio.PaperTouch);

        private void DrawStation(int index,Rect position)
        {
            if (!WardUpright || Event.current.type!=EventType.Repaint || _furniture[index]==null) return;
            Color old=GUI.color;
            if (_emergencyLights) GUI.color=new Color(.54f,.60f,.70f,1);
            GUI.DrawTexture(ProjectWardArt(position),_furniture[index],ScaleMode.StretchToFill);
            GUI.color=old;
        }

        private bool DrawWardDevices(bool active,bool includeDiagnostics = true,bool leftActive = true,bool artworkOnly = false)
        {
            if (!WardArtworkAvailable) return false;
            if (_model>=2)
            {
                if (_interiorGrade>=3) DrawStation(4,new Rect(198.5f,24,34,44));
                DrawStation(3,new Rect(211,48,106,33));
            }
            if (!IsLesson || LessonReadyToFile) DrawStation(0,new Rect(2,78,117,36));
            if (_defibId != null && _silvaVisit != SilvaEncounter.CuffLesson)
            {
                DrawStation(1,new Rect(219,81,44,31));
                bool manual = _session.View.ManualDefibrillator;
                string issue = DefibControlsIssue;
                string description = !DefibPadsAttached ? "Place both pads on the patient's chest." :
                    manual ? "Set the energy, charge and deliver a shock." : "Open the AED to analyze the rhythm.";
                Color lamp = issue != null ? WarningInk : _session.View.ChargedJoules > 0 ? ShockLamp : EcgInk;
                bool ready = !IsLesson || _lessonOperation == LessonOperation.OpenDefibrillator ||
                    _lessonOperation == LessonOperation.AttachDefibPads;
                if (WardObject(ProjectWardArt(WardDefibrillatorArt),manual ? "doctor_ward_defibrillator" : "doctor_ward_aed",
                    DefibOpener,description,active && ready,issue,new Rect(5,4,37,26),(lamp,new Rect(33,13,1.5f,1.5f)),
                    warning:issue != null,title:manual ? "Manual defibrillator" : "Portable AED",
                    guide:IsLesson && _lessonOperation == LessonOperation.OpenDefibrillator,artworkOnly:artworkOnly))
                    OpenWardDefibrillator();
                DrawCarmichealStamp(ProjectWardArt(new Rect(WardDefibrillatorArt.x+18,WardDefibrillatorArt.y+9,8,4)));
            }
            if (IsLesson) return true;

            if (WardObject(ProjectWardArt(MedicinesArt),"doctor_ward_medicines","Medication tray",
                "Choose a medicine and check the lot before giving it.",active && leftActive,
                visiblePixels:new Rect(2,2,40,26),exposed:leftActive,artworkOnly:artworkOnly))
            {
                if (_silvaVisit == SilvaEncounter.Farewell) OpenMedicineTray();
                else OpenQuickCare(QuickPanel.Medicines);
            }

            if (includeDiagnostics && ShowsInstrumentRail &&
                WardObject(ProjectWardArt(DiagnosticsArt),"doctor_ward_diagnostics","Clinical instruments",
                    "Choose an instrument for a test or procedure.",active && leftActive,
                    visiblePixels:new Rect(5,2,36,26),exposed:leftActive,artworkOnly:artworkOnly))
            {
                if (Workflow) ChooseArea(WorkArea.Tests);
                else
                {
                    OpenWardInstrument(WardInstrument.Diagnostics);
                    _criticalPage = 0;
                }
            }

            if (WardFitted(CriticalGear.Ventilator))
            {
                DrawStation(2,new Rect(261,81,44,31));
                string issue = CriticalEquipmentIssue(CriticalAction.Ventilate,acquiring:false);
                Color lamp = issue != null ? WarningInk : _session.VentilatorRunning ? EcgInk : MutedInk;
                if (WardObject(ProjectWardArt(WardVentilatorArt),"doctor_ward_ventilator","Open ventilator",
                    "Start assisted breathing or check the circuit.",active,issue,new Rect(7,3,31,29),
                    (lamp,new Rect(30,18,1,1)),warning:issue != null,title:"Ventilator",artworkOnly:artworkOnly))
                    OpenWardInstrument(WardInstrument.Ventilator,BodyPart.Head);
            }

            bool bloodStation = WardFitted(CriticalGear.BloodStation);
            if (bloodStation || WardFitted(CriticalGear.Pump))
            {
                string issue = CriticalEquipmentIssue(bloodStation ? CriticalAction.Blood : CriticalAction.Pump,acquiring:false);
                bool bloodRunning = _session.MachineSeconds(CriticalAction.Blood) > 0;
                bool infusionRunning = _session.MachineSeconds(CriticalAction.Pump) > 0;
                string hint = bloodRunning ? ClinicSession.BloodRunningCue : infusionRunning ? "ClearFlow infusion is running." : issue;
                Color lamp = bloodRunning || infusionRunning ? EcgInk : issue == null ? MutedInk : WarningInk;
                if (WardObject(ProjectWardArt(WardPumpArt),"doctor_ward_pump",bloodStation ? "Blood station" : "Infusion pump",
                    Workflow ? "Open pump / blood" :
                    bloodStation ? "Choose a blood bag and confirm the transfusion." : "Set up an infusion through a forearm port.",
                    active,hint,new Rect(4,5,23,36),(lamp,new Rect(9,30,2,1)),warning:issue != null,
                    title:InfusionDevice,artworkOnly:artworkOnly))
                    OpenWardInstrument(WardInstrument.Pump);
            }

            bool ecmoFitted = EcmoConsoleVisible;
            if (ecmoFitted &&
                WardObject(ProjectWardArt(WardEcmoArt),"doctor_ward_ecmo","ECMO console",_session.EcmoStatus,
                    active,hint:EcmoSupplyIssue,visiblePixels:WardEcmoHousing,artworkOnly:artworkOnly))
                OpenWardInstrument(WardInstrument.Ecmo);

            if (HasCompressorDevice)
            {
                string issue = CompressorPowerIssue();
                const string name = "Open compressor", title = "Chest compressor";
                const string description = "Open the controls for powered chest compressions.";
                Color lamp = _session.View.PoweredCprActive ? EcgInk : issue == null ? MutedInk : WarningInk;
                Vector2 sternum = default;
                bool mountedOverPatient = WardUpright && _session.CompressorAttached &&
                    TryProjectPatientSite(BodyPart.Chest,out sternum);
                Rect parked = WardCompressorArt;
                if (!mountedOverPatient)
                    CpImage(8,ProjectWardArt(new Rect(parked.x,parked.y+2,parked.width,25)));
                bool pressed = mountedOverPatient
                    ? !artworkOnly && WardDeviceControl(new Rect(sternum.x-65,sternum.y-23,130,21),name,description,
                        active,issue,issue != null,title,true,false)
                    : WardObject(ProjectWardArt(parked),
                        "doctor_ward_compressor",name,description,active,issue,new Rect(3,3,31,20),
                        (lamp,new Rect(16,12,2,1)),warning:issue != null,title:title,artworkOnly:artworkOnly);
                if (pressed) OpenCompressorPanel();
            }
            return true;
        }

        private bool WardRackCabinet(bool active) =>
            WardObject(ProjectWardArt(DiagnosticsArt),"doctor_ward_diagnostics","Fitted equipment",
                "Check which instruments are fitted to the rack.",active,
                visiblePixels:new Rect(5,2,36,26));

        // IMGUI already disables the background for the chart, procedure, medication and instrument menus.
        // These faces paint over the room while leaving their own controls enabled.
        private bool WardDeviceLayerExposed => GUI.enabled && (Workflow || !_wardChartOpen && !_defibOpen && !_compressorOpen) &&
            !_confirmReset && !_hostPaused && !(_wardKitOpen && !LiveCare);

        private void DrawWardMonitorTarget(bool active)
        {
            if (!InteractiveWard || _model < 2 || _session.View.SettlementReady) return;
            Rect bounds = ActiveMonitorBounds;
            string caption = Texts.T("Bedside monitor");
            bool available = active && GUI.enabled;
            Rect face=bounds;
            if (Workflow && MonitorIssue==null && _session.GetMonitorAlarm(MonitorAlarmChannel.Power).Level==MonitorAlarmLevel.None)
            {
                // The last 46 pixels of the monitor glass are reserved for NIBP and, on M4, temperature.
                var glass=MonitorGlassBounds(_model,bounds);
                float top=glass.yMax-MonitorReadoutHeight;
                face.height=top-bounds.y;
                var pressure=new Rect(glass.x+6,top,glass.width-12,MonitorReadoutHeight-4);
                if (TemperatureOnGlass(_model,_session))
                {
                    pressure.width-=TemperatureColumn+MonitorColumnGap;
                    var thermal=new Rect(pressure.xMax+MonitorColumnGap,top,TemperatureColumn,pressure.height);
                    if (WardReadout(thermal,Texts.T("Open thermometer"),available))
                    {
                        ChooseArea(WorkArea.Site);
                        _selectedPart=BodyPart.Head;
                        _accessoryFace=AccessoryFace.Thermometer;
                    }
                }
                bool repeat = CanRepeatCuff;
                if (WardReadout(pressure,Texts.T(repeat ? "NIBP · repeat reading" : "NIBP · pressure cuff"),available))
                    WorkCuffReading(repeat);
            }
            Observe(face,"button",caption,available);
            if (WardDeviceLayerExposed)
            {
                string issue = MonitorIssue;
                bool hover = face.Contains(_pointer);
                var powerAlarm = _session.GetMonitorAlarm(MonitorAlarmChannel.Power);
                bool signal = powerAlarm.Level == MonitorAlarmLevel.Urgent || issue != null;
                if (available) DrawWardDeviceOutline(bounds,hover,signal);
                if (hover) SetWardDeviceHint(caption,"Open the monitor to connect sensors and take readings.",issue ?? _hoverReason);
            }
            if (available && TrackPress(_replaying ? ReplayPress(face,caption) : GUI.Button(face,GUIContent.none,GUIStyle.none)))
            {
                if (Workflow) LeaveWorkFace();
                OpenWardInstrument(WardInstrument.Diagnostics,Workflow ? BodyPart.None : BodyPart.Chest);
            }
        }

        private bool CanRepeatCuff => _cuffWrappedAt!=BodyPart.None && !_session.View.CuffMeasuring && !_session.View.HandsBusy &&
            !HasSilvaVisit && EquipmentIssue(ClinicalAction.MeasureCuff)==null &&
            _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,_cuffWrappedAt)==null;

        private void WorkCuffReading(bool repeat)
        {
            WorkCuff();
            if (repeat && _selectedPart==_cuffWrappedAt && _accessoryFace==AccessoryFace.Cuff) Act(ClinicalAction.MeasureCuff);
        }

        private bool WardReadout(Rect rect,string caption,bool active)
        {
            Observe(rect,"button",caption,active);
            if (!active) return false;
            if (rect.Contains(_pointer))
            {
                DrawWardDeviceOutline(rect,true,false);
                _hoverReason=caption;
            }
            return TrackPress(_replaying ? ReplayPress(rect,caption) : GUI.Button(rect,GUIContent.none,GUIStyle.none));
        }

        private void DrawWardMonitorConnectorKeys(bool active)
        {
            bool ecgConnected = _session.View.EcgConnected;
            ClinicalAction ecgAction = ecgConnected ? ClinicalAction.CheckConnections : ClinicalAction.AttachEcg;
            if (ProcedureControl(Workflow ? new Rect(23,182,225,36) : new Rect(29,335,180,34),Texts.T(ecgConnected ? "Check connections" : "Attach ECG"),
                active && (!IsLesson || _suggestedAction == ecgAction),EquipmentIssue(ecgAction),tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(BodyPart.Chest);
                Act(ecgAction);
            }
            if (ProcedureControl(Workflow ? new Rect(253,182,225,36) : new Rect(219,335,180,34),Texts.T("Attach oximeter"),
                active && !_session.View.OximeterConnected && (!IsLesson || _suggestedAction == ClinicalAction.AttachOximeter),
                EquipmentIssue(ClinicalAction.AttachOximeter) ?? _session.ClinicalSiteIssue(ClinicalAction.AttachOximeter,_session.PreferredFinger),
                tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(_session.PreferredFinger);
                Act(ClinicalAction.AttachOximeter);
            }
            if (ProcedureControl(Workflow ? new Rect(23,222,225,36) : new Rect(409,335,180,34),Texts.T("Open pressure cuff"),
                active && (!IsLesson || _suggestedAction == ClinicalAction.MeasureCuff),
                EquipmentIssue(ClinicalAction.MeasureCuff) ?? _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,_session.PreferredUpperArm),
                tone:ControlTone.Assessment))
            {
                if (Workflow) WorkCuff();
                else
                {
                    CloseWardDeviceFace(_session.PreferredUpperArm);
                    _accessoryFace = AccessoryFace.Cuff;
                }
            }
            if (IsLesson) return;
            string thermalIssue = _session.TemperatureMode != ThermometerMode.None ? null :
                _fitted[ThermalMonitorSlot] ? ThermalPowerIssue : "Fit a thermometer to the bedside rack.";
            if (ProcedureControl(Workflow ? new Rect(253,222,225,36) : new Rect(599,335,180,34),Texts.T("Open thermometer"),active,thermalIssue,tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(BodyPart.Head);
                _accessoryFace = AccessoryFace.Thermometer;
            }
        }

        private void CloseWardDeviceFace(BodyPart site)
        {
            _criticalOpen = false;
            _criticalPage = 0;
            _selectedPart = site;
        }

        private bool WardObject(Rect bounds,string spriteId,string name,string description,bool active,string hint = null,
            Rect? visiblePixels = null,(Color Ink, Rect Pixels)? indicator = null,bool warning = false,
            string title = null,bool exposed = true,bool guide = false,bool artworkOnly = false,string cue = BedsideAudio.DeviceSwitch)
        {
            int index = Array.IndexOf(WardSpriteNames,spriteId);
            Texture2D sprite = index < 0 ? null : _wardSprites[index];
            if (sprite == null) return false;
            Rect PixelRect(Rect pixels)
            {
                // Device hit areas and lamps use authored stage units at any raster density.
                float zoom = spriteId=="doctor_ward_pump" || spriteId=="doctor_ward_ecmo" ? .75f : 1f;
                float x = WardViewport.width/320f*zoom, y = WardViewport.height/160f*zoom;
                return new Rect(bounds.x+pixels.x*x,bounds.y+pixels.y*y,pixels.width*x,pixels.height*y);
            }
            Rect hit = visiblePixels.HasValue ? PixelRect(visiblePixels.Value) : bounds;
            if (Event.current.type == EventType.Repaint)
            {
                if (_emergencyLights && !warning && (spriteId=="doctor_ward_ventilator" && _session.VentilatorRunning ||
                    spriteId=="doctor_ward_ecmo" && _session.EcmoRunning ||
                    spriteId=="doctor_ward_pump" && (_session.BagRemaining(true)>0 || _session.BagRemaining(false)>0) ||
                    (spriteId=="doctor_ward_aed" || spriteId=="doctor_ward_defibrillator") && DefibPadsAttached))
                    DrawBackupPool(bounds);
                if (!AnimatedProp(spriteId,bounds)) GUI.DrawTexture(bounds,sprite,ScaleMode.StretchToFill);
                WardIndicators(spriteId,bounds);
                if (indicator.HasValue)
                    Fill(PixelRect(indicator.Value.Pixels),indicator.Value.Ink);
            }
            return !artworkOnly && WardDeviceControl(hit,name,description,active,hint,warning,title,exposed,guide,cue);
        }

        private bool WardDeviceControl(Rect hit,string name,string description,bool active,string hint,
            bool warning,string title,bool exposed,bool guide,string cue = BedsideAudio.DeviceSwitch)
        {
            if (!exposed && Workflow) return false;
            bool usable = active && WardDeviceLayerExposed;
            bool hover = exposed && WardDeviceLayerExposed && hit.Contains(_pointer);
            string nameText = Texts.T(name);
            Observe(hit,"button",nameText,usable);
            if (usable)
            {
                if (name is "Infusion pump" or "Blood station" && GuideInfusion && !WorkBusy &&
                    !AccessoryAtSite && Event.current.type==EventType.Repaint && WorkHighlight())
                    DrawWardFocus(hit,BedsideHighlightInk);
                else DrawWardDeviceOutline(hit,hover,warning,name=="Patient chart");
            }
            if (usable && guide) _lessonFocus = hit;
            if (hover)
            {
                SetWardDeviceHint(title == null ? nameText : Texts.T(title),description,hint);
            }
            if (!usable || !TrackPress(_replaying ? ReplayPress(hit,nameText) : GUI.Button(hit,GUIContent.none,GUIStyle.none),cue))
                return false;
            if (Workflow) LeaveWorkFace();
            return true;
        }

        // The gap below the support cart clears all mounted devices and the transport controls.
        // A pointer parked on the monitor must not hide the rescue cart while a page is open.
        private static readonly Rect StationHint = new Rect(822,613,435,33);
        private string _stationAction;

        private void SetWardDeviceHint(string localizedName,string description,string state)
        {
            if (Workflow && _pointer.x>=810 && _pointer.y<StationHint.y)
            {
                _wardHint.text = String.IsNullOrEmpty(state) ? localizedName : localizedName+" · "+Texts.T(state);
                _stationAction = Texts.T(description);
                return;
            }
            _stationAction = null;
            _wardHint.text = localizedName + "\n" + Texts.T(description);
            if (!string.IsNullOrEmpty(state)) _wardHint.text += "\n" + Texts.T(state);
        }

        private void DrawWardDeviceOutline(Rect bounds,bool hover,bool signal,bool chart=false)
        {
            if (Event.current.type != EventType.Repaint || !(hover || signal)) return;
            if (!Workflow) { DrawWardFocus(bounds,BedsideHighlightInk); return; }
            if (chart && signal && !_observedCritical && !_session.View.CuffMeasuring &&
                !GuideInfusion && !GuideArterial && !WorkBleedAtSite && WorkHighlight())
                DrawWardFocus(bounds,BedsideHighlightInk);
            else if (!chart && signal) DrawWardFocus(bounds,WarningInk);
            else if (hover) DrawWardFocus(bounds,WorkSelectionInk);
        }

        internal static void DrawWardOutline(Rect bounds,Color ink,float stroke = 1.5f)
        {
            if (Event.current.type != EventType.Repaint) return;
            Fill(new Rect(bounds.x,bounds.y,bounds.width,stroke),ink);
            Fill(new Rect(bounds.x,bounds.yMax-stroke,bounds.width,stroke),ink);
            float sideHeight = bounds.height-2f*stroke;
            Fill(new Rect(bounds.x,bounds.y+stroke,stroke,sideHeight),ink);
            Fill(new Rect(bounds.xMax-stroke,bounds.y+stroke,stroke,sideHeight),ink);
        }

        private static void DrawWardFocus(Rect bounds,Color color)
        {
            const float arm = 8, stroke = 1.5f;
            Fill(new Rect(bounds.x,bounds.y,arm,stroke),color);
            Fill(new Rect(bounds.x,bounds.y,stroke,arm),color);
            Fill(new Rect(bounds.xMax-arm,bounds.y,arm,stroke),color);
            Fill(new Rect(bounds.xMax-stroke,bounds.y,stroke,arm),color);
            Fill(new Rect(bounds.x,bounds.yMax-stroke,arm,stroke),color);
            Fill(new Rect(bounds.x,bounds.yMax-arm,stroke,arm),color);
            Fill(new Rect(bounds.xMax-arm,bounds.yMax-stroke,arm,stroke),color);
            Fill(new Rect(bounds.xMax-stroke,bounds.yMax-arm,stroke,arm),color);
        }

        private void DrawWardTooltip()
        {
            if (!String.IsNullOrEmpty(_wardHint.text) && _stationAction!=null)
            {
                Fill(StationHint,Background);
                Fill(new Rect(StationHint.x,StationHint.y,3,StationHint.height),WorkSelectionInk);
                var line=new Rect(StationHint.x+8,StationHint.y,StationHint.width-14,16);
                ReadableLabel(line,_wardHint.text,FitSingleLineStatusText(line,_wardHint.text),fit:true);
                line.y+=16;
                ReadableLabel(line,_stationAction,FitSingleLineStatusText(line,_stationAction),fit:true);
                _wardHint.text = "";
                _stationAction = null;
                return;
            }
            if (String.IsNullOrEmpty(_wardHint.text) && _hoverReason != null && InteractiveWard)
                _wardHint.text = Texts.T(_hoverReason);
            if (String.IsNullOrEmpty(_wardHint.text)) return;
            // Short body-site names shouldn't occupy an entire equipment tooltip.
            float width = _wardHint.text.IndexOf('\n') >= 0 ? 296 :
                Mathf.Clamp(Mathf.RoundToInt(MeasureTextWidth(_small,_wardHint))+21,72,296);
            float height = Mathf.Clamp(MeasureTextHeight(_small,_wardHint,width-18)+12,28,Height-72);
            float left = _pointer.x+14;
            if (left+width > Width-12) left = _pointer.x-width-14;
            left = Mathf.Clamp(left,12,Width-width-12);
            float top = _pointer.y+21;
            if (top+height > Height-43) top = _pointer.y-height-10;
            top = Mathf.Clamp(top,12,Height-43-height);
            var plate = new Rect(left,top,width,height);
            Rect monitor = ActiveMonitorBounds;
            if (WardUpright)
            {
                // Keep other hover tips off the patient, findings and live traces.
                float edge = WardFindingStatusBounds.xMax;
                float below = monitor.yMax+6;
                bool right = _pointer.x >= Width*.5f && below+height <= 600;
                if (right)
                {
                    plate.x = Mathf.Clamp(left,810,Width-width-18);
                    plate.y = Mathf.Clamp(top,below,600-height);
                    if (plate.Contains(_pointer))
                    {
                        if (_pointer.y-10-height >= below) plate.y = _pointer.y-10-height;
                        else right = false;
                    }
                }
                if (!right)
                {
                    plate.x = Mathf.Clamp(left,18,edge-width);
                    plate.y = Mathf.Clamp(top,12,WardFindingStatusBounds.y-6-height);
                    if (plate.Contains(_pointer)) plate.y = Mathf.Max(12,_pointer.y-height-10);
                }
            }
            else if (plate.Overlaps(monitor) || plate.Overlaps(WardFindingStatusBounds))
                plate.x = Mathf.Max(12,monitor.x-width-8);
            if (!DrawWardPlate(plate))
            {
                Fill(plate,Background);
                Fill(new Rect(plate.x,plate.y,2,plate.height),ChargeLamp);
            }
            ReadableLabel(new Rect(plate.x+8,plate.y+4,plate.width-14,plate.height-7),_wardHint.text,_small);
            _wardHint.text = "";
        }

        private void OpenWardDefibrillator()
        {
            if (_defibPadsStarted < 0)
            {
                BeginChestPadPlacement();
                _wardReturnToDefibrillator = _chestPadsOpen;
                return;
            }
            _defibOpen = true;
            _manualShockConfirmation = false;
            RefreshText();
        }
    }
}
