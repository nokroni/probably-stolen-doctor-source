using System;
using ProbablyStolenDoctor.Clinic;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        private const double PadPlacementSeconds = .5;
        private bool _defibOpen;
        private bool _chestPadsOpen;
        private bool _manualShockConfirmation;
        private GUIStyle _defibIconButton;
        private GUIStyle _defibConfirmationIconButton;
        private double _defibPadsStarted = -1;
        private int _defibPadMask, _defibPadSelected, _defibPadPressed;
        private int _lastPlacedDefibPad;
        private bool _defibPadDragging;
        private bool _padContactPending;
        private static readonly Color DefibCabinet = new Color(.29f,.34f,.30f,1);
        private static readonly Color DefibRubber = new Color(.105f,.13f,.12f,1);
        private static readonly Color DefibFront = new Color(.39f,.43f,.36f,1);
        private static readonly Color DefibBumper = new Color(.58f,.39f,.20f,1);
        private static readonly Color DefibScreen = new Color(.08f,.13f,.12f,1);
        private static readonly Color ChargeLamp = new Color(.33f,.85f,.79f,1);
        private static readonly Color ShockLamp = new Color(1f,.64f,.33f,1);
        private static readonly Color DefibKeyIdle = new Color(.16f,.17f,.16f,1);
        private static readonly Color DefibKeyIdleInk = new Color(.59f,.65f,.60f,1);
        private static readonly string[] ShockBolt =
        {
            "......####", ".....####.", "....####..", "...####...", "..####....", ".########.",
            "...#####..", "...####...", "..####....", "..###.....", ".##.......", ".#........"
        };

        private double DefibPadProgress => _defibPadsStarted < 0 ? 0 :
            Math.Min(1,Math.Max(0,(_session.WaveformTime-_defibPadsStarted)/PadPlacementSeconds));

        private bool DefibPadsAttached => DefibPadProgress >= 1;
        private string DefibOpener => _defibId != null && !_session.View.ManualDefibrillator ? "Open AED" : "Open defibrillator";
        private float DefibPanelTop => IsLesson ? 407 : 470;

        private Vector2? WardDefibSocket => _defibPadMask != 0 && InteractiveWard && LiveCare && _defibId != null ?
            // Front sockets baked just inside the left bumper. These offsets are in stage units.
            new Vector2 { x=WardDefibrillatorArt.x+(_session.View.ManualDefibrillator ? 7.1f : 9.6f),
                y=WardDefibrillatorArt.y+(_session.View.ManualDefibrillator ? 23.6f : 23.8f) } : (Vector2?)null;

        private void DrawDefibrillatorDock(bool active,bool compact)
        {
            if (!HasSilvaVisit)
            {
                DrawRoomDefibrillator(active);
                DrawRoomSupportDevices(active);
                return;
            }
            float top = IsLesson ? 553 : 623;
            var button = compact ? new Rect(1058,469,201,39) : new Rect(1011,top+21,241,43);
            bool permitted = active && (!IsLesson || _lessonOperation == LessonOperation.OpenDefibrillator);
            if (WorkshopControl(LessonOperation.OpenDefibrillator,button,Texts.T(DefibOpener),permitted,
                _defibId == null ? "Fit a defibrillator." : null))
            {
                _defibOpen = true;
                _manualShockConfirmation = false;
                RefreshText();
            }
            var rect = compact ? new Rect(1004,469,48,39) : new Rect(923,top+14,73,58);
            DrawDefibShell(rect,_session.View.ManualDefibrillator);
            Fill(new Rect(rect.x+rect.width*.15f,rect.y+rect.height*.33f,rect.width*.62f,rect.height*.28f),DefibScreen);
            Fill(new Rect(rect.x+rect.width*.23f,rect.y+rect.height*.43f,rect.width*.41f,3),DefibPadsAttached ? EcgInk : Grid);
            if (_session.View.ChargedJoules > 0)
                Fill(new Rect(rect.x+rect.width*.76f,rect.y+rect.height*.7f,rect.width*.12f,rect.height*.1f),ShockLamp);
            if (_defibId != null && !compact)
            {
                var reading = IsLesson ? new Rect(1015,top+2,232,19) : new Rect(819,645,99,42);
                ReadableLabel(reading,PowerText(_defibPower,_defibCapacity,_defibId),IsLesson ? _small : _monitorCaption);
            }
        }

        private static void DrawDefibShell(Rect r,bool manual)
        {
            float edge = r.width < 100 ? 3 : 7;
            float grip = r.width * .31f;
            Fill(new Rect(r.x+r.width*.36f,r.y,r.width*.28f,edge*3),DefibRubber);
            Fill(new Rect(r.x+r.width*.36f+edge,r.y+edge,r.width*.28f-edge*2,edge),Background);
            Fill(new Rect(r.x,r.y+edge*2,r.width,r.height-edge*2),Background);
            Fill(new Rect(r.x+edge,r.y+edge*3,r.width-edge*2,r.height-edge*4),DefibCabinet);
            Fill(new Rect(r.x+edge*2,r.y+edge*4,r.width-edge*4,r.height-edge*6),DefibFront);
            Fill(new Rect(r.x+edge,r.y+edge*3,edge,r.height-edge*4),DefibBumper);
            Fill(new Rect(r.x+r.width-edge*2,r.y+edge*3,edge,r.height-edge*4),DefibBumper);
            for (int i=0;i<4;i++) Fill(new Rect(r.x+edge*3+i*edge*2,r.y+r.height-edge*2,edge,edge*.42f),DefibRubber);
            Fill(new Rect(r.x+r.width-grip-edge*2,r.y+r.height-edge*2,grip,edge*.42f),manual ? DefibRubber : DefibBumper);
            if (r.width < 100)
                DrawCarmichealStamp(new Rect(r.x+r.width*.50f,r.y+r.height*.66f,r.width*.25f,r.height*.19f));
        }

        private void DrawDefibrillatorPopup(bool active)
        {
            ClinicView v = _session.View;
            float top = DefibPanelTop;
            float faceTop = v.ManualDefibrillator ? top-46 : top;
            var panel = MobileFace(811,faceTop,454,top-faceTop+226);
            if (!v.ManualDefibrillator || !CpImage(7,panel)) DrawDefibShell(panel,v.ManualDefibrillator);
            if (v.ManualDefibrillator && panel.Contains(_pointer)) _hoverReason = null;
            ReadableLabel(MobileFace(832,faceTop+16,226,30),Texts.T(v.ManualDefibrillator ? "Manual defib" : "AED"),_label);
            DrawCarmichealPlate(MobileFace(1092,faceTop+25,104,15));
            if (Button(MobileFace(1208,faceTop+15,38,30),_close,true))
            {
                _defibOpen = false;
                _manualShockConfirmation = false;
                RefreshText();
                return;
            }

            bool pads = DefibPadsAttached;
            bool placing = _defibPadsStarted >= 0 && !pads;
            bool hasSyncMode = v.ManualDefibrillator && !IsLesson;
            string syncEquipment = hasSyncMode ? CriticalEquipmentIssue(CriticalAction.ToggleSync) : null;
            if (!active || !pads || !v.CanShock || !v.ManualDefibrillator)
                _manualShockConfirmation = false;
            float screenHeight = (_manualShockConfirmation ? 93 : 52) + top-faceTop;
            Fill(MobileFace(832,faceTop+48,412,screenHeight),DefibRubber);
            Fill(MobileFace(835,faceTop+51,406,screenHeight-6),v.ManualDefibrillator ? GlassBlack : DefibScreen);
            string padStatus = Texts.T(placing ? "Connecting pads…" : "Pads disconnected");
            if (v.ManualDefibrillator)
            {
                bool devicePowered = DefibIssue == null;
                bool monitorAvailable = MonitorIssue == null &&
                    _session.GetMonitorAlarm(MonitorAlarmChannel.Power).Level == MonitorAlarmLevel.None;
                bool connected = devicePowered && monitorAvailable && v.EcgConnected;
                var row = MobileFace(842,faceTop+53,392,57);
                Rect graph = DrawGlassWave(row,"ECG",_ecgTrace,connected,MonitorChannel.Ecg,default,
                    !devicePowered ? "POWER OFF" : !monitorAvailable || connected ? "NO SIGNAL" : "LEADS OFF");
                DrawGlassReading(row,"HR","bpm",connected && _ecgTrace.HasSignal ? _hr : "--",
                    MonitorChannel.Ecg,maximumHeight:30);
                if (connected && _ecgTrace.HasSignal) DrawSyncMarkers(graph);
                string status = pads ? ManualDefibrillatorStatus(v) : padStatus;
                ReadableLabel(MobileFace(843,top+65,396,_manualShockConfirmation ? 60 : 27),status,
                    v.ChargedJoules > 0 ? _warning : _small);
            }
            else
            {
                ReadableLabel(MobileFace(843,top+51,396,screenHeight-11),pads ? AedStatus(v) : padStatus,
                    v.ChargedJoules > 0 && (v.CanShock || v.CprActive) ? _warning : _small);
            }

            active &= !_session.PowerNeedsIsolation;
            if (_manualShockConfirmation)
            {
                var confirm = MobileFace(1041,top+178,203,35);
                var cancel = MobileFace(832,top+178,198,35);
                if (IsLesson && active) _lessonFocus = confirm;
                if (DefibConfirmationKey(confirm,"Deliver",active && EquipmentIssue(ClinicalAction.Shock) == null,true))
                {
                    _manualShockConfirmation = false;
                    ReadEquipment();
                    if (DefibPadsAttached && MayUse(ClinicalAction.Shock))
                    {
                        if (_session.ManualShockRequiresConfirmation)
                        {
                            _session.TryAction(ClinicalAction.ConfirmManualShock);
                            ShowProcedureResult();
                        }
                        else
                        {
                            Act(ClinicalAction.Shock);
                            if (_session.WaitingForR) _audio.AnimationCue(BedsideAudio.DeviceSwitch);
                        }
                    }
                }
                if (DefibConfirmationKey(cancel,"Cancel",active,false))
                {
                    _manualShockConfirmation = false;
                    _audio.AnimationCue(BedsideAudio.DeviceSwitch);
                }
                return;
            }
            Fill(MobileFace(843,top+93,387,3),Grid);
            float progress = placing ? (float)DefibPadProgress : (float)v.ChargeProgress;
            if (progress > 0) Fill(MobileFace(843,top+93,387*progress,3),placing ? EcgInk : ChargeLamp);
            if (!pads)
            {
                if (WorkshopControl(LessonOperation.AttachDefibPads,MobileFace(832,top+111,412,39),
                    Texts.T("Attach pads to chest"),active && !placing && _defibId != null,
                    !v.ManualDefibrillator && _defibId == null ? "Fit a defibrillator." : null))
                    BeginChestPadPlacement();
                return;
            }

            if (v.ManualDefibrillator)
            {
                EnergyDial(MobileFace(833,top+111,56,56),active && !IsLesson && DefibControlsIssue==null &&
                    !v.DefibCharging && !v.AedAnalyzing && !_session.WaitingForR);
                for (int i=0;i<ManualSettings.Length;i++)
                {
                    int joules = ManualSettings[i];
                    var key = MobileFace(896+i*70,top+106,67,34);
                    if (WorkshopControl(LessonOperation.SelectEnergy,key,joules+" J",
                        active && DefibControlsIssue == null && !v.DefibCharging && !v.AedAnalyzing &&
                        joules != v.SelectedJoules && (!IsLesson || joules == 300),null))
                    {
                        ReadEquipment();
                        if (DefibPadsAttached && _session.View.ManualDefibrillator && DefibControlsIssue == null)
                            _session.TrySelectShockEnergy(joules);
                        RefreshText();
                    }
                    if (v.SelectedJoules == joules) Fill(new Rect(key.x+8,key.y+key.height-3,key.width-16,3),EcgInk);
                }
                if (hasSyncMode && ProcedureControl(MobileFace(896,top+145,155,29),Texts.T(_session.SyncEnabled ? "Disable SYNC" : "Enable SYNC"),
                    active && syncEquipment == null && _session.CriticalActionIssue(CriticalAction.ToggleSync,_selectedPart) == null,
                    tone:ProcedureTone(CriticalAction.ToggleSync)))
                    RunCritical(CriticalAction.ToggleSync);
                if (hasSyncMode) Fill(MobileFace(1056,top+153,7,12),_session.SyncEnabled ? EcgInk : DefibRubber);
                for (int i=0;i<10;i++)
                    Fill(MobileFace(1075+i*17,top+154,13,9),v.ChargedJoules>0 || (i+1)<=progress*10 ? ChargeLamp : DefibRubber);
            }
            else
            {
                if (TreatmentControl(MobileFace(832,top+111,412,39),Texts.T("Analyze rhythm"),
                    active && !v.AedAnalyzing && !v.DefibCharging && v.ChargedJoules == 0,
                    ClinicalAction.AedAnalyze,EquipmentIssue(ClinicalAction.AedAnalyze)))
                    Act(ClinicalAction.AedAnalyze);
                if (!string.IsNullOrEmpty(_aedAdvice))
                    ReadableLabel(MobileFace(839,top+152,394,25),_aedAdvice,_small);
            }
            var charge = MobileFace(832,top+178,198,35);
            var shock = MobileFace(1041,top+178,203,35);
            if (DefibIconKey(charge,"Charge",ClinicalAction.ChargeDefibrillator,active && v.CanCharge,v.DefibCharging))
                Act(ClinicalAction.ChargeDefibrillator);
            if (DefibIconKey(shock,"Deliver",ClinicalAction.Shock,active && v.CanShock))
            {
                if (v.ManualDefibrillator)
                {
                    _manualShockConfirmation = true;
                    _audio.AnimationCue(BedsideAudio.DeviceSwitch);
                }
                else Act(ClinicalAction.Shock);
            }
        }

        private Rect DefibPadRect(int pad,bool target)
        {
            if (RoomBedside && _scene.TryProjectDefibPad(pad,PatientViewport,PatientProjection,out var point))
            {
                if (target) return new Rect(point.x-12,point.y-10,24,20);
                if (InteractiveWard) return new Rect(891+(pad-1)*78,473,60,38);
                return new Rect(266+(pad-1)*68,366,55,36);
            }
            Vector2 chest = AnatomyMap.Center(ChartRect,BodyPart.Chest);
            if (target) return new Rect(chest.x + (pad == 1 ? -33 : 5),chest.y + (pad == 1 ? -22 : 1),28,21);
            return new Rect(pad == 1 ? ChartRect.x + 37 : ChartRect.x + ChartRect.width - 92,chest.y+49,55,36);
        }

        private void DrawChestPadOpener(bool active)
        {
            if (_defibPadsStarted >= 0 || _chestPadsOpen || _defibOpen ||
                _silvaVisit == SilvaEncounter.CuffLesson) return;
            var button = InteractiveWard ? new Rect(20,487,WardUpright ? 193 : 155,28) : RoomBedside ? RoomPadAction : new Rect(431,205,249,40);
            if (WorkshopControl(LessonOperation.AttachDefibPads,button,Texts.T("Attach pads to chest"),active,
                _defibId == null ? "Fit a defibrillator." : null,RoomBedside ? _roomRailKey : null))
                BeginChestPadPlacement();
        }

        private void BeginChestPadPlacement()
        {
            ReadEquipment();
            if (_defibId == null || _defibPadsStarted >= 0) return;
            CloseAccessoryFace();
            _selectedPart = BodyPart.Chest;
            _defibOpen = _manualShockConfirmation = _diagnosisOpen = false;
            _chestPadsOpen = true;
            _padMisses=0;
            _padDemoUntil=0;
            if (Workflow && !WorkFlag(HideGuidance) && !_padDemoSeen)
            {
                _padDemoSeen=true;
                PadDemo();
            }
            RefreshText();
        }

        private void CloseChestPadPlacement(bool padsConnected = false)
        {
            _chestPadsOpen = false;
            _defibPadSelected = _defibPadPressed = 0;
            _defibPadDragging = false;
            if (padsConnected && _wardReturnToDefibrillator && _defibId != null)
            {
                _defibOpen = true;
                _manualShockConfirmation = false;
            }
            _wardReturnToDefibrillator = false;
        }

        private void ResetDefibPads()
        {
            CloseChestPadPlacement();
            _defibPadMask = _lastPlacedDefibPad = 0;
            _defibPadsStarted = -1;
            _padContactPending = false;
        }

        private double VisualPadProgress(int pad) => (_defibPadMask & pad) == 0 ? 0 :
            _defibPadsStarted >= 0 && pad == _lastPlacedDefibPad ? Math.Max(.01,DefibPadProgress) : 1;

        private void DrawAttachedChartPads()
        {
            for (int pad = 1; pad <= 2; pad++)
            {
                if ((_defibPadMask & pad) == 0) continue;
                DrawDefibPad(DefibPadRect(pad,true),pad,EcgInk);
            }
        }

        private bool _padDemoSeen;
        private float _padDemoUntil;
        private int _padMisses;

        private bool PadContact(int pad,Vector2 p)
        {
            Rect here=DefibPadRect(pad,true);
            if (here.Contains(p)) return true;
            if (!Workflow) return false;
            Rect other=DefibPadRect(3-pad,true);
            float d=PadDistance(here,p);
            return d<=22*22 && !other.Contains(p) && d<PadDistance(other,p);
        }

        private static float PadDistance(Rect r,Vector2 p)
        {
            float x=r.x+r.width*.5f-p.x, y=r.y+r.height*.5f-p.y;
            return x*x+y*y;
        }

        private void PadDemo()
        {
            _padDemoUntil=Time.unscaledTime+1.9f;
            _padMisses=0;
        }

        // The guide is drawn in the same projection as the pad hit test, and never sends input.
        private void PadPath(Rect source,Rect target,bool demo)
        {
            if (Event.current.type!=EventType.Repaint) return;
            float dx=target.x+target.width*.5f-source.x-source.width*.5f;
            float dy=target.y+target.height*.5f-source.y-source.height*.5f;
            Vector2 Point(float t) => new Vector2(source.x+source.width*.5f+dx*t,
                source.y+source.height*.5f+dy*t+120*t*(1-t));
            for (int i=5;i<39;i++)
            {
                Vector2 dot=Point(i/41f);
                Fill(new Rect(dot.x-3,dot.y-3,6,6),GlassBlack);
                Fill(new Rect(dot.x-2,dot.y-2,4,4),BedsideHighlightInk);
            }
            if (!demo) return;
            float f=Math.Max(0,Math.Min(1,1.15f-(_padDemoUntil-Time.unscaledTime)*.7f));
            Vector2 tip=Point(f);
            for (int i=0;i<7;i++)
            {
                Fill(new Rect(tip.x-1,tip.y+2*i-1,4+2*i,4),GlassBlack);
                Fill(new Rect(tip.x,tip.y+2*i,2+2*i,2),Color.white);
            }
        }

        private void DrawChestPadPlacement(bool active)
        {
            bool connecting = _defibPadMask == 3;
            var cue = InteractiveWard ? new Rect(20,119,369,49) : RoomBedside ?
                new Rect(427,294,369,55) : new Rect(425,193,369,55);
            Frame(cue);
            if (Workflow && !connecting)
            {
                string hint = _defibPadSelected==0 ? Texts.T("Pick a pad or drag it.") :
                    Format("Pad {0} · tap its outline",_defibPadSelected);
                ReadableLabel(new Rect(cue.x+6,cue.y+2,172,45),hint,_small,fit:true);
                if (Control(new Rect(cue.x+181,cue.y+9,84,36),Texts.T("Show demo"),active)) PadDemo();
            }
            else ReadableLabel(new Rect(cue.x+8,cue.y+4,connecting ? 350 : 254,43),
                Texts.T(connecting ? "Connecting pads…" : "Place both pads on the outlined spots."),_small);
            if (!connecting && Control(new Rect(cue.x+270,cue.y+9,92,36),Texts.T("Cancel"),active))
            {
                CloseChestPadPlacement();
                RefreshText();
                return;
            }
            active &= !connecting && _defibId != null;
            for (int pad = 1; pad <= 2; pad++)
            {
                bool fitted = (_defibPadMask & pad) != 0;
                var target = DefibPadRect(pad,true);
                var source = DefibPadRect(pad,false);
                if (fitted)
                {
                    // The room camera draws the installed electrode and its trailing lead.
                    if (!RoomBedside || _scene.Image == null) DrawDefibPad(target,pad,EcgInk);
                    continue;
                }
                bool selected = _defibPadSelected == pad;
                bool next = _defibPadSelected==0 && pad==((_defibPadMask & 1)==0 ? 1 : 2);
                bool guide = active && (selected || next) && WorkHighlight();
                Color outline = active && selected ? (guide ? BedsideHighlightInk : WorkSelectionInk) : DefibKeyIdleInk;
                string label = Texts.T(pad == 1 ? "Pad 1" : "Pad 2");
                if (Workflow)
                {
                    bool demo=active && _padDemoUntil>Time.unscaledTime && (selected || next);
                    if (demo || guide && selected) PadPath(source,target,demo);
                    if (demo || selected)
                    {
                        DrawWardOutline(new Rect(target.x-2,target.y-2,target.width+4,target.height+4),GlassBlack,3);
                        Fill(new Rect(target.x+2,target.y+2,target.width-4,target.height-4),new Color(.04f,.09f,.08f,.8f));
                        if (demo) outline=BedsideHighlightInk;
                    }
                }
                if (InteractiveWard) DrawWardOutline(target,outline,selected ? 2f : 1f);
                else DrawWardFocus(target,outline);
                if (Workflow)
                {
                    // Use a tiny, centred pixel numeral. A full line of UI type clips on a 24 x 20 pad.
                    float x=target.x+target.width*.5f-3, y=target.y+target.height*.5f-5;
                    if (Event.current.type==EventType.Repaint)
                    {
                        Fill(new Rect(x-2,y-2,10,14),GlassBlack);
                        int glyph=pad==1 ? 0b010_110_010_010_111 : 0b111_001_111_100_111;
                        for (int i=0;i<15;i++)
                            if ((glyph & (1<<(14-i)))!=0)
                                Fill(new Rect(x+i%3*2,y+i/3*2,2,2),Ink);
                    }
                }
                else ReadableLabel(target,pad.ToString(),_small);
                Observe(target,"button",Texts.T(pad == 1 ? "Pad 1 outline" : "Pad 2 outline"),
                    active && _defibPadSelected == pad);
                if (!_defibPadDragging || _defibPadPressed != pad)
                    DrawDefibPad(source,pad,Workflow ? (next && guide ? BedsideHighlightInk : WorkSelectionInk) :
                        InteractiveWard && active ? BedsideHighlightInk : outline);
                Observe(source,"button",label,active);
            }
            if (IsLesson && active)
            {
                int pad = _defibPadSelected != 0 ? _defibPadSelected : (_defibPadMask & 1) == 0 ? 1 : 2;
                _lessonFocus = DefibPadRect(pad,_defibPadSelected != 0);
            }
            if (_defibPadDragging && _defibPadPressed != 0)
            {
                var rect = new Rect(_pointer.x-25,_pointer.y-16,50,32);
                DrawDefibPad(rect,_defibPadPressed,Workflow ? WorkSelectionInk : BedsideHighlightInk);
            }
            if (!active) return;

            Event pointer = Event.current;
            if (pointer.button != 0) return;
            if (pointer.type == EventType.MouseDown)
            {
                _defibPadPressed = 0;
                _defibPadDragging = false;
                for (int pad = 1; pad <= 2; pad++)
                {
                    if ((_defibPadMask & pad) != 0 || !DefibPadRect(pad,false).Contains(_pointer)) continue;
                    _padDemoUntil=0;
                    _defibPadPressed = _defibPadSelected = pad;
                    _audio.AnimationCue(BedsideAudio.InstrumentGrip);
                    pointer.Use();
                    return;
                }
            }
            else if (pointer.type == EventType.MouseDrag && _defibPadPressed != 0)
            {
                _defibPadDragging = true;
                pointer.Use();
            }
            else if (pointer.type == EventType.MouseUp && _defibPadSelected != 0)
            {
                int pad = _defibPadSelected;
                bool handled = _defibPadPressed != 0;
                if (PadContact(pad,_pointer))
                {
                    _defibPadMask |= pad;
                    _lastPlacedDefibPad = pad;
                    _padDemoUntil=0;
                    _padMisses=0;
                    _defibPadSelected = Workflow && _defibPadMask!=3 ? 3-pad : 0;
                    handled = true;
                    if (_defibPadMask == 3)
                    {
                        _defibPadsStarted = _session.WaveformTime;
                        RefreshText();
                    }
                    // The flat chart draws a seated pad immediately. Only the last 3D pad travels.
                    _padContactPending = _defibPadMask == 3 && _scene.Image != null;
                    if (!_padContactPending) _audio.EquipmentCue(ClinicEventKind.PadsSeated);
                }
                else
                {
                    if (_defibPadDragging) _audio.AnimationCue(BedsideAudio.InstrumentReturn);
                    if (Workflow && !WorkFlag(HideGuidance) && (_defibPadDragging || !handled) &&
                        ++_padMisses>=2) PadDemo();
                }
                _defibPadPressed = 0;
                _defibPadDragging = false;
                if (handled) pointer.Use();
            }
        }

        private void DrawDefibPad(Rect rect,int pad,Color edge)
        {
            if (_scene.DefibElectrodeAtlas != null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    float height = Mathf.Min(rect.height,rect.width*34/44);
                    float width = height*44/34;
                    Rect picture = new Rect(rect.x+(rect.width-width)*.5f,rect.y+(rect.height-height)*.5f,width,height);
                    GUI.DrawTextureWithTexCoords(picture,_scene.DefibElectrodeAtlas,new Rect((pad-1)*.5f,0,.5f,1));
                }
                if (InteractiveWard) DrawWardOutline(rect,edge);
                else DrawWardFocus(rect,edge);
                return;
            }
            Fill(new Rect(rect.x+rect.width*.5f-2,rect.y-6,4,8),DefibRubber);
            Fill(rect,DefibRubber);
            Fill(new Rect(rect.x+2,rect.y+2,rect.width-4,rect.height-4),DefibCabinet);
            Fill(new Rect(rect.x+3,rect.y+3,rect.width-6,2),edge);
            ReadableLabel(new Rect(rect.x+rect.width*.5f-6,rect.y,22,rect.height),pad.ToString(),_small);
        }

        private bool DefibConfirmationKey(Rect rect,string label,bool enabled,bool shock)
        {
            bool usable = enabled && GUI.enabled;
            Color ink = usable ? (shock ? ShockLamp : Ink) : DefibKeyIdleInk;
            float x = Mathf.RoundToInt(rect.x+rect.width*.5f);
            float y = Mathf.RoundToInt(rect.y+rect.height*.5f);
            if (shock)
            {
                for (int row=0; row<ShockBolt.Length; row++)
                {
                    string pixels = ShockBolt[row];
                    int left = pixels.IndexOf('#'), right = pixels.LastIndexOf('#');
                    Fill(new Rect(x-10+left*2,y-12+row*2,(right-left+1)*2,2),ink);
                }
            }
            else
            {
                for (int step=0; step<10; step++)
                {
                    Fill(new Rect(x-10+step*2,y-10+step*2,3,3),ink);
                    Fill(new Rect(x+8-step*2,y-10+step*2,3,3),ink);
                }
            }
            if (usable && rect.Contains(_pointer))
                Fill(new Rect(x-18,rect.yMax-3,36,2),ink);
            if (_defibConfirmationIconButton == null)
            {
                _defibConfirmationIconButton = new GUIStyle(GUIStyle.none);
                var clear = new Color(0,0,0,0);
                _defibConfirmationIconButton.normal.textColor = _defibConfirmationIconButton.hover.textColor =
                    _defibConfirmationIconButton.active.textColor = _defibConfirmationIconButton.focused.textColor = clear;
            }
            bool previous = GUI.enabled;
            GUI.enabled = usable;
            try { return Pressed(rect,Texts.T(label),_defibConfirmationIconButton,tone:null); }
            finally { GUI.enabled = previous; }
        }

        private bool DefibIconKey(Rect rect,string label,ClinicalAction action,bool available,bool working=false)
        {
            string issue = EquipmentIssue(working ? ClinicalAction.Shock : action);
            bool showHints = !_session.View.ManualDefibrillator;
            bool usable = TreatmentEnabled(rect,available,action,issue,showHints) && issue == null && GUI.enabled;
            bool charge = action == ClinicalAction.ChargeDefibrillator;
            bool lit = usable || working && GUI.enabled && issue == null;
            bool hovered = rect.Contains(_pointer);
            Color lamp = charge ? ChargeLamp : ShockLamp;
            Color glyph = lit ? lamp : DefibKeyIdleInk;
            DrawControlFace(rect,ControlTone.Resuscitation,usable,_pointer,workflow:Workflow);
            bool pressed=hovered && usable && GUIUtility.hotControl!=0;
            Fill(new Rect(rect.x+3,rect.y+2,rect.width-6,2),pressed ? DefibRubber : DefibFront);
            Fill(new Rect(rect.x+3,rect.yMax-4,rect.width-6,2),pressed ? DefibFront : DefibRubber);
            Fill(new Rect(rect.xMax-14,rect.y+8,5,5),lit ? lamp : DefibKeyIdle);
            if (usable && hovered)
                Fill(new Rect(rect.x+48,rect.yMax-5,rect.width-65,1),lamp);
            float x = rect.x+25;
            float y = Mathf.RoundToInt(rect.y+rect.height*.5f)+1;
            if (charge) DrawChargeGlyph(x,y,glyph);
            else
                for(int row=0; row<ShockBolt.Length; row++)
                {
                    string pixels = ShockBolt[row];
                    int left = pixels.IndexOf('#'), right = pixels.LastIndexOf('#');
                    Fill(new Rect(x-10+left*2,y-12+row*2,(right-left+1)*2,2),glyph);
                }
            if (showHints && issue != null) MissingEquipment(rect,issue);
            if (showHints && hovered && _hoverReason == null) _hoverReason = label;
            _defibIconButton ??= new GUIStyle(GUIStyle.none)
            {
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(48,20,0,0)
            };
            _defibIconButton.fontSize = _small.fontSize;
            _defibIconButton.normal.textColor = usable ? Ink : MutedInk;
            _defibIconButton.hover.textColor = _defibIconButton.focused.textColor =
                _defibIconButton.active.textColor = lamp;
            bool previouslyEnabled = GUI.enabled;
            GUI.enabled = usable;
            try { return Pressed(rect,Texts.T(label),_defibIconButton,tone:null); }
            finally { GUI.enabled = previouslyEnabled; }
        }

        private static void DrawChargeGlyph(float x,float y,Color ink)
        {
            Fill(new Rect(x-14,y-9,26,2),ink);
            Fill(new Rect(x-14,y+7,26,2),ink);
            Fill(new Rect(x-14,y-7,2,14),ink);
            Fill(new Rect(x+10,y-7,2,14),ink);
            Fill(new Rect(x+12,y-4,3,8),ink);
            for(int bar=0; bar<3; bar++)
            {
                int height=4+bar*3;
                Fill(new Rect(x-10+bar*6,y+5-height,4,height),ink);
            }
        }

    }
}
