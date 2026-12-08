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
        private readonly GUIContent _wardHint = new GUIContent();
        private bool _wardReturnToDefibrillator, _wardArtReady;
        private static readonly Rect WardChartArt = new Rect(4,67,39,38);
        private static readonly Rect WardMedicinesArt = new Rect(47,71,44,29);
        private static readonly Rect WardDiagnosticsArt = new Rect(47,107,46,30);
        private static readonly Rect WardMonitorArt = new Rect(208,5,112,66);
        private static readonly Rect WardDefibrillatorArt = new Rect(222,73,47,33);
        private static readonly Rect WardVentilatorArt = new Rect(273,75,46,33);
        private static readonly Rect WardPumpArt = new Rect(277,109,30,45);
        private static readonly Rect WardCompressorArt = new Rect(226,126,38,26);
        // Both tables share the defibrillator's centerline. Only the ECMO housing accepts input.
        private static readonly Rect WardEcmoArt = new Rect(220.5f,121,50,38);
        private static readonly Rect WardEcmoHousing = new Rect(8,1,34,26);
        private static readonly Rect WardCompressorBesideEcmo = new Rect(182,133,38,26);
        private Rect ChartArt => WardUpright ? new Rect(12,67,39,38) : WardChartArt;
        private Rect MedicinesArt => WardUpright ? new Rect(61,71,44,29) : WardMedicinesArt;
        private Rect DiagnosticsArt => WardUpright ? new Rect(57,107,46,30) : WardDiagnosticsArt;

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
            WardInstrument.Pump => WardFitted(CriticalGear.BloodStation) ? "Blood station" : "Infusion pump",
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
        private string WardBloodGuide => WardFitted(CriticalGear.BloodStation) ? "Use the blood station at the foot of the bed." :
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
                warning:LessonReadyToFile || _session.ChartActionPending,cue:BedsideAudio.PaperTouch);

        private bool DrawWardDevices(bool active,bool includeDiagnostics = true,bool leftActive = true,bool artworkOnly = false)
        {
            if (!WardArtworkAvailable) return false;
            if (_defibId != null && _silvaVisit != SilvaEncounter.CuffLesson)
            {
                bool manual = _session.View.ManualDefibrillator;
                string issue = DefibControlsIssue;
                string description = !DefibPadsAttached ? "Place both pads on the patient's chest." :
                    manual ? "Set the energy, charge and deliver a shock." : "Open the AED to analyze the rhythm.";
                Color lamp = issue != null ? WarningInk : _session.View.ChargedJoules > 0 ? ShockLamp : EcgInk;
                bool ready = !IsLesson || _lessonOperation == LessonOperation.OpenDefibrillator ||
                    _lessonOperation == LessonOperation.AttachDefibPads;
                if (WardObject(ProjectWardArt(WardDefibrillatorArt),manual ? "doctor_ward_defibrillator" : "doctor_ward_aed",
                    DefibOpener,description,active && ready,issue,new Rect(5,4,37,26),(lamp,new Rect(26,24,1,1)),
                    warning:issue != null,title:manual ? "Manual defibrillator" : "Portable AED",
                    guide:IsLesson && _lessonOperation == LessonOperation.OpenDefibrillator,artworkOnly:artworkOnly))
                    OpenWardDefibrillator();
                DrawCarmichealStamp(ProjectWardArt(new Rect(WardDefibrillatorArt.x+13,WardDefibrillatorArt.y+13,8,4)));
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
                OpenWardInstrument(WardInstrument.Diagnostics);
                _criticalPage = 0;
            }

            if (WardFitted(CriticalGear.Ventilator))
            {
                string issue = CriticalEquipmentIssue(CriticalAction.Ventilate,acquiring:false);
                Color lamp = issue != null ? WarningInk : _session.VentilatorRunning ? EcgInk : MutedInk;
                if (WardObject(ProjectWardArt(WardVentilatorArt),"doctor_ward_ventilator","Open ventilator",
                    "Start assisted breathing or check the circuit.",active,issue,new Rect(7,3,31,29),
                    (lamp,new Rect(29,17,1,1)),warning:issue != null,title:"Ventilator",artworkOnly:artworkOnly))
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
                    bloodStation ? "Choose a blood bag and confirm the transfusion." : "Set up an infusion through a forearm port.",
                    active,hint,new Rect(4,5,23,38),(lamp,new Rect(18,28,1,1)),warning:issue != null,artworkOnly:artworkOnly))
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
                bool pressed = mountedOverPatient
                    ? !artworkOnly && WardDeviceControl(new Rect(sternum.x-64,sternum.y-48,128,29),name,description,
                        active,issue,issue != null,title,true,false)
                    : WardObject(ProjectWardArt(ecmoFitted ? WardCompressorBesideEcmo : WardCompressorArt),
                        "doctor_ward_compressor",name,description,active,issue,new Rect(3,0,31,26),
                        (lamp,new Rect(22,9,1,1)),warning:issue != null,title:title,artworkOnly:artworkOnly);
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
        private bool WardDeviceLayerExposed => GUI.enabled && !_wardChartOpen && !_defibOpen && !_compressorOpen &&
            !_confirmReset && !_hostPaused && !(_wardKitOpen && !LiveCare);

        private void DrawWardMonitorTarget(bool active)
        {
            if (!InteractiveWard || _model < 2 || _session.View.SettlementReady) return;
            Rect bounds = ActiveMonitorBounds;
            string caption = Texts.T("Bedside monitor");
            bool available = active && GUI.enabled;
            Observe(bounds,"button",caption,available);
            if (WardDeviceLayerExposed)
            {
                string issue = MonitorIssue;
                bool hover = bounds.Contains(_pointer);
                var powerAlarm = _session.GetMonitorAlarm(MonitorAlarmChannel.Power);
                bool signal = powerAlarm.Level == MonitorAlarmLevel.Urgent || issue != null;
                if (available) DrawWardDeviceOutline(bounds,hover,signal);
                if (hover) SetWardDeviceHint(caption,"Open the monitor to connect sensors and take readings.",issue ?? _hoverReason);
            }
            if (available && TrackPress(_replaying ? ReplayPress(bounds,caption) : GUI.Button(bounds,GUIContent.none,GUIStyle.none)))
                OpenWardInstrument(WardInstrument.Diagnostics,BodyPart.Chest);
        }

        private void DrawWardMonitorConnectorKeys(bool active)
        {
            bool ecgConnected = _session.View.EcgConnected;
            ClinicalAction ecgAction = ecgConnected ? ClinicalAction.CheckConnections : ClinicalAction.AttachEcg;
            if (ProcedureControl(new Rect(29,335,180,34),Texts.T(ecgConnected ? "Check connections" : "Attach ECG"),
                active && (!IsLesson || _suggestedAction == ecgAction),EquipmentIssue(ecgAction),tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(BodyPart.Chest);
                Act(ecgAction);
            }
            if (ProcedureControl(new Rect(219,335,180,34),Texts.T("Attach oximeter"),
                active && !_session.View.OximeterConnected && (!IsLesson || _suggestedAction == ClinicalAction.AttachOximeter),
                EquipmentIssue(ClinicalAction.AttachOximeter) ?? _session.ClinicalSiteIssue(ClinicalAction.AttachOximeter,_session.PreferredFinger),
                tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(_session.PreferredFinger);
                Act(ClinicalAction.AttachOximeter);
            }
            if (ProcedureControl(new Rect(409,335,180,34),Texts.T("Open pressure cuff"),
                active && (!IsLesson || _suggestedAction == ClinicalAction.MeasureCuff),
                EquipmentIssue(ClinicalAction.MeasureCuff) ?? _session.ClinicalSiteIssue(ClinicalAction.MeasureCuff,_session.PreferredUpperArm),
                tone:ControlTone.Assessment))
            {
                CloseWardDeviceFace(_session.PreferredUpperArm);
                _accessoryFace = AccessoryFace.Cuff;
            }
            if (IsLesson) return;
            string thermalIssue = _session.TemperatureMode != ThermometerMode.None ? null :
                _fitted[ThermalMonitorSlot] ? ThermalPowerIssue : "Fit a thermometer to the bedside rack.";
            if (ProcedureControl(new Rect(599,335,180,34),Texts.T("Open thermometer"),active,thermalIssue,tone:ControlTone.Assessment))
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
                float x = WardViewport.width/320f, y = WardViewport.height/160f;
                return new Rect(bounds.x+pixels.x*x,bounds.y+pixels.y*y,pixels.width*x,pixels.height*y);
            }
            Rect hit = visiblePixels.HasValue ? PixelRect(visiblePixels.Value) : bounds;
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(bounds,sprite,ScaleMode.StretchToFill);
                if (indicator.HasValue)
                    Fill(PixelRect(indicator.Value.Pixels),indicator.Value.Ink);
            }
            return !artworkOnly && WardDeviceControl(hit,name,description,active,hint,warning,title,exposed,guide,cue);
        }

        private bool WardDeviceControl(Rect hit,string name,string description,bool active,string hint,
            bool warning,string title,bool exposed,bool guide,string cue = BedsideAudio.DeviceSwitch)
        {
            bool usable = active && WardDeviceLayerExposed;
            bool hover = exposed && WardDeviceLayerExposed && hit.Contains(_pointer);
            string nameText = Texts.T(name);
            Observe(hit,"button",nameText,usable);
            if (usable) DrawWardDeviceOutline(hit,hover,warning);
            if (usable && guide) _lessonFocus = hit;
            if (hover)
            {
                SetWardDeviceHint(title == null ? nameText : Texts.T(title),description,hint);
            }
            return usable && TrackPress(_replaying ? ReplayPress(hit,nameText) : GUI.Button(hit,GUIContent.none,GUIStyle.none),cue);
        }

        private void SetWardDeviceHint(string localizedName,string description,string state)
        {
            _wardHint.text = localizedName + "\n" + Texts.T(description);
            if (!string.IsNullOrEmpty(state)) _wardHint.text += "\n" + Texts.T(state);
        }

        private static void DrawWardDeviceOutline(Rect bounds,bool hover,bool signal)
        {
            if (Event.current.type == EventType.Repaint && (hover || signal))
                DrawWardFocus(bounds,BedsideHighlightInk);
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
            if (String.IsNullOrEmpty(_wardHint.text) && _hoverReason != null && InteractiveWard)
                _wardHint.text = Texts.T(_hoverReason);
            if (String.IsNullOrEmpty(_wardHint.text)) return;
            const float width = 296;
            float height = Mathf.Clamp(MeasureTextHeight(_small,_wardHint,width-18)+12,28,Height-72);
            float left = _pointer.x+14;
            if (left+width > Width-12) left = _pointer.x-width-14;
            left = Mathf.Clamp(left,12,Width-width-12);
            float top = _pointer.y+21;
            if (top+height > Height-43) top = _pointer.y-height-10;
            top = Mathf.Clamp(top,12,Height-43-height);
            var plate = new Rect(left,top,width,height);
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
