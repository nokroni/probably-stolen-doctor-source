using ProbablyStolenDoctor.Clinic;
using ProbablyStolenDoctor.Host;
using UnityEngine;
using Prep = ProbablyStolenDoctor.Host.DoctorCalendarPrep;

namespace ProbablyStolenDoctor.UI
{
    public sealed partial class BedsideView
    {
        // The empty strip between the four stop switches and the handbook.
        private static readonly Rect GearMapKey = new Rect(1103,699,94,38);
        private float _gearMapUntil, _gearPressAt = -1;
        private bool _seenEmptyRoom, _seenSupportCart, _automaticMap, _showingEmptyRoom;
        private string _prepSelection;
        private bool CanShowGearMap => WardUpright && (Workflow || VacantShopBed) &&
            !_dispatchOpen && !_wardKitOpen && !VacantPreferences && !_confirmReset && !CareReviewOpen &&
            !_wardChartOpen && !_chestPadsOpen && _session.ActiveProcedure==null && !_diagnosisOpen &&
            !_trayOpen && !_chaseReferralOpen && (!QuickCareOpen || WorkPanel) && !_session.PowerNeedsIsolation;

        private void DrawGearMap()
        {
            if (!CanShowGearMap) { _gearPressAt=-1; _gearMapUntil=0; return; }
            bool empty=VacantShopBed, support=!empty && _workArea==WorkArea.Support && !WorkBusy;
            bool guide=!WorkFlag(HideGuidance) && !_handbookOpen && (empty || !_observedCritical);
            float now=Time.unscaledTime;
            if (empty!=_showingEmptyRoom || _automaticMap && (!guide || !empty && !support))
                _gearMapUntil=0;
            _showingEmptyRoom=empty;
            if (guide && (empty && !_seenEmptyRoom || support && !_seenSupportCart))
            {
                if (empty) _seenEmptyRoom=true;
                else _seenSupportCart=true;
                _gearMapUntil=now+4;
                _automaticMap=true;
            }

            bool active=GUI.enabled && ControlsAvailable && !_hostPaused;
            Event e=Event.current;
            if (e.type==EventType.MouseDown && e.button==0 && GearMapKey.Contains(_pointer) && active) _gearPressAt=now;
            bool held=_gearPressAt>=0 && now-_gearPressAt>=.32f;
            bool released=e.type==EventType.MouseUp;
            bool open=now<_gearMapUntil;
            if (Control(GearMapKey,Texts.T(open && !held ? "Hide labels" : "Gear map"),active))
            {
                _gearMapUntil=open || held ? 0 : now+8;
                _automaticMap=false;
            }
            if (released || !active || !GearMapKey.Contains(_pointer)) _gearPressAt=-1;
            if (e.type!=EventType.Repaint) return;
            int hover=-1;
            if (support && guide && !open && !held)
                for (int i=0;i<7;i++)
                    if (WorkButton(i).Contains(_pointer)) { hover=i; break; }
            if (!held && !open && hover<0) return;

            bool all=held || open;
            if (all && (empty || !_automaticMap || held) && !_handbookOpen && (empty || !WorkPanel && !AccessoryAtSite && _workArea!=WorkArea.Rescue &&
                _workArea!=WorkArea.Preferences && _workArea!=WorkArea.Shortcuts && !_bodyExamListOpen))
            {
                if (!empty) GearCaption(ChartArt,"Patient chart",131);
                GearCaption(MedicinesArt,"Medication tray",151);
                if (empty || ShowsInstrumentRail)
                    GearCaption(DiagnosticsArt,empty ? "Fitted equipment" : "Clinical instruments",157);
            }

            // Anchor to the same projected artwork as the hit tests. Leave the monitor glass,
            // the patient's silhouette and the bottom row of handover actions clear.
            if (_model>=2 && (all || hover==6))
                GearLabel(new Rect(ActiveMonitorBounds.x+45,1,194,21),"M"+_model+" · "+Texts.T("Monitor"));
            bool alertOverCart=_handbookOpen && !empty && (!string.IsNullOrEmpty(_clinicalAlert) || !string.IsNullOrEmpty(_technicalAlert));
            if (_defibId!=null && (all || hover==0))
                GearCaption(WardDefibrillatorArt,_session.View.ManualDefibrillator ? "Manual defib" : "AED",144,alertOverCart ? 36 : 0);
            if (WardFitted(CriticalGear.Ventilator) && (all || hover==3))
                GearCaption(WardVentilatorArt,"Ventilator",145,alertOverCart ? 36 : 0);
            if (HasCompressorDevice && (all || hover==1))
            {
                if (_session.CompressorAttached && !empty && TryProjectPatientSite(BodyPart.Chest,out var sternum))
                    GearLabel(new Rect(752,Mathf.Clamp(sternum.y+38,224,303),78,24),Texts.T("Compressor"));
                else GearCaption(WardCompressorArt,"Chest compressor",151);
            }
            if (EcmoConsoleVisible && (all || hover==5)) GearCaption(WardEcmoArt,"ECMO",104);
            if ((WardFitted(CriticalGear.Pump) || WardFitted(CriticalGear.BloodStation)) && (all || hover==4))
                GearCaption(WardPumpArt,"Pump / blood",103,18);
        }

        private void GearCaption(Rect art,string key,float width,float offset=0)
        {
            var r=ProjectWardArt(art);
            float x=Mathf.Clamp(r.x+(r.width-width)*.5f,12,1273-width);
            bool left=x<500;
            GearLabel(new Rect(x,left ? Mathf.Min(r.yMax+offset,458) : r.y+offset,width,24),Texts.T(key));
        }

        private void GearLabel(Rect box,string label)
        {
            Fill(box,Background);
            Fill(new Rect(box.x,box.y,box.width,2),WorkSelectionInk);
            Rect line=new Rect(box.x+5,box.y+1,box.width-10,box.height-1);
            var style=FitSingleLineStatusText(line,label);
            Observe(line,"hint",label,false);
            _typography.Label(line,label,style,_chinese,false,fit:true);
        }

        private Sprite PrepIcon(string id)
        {
            if (id==DoctorSupplies.Tray) return _trayIcon;
            if (id==DoctorSupplies.Meter) return _samplerIcon;
            for (int i=0;i<_icons.Length;i++)
                if (DoctorRack.Instruments[i].Id==id) return _icons[i];
            return null;
        }

        private void DrawPrepChecklist()
        {
            var forecast=_calendarForecast;
            var rail=BedsideFindingsRail(FindingsLeft);
            bool available=!VacantPreferences && !QuickCareOpen && !_hostPaused && ControlsAvailable && GUI.enabled;
            if (!_wardKitOpen || !available) _prepSelection=null;
            // At most five devices. Even with the mounted kit expanded the last row clears its title.
            var top=new Rect(rail.x,69,rail.width,79);
            DrawStatusPlate(top,Texts.T("Clinic prep")+"\n"+forecast.Outlook);
            float y=top.yMax+4;
            string explanation=null;
            foreach (var row in forecast.Devices)
            {
                var item=new Rect(rail.x,y,rail.width,33);
                bool ready=row.Status==Prep.Readiness.Mounted;
                string status=Texts.T(row.Status switch {
                    Prep.Readiness.Mounted => "Fitted",
                    Prep.Readiness.InStock => "In stock",
                    Prep.Readiness.NoPower => "Needs power",
                    Prep.Readiness.Monitor => "Check monitor",
                    _ => "Missing"
                });
                if (PressHandbookArtwork(item,row.Detail,available))
                {
                    _prepSelection=row.Id;
                    if (!_wardKitOpen && PhysicalEquipment && DoctorRack.Tier>=2) ReadReferralStock();
                    _wardKitOpen=true;
                    _audio.ControlCue(BedsideAudio.DeviceSwitch);
                }
                bool selected=row.Id==_prepSelection;
                if (selected) explanation=row.Status switch {
                    Prep.Readiness.Missing => Texts.T("Ask the medical supplier for this device."),
                    Prep.Readiness.InStock => Texts.T("Open the rack and move this device into it."),
                    Prep.Readiness.Monitor => row.Detail,
                    Prep.Readiness.NoPower => Texts.T("Check the device's power source on the rack."),
                    _ => Texts.T("Highlighted below on the equipment rack.")
                };
                if (Event.current.type==EventType.Repaint)
                {
                    DrawControlFace(item,ControlTone.Navigation,available,_pointer);
                    var icon=PrepIcon(row.Id);
                    if (icon!=null) DrawHandbookSprite(new Rect(item.x+6,y+3,28,27),icon,true,Color.white);
                    var nameBox=new Rect(item.x+39,y+1,197,31);
                    var stateBox=new Rect(item.x+247,y+1,item.width-253,31);
                    Fill(new Rect(item.x+240,y+6,3,21),ready ? FindingsGreen : FindingsYellow);
                    _typography.Label(nameBox,row.Name,FitSingleLineStatusText(nameBox,row.Name),_chinese,false,fit:true);
                    _typography.Label(stateBox,status,FitSingleLineStatusText(stateBox,status),_chinese,false,fit:true);
                    if (selected) DrawWardOutline(item,WorkSelectionInk);
                }
                y+=36;
            }
            string bottom=_wardKitOpen ? explanation : forecast.Supplies.TrimStart();
            if (string.IsNullOrEmpty(bottom)) return;
            _statusCaption.text=bottom;
            _statusLine.fontSize=_small.fontSize;
            float height=MeasureTextHeight(_statusLine,_statusCaption,rail.width-15)+9;
            DrawStatusPlate(new Rect(rail.x,y,rail.width,Mathf.Min(height,(_wardKitOpen ? 388 : 600)-y)),bottom);
        }
    }
}
